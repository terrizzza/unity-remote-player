using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEditor;
using UnityEngine;

namespace Terrizzza.RemotePlayer
{
    // Stored per machine in EditorPrefs so the project itself is never modified.
    static class RemotePlayerSettings
    {
        const string P = "Terrizzza.RemotePlayer.";

        public static bool Enabled { get => EditorPrefs.GetBool(P + "Enabled", true); set => EditorPrefs.SetBool(P + "Enabled", value); }
        public static int Port { get => EditorPrefs.GetInt(P + "Port", 47800); set => EditorPrefs.SetInt(P + "Port", value); }
        public static string Token { get => EditorPrefs.GetString(P + "Token", ""); set { EditorPrefs.SetString(P + "Token", value); CachedToken = value; } }
        /// A token of 4 digits is a PIN. Longer ones, from versions before the PIN, keep working.
        public static bool IsPin(string s) => s != null && s.Length == 4 && s.All(c => c >= '0' && c <= '9');
        public static int Quality { get => EditorPrefs.GetInt(P + "Quality", 70); set => EditorPrefs.SetInt(P + "Quality", value); }
        public static int MaxWidth { get => EditorPrefs.GetInt(P + "MaxWidth", 1280); set => EditorPrefs.SetInt(P + "MaxWidth", value); }

        // EditorPrefs is main-thread only; the socket thread reads this copy.
        public static volatile string CachedToken = EditorPrefs.GetString(P + "Token", "");
    }

    class RemotePlayerWindow : EditorWindow
    {
        string newPin = "";

        [MenuItem("Tools/Remote Player")]
        static void Open() => GetWindow<RemotePlayerWindow>("Remote Player");

        void OnGUI()
        {
            EditorGUI.BeginChangeCheck();
            bool enabled = EditorGUILayout.Toggle("Server enabled", RemotePlayerSettings.Enabled);
            int port = EditorGUILayout.IntField("Port", RemotePlayerSettings.Port);
            int quality = EditorGUILayout.IntSlider("JPEG quality", RemotePlayerSettings.Quality, 30, 95);
            int maxWidth = EditorGUILayout.IntSlider("Max width", RemotePlayerSettings.MaxWidth, 320, 3840);
            if (EditorGUI.EndChangeCheck())
            {
                bool restart = enabled != RemotePlayerSettings.Enabled || port != RemotePlayerSettings.Port;
                RemotePlayerSettings.Enabled = enabled;
                RemotePlayerSettings.Port = Mathf.Clamp(port, 1024, 65535);
                RemotePlayerSettings.Quality = quality;
                RemotePlayerSettings.MaxWidth = maxWidth;
                if (restart) RemotePlayerServer.Restart();
            }
            EditorGUILayout.Space();
            PinGUI();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Status", RemotePlayerServer.Status);
            EditorGUILayout.LabelField("Viewers", RemotePlayerServer.ViewerCount > 0 ? $"{RemotePlayerServer.ViewerCount} connected · {RemotePlayerServer.SentFps} fps" : "none");
            var ips = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && RemotePlayerServer.IsLocalNetwork(a.Address) && !System.Net.IPAddress.IsLoopback(a.Address))
                .Select(a => a.Address.ToString());
            EditorGUILayout.LabelField("This computer", string.Join(", ", ips));
            EditorGUILayout.LabelField("Web client", RemotePlayerServer.WebStatus.StartsWith("http") ? string.Join(", ", ips.Select(ip => $"http://{ip}:{RemotePlayerSettings.Port + 1}")) : RemotePlayerServer.WebStatus);
#if !RP_INPUTSYSTEM
            EditorGUILayout.HelpBox("Input System package not installed: keyboard/mouse from the client are ignored. The legacy Input Manager cannot be injected.", MessageType.Warning);
#endif
        }

        void PinGUI()
        {
            string token = RemotePlayerSettings.Token;
            EditorGUILayout.HelpBox(token == "" ? "No PIN: anybody on your network can watch the game and control Unity."
                : RemotePlayerSettings.IsPin(token) ? "PIN on. If you forget it, set another one: everybody connected will have to enter it."
                : "A token from an older version is on. It keeps working until you set a PIN or remove it.", token == "" ? MessageType.Warning : MessageType.Info);
            newPin = new string(EditorGUILayout.TextField("New PIN (4 digits)", newPin).Where(c => c >= '0' && c <= '9').Take(4).ToArray());
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!RemotePlayerSettings.IsPin(newPin)))
                    if (GUILayout.Button(token == "" ? "Set PIN" : "Change PIN")) ApplyPin(newPin);
                using (new EditorGUI.DisabledScope(token == ""))
                    if (GUILayout.Button("Remove")) ApplyPin("");
            }
        }

        void ApplyPin(string pin)
        {
            RemotePlayerServer.ChangePin(pin);
            newPin = "";
            GUI.FocusControl(null); // the focused field would keep showing the digits
        }

        void OnInspectorUpdate() => Repaint();
    }
}
