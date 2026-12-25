using System;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;

namespace Terrizzza.RemotePlayer
{
    // Hardware H.264 (macOS, see Native~), for web viewers that ask for it. Message type 4:
    // [2][key frame][0 x6][f64 LE capture time in ms][Annex B]. The leading 2 tells it apart from sound (1) and JPEG (0xFF).
    static partial class RemotePlayerServer
    {
        const string VideoLib = "RemotePlayerVideo";
        [DllImport(VideoLib)] static extern IntPtr RPV_Event();
        [DllImport(VideoLib)] static extern void RPV_Queue(IntPtr texture, double time, int key, int bitrate, int fps);
        [DllImport(VideoLib)] static extern int RPV_Encoding();
        [DllImport(VideoLib)] static extern int RPV_Take(byte[] buffer, int capacity, int timeoutMs, out double time, out int key);

        [DllImport(VideoLib)] static extern int RPV_HoldWindows(int hold);

        const int VideoHeader = 16;
        const int VideoWindow = 5; // frames between the GPU and the viewer's screen; more only adds delay
        static IntPtr videoEvent, videoPtr;
        static int heldWindows;
        static RenderTexture videoTex;
        static volatile bool videoKey;
        static readonly double videoEpoch = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds - EditorApplication.timeSinceStartup * 1000;

        static void StartVideo(TcpListener l)
        {
            videoEvent = IntPtr.Zero;
            try
            {
                RPV_HoldWindows(0); // the newest function: missing while the Editor still has an older library loaded
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Metal) videoEvent = RPV_Event();
            }
            catch (Exception) { } // no library for this platform, or package updated without restarting: viewers stay on JPEG
            if (videoEvent != IntPtr.Zero) new Thread(() => VideoLoop(l)) { IsBackground = true, Name = "RemotePlayer video" }.Start();
        }

        /// While Unity is in the background, painting its own windows costs more than the game itself.
        static void HoldWindows(bool hold)
        {
            if (videoEvent == IntPtr.Zero || (!hold && heldWindows == 0)) return;
            int held = RPV_HoldWindows(hold ? 1 : 0);
            if (held < heldWindows) InternalEditorUtility.RepaintAllViews();
            heldWindows = held;
        }

        static void StopVideo()
        {
            HoldWindows(false);
            if (videoTex != null) UnityEngine.Object.DestroyImmediate(videoTex);
        }

        static void VideoLoop(TcpListener l)
        {
            var buffer = new byte[4 << 20];
            while (listener == l)
            {
                int size = RPV_Take(buffer, buffer.Length, 100, out double time, out int key);
                if (size < 0) buffer = new byte[-size];
                if (size <= 0) continue;
                var message = new byte[VideoHeader + size];
                message[0] = 2;
                message[1] = (byte)key;
                BitConverter.GetBytes(time).CopyTo(message, 8);
                Buffer.BlockCopy(buffer, 0, message, VideoHeader, size);
                // shortcut: one sender for all viewers, like the sound. A slow one (tried at 1 Mb/s) does not delay the rest while its
                // pending frames fit in the system's send buffer, which macOS grows to 4 MB; a thread per viewer if that ever falls short.
                foreach (var c in Client.All) if (c.Video) c.SendVideo(key != 0, message);
            }
        }

        static void VideoTick(RenderTexture src, double now)
        {
            int behind = int.MaxValue;
            foreach (var v in viewers) if (v.Video) behind = Math.Min(behind, v.VideoInFlight);
            if (behind == int.MaxValue || behind + RPV_Encoding() >= VideoWindow) return;
            // shortcut: one stream for all, at the lowest limits any of them asked for; an encoder per viewer if that ever gets in the way.
            int side = 0, kbps = 0;
            foreach (var v in viewers)
            {
                if (v.Video && v.Side > 0) side = side == 0 ? v.Side : Math.Min(side, v.Side);
                if (v.Video && v.Kbps > 0) kbps = kbps == 0 ? v.Kbps : Math.Min(kbps, v.Kbps);
            }
            int w = LimitedWidth(src, side, src.width), h = Math.Max(2, src.height * w / src.width);
            if (videoTex == null || !videoTex.IsCreated() || videoTex.width != w || videoTex.height != h)
            {
                if (videoTex != null) UnityEngine.Object.DestroyImmediate(videoTex);
                videoTex = new RenderTexture(w, h, 0, RenderTextureFormat.BGRA32, RenderTextureReadWrite.sRGB) { hideFlags = HideFlags.HideAndDontSave };
                videoTex.Create();
                videoPtr = videoTex.GetNativeTexturePtr();
            }
            CopyScaled(src, videoTex, false); // the encoder reads the texture top-down, as it is stored
            bool key = videoKey;
            videoKey = false;
            int bitrate = (int)(w * (long)h * 7.2);
            if (kbps > 0) bitrate = (int)Math.Min(bitrate, kbps * 1000L);
            RPV_Queue(videoPtr, videoEpoch + now * 1000, key ? 1 : 0, bitrate, 120); // 120: a hint for the encoder, not a limit
            GL.IssuePluginEvent(videoEvent, 0);
            framesThisSecond++;
        }

        partial class Client
        {
            public volatile bool Video;
            public volatile int VideoInFlight;
            volatile bool needKey;

            /// Also how a viewer recovers from a decoding error: it starts over from a key frame.
            public void StartVideo(bool on)
            {
                VideoInFlight = 0;
                needKey = videoKey = true;
                Video = on && videoEvent != IntPtr.Zero;
            }

            /// Each frame builds on the one before, so a viewer that falls behind skips all of them up to the next key frame.
            public void SendVideo(bool key, byte[] message)
            {
                if (key) needKey = false;
                else if (!needKey && VideoInFlight >= VideoWindow * 3) needKey = true;
                if (needKey)
                {
                    if (VideoInFlight < VideoWindow) videoKey = true;
                    return;
                }
#pragma warning disable 420 // Interlocked is fine on a volatile field
                Interlocked.Increment(ref VideoInFlight);
#pragma warning restore 420
                Send(4, message);
            }

            public void VideoAck()
            {
#pragma warning disable 420
                if (VideoInFlight > 0) Interlocked.Decrement(ref VideoInFlight);
#pragma warning restore 420
            }
        }
    }
}
