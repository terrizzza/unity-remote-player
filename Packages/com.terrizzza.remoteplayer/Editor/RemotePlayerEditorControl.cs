using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

namespace Terrizzza.RemotePlayer
{
    // Keeps the Editor usable while the Mac is locked or Unity is unfocused: auto-refresh on file changes,
    // editor commands (refresh, save, recompile, restart, quit), compile progress/errors and a queued Play.
    static partial class RemotePlayerServer
    {
        const string PendingPlayKey = "RemotePlayer.pendingPlay";
        static double nextRefresh, lastStatus;
        static int compiled, compileTotal;
        static string lastAssembly;
        static readonly List<string> compileErrors = new List<string>();
        static volatile string statusJson = "{}";

        static void InitEditorControl()
        {
            KeepAwake();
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

        static bool EditorBusy => EditorApplication.isCompiling || EditorApplication.isUpdating;
        static bool PendingPlay => SessionState.GetBool(PendingPlayKey, false);

        static void EditorControlTick()
        {
            double now = EditorApplication.timeSinceStartup;
            // Unity only refreshes assets when it gains focus; refresh ourselves so edits made while locked compile.
            if (!InternalEditorUtility.isApplicationActive && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorBusy && now >= nextRefresh)
            {
                AssetDatabase.Refresh();
                double took = EditorApplication.timeSinceStartup - now;
                nextRefresh = EditorApplication.timeSinceStartup + Math.Max(2, took * 20); // back off on big projects
            }
            if (PendingPlay && !EditorBusy)
            {
                SessionState.EraseBool(PendingPlayKey);
                if (!EditorUtility.scriptCompilationFailed) EditorApplication.isPlaying = true;
            }
            if (now - lastStatus > 0.25)
            {
                lastStatus = now;
                statusJson = "{\"state\":\"" + (!EditorApplication.isPlaying ? "editing" : EditorApplication.isPaused ? "paused" : "playing")
                    + "\",\"compiling\":" + Json(EditorApplication.isCompiling) + ",\"importing\":" + Json(EditorApplication.isUpdating)
                    + ",\"compileErrors\":" + Json(EditorUtility.scriptCompilationFailed) + ",\"pendingPlay\":" + Json(PendingPlay)
                    + ",\"focused\":" + Json(InternalEditorUtility.isApplicationActive) + "}";
            }
        }

        static string Json(bool b) => b ? "true" : "false";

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
                    SaveAll();
                    EditorApplication.OpenProject(Directory.GetParent(Application.dataPath).FullName);
                    return true;
                case "quit":
                    if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                    SaveAll();
                    EditorApplication.Exit(0);
                    return true;
            }
            return false;
        }

        static void SaveAll()
        {
            if (!EditorApplication.isPlaying) EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
        }

        // App Nap throttles a hidden or locked Unity; a user-initiated activity keeps it running at full speed.
        const string ObjC = "/usr/lib/libobjc.dylib";
        [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
        [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Msg0(IntPtr target, IntPtr sel);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr MsgStr(IntPtr target, IntPtr sel, string utf8);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr MsgActivity(IntPtr target, IntPtr sel, ulong options, IntPtr reason);

        static void KeepAwake()
        {
            if (Application.platform != RuntimePlatform.OSXEditor || SessionState.GetBool("RemotePlayer.awake", false)) return;
            try
            {
                var reason = MsgStr(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), "Remote Player for Unity");
                var info = Msg0(objc_getClass("NSProcessInfo"), sel_registerName("processInfo"));
                var activity = MsgActivity(info, sel_registerName("beginActivityWithOptions:reason:"), 0x00FFFFFFUL, reason); // NSActivityUserInitiatedAllowingIdleSystemSleep
                Msg0(activity, sel_registerName("retain")); // held for the life of the process
                SessionState.SetBool("RemotePlayer.awake", true);
            }
            catch (Exception e) { Debug.LogWarning("[RemotePlayer] Could not disable App Nap: " + e.Message); }
        }
    }
}
