using System;
using System.Collections.Concurrent;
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
        [DllImport(VideoLib)] static extern void RPV_Queue(IntPtr texture, double time, int key, int bitrate, int fps, int stream);
        [DllImport(VideoLib)] static extern int RPV_Encoding(int stream);
        [DllImport(VideoLib)] static extern int RPV_Take(byte[] buffer, int capacity, int timeoutMs, out double time, out int key, out int stream);
        [DllImport(VideoLib)] static extern int RPV_HoldWindows(int hold);
        [DllImport(VideoLib)] static extern int RPV_Streams();

        const int VideoHeader = 16;
        const int SpareQueue = 2; // frames being encoded with which it still keeps up
        const int VideoWindow = 5; // frames between the GPU and the viewer's screen; more only adds delay
        static IntPtr videoEvent;
        static int heldWindows, streamCount;

        /// One for the viewers without limits and another for the rest, so that a phone with bad Wi-Fi does not spoil the first.
        sealed class VideoStream
        {
            public RenderTexture Tex;
            public IntPtr Ptr;
            public volatile bool Key;
            public int Kbps, FullKbps; // of the latest frame, and what it would be without a limit
        }
        static readonly VideoStream[] streams = { new VideoStream(), new VideoStream() };

        static readonly double videoEpoch = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds - EditorApplication.timeSinceStartup * 1000;

        static void StartVideo(TcpListener l)
        {
            videoEvent = IntPtr.Zero;
            try
            {
                RPV_HoldWindows(0); // missing in the oldest libraries
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Metal) videoEvent = RPV_Event();
            }
            catch (Exception) { } // no library for this platform, or package updated without restarting: viewers stay on JPEG
            try { streamCount = RPV_Streams(); }
            catch (Exception) { streamCount = 1; } // the Editor still has an older library loaded: JPEG for the network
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
            foreach (var s in streams) if (s.Tex != null) UnityEngine.Object.DestroyImmediate(s.Tex);
        }

        static void VideoLoop(TcpListener l)
        {
            var buffer = new byte[4 << 20];
            while (listener == l)
            {
                int size = RPV_Take(buffer, buffer.Length, 100, out double time, out int key, out int stream);
                if (size < 0) buffer = new byte[-size];
                if (size <= 0) continue;
                var message = new byte[VideoHeader + size];
                message[0] = 2;
                message[1] = (byte)key;
                BitConverter.GetBytes(time).CopyTo(message, 8);
                Buffer.BlockCopy(buffer, 0, message, VideoHeader, size);
                // shortcut: one sender for all viewers, like the sound. A slow one (tried at 1 Mb/s) does not delay the rest while its
                // pending frames fit in the system's send buffer, which macOS grows to 4 MB; a thread per viewer if that ever falls short.
                foreach (var c in Client.All) if (c.Video && c.Stream == stream) c.SendVideo(key != 0, message);
            }
        }

        static void VideoTick(RenderTexture src, double now)
        {
            // The first stream goes before: the second only gets what the encoder has to spare, or both would queue and lag.
            bool spare = streamCount > 1 && RPV_Encoding(0) + RPV_Encoding(1) <= SpareQueue;
            VideoTick(src, now, 0);
            if (spare) VideoTick(src, now, 1);
        }

        static void VideoTick(RenderTexture src, double now, int id)
        {
            var stream = streams[id];
            // shortcut: all the viewers of a stream share it, at the lowest limits of any of them; an encoder per viewer if that ever gets in the way.
            int behind = int.MaxValue, side = 0, kbps = 0;
            foreach (var v in viewers)
            {
                if (!v.Video || v.Stream != id) continue;
                behind = Math.Min(behind, v.VideoInFlight);
                side = Lowest(side, v.Side);
                kbps = Lowest(kbps, Lowest(v.Kbps, v.NetworkKbps));
            }
            if (behind == int.MaxValue || behind + RPV_Encoding(id) >= VideoWindow) return;
            int w = LimitedWidth(src, side, src.width), h = Math.Max(2, src.height * w / src.width);
            if (stream.Tex == null || !stream.Tex.IsCreated() || stream.Tex.width != w || stream.Tex.height != h)
            {
                if (stream.Tex != null) UnityEngine.Object.DestroyImmediate(stream.Tex);
                stream.Tex = new RenderTexture(w, h, 0, RenderTextureFormat.BGRA32, RenderTextureReadWrite.sRGB) { hideFlags = HideFlags.HideAndDontSave };
                stream.Tex.Create();
                stream.Ptr = stream.Tex.GetNativeTexturePtr();
            }
            CopyScaled(src, stream.Tex, false); // the encoder reads the texture top-down, as it is stored
            bool key = stream.Key;
            stream.Key = false;
            int bitrate = (int)(w * (long)h * 7.2);
            stream.FullKbps = bitrate / 1000;
            if (kbps > 0) bitrate = (int)Math.Min(bitrate, kbps * 1000L);
            stream.Kbps = bitrate / 1000;
            RPV_Queue(stream.Ptr, videoEpoch + now * 1000, key ? 1 : 0, bitrate, 120, id); // 120: a hint for the encoder, not a limit
            GL.IssuePluginEvent(videoEvent, 0);
            framesThisSecond++;
        }

        /// Of two limits where 0 is none.
        static int Lowest(int a, int b) => a == 0 ? b : b == 0 ? a : Math.Min(a, b);

        partial class Client
        {
            public volatile bool Video;
            public volatile int Stream;
            public int VideoInFlight => sent.Count;
            readonly ConcurrentQueue<(double at, int bytes)> sent = new ConcurrentQueue<(double at, int bytes)>(); // not acknowledged yet
            volatile bool needKey;

            // What the network takes, worked out from how long the frames need to arrive.
            public int NetworkKbps { get; private set; } // 0 = no need for a limit
            readonly object arrivals = new object();
            double waited, quickest = double.MaxValue;
            int arrived, arrivedBytes, videoCalm, videoPatience = 3;
            static double Clock => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

            /// Also how a viewer recovers from a decoding error: it starts over from a key frame.
            public void StartVideo(bool on)
            {
                sent.Clear();
                needKey = true;
                Video = on && videoEvent != IntPtr.Zero && (Local || streamCount > 1);
                if (Video) streams[Stream].Key = true;
            }

            /// Editor thread, whenever a limit changes.
            void PickStream()
            {
                int pick = streamCount > 1 && (Side > 0 || Kbps > 0 || NetworkKbps > 0) ? 1 : 0;
                if (pick == Stream) return;
                needKey = true;
                Stream = pick;
                needKey = true; // again: the sender thread may have found a key frame of the old one meanwhile
                streams[pick].Key = true;
            }

            /// Each frame builds on the one before, so a viewer that falls behind skips all of them up to the next key frame.
            public void SendVideo(bool key, byte[] message)
            {
                if (key) needKey = false;
                else if (!needKey && VideoInFlight >= VideoWindow * 3) needKey = true;
                if (needKey)
                {
                    if (VideoInFlight < VideoWindow) streams[Stream].Key = true;
                    return;
                }
                sent.Enqueue((Clock, message.Length));
                Send(4, message);
            }

            public void VideoAck()
            {
                if (!sent.TryDequeue(out var frame)) return;
                lock (arrivals) { waited += Clock - frame.at; arrived++; arrivedBytes += frame.bytes; }
            }

            /// Once a second. Frames that take longer and longer to arrive are queueing somewhere: the bit rate drops below what
            /// got through, and is tried a bit higher after some calm, which gets longer each time that did not work.
            void AdaptVideo()
            {
                double wait;
                int kbps;
                lock (arrivals)
                {
                    wait = arrived > 0 ? waited / arrived : sent.TryPeek(out var oldest) ? Clock - oldest.at : 0;
                    if (arrived > 0) quickest = Math.Min(quickest, wait);
                    kbps = arrivedBytes / 125;
                    waited = arrived = arrivedBytes = 0;
                }
                if (wait > 0.08 + (quickest < double.MaxValue ? quickest : 0))
                {
                    if (videoCalm < 0) videoPatience = Math.Min(videoPatience * 2, 60);
                    videoCalm = 0;
                    NetworkKbps = Math.Max(500, Math.Max(kbps * 7 / 10, streams[Stream].Kbps / 2)); // half at most: a still picture hardly needs data
                }
                else if (NetworkKbps > 0 && ++videoCalm >= videoPatience)
                {
                    videoCalm = -2; // trouble in the next two seconds is because of this
                    NetworkKbps = NetworkKbps > streams[Stream].FullKbps * 1.3 ? 0 : NetworkKbps * 13 / 10;
                }
                PickStream();
            }
        }
    }
}
