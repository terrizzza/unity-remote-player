#!/usr/bin/env python3
"""/control/quit really closes Unity, never waits on a dialog and never drops unsaved work.
Usage: quit_test.py <Unity executable>, e.g. ".../6000.3.27f2/Editor/Unity.exe" or "/Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/MacOS/Unity"
Makes a temporary project, opens Unity on it three times and deletes it. Close any other Editor with this package first: the ports are
the default ones, without a PIN."""
import http.client, json, os, pathlib, shutil, stat, subprocess, sys, tempfile, time

unity = sys.argv[1]
package = pathlib.Path(__file__).resolve().parent.parent / "Packages" / "com.terrizzza.remoteplayer"

HELPER = """
using System; using System.IO; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
class UnsavedWindow : EditorWindow { }
[InitializeOnLoad] static class Helper
{
    static Helper()
    {
        EditorApplication.update += Tick;
        UnityEditor.Compilation.CompilationPipeline.compilationFinished += _ =>
        {
            if (!File.Exists("slow.txt")) return;
            File.Delete("slow.txt");
            System.Threading.Thread.Sleep(3000);
        };
    }
    static void Tick()
    {
        if (!File.Exists("do.txt")) return;
        string[] a; try { a = File.ReadAllText("do.txt").Split(' '); File.Delete("do.txt"); } catch (IOException) { return; }
        string result = "ok";
        try { Do(a); } catch (Exception e) { result = e.ToString(); }
        File.WriteAllText("done.tmp", result); File.Move("done.tmp", "done.txt");
    }
    static void Do(string[] a)
    {
        if (a[0] == "object") { new GameObject(a[1]); EditorSceneManager.MarkAllScenesDirty(); }
        if (a[0] == "window")
        {
            var w = EditorWindow.GetWindow<UnsavedWindow>("Unsaved thing");
            typeof(EditorWindow).GetProperty("hasUnsavedChanges").SetValue(w, a[1] == "on");
            if (a[1] != "on") w.Close();
        }
        if (a[0] == "prefab")
        {
            var g = new GameObject("Root"); PrefabUtility.SaveAsPrefabAsset(g, "Assets/P.prefab"); UnityEngine.Object.DestroyImmediate(g);
            var stage = PrefabStageUtility.OpenPrefab("Assets/P.prefab");
            new GameObject(a[1]).transform.SetParent(stage.prefabContentsRoot.transform);
            EditorSceneManager.MarkSceneDirty(stage.scene);
        }
    }
}
"""

def control(command):
    c = http.client.HTTPConnection("127.0.0.1", 47801, timeout=3)
    try:
        c.request("GET", "/control/" + command)
        return json.loads(c.getresponse().read())
    finally: c.close()

def until(check, what, seconds):
    end = time.time() + seconds
    while time.time() < end:
        try:
            if check(): return
        except (OSError, http.client.HTTPException, ValueError): pass
        time.sleep(0.3)
    log = project / "editor.log"
    if log.exists(): print(*log.read_text(errors="replace").splitlines()[-25:], sep="\n")
    try: print(control("status"))
    except (OSError, http.client.HTTPException): print("no answer")
    raise SystemExit("FAIL: " + what)

def do(command):
    done = project / "done.txt"
    done.unlink(missing_ok=True)
    (project / "do.tmp").write_text(command)
    os.replace(project / "do.tmp", project / "do.txt")
    until(done.exists, "no answer to " + command, 30)
    assert done.read_text() == "ok", done.read_text()

def open_unity():
    global editor
    editor = subprocess.Popen([unity, "-projectPath", str(project), "-logFile", str(project / "editor.log")])
    until(lambda: (s := control("status")).get("state") == "editing" and not s["compiling"] and not s["importing"], "Unity did not open", 300)

def quit_closes(name):
    control("quit")
    until(lambda: editor.poll() is not None, f"{name}: Unity is still open", 60)
    assert editor.returncode == 0, (name, editor.returncode)

def quit_refused(name, what):
    control("quit")
    until(lambda: what in control("status")["unsaved"], f"{name}: the status does not say {what}", 10)
    time.sleep(2)
    assert editor.poll() is None, name + ": Unity closed and lost it"

try: control("status")
except OSError: pass
else: raise SystemExit("An Editor is already open with this package. Close it first.")

project = pathlib.Path(tempfile.mkdtemp(prefix="urp-quit-")).resolve()
assets, editor = project / "Assets", None
try:
    subprocess.run([unity, "-batchmode", "-quit", "-createProject", str(project), "-logFile", str(project / "create.log")], check=True)
    manifest = project / "Packages" / "manifest.json"
    m = json.loads(manifest.read_text())
    m["dependencies"]["com.terrizzza.remoteplayer"] = "file:" + package.as_posix()
    manifest.write_text(json.dumps(m))
    (assets / "Editor").mkdir(parents=True)
    (assets / "Editor" / "Helper.cs").write_text(HELPER)

    open_unity()
    quit_closes("new scene")
    assert not list(assets.glob("*.unity")), "an untouched scene was saved"
    print("OK closes with a scene that was never saved")

    open_unity()
    do("object InNewScene")
    do("prefab InPrefab")
    do("window on")
    quit_refused("window", "Unsaved thing")
    do("window off")
    # Unity stops for a while after compiling and then reloads: a command that arrives in between must not be lost.
    slow = project / "slow.txt"
    slow.touch()
    (assets / "Editor" / "Another.cs").write_text("class Another { }")
    control("refresh")
    until(lambda: not slow.exists(), "it did not compile", 60)
    time.sleep(1)
    quit_closes("reloading")
    scene, prefab = assets / "Untitled.unity", assets / "P.prefab"
    assert "InNewScene" in scene.read_text(), "new scene lost"
    assert "InPrefab" in prefab.read_text(), "prefab lost"
    print("OK saves a new scene and an open prefab, does not close over a window with changes, and remembers the command if it reloads")

    open_unity()
    do("object BeforePlay")
    scene.chmod(stat.S_IREAD)
    quit_refused("read-only", scene.name)
    scene.chmod(stat.S_IREAD | stat.S_IWRITE)
    control("play")
    until(lambda: control("status").get("state") == "playing", "no Play", 60)
    quit_closes("playing")
    assert "BeforePlay" in scene.read_text(), "changes made before Play lost"
    print("OK does not close over a file it cannot write, and saves what was changed before Play")
finally:
    if editor and editor.poll() is None: editor.kill(); editor.wait()
    time.sleep(1)
    def writable(remove, path, _): os.chmod(path, stat.S_IWRITE); remove(path)
    shutil.rmtree(project, onerror=writable)
