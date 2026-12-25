using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Terrizzza.RemotePlayer
{
    // Wire format, both directions: [u32 big-endian length][u8 type][payload], type 1 = UTF-8 JSON, 2 = JPEG, 3 = sound, 4 = H.264.
    [Serializable]
    class Msg
    {
        public string t, c, token, k, s;
        public double ts;
        public float x, y, lx, ly, rx, ry, lt, rt;
        public float[] v;
        public int b, side, kbps;
        public bool d;
    }

    [Serializable]
    class LogMsg
    {
        public string t = "log", m, st, dom;
        public int l, n;
    }

    [Serializable]
    class BusyMsg
    {
        public string t = "busy", s, d;
        public float p = -1;
    }

    [Serializable]
    class SizesMsg
    {
        public string t = "sizes";
        public string[] list;
        public int sel;
        public bool fit; // this viewer's window sets the size
        public int own; // our entry in the list, -1 if none
    }

    [InitializeOnLoad]
    static partial class RemotePlayerServer
    {
        // Captures waiting for the GPU plus frames not acknowledged yet, per viewer. More = smoother, fewer = less delay on slow links.
        const int LocalWindow = 4, RemoteWindow = 3;

        static TcpListener listener;
        static readonly System.Collections.Generic.List<Client> viewers = new System.Collections.Generic.List<Client>(); // editor thread only
        static readonly ConcurrentQueue<Msg> inbox = new ConcurrentQueue<Msg>();
        static double lastCapture, nextFrame, nextJpeg;
        static bool frameDue;
        static int lastFrameCount;
        static int gameRate, heldRate; // Application.targetFrameRate as the game set it, and as we left it
        static int captureSeq, encoding;
        // Reused, by size: allocating ~10 MB per frame stalls the Editor for half a second when it is collected.
        static readonly ConcurrentDictionary<int, ConcurrentQueue<byte[]>> pixelPools = new ConcurrentDictionary<int, ConcurrentQueue<byte[]>>();
        // Same-machine viewers have no bandwidth limit: full resolution, near-lossless JPEG.
        const int LocalQuality = 92;
        static string lastState;
        static int lastW, lastH;
        static EditorWindow gameView;
        internal static volatile int fpsCached = 60;
        // JPEG viewers get at most 60: more would only fill the network.
        const int JpegFps = 60;
        // Video on a data limit looks better with fewer frames, too.
        static int StreamFps => viewers.Exists(v => v.Video) && !viewers.Exists(v => v.Video && v.Kbps > 0) ? RemotePlayerSettings.Fps : Math.Min(RemotePlayerSettings.Fps, JpegFps);
        static int framesThisSecond;
        static double secondStart;
        public static int SentFps { get; private set; }

        // Console mirror: recent history is replayed to each new viewer; "dom" changes on every domain reload so the client can dedupe.
        const int LogHistory = 300;
        static readonly string domainId = Guid.NewGuid().ToString("N").Substring(0, 8);
        static readonly ConcurrentQueue<LogMsg> pendingLogs = new ConcurrentQueue<LogMsg>();
        static readonly System.Collections.Generic.List<LogMsg> logs = new System.Collections.Generic.List<LogMsg>();
        static int logSeq;
        static string lastBusy;
        static double lastBusySent;

        static readonly Assembly editorAsm = typeof(Editor).Assembly;
        static readonly Type gameViewType = editorAsm.GetType("UnityEditor.GameView");
        static readonly FieldInfo targetTexField = editorAsm.GetType("UnityEditor.PlayModeView")
            ?.GetField("m_TargetTexture", BindingFlags.NonPublic | BindingFlags.Instance);
        // Wakes the editor loop; without it an unfocused editor in Edit mode only ticks ~6 times per second.
        static readonly MethodInfo signalTick = typeof(EditorApplication).GetMethod("SignalTick", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        public static string Status { get; private set; } = "Stopped";

        static RemotePlayerServer()
        {
            // Import workers and batch-mode Editors run [InitializeOnLoad] too; only the interactive Editor may own the port.
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
            AssemblyReloadEvents.beforeAssemblyReload += () => { SendBusy("reloading", null, -1); Stop(); };
            Application.logMessageReceivedThreaded += OnLog;
            EditorApplication.quitting += () => { EndFit(true); Stop(); };
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += _ => Application.runInBackground = true;
            InitEditorControl();
            Restart();
        }

        public static void Restart()
        {
            Stop();
            fpsCached = RemotePlayerSettings.Fps;
            if (!RemotePlayerSettings.Enabled) return;
            if (targetTexField == null) { Status = "Error: GameView internals not found in this Unity version"; Debug.LogError("[RemotePlayer] " + Status); return; }
            try
            {
                listener = new TcpListener(IPAddress.Any, RemotePlayerSettings.Port);
                AllowRebindAfterReload(listener.Server);
                listener.Start();
                var l = listener;
                new Thread(() => AcceptLoop(l)) { IsBackground = true, Name = "RemotePlayer accept" }.Start();
                new Thread(() => TickLoop(l)) { IsBackground = true, Name = "RemotePlayer tick" }.Start();
                StartVideo(l);
                Status = "Listening on port " + RemotePlayerSettings.Port;
                StartAudio();
                StartWeb(RemotePlayerSettings.Port + 1);
            }
            catch (Exception e)
            {
                Status = "Error: " + e.Message;
                Debug.LogError("[RemotePlayer] " + Status);
            }
        }

        // Mono's ReuseAddress also sets SO_REUSEPORT on macOS, which let a second process bind the same port.
        // Plain SO_REUSEADDR only lets us rebind over our own TIME_WAIT sockets after a domain reload.
        [System.Runtime.InteropServices.DllImport("libc")]
        static extern int setsockopt(IntPtr fd, int level, int name, ref int value, int len);

        static void AllowRebindAfterReload(Socket s)
        {
            int on = 1;
            // SOL_SOCKET, SO_REUSEADDR. Windows needs neither.
            if (Application.platform == RuntimePlatform.OSXEditor) setsockopt(s.Handle, 0xFFFF, 0x4, ref on, 4);
            else if (Application.platform == RuntimePlatform.LinuxEditor) setsockopt(s.Handle, 1, 2, ref on, 4);
        }

        static void Stop()
        {
            try { listener?.Stop(); } catch { }
            listener = null;
            StopWeb();
            StopAudio();
            StopVideo();
            foreach (var v in viewers) v.Close();
            viewers.Clear();
            SpinWait.SpinUntil(() => Volatile.Read(ref encoding) == 0, 1000); // native encoders must not outlive a domain reload
            Status = "Stopped";
        }

        static void AcceptLoop(TcpListener l)
        {
            while (true)
            {
                TcpClient tcp;
                try { tcp = l.AcceptTcpClient(); } catch { return; }
                var ip = ((IPEndPoint)tcp.Client.RemoteEndPoint).Address;
                if (!IsLocalNetwork(ip)) { tcp.Close(); continue; }
                tcp.NoDelay = true;
                var c = new Client(tcp);
                new Thread(() => ReadLoop(c)) { IsBackground = true, Name = "RemotePlayer read" }.Start();
            }
        }

        static volatile bool wakePending;
        static int wakeSentAt;

        // One wake-up at a time, so they never pile up while the main thread is busy; retried after 1 s in case one is lost.
        static void WakeEditor()
        {
            if (wakePending && unchecked(Environment.TickCount - wakeSentAt) < 1000) return;
            wakePending = true;
            wakeSentAt = Environment.TickCount;
            if (signalTick != null) try { signalTick.Invoke(null, null); } catch { }
            WakeMacEditor(); // the signal only marks a tick as due; macOS still sleeps until its next event
        }

        static void TickLoop(TcpListener l)
        {
            while (listener == l)
            {
                if (viewers.Count > 0) WakeEditor();
                Thread.Sleep(1000 / Math.Max(10, fpsCached));
            }
        }

        // Only private ranges: LAN, loopback, link-local and 100.64/10 (common for VPN tunnels such as WireGuard).
        internal static bool IsLocalNetwork(IPAddress ip)
        {
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (IPAddress.IsLoopback(ip)) return true;
            if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || (ip.GetAddressBytes()[0] & 0xFE) == 0xFC;
            var b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && (b[1] & 0xF0) == 16) || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && (b[1] & 0xC0) == 64);
        }

        /// Also true when the viewer used this machine's LAN address instead of localhost.
        static bool IsSameMachine(TcpClient tcp)
        {
            var remote = ((IPEndPoint)tcp.Client.RemoteEndPoint).Address;
            return IPAddress.IsLoopback(remote) || remote.Equals(((IPEndPoint)tcp.Client.LocalEndPoint).Address);
        }

        static void ReadLoop(Client c)
        {
            var stream = c.Tcp.GetStream();
            var header = new byte[5];
            bool authed = false;
            try
            {
                while (true)
                {
                    ReadExact(stream, header, 5);
                    int len = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
                    if (len < 1 || len > 65536) return;
                    var payload = new byte[len - 1];
                    ReadExact(stream, payload, payload.Length);
                    if (header[4] == 1 && !HandleIncoming(c, payload, ref authed)) return;
                }
            }
            catch { }
            finally { c.Close(); }
        }

        /// One JSON message from a viewer (TCP or WebSocket). Returns false when the connection must close.
        static bool HandleIncoming(Client c, byte[] payload, ref bool authed)
        {
            var m = JsonUtility.FromJson<Msg>(Encoding.UTF8.GetString(payload));
            if (!authed)
            {
                if (m.t != "hello" || (m.token ?? "") != RemotePlayerSettings.CachedToken)
                {
                    c.SendJson("{\"t\":\"error\",\"m\":\"bad token\"}");
                    return false;
                }
                authed = true;
                inbox.Enqueue(new Msg { t = "_connected", ts = c.Id });
                return true;
            }
            if (m.t == "ack" && m.b == 4) c.VideoAck();
            else if (m.t == "ack") Interlocked.Decrement(ref c.InFlight);
            else if (m.t == "ping") c.SendJson("{\"t\":\"pong\",\"ts\":" + m.ts.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "}");
            else { m.ts = c.Id; inbox.Enqueue(m); }
            return true;
        }

        static void ReadExact(NetworkStream s, byte[] buf, int n)
        {
            int off = 0;
            while (off < n)
            {
                int r = s.Read(buf, off, n - off);
                if (r <= 0) throw new Exception("closed");
                off += r;
            }
        }

        static void OnLog(string message, string stack, LogType type)
        {
            int level = type == LogType.Log ? 0 : type == LogType.Warning ? 1 : 2;
            pendingLogs.Enqueue(new LogMsg { m = Truncate(message), st = Truncate(stack), l = level, dom = domainId, n = Interlocked.Increment(ref logSeq) });
        }

        static readonly PropertyInfo consoleFlags = editorAsm.GetType("UnityEditor.LogEntries")
            ?.GetProperty("consoleFlags", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        /// Entering Play: empties the mirror too when Unity's own console has "Clear on Play" on.
        static void ClearLogsOnPlay()
        {
            if (!(consoleFlags?.GetValue(null) is int flags) || (flags & 2) == 0) return; // ConsoleWindow.ConsoleFlags.ClearOnPlay
            while (pendingLogs.TryDequeue(out _)) { }
            logs.Clear();
            SendAll("{\"t\":\"clear\"}");
        }

        static string Truncate(string s) => s != null && s.Length > 4000 ? s.Substring(0, 4000) + "…" : s;

        static void SendBusy(string state, string detail, float progress)
        {
            lastBusy = state;
            lastBusySent = EditorApplication.timeSinceStartup;
            SendAll(JsonUtility.ToJson(new BusyMsg { s = state ?? "", d = detail, p = progress }));
        }

        static void UpdateBusy()
        {
            var (busy, detail, progress) = CompileState();
            if (busy == null || busy == "errors")
                busy = EditorApplication.isUpdating ? "importing"
                    : EditorApplication.isPlayingOrWillChangePlaymode != EditorApplication.isPlaying ? "switching" : busy;
            if (detail == null)
                foreach (var item in Progress.EnumerateItems())
                {
                    if (item.running) { detail = item.name; progress = item.indefinite ? -1 : item.progress; busy = busy ?? "working"; break; }
                }
            if (PendingPlay) detail = (detail == null ? "" : detail + " · ") + "Play al terminar";
            double now = EditorApplication.timeSinceStartup;
            if (busy != lastBusy || (busy != null && now - lastBusySent > 0.25)) SendBusy(busy, detail, progress);
        }

        static void Tick()
        {
            wakePending = false;
            EditorControlTick();
            while (inbox.TryDequeue(out var m)) Handle(m);
            if (viewers.RemoveAll(v => v.Closed) > 0) RemoteInput.ReleaseAll(); // a viewer leaving must not leave keys held
            while (pendingLogs.TryDequeue(out var log))
            {
                logs.Add(log);
                if (logs.Count > LogHistory) logs.RemoveAt(0);
                SendAll(JsonUtility.ToJson(log));
            }
            FitTick();
            AudioTick();
            HoldWindows(viewers.Count > 0 && !InternalEditorUtility.isApplicationActive);
            MatchGameRate();
            if (viewers.Count == 0) return;
            fpsCached = StreamFps;
            UpdateBusy();
            int sel = SelectedSize();
            if (sel != lastSizeSel) SendSizes(sel);

            string state = !EditorApplication.isPlaying ? "editing" : EditorApplication.isPaused ? "paused" : "playing";
            if (EditorApplication.isPlayingOrWillChangePlaymode != EditorApplication.isPlaying) state = "switching";
            if (state != lastState || lastW == 0) SendState(state);

            // Keep the Game view rendering while Unity is unfocused or the screen is locked.
            if (gameView == null) gameView = FindGameView();
            if (gameView == null) return;
            double now = EditorApplication.timeSinceStartup;
            // The Editor ticks faster than we stream. When the game runs at our rate or less, take each of its frames exactly
            // once; otherwise keep a fixed beat, not "so long since the last one", so that motion stays even.
            double period = 1.0 / StreamFps;
            int target = Application.targetFrameRate;
            bool everyFrame = state == "playing" && target > 0 && target <= StreamFps && now < nextFrame + 0.1;
            if (everyFrame ? Time.frameCount != lastFrameCount : now >= nextFrame)
            {
                nextFrame = nextFrame + period < now ? now + period : nextFrame + period;
                lastFrameCount = Time.frameCount;
                frameDue = true;
                if (now >= nextJpeg - period / 2)
                {
                    nextJpeg = Math.Max(now, nextJpeg + 1.0 / Math.Min(StreamFps, JpegFps));
                    foreach (var v in viewers) v.FrameDue();
                }
                gameView.Repaint();
                if (!EditorApplication.isPlaying) EditorApplication.QueuePlayerLoopUpdate();
            }

            if (now - secondStart >= 1)
            {
                SentFps = framesThisSecond;
                foreach (var v in viewers) v.AdaptQuality(Math.Min(StreamFps, JpegFps));
                framesThisSecond = 0;
                secondStart = now;
            }
            // A readback whose source texture is destroyed mid-flight (e.g. entering Play mode) may never call back.
            if (now - lastCapture > 1) foreach (var v in viewers) v.Readbacks = 0;
            if (!frameDue) return;
            // Each viewer gets frames at its own pace.
            var ready = viewers.FindAll(v => v.Ready(now));
            if (ready.Count == 0 && !viewers.Exists(v => v.Video)) return;

            var src = targetTexField.GetValue(gameView) as RenderTexture;
            if (src == null || !src.IsCreated()) return;
            lastCapture = now;
            frameDue = false;
            if (src.width != lastW || src.height != lastH) { lastW = src.width; lastH = src.height; SendState(state); }
            VideoTick(src, now);
            foreach (var same in ready.GroupBy(v => LimitedWidth(src, v.Side, v.Local ? src.width : RemotePlayerSettings.MaxWidth))) Capture(src, same.ToArray(), same.Key, now);
        }

        /// side: what the viewer asked for, as in "720p" (the short side of the picture); 0 = no limit.
        static int LimitedWidth(RenderTexture src, int side, int maxWidth)
        {
            if (side > 0) maxWidth = Math.Min(maxWidth, (int)Math.Round(src.width * (double)side / Math.Min(src.width, src.height)));
            return Math.Max(2, Math.Min(src.width, maxWidth));
        }

        /// Rendering more frames than anyone sees keeps the GPU full, and then all of them come late. Only while Unity is
        /// in the background: the game's own setting returns when it comes back or the last viewer leaves.
        static void MatchGameRate()
        {
            if (!EditorApplication.isPlaying) { heldRate = 0; return; } // Unity resets it by itself
            if (Application.targetFrameRate != heldRate) gameRate = Application.targetFrameRate; // set by the game just now
            bool hold = viewers.Count > 0 && !InternalEditorUtility.isApplicationActive && (gameRate <= 0 || gameRate > StreamFps);
            heldRate = hold ? StreamFps : gameRate;
            if (Application.targetFrameRate != heldRate) Application.targetFrameRate = heldRate;
        }

        /// The Game view texture is stored top-down, except on OpenGL, and JPEG encoding wants it bottom-up.
        /// Halves it as often as it can first: one big step skips pixels, and then edges flicker as they move.
        static void CopyScaled(RenderTexture src, RenderTexture target, bool upright)
        {
            var prevActive = RenderTexture.active;
            var prevFilter = src.filterMode;
            src.filterMode = FilterMode.Bilinear;
            var from = src;
            while (from.width >= target.width * 2)
            {
                var half = RenderTexture.GetTemporary(from.width / 2, Math.Max(1, from.height / 2), 0, target.format, RenderTextureReadWrite.sRGB);
                half.filterMode = FilterMode.Bilinear;
                Graphics.Blit(from, half);
                if (from != src) RenderTexture.ReleaseTemporary(from);
                from = half;
            }
            if (upright && SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(from, target, new Vector2(1, -1), new Vector2(0, 1));
            else Graphics.Blit(from, target);
            RenderTexture.active = prevActive; // Blit leaves the target active; releasing it then logs a warning
            if (from != src) RenderTexture.ReleaseTemporary(from);
            src.filterMode = prevFilter;
        }

        static void Capture(RenderTexture src, Client[] targets, int w, double now)
        {
            int h = Math.Max(1, src.height * w / src.width);
            var tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            CopyScaled(src, tmp, true);
            int seq = ++captureSeq;
            foreach (var t in targets) t.FrameTaken(now);
            var byQuality = targets.GroupBy(t => t.Quality).ToArray();
            AsyncGPUReadback.Request(tmp, 0, TextureFormat.RGBA32, req =>
            {
                foreach (var t in targets) t.Readbacks = Math.Max(0, t.Readbacks - 1);
                if (req.hasError) return;
                var data = req.GetData<byte>();
                if (pixelPools.Count > 8) pixelPools.Clear(); // left over from other sizes
                var pool = pixelPools.GetOrAdd(data.Length, _ => new ConcurrentQueue<byte[]>());
                if (!pool.TryDequeue(out var pixels)) pixels = new byte[data.Length];
                data.CopyTo(pixels);
                Interlocked.Increment(ref encoding);
                framesThisSecond++;
                foreach (var t in targets) Interlocked.Increment(ref t.InFlight);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    // Keeps encoding off the editor thread. Not EncodeNativeArrayToJPG: since Unity 6 that one is main thread only.
                    try
                    {
                        foreach (var same in byQuality)
                        {
                            byte[] jpg = ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_SRGB, (uint)w, (uint)h, 0, same.Key);
                            foreach (var t in same) t.SendFrame(seq, jpg);
                        }
                    }
                    finally { pool.Enqueue(pixels); Interlocked.Decrement(ref encoding); }
                });
            });
            RenderTexture.ReleaseTemporary(tmp);
            if (EditorApplication.isPaused) AsyncGPUReadback.WaitAllRequests(); // otherwise they only complete as the game advances
        }

        static void SendState(string state)
        {
            lastState = state;
            SendAll($"{{\"t\":\"state\",\"s\":\"{state}\",\"w\":{lastW},\"h\":{lastH}}}");
        }

        static EditorWindow FindGameView()
        {
            var views = Resources.FindObjectsOfTypeAll(gameViewType);
            return views.Length > 0 ? (EditorWindow)views[0] : EditorWindow.GetWindow(gameViewType, false, "Game", false);
        }

        static void Handle(Msg m)
        {
            if (m.t == "_connected")
            {
                // Any number of viewers; all of them see the game and can control it.
                var c = Client.ById((int)m.ts);
                if (c == null) return;
                c.Limit(0, 0);
                viewers.Add(c);
                lastState = null;
                lastBusy = "";
                lastSizeSel = -2;
                foreach (var log in logs) c.SendJson(JsonUtility.ToJson(log));
                Application.runInBackground = true;
                return;
            }
            if (m.t == "_ctl") { EditorCommand(m.c); return; } // localhost control endpoint
            switch (m.t)
            {
                case "cmd":
                    if (EditorCommand(m.c)) break;
                    if (m.c == "pause") EditorApplication.isPaused = !EditorApplication.isPaused;
                    else if (m.c == "step") EditorApplication.Step();
                    break;
                case "audio":
                    if (Client.ById((int)m.ts) is Client viewer) viewer.Audio = m.d;
                    break;
                case "video":
                    Client.ById((int)m.ts)?.StartVideo(m.d);
                    break;
                case "quality":
                    Client.ById((int)m.ts)?.Limit(m.side, m.kbps);
                    break;
                case "size":
                    SelectSize(m.b);
                    break;
                case "fit":
                    Fit(m);
                    break;
                default:
                    if (EditorApplication.isPlaying) RemoteInput.Handle(m, lastW, lastH);
                    break;
            }
        }

        public static int ViewerCount => viewers.Count;

        static void SendAll(string json) { foreach (var v in viewers) v.SendJson(json); }

        partial class Client
        {
            static int nextId;
            static readonly ConcurrentDictionary<int, Client> all = new ConcurrentDictionary<int, Client>();
            public readonly int Id = Interlocked.Increment(ref nextId);
            public readonly TcpClient Tcp;
            public bool Ws; // WebSocket framing instead of the native [len][type] framing
            public int InFlight;
            public volatile bool Closed;
            public volatile bool Audio; // off until the viewer asks for sound
            readonly object sendLock = new object();

            public readonly bool Local; // viewer on this same machine
            public Client(TcpClient tcp) { Tcp = tcp; Local = IsSameMachine(tcp); all[Id] = this; }
            public static System.Collections.Generic.ICollection<Client> All => all.Values;
            public static Client ById(int id) => all.TryGetValue(id, out var c) && !c.Closed ? c : null;

            // Editor thread only. Picture limits this viewer asked for; 0 = none.
            public int Side, Kbps, Quality, Readbacks;
            int missed, calm, patience;
            bool waiting, raised;
            double freeAt;
            volatile int lastBytes;
            int lastFrame;

            public void Limit(int side, int kbps)
            {
                Side = side <= 0 ? 0 : Math.Max(120, side);
                Kbps = kbps <= 0 ? 0 : Math.Max(500, kbps);
                Quality = Local && Kbps == 0 ? LocalQuality : RemotePlayerSettings.Quality;
                missed = calm = 0;
                patience = 10;
                freeAt = 0;
            }

            public void FrameDue()
            {
                if (waiting) missed++;
                waiting = true;
            }

            public bool Ready(double now) => waiting && !Video && now >= freeAt && InFlight + Readbacks < (Local ? LocalWindow : RemoteWindow);

            /// Under a data limit the next frame waits for as long as this one takes at that speed, so that they come evenly.
            public void FrameTaken(double now)
            {
                waiting = false;
                Readbacks++;
                if (Kbps > 0) freeAt = Math.Max(freeAt, now) + lastBytes * 8.0 / (Kbps * 1000.0); // this one's size is not known yet; they hardly change
            }

            /// Once a second. Changing the quality makes flat areas visibly jump, so it moves in rare steps: down when over a
            /// quarter of the frames were missed, up after some calm, which gets longer each time going up did not work.
            public void AdaptQuality(int rate)
            {
                bool slow = missed > rate / 4;
                missed = 0;
                if (Video || (Local && Kbps == 0)) return;
                calm = slow ? 0 : calm + 1;
                if (slow && Quality > 40)
                {
                    if (raised) patience = Math.Min(patience * 2, 160);
                    raised = false;
                    Quality = Math.Max(40, Quality - 10);
                }
                else if (calm >= patience && Quality < RemotePlayerSettings.Quality)
                {
                    raised = true;
                    calm = 0;
                    Quality += 10;
                }
                Quality = Math.Min(Quality, RemotePlayerSettings.Quality);
            }

            /// Frames are encoded in parallel; one that finishes after a newer one is dropped.
            public void SendFrame(int seq, byte[] jpg)
            {
                lock (sendLock)
                {
                    if (seq < lastFrame) { Interlocked.Decrement(ref InFlight); return; } // never sent, so never acknowledged
                    lastFrame = seq;
                    lastBytes = jpg.Length;
                    Send(2, jpg);
                }
            }

            public void SendJson(string json) => Send(1, Encoding.UTF8.GetBytes(json));

            public void Send(byte type, byte[] payload)
            {
                if (Closed) return;
                int len = payload.Length + 1;
                var header = Ws ? WsHeader(type == 1 ? 1 : 2, payload.Length)
                    : new byte[] { (byte)(len >> 24), (byte)(len >> 16), (byte)(len >> 8), (byte)len, type };
                try
                {
                    lock (sendLock)
                    {
                        var s = Tcp.GetStream();
                        s.Write(header, 0, header.Length);
                        s.Write(payload, 0, payload.Length);
                    }
                }
                catch { Close(); }
            }

            public void Close()
            {
                Closed = true;
                all.TryRemove(Id, out _);
                try { Tcp.Close(); } catch { }
            }
        }
    }
}
