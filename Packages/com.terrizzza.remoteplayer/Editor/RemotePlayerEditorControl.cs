using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Terrizzza.RemotePlayer
{
    // Keeps the Editor usable while the Mac is locked or Unity is unfocused: auto-refresh on file changes,
    // editor commands (refresh, save, recompile, restart, quit), compile progress/errors and a queued Play.
    static partial class RemotePlayerServer
    {
        const string PendingPlayKey = "RemotePlayer.pendingPlay", PendingQuitKey = "RemotePlayer.pendingQuit", CommandsKey = "RemotePlayer.commands";
        static double nextRefresh, lastStatus;
        static int compiled, compileTotal;
        static string lastAssembly;
        static readonly List<string> compileErrors = new List<string>();
        static volatile string statusJson = "{}";
        static string unsaved = ""; // what the last save, restart or quit could not save

        static void InitEditorControl()
        {
            foreach (var c in SessionState.GetString(CommandsKey, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)) inbox.Enqueue(new Msg { t = "_ctl", c = c });
            SessionState.EraseString(CommandsKey);
            KeepAwake();
            CreateWakeEvent();
            // A slow reload leaves time to switch to another app, so it is held whether or not Unity is in front now.
            HoldActivation(EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying);
            EditorApplication.playModeStateChanged += s =>
            {
                HoldActivation(s == PlayModeStateChange.ExitingEditMode);
                if (s == PlayModeStateChange.ExitingEditMode) { KeepInBackground(); ClearLogsOnPlay(); }
                else if (s == PlayModeStateChange.EnteredPlayMode) GameViewCall("ClearStartView");
            };
            EditorApplication.pauseStateChanged += s => { if (s == PauseState.Unpaused) KeepInBackground(); }; // resuming focuses the Game view too
            CompilationPipeline.compilationStarted += _ =>
            {
                compiled = 0;
                lastAssembly = null;
                compileErrors.Clear();
                // shortcut: total counts every Editor assembly, though Unity often recompiles only some; the bar may end early.
                compileTotal = CompilationPipeline.GetAssemblies(AssembliesType.Editor).Length;
            };
            CompilationPipeline.assemblyCompilationFinished += (path, messages) =>
            {
                compiled++;
                lastAssembly = Path.GetFileNameWithoutExtension(path);
                foreach (var m in messages) if (m.type == CompilerMessageType.Error) compileErrors.Add(m.message);
            };
        }

        /// Commands already answered with "ok" that a domain reload would drop: a slow one leaves seconds for them to arrive.
        static void KeepCommands()
        {
            var commands = new List<string>();
            while (inbox.TryDequeue(out var m)) if (m.t == "_ctl" || m.t == "cmd") commands.Add(m.c);
            SessionState.SetString(CommandsKey, string.Join("\n", commands));
        }

        static bool EditorBusy => EditorApplication.isCompiling || EditorApplication.isUpdating;
        static bool PendingPlay => SessionState.GetBool(PendingPlayKey, false);

        static void EditorControlTick()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) HoldActivation(false); // Play was cancelled
            double now = EditorApplication.timeSinceStartup;
            // Unity only refreshes assets when it gains focus; refresh ourselves so edits made while locked compile.
            if (!InternalEditorUtility.isApplicationActive && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorBusy && now >= nextRefresh)
            {
                AssetDatabase.Refresh();
                double took = EditorApplication.timeSinceStartup - now;
                nextRefresh = EditorApplication.timeSinceStartup + Math.Max(2, took * 100); // scanning a big project stalls the stream; Play and /control/refresh refresh at once
            }
            if (PendingPlay && !EditorBusy)
            {
                SessionState.EraseBool(PendingPlayKey);
                if (!EditorUtility.scriptCompilationFailed) EditorApplication.isPlaying = true;
            }
            if (SessionState.GetBool(PendingQuitKey, false) && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SessionState.EraseBool(PendingQuitKey);
                Quit();
            }
            if (now - lastStatus > 0.25)
            {
                lastStatus = now;
                statusJson = "{\"state\":\"" + (!EditorApplication.isPlaying ? "editing" : EditorApplication.isPaused ? "paused" : "playing")
                    + "\",\"compiling\":" + Json(EditorApplication.isCompiling) + ",\"importing\":" + Json(EditorApplication.isUpdating)
                    + ",\"compileErrors\":" + Json(EditorUtility.scriptCompilationFailed) + ",\"pendingPlay\":" + Json(PendingPlay)
                    + ",\"focused\":" + Json(InternalEditorUtility.isApplicationActive) + ",\"unsaved\":" + Json(unsaved) + "}";
            }
        }

        static string Json(bool b) => b ? "true" : "false";
        static string Json(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", "") + "\"";

        /// Detail and progress for the busy overlay while compiling, or the first error once compilation failed.
        static (string busy, string detail, float progress) CompileState()
        {
            if (EditorApplication.isCompiling)
                return ("compiling", lastAssembly == null ? null : $"{lastAssembly} ({compiled}/{compileTotal})",
                    compileTotal > 0 ? Math.Min(0.99f, (float)compiled / compileTotal) : -1);
            if (EditorUtility.scriptCompilationFailed && !EditorApplication.isUpdating)
                return ("errors", compileErrors.Count > 0 ? $"{compileErrors.Count} · {compileErrors[0]}" : "Revisa la consola", -1);
            return (null, null, -1);
        }

        /// Commands from viewers and from the localhost control endpoint. Returns false for unknown commands.
        static bool EditorCommand(string c)
        {
            switch (c)
            {
                case "play":
                    AssetDatabase.Refresh(); // unfocused, Unity has not seen the latest edits yet
                    if (EditorBusy) SessionState.SetBool(PendingPlayKey, true); // enters Play once compilation finishes
                    else EditorApplication.isPlaying = true;
                    return true;
                case "stop":
                    SessionState.EraseBool(PendingPlayKey);
                    EditorApplication.isPlaying = false;
                    return true;
                case "refresh":
                    AssetDatabase.Refresh();
                    return true;
                case "save":
                    SaveAll();
                    return true;
                case "recompile":
                    AssetDatabase.Refresh();
                    CompilationPipeline.RequestScriptCompilation();
                    return true;
                case "restart":
                    if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return true; } // send again once stopped
                    if (!SaveAll()) return true;
                    EditorApplication.OpenProject(Directory.GetParent(Application.dataPath).FullName);
                    return true;
                case "quit":
                    // Leaving Play takes some frames, and until then the scenes as they were before Play cannot be saved.
                    if (EditorApplication.isPlayingOrWillChangePlaymode)
                    {
                        SessionState.EraseBool(PendingPlayKey);
                        SessionState.SetBool(PendingQuitKey, true);
                        EditorApplication.isPlaying = false;
                    }
                    else Quit();
                    return true;
            }
            return false;
        }

        /// Exit closes without asking, so it only goes ahead once nothing would be lost.
        static void Quit()
        {
            if (SaveAll()) EditorApplication.Exit(0);
        }

        /// Never opens a dialog: with nobody in front of this computer it would block Unity for good. SaveOpenScenes opens one for a
        /// scene without a file, even an untouched one. Returns false if something is still unsaved, and says what in the status.
        static bool SaveAll()
        {
            var failed = new List<string>();
            if (!EditorApplication.isPlaying)
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded || !scene.isDirty) continue;
                    bool untitled = scene.path == "";
                    string path = untitled ? AssetDatabase.GenerateUniqueAssetPath("Assets/Untitled.unity") : scene.path;
                    if (!CanWrite(path) || !EditorSceneManager.SaveScene(scene, path)) failed.Add(path);
                    else if (untitled) Debug.Log("[RemotePlayer] Scene saved as " + path);
                }
                var prefab = PrefabStageUtility.GetCurrentPrefabStage();
                if (prefab != null && prefab.scene.isDirty)
                {
                    bool saved = false;
                    if (CanWrite(prefab.assetPath)) PrefabUtility.SaveAsPrefabAsset(prefab.prefabContentsRoot, prefab.assetPath, out saved);
                    if (saved) prefab.ClearDirtiness();
                    else failed.Add(prefab.assetPath);
                }
            }
            AssetDatabase.SaveAssets();
            // Import settings not applied, graphs and the like. Their own save may ask something, so they are left to the user.
            foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (window.hasUnsavedChanges) failed.Add(window.titleContent.text);
            unsaved = string.Join(", ", failed);
            if (unsaved == "") return true;
            Debug.LogError("[RemotePlayer] Not saved: " + unsaved + ". Unity will not be closed or restarted from here until it is.");
            return false;
        }

        /// Saving over a read-only file opens a dialog.
        static bool CanWrite(string path) => !File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReadOnly) == 0;

        // App Nap throttles a hidden or locked Unity; a user-initiated activity keeps it running at full speed.
        const string ObjC = "/usr/lib/libobjc.dylib";
        [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
        [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Msg0(IntPtr target, IntPtr sel);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr MsgStr(IntPtr target, IntPtr sel, string utf8);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr MsgActivity(IntPtr target, IntPtr sel, ulong options, IntPtr reason);

        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void MsgPost(IntPtr target, IntPtr sel, IntPtr ev, [MarshalAs(UnmanagedType.I1)] bool atStart);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr MsgEvent(IntPtr target, IntPtr sel, ulong type, double x, double y, ulong flags, double time, long window, IntPtr context, short subtype, long data1, long data2);

        static IntPtr macApp, wakeEvent, postSel;

        /// Unfocused in Edit mode, macOS Unity sleeps ~200 ms waiting for an event and SignalTick does not wake it; an empty event does.
        static void CreateWakeEvent()
        {
            if (Application.platform != RuntimePlatform.OSXEditor) return;
            try
            {
                postSel = sel_registerName("postEvent:atStart:");
                macApp = Msg0(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
                var ev = MsgEvent(objc_getClass("NSEvent"), sel_registerName("otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:"),
                    15, 0, 0, 0, 0, 0, IntPtr.Zero, 0, 0, 0); // NSEventTypeApplicationDefined
                wakeEvent = Msg0(ev, sel_registerName("retain"));
            }
            catch (Exception e) { Debug.LogWarning("[RemotePlayer] Could not create the wake event: " + e.Message); }
        }

        static void WakeMacEditor()
        {
            if (wakeEvent != IntPtr.Zero) MsgPost(macApp, postSel, wakeEvent, false);
        }

        const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static EditorWindow ViewToPlay() =>
            editorAsm.GetType("UnityEditor.PlayModeView")?.GetMethod("GetCorrectPlayModeViewToFocus", any)?.Invoke(null, null) as EditorWindow;

        static void GameViewCall(string method)
        {
            var view = ViewToPlay();
            var parent = view == null ? null : typeof(EditorWindow).GetField("m_Parent", any)?.GetValue(view);
            if (parent != null) editorAsm.GetType("UnityEditor.GUIView")?.GetMethod(method, any)?.Invoke(parent, null);
        }

        /// Entering Play or resuming, Unity focuses the Game view, which raises its window and restores it if minimized, on every
        /// platform. Unity skips that step when it believes it was already done, so with Unity in the background it is told so.
        static void KeepInBackground()
        {
            try
            {
                var layout = editorAsm.GetType("UnityEditor.WindowLayout");
                var stateType = editorAsm.GetType("UnityEditor.WindowFocusState");
                var focusState = stateType.GetProperty("instance", any).GetValue(null);
                bool background = !InternalEditorUtility.isApplicationActive
                    || macApp != IntPtr.Zero && Msg0(macApp, sel_registerName("mainWindow")) == IntPtr.Zero; // a Mac app stays active when minimized
                stateType.GetField("m_CurrentlyInPlayMode", any).SetValue(focusState, background);
                if (!background) return;
                // The rest of the skipped step: remember what to go back to on Stop, and show the Game tab.
                bool maximized = layout.GetMethod("GetMaximizedWindow", any).Invoke(null, null) as EditorWindow != null;
                stateType.GetField("m_WasMaximizedBeforePlay", any).SetValue(focusState, maximized);
                var view = ViewToPlay();
                if (view == null) return;
                if (!maximized)
                {
                    layout.GetMethod("SaveCurrentFocusedWindowInSameDock", any).Invoke(null, new object[] { view });
                    view.ShowTab();
                }
                if (!EditorApplication.isPlaying) GameViewCall("SetAsStartView"); // or Awake sees a wrong Screen size
                GameViewCall("SetAsLastPlayModeView");
            }
            catch (Exception e) { Debug.LogWarning("[RemotePlayer] Could not keep Unity in the background: " + e.Message); }
        }

        [DllImport(ObjC)] static extern IntPtr class_getInstanceMethod(IntPtr cls, IntPtr sel);
        [DllImport(ObjC)] static extern IntPtr method_getImplementation(IntPtr method);
        [DllImport(ObjC)] static extern IntPtr method_setImplementation(IntPtr method, IntPtr implementation);

        const string ActivateKey = "RemotePlayer.activate"; // Unity's own implementation while held; must outlive the domain reload

        /// Entering Play, Unity focuses the Game view and brings the whole app to the front. While held, that activation does nothing;
        /// clicks, the Dock and Cmd-Tab do not go through it.
        static void HoldActivation(bool hold)
        {
            if (Application.platform != RuntimePlatform.OSXEditor) return;
            string original = SessionState.GetString(ActivateKey, "");
            if (hold == (original != "")) return;
            try
            {
                var activate = class_getInstanceMethod(objc_getClass("NSApplication"), sel_registerName("activateIgnoringOtherApps:"));
                if (activate == IntPtr.Zero) return;
                if (hold)
                {
                    SessionState.SetString(ActivateKey, method_getImplementation(activate).ToInt64().ToString());
                    // -[NSObject self] does nothing and, unlike a C# callback, survives the domain reload.
                    method_setImplementation(activate, method_getImplementation(class_getInstanceMethod(objc_getClass("NSObject"), sel_registerName("self"))));
                }
                else
                {
                    method_setImplementation(activate, new IntPtr(long.Parse(original)));
                    SessionState.EraseString(ActivateKey);
                }
            }
            catch (Exception e) { Debug.LogWarning("[RemotePlayer] Could not keep Unity in the background: " + e.Message); }
        }

        static void KeepAwake()
        {
            if (Application.platform != RuntimePlatform.OSXEditor || SessionState.GetBool("RemotePlayer.awake", false)) return;
            try
            {
                var reason = MsgStr(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), "Unity Remote Player");
                var info = Msg0(objc_getClass("NSProcessInfo"), sel_registerName("processInfo"));
                var activity = MsgActivity(info, sel_registerName("beginActivityWithOptions:reason:"), 0x00FFFFFFUL, reason); // NSActivityUserInitiatedAllowingIdleSystemSleep
                Msg0(activity, sel_registerName("retain")); // held for the life of the process
                SessionState.SetBool("RemotePlayer.awake", true);
            }
            catch (Exception e) { Debug.LogWarning("[RemotePlayer] Could not disable App Nap: " + e.Message); }
        }
    }
}
