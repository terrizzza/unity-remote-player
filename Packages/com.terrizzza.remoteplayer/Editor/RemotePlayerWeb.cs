using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace Terrizzza.RemotePlayer
{
    // Web client: serves Web~/index.html on Port+1 and upgrades /ws to a WebSocket carrying the same JSON/JPEG messages.
    static partial class RemotePlayerServer
    {
        static TcpListener webListener;
        static string webPagePath;
        public static string WebStatus { get; private set; } = "Stopped";

        static void StartWeb(int port)
        {
            webPagePath = Path.Combine(UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(RemotePlayerServer).Assembly)?.resolvedPath ?? "", "Web~", "index.html");
            try
            {
                webListener = new TcpListener(IPAddress.Any, port);
                AllowRebindAfterReload(webListener.Server);
                webListener.Start();
                var l = webListener;
                new Thread(() => WebAcceptLoop(l)) { IsBackground = true, Name = "RemotePlayer web" }.Start();
                WebStatus = "http://<this computer>:" + port;
            }
            catch (Exception e)
            {
                WebStatus = "Error: " + e.Message;
                Debug.LogError("[RemotePlayer] Web: " + e.Message);
            }
        }

        static void StopWeb()
        {
            try { webListener?.Stop(); } catch { }
            webListener = null;
            WebStatus = "Stopped";
        }

        static void WebAcceptLoop(TcpListener l)
        {
            while (true)
            {
                TcpClient tcp;
                try { tcp = l.AcceptTcpClient(); } catch { return; }
                if (!IsLocalNetwork(((IPEndPoint)tcp.Client.RemoteEndPoint).Address)) { tcp.Close(); continue; }
                tcp.NoDelay = true;
                new Thread(() => ServeHttp(tcp)) { IsBackground = true, Name = "RemotePlayer http" }.Start();
            }
        }

        static void ServeHttp(TcpClient tcp)
        {
            try
            {
                var stream = tcp.GetStream();
                string request = ReadHeaders(stream);
                var lines = request.Split(new[] { "\r\n" }, StringSplitOptions.None);
                var parts = lines[0].Split(' ');
                string path = parts.Length > 1 ? parts[1] : "/";
                if (!IsLocalName(Header(lines, "Host")))
                {
                    Reply(stream, "403 Forbidden", "text/plain", Encoding.UTF8.GetBytes("Open it by IP address or by a local name, such as my-computer.local"));
                    tcp.Close();
                    return;
                }
                string wsKey = Header(lines, "Sec-WebSocket-Key"), origin = Header(lines, "Origin");
                // Any web page open in a browser of this network could reach us through it; only our own page may.
                bool foreign = Header(lines, "Sec-Fetch-Site") == "cross-site" || (origin != null && !origin.EndsWith("//" + Header(lines, "Host"), StringComparison.OrdinalIgnoreCase));
                if (foreign && (path == "/ws" || path.StartsWith("/control/")))
                {
                    Reply(stream, "403 Forbidden", "text/plain", Encoding.UTF8.GetBytes("Not from another site"));
                    tcp.Close();
                    return;
                }

                if (path == "/ws" && wsKey != null)
                {
                    string accept = Convert.ToBase64String(SHA1.Create().ComputeHash(Encoding.ASCII.GetBytes(wsKey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                    var hs = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                    stream.Write(hs, 0, hs.Length);
                    WsReadLoop(new Client(tcp) { Ws = true });
                    return;
                }
                // Localhost-only control for agents: /control/status, /control/<refresh|save|recompile|restart|quit|play|stop>.
                if (path.StartsWith("/control/") && IPAddress.IsLoopback(((IPEndPoint)tcp.Client.RemoteEndPoint).Address))
                {
                    int wait = 0;
                    // A token from before the PIN never applied here, and scripts may rely on that.
                    var access = RemotePlayerSettings.IsPin(RemotePlayerSettings.CachedToken)
                        ? CheckAccess(IPAddress.Loopback, Header(lines, "X-Pin"), out wait) : Access.Granted;
                    if (access != Access.Granted)
                    {
                        Reply(stream, access == Access.Locked ? "429 Too Many Requests" : "401 Unauthorized", "application/json",
                            Encoding.UTF8.GetBytes(access == Access.Locked ? "{\"error\":\"locked\",\"wait\":" + wait + "}" : "{\"error\":\"send the PIN in the X-Pin header\"}"));
                        tcp.Close();
                        return;
                    }
                    string cmd = path.Substring(9);
                    if (cmd != "status") inbox.Enqueue(new Msg { t = "_ctl", c = cmd });
                    Reply(stream, "200 OK", "application/json", Encoding.UTF8.GetBytes(cmd == "status" ? statusJson : "{\"ok\":true}"));
                    tcp.Close();
                    return;
                }
                string icon = Path.Combine(Path.GetDirectoryName(webPagePath), "icon.png");
                if (path == "/icon.png" && File.Exists(icon))
                {
                    Reply(stream, "200 OK", "image/png", File.ReadAllBytes(icon));
                    tcp.Close();
                    return;
                }
                // Browsers only offer hardware video decoding on localhost (or https).
                if (path == "/" && IsSameMachine(tcp) && !IPAddress.IsLoopback(((IPEndPoint)tcp.Client.RemoteEndPoint).Address))
                {
                    var redirect = Encoding.ASCII.GetBytes("HTTP/1.1 302 Found\r\nLocation: http://localhost:" + ((IPEndPoint)tcp.Client.LocalEndPoint).Port
                        + "/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    stream.Write(redirect, 0, redirect.Length);
                    tcp.Close();
                    return;
                }
                bool page = path == "/" || path.StartsWith("/?") || path == "/index.html";
                byte[] body = page && File.Exists(webPagePath) ? File.ReadAllBytes(webPagePath) : Encoding.UTF8.GetBytes("Not found");
                Reply(stream, page ? "200 OK" : "404 Not Found", page ? "text/html; charset=utf-8" : "text/plain", body);
            }
            catch { }
            try { tcp.Close(); } catch { }
        }

        static string Header(string[] lines, string name)
        {
            foreach (var line in lines)
                if (line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)) return line.Substring(name.Length + 1).Trim();
            return null;
        }

        static void Reply(NetworkStream stream, string status, string type, byte[] body)
        {
            var h = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + type
                + "\r\nCache-Control: no-store\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
            stream.Write(h, 0, h.Length);
            stream.Write(body, 0, body.Length);
        }

        static string ReadHeaders(NetworkStream s)
        {
            var sb = new StringBuilder();
            var b = new byte[1];
            while (sb.Length < 8192)
            {
                if (s.Read(b, 0, 1) <= 0) throw new Exception("closed");
                sb.Append((char)b[0]);
                if (sb.Length >= 4 && sb[sb.Length - 1] == '\n' && sb[sb.Length - 2] == '\r' && sb[sb.Length - 3] == '\n' && sb[sb.Length - 4] == '\r') break;
            }
            return sb.ToString();
        }

        static void WsReadLoop(Client c)
        {
            var stream = c.Tcp.GetStream();
            var head = new byte[2];
            var mask = new byte[4];
            bool authed = false;
            try
            {
                while (true)
                {
                    ReadExact(stream, head, 2);
                    int opcode = head[0] & 0x0F;
                    long len = head[1] & 0x7F;
                    if (len == 126) { var e = new byte[2]; ReadExact(stream, e, 2); len = (e[0] << 8) | e[1]; }
                    else if (len == 127) { var e = new byte[8]; ReadExact(stream, e, 8); len = 0; for (int i = 0; i < 8; i++) len = (len << 8) | e[i]; }
                    if (len > 65536 || (head[1] & 0x80) == 0) return; // clients must mask; cap size like the TCP path
                    ReadExact(stream, mask, 4);
                    var payload = new byte[len];
                    ReadExact(stream, payload, (int)len);
                    for (int i = 0; i < payload.Length; i++) payload[i] ^= mask[i & 3];
                    if (opcode == 8) return;
                    // shortcut: assumes unfragmented frames, which browsers use for small messages like ours.
                    if (opcode == 1 && !HandleIncoming(c, payload, ref authed)) return;
                }
            }
            catch { }
            finally { c.Close(); }
        }

        static byte[] WsHeader(int opcode, int len)
        {
            if (len < 126) return new[] { (byte)(0x80 | opcode), (byte)len };
            if (len < 65536) return new[] { (byte)(0x80 | opcode), (byte)126, (byte)(len >> 8), (byte)len };
            var h = new byte[10];
            h[0] = (byte)(0x80 | opcode);
            h[1] = 127;
            for (int i = 0; i < 8; i++) h[9 - i] = (byte)((long)len >> (8 * i));
            return h;
        }

        // Game view size list (the Game view's resolution dropdown), via reflection on internal GameViewSizes.
        static int lastSizeSel = -2;
        static readonly PropertyInfo selectedSizeProp = gameViewType?.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sizeCallback = gameViewType?.GetMethod("SizeSelectionCallback", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static object CurrentSizeGroup()
        {
            var sizesType = editorAsm.GetType("UnityEditor.GameViewSizes");
            var instance = typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance").GetValue(null);
            return sizesType.GetProperty("currentGroup").GetValue(instance);
        }

        static int SelectedSize()
        {
            try { return gameView != null && selectedSizeProp != null ? (int)selectedSizeProp.GetValue(gameView) : -1; } catch { return -1; }
        }

        static void SendSizes(int sel)
        {
            lastSizeSel = sel;
            string[] list = Array.Empty<string>();
            int own = -1;
            try
            {
                var group = CurrentSizeGroup();
                list = (string[])group.GetType().GetMethod("GetDisplayTexts").Invoke(group, null);
                own = FindFit(group);
            }
            catch (Exception e) { Debug.LogWarning("[RemotePlayer] Game view sizes unavailable: " + e.Message); }
            foreach (var v in viewers) v.SendJson(JsonUtility.ToJson(new SizesMsg { list = list, sel = sel, fit = v.Id == fitOwner, own = own }));
        }

        static void SelectSize(int index)
        {
            if (gameView == null || index < 0) return;
            try
            {
                if (sizeCallback != null) sizeCallback.Invoke(gameView, new object[] { index, null });
                else selectedSizeProp?.SetValue(gameView, index);
                gameView.Repaint();
            }
            catch (Exception e) { Debug.LogWarning("[RemotePlayer] Could not change Game view size: " + e.Message); }
        }

        // "Fit to this window": an entry of our own in that list, with the size of the window that asked last.
        // It is on while FitPrev holds the entry to go back to; that has to survive the reload when entering Play.
        const string FitName = "Remote Player", FitPrev = "Terrizzza.RemotePlayer.FitPrev";
        const int FitMax = 4096; // pixels, long side
        const double FitGrace = 10; // seconds for its viewer to reconnect
        static int fitOwner, fitIndex = -1;
        static double fitAlone = -1;

        static void Fit(Msg m)
        {
            int id = (int)m.ts, prev = SessionState.GetInt(FitPrev, -1);
            // Without "d" it is a resize or a reconnection, which must not take the size from somebody else.
            if (!m.d && (prev < 0 || (fitOwner != id && Client.ById(fitOwner) != null))) return;
            if (m.x <= 0 || m.y <= 0) { if (fitOwner == id) EndFit(true); return; }
            if (gameView == null) gameView = FindGameView();
            float k = Math.Min(1, FitMax / Math.Max(1, Math.Max(m.x, m.y)));
            int w = Math.Max(64, (int)(m.x * k) & ~1), h = Math.Max(64, (int)(m.y * k) & ~1);
            try
            {
                var group = CurrentSizeGroup();
                var sizeType = editorAsm.GetType("UnityEditor.GameViewSize");
                int index = FindFit(group);
                if (index < 0)
                {
                    var fixedSize = Enum.Parse(editorAsm.GetType("UnityEditor.GameViewSizeType"), "FixedResolution");
                    group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { Activator.CreateInstance(sizeType, fixedSize, w, h, FitName) });
                    index = FindFit(group);
                }
                else
                {
                    var size = group.GetType().GetMethod("GetGameViewSize").Invoke(group, new object[] { index });
                    sizeType.GetProperty("width").SetValue(size, w);
                    sizeType.GetProperty("height").SetValue(size, h);
                }
                int sel = SelectedSize();
                if (prev < 0) SessionState.SetInt(FitPrev, sel == index ? 0 : Math.Max(0, sel));
                fitIndex = index;
                if (sel != index) SelectSize(index);
                else gameView.Repaint();
                fitOwner = id;
                lastSizeSel = -2; // tell everybody
            }
            catch (Exception e) { Debug.LogWarning("[RemotePlayer] Could not fit the Game view: " + e.Message); }
        }

        static int FindFit(object group)
        {
            var get = group.GetType().GetMethod("GetGameViewSize");
            for (int i = (int)group.GetType().GetMethod("GetTotalCount").Invoke(group, null) - 1; i >= 0; i--)
            {
                var size = get.Invoke(group, new object[] { i });
                if ((string)size.GetType().GetProperty("baseText").GetValue(size) == FitName) return i;
            }
            return -1;
        }

        /// Ends when somebody picks another size, here or in Unity, or when its viewer does not come back.
        static void FitTick()
        {
            if (SessionState.GetInt(FitPrev, -1) < 0) return;
            if (gameView == null) gameView = FindGameView();
            if (fitIndex < 0) try { fitIndex = FindFit(CurrentSizeGroup()); } catch { }
            double now = EditorApplication.timeSinceStartup;
            if (fitAlone < 0 || Client.ById(fitOwner) != null) fitAlone = now;
            if (SelectedSize() != fitIndex) EndFit(false);
            else if (now - fitAlone > FitGrace) EndFit(true);
        }

        static void EndFit(bool goBack)
        {
            int prev = SessionState.GetInt(FitPrev, -1);
            if (prev < 0) return;
            SessionState.EraseInt(FitPrev);
            fitOwner = 0;
            lastSizeSel = -2;
            if (goBack) SelectSize(prev);
        }
    }
}
