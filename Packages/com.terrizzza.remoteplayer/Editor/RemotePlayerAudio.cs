using System;
using System.Collections.Concurrent;
using System.Threading;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Terrizzza.RemotePlayer
{
    // Game sound, only for viewers that asked for it. Message type 3: [1][channels][0][0][i32 LE sample rate][PCM16 LE interleaved].
    // The leading 1 tells it apart from a JPEG (0xFF) for web clients, which get no type byte.
    static partial class RemotePlayerServer
    {
        const int AudioHeader = 8;
        static BlockingCollection<byte[]> audioBlocks;
        static RemotePlayerAudioTap audioTap;
        static volatile int audioRate;
        static double nextTapCheck, unpauseUntil;
        static bool wasActive, unpaused;

        static void StartAudio()
        {
            var blocks = audioBlocks = new BlockingCollection<byte[]>(16); // ~0.3 s; when a viewer stalls, blocks are dropped
            // shortcut: one sender for all viewers, so a stalled one makes the others skip; give each its own queue if that shows up.
            new Thread(() =>
            {
                foreach (var block in blocks.GetConsumingEnumerable())
                    foreach (var c in Client.All)
                        if (c.Audio) c.Send(3, block);
            }) { IsBackground = true, Name = "RemotePlayer audio" }.Start();
            RemotePlayerAudioTap.Samples = OnSamples;
        }

        static void StopAudio()
        {
            RemotePlayerAudioTap.Samples = null;
            audioBlocks?.CompleteAdding();
            audioBlocks = null;
        }

        static void AudioTick()
        {
            bool wanted = EditorApplication.isPlaying && viewers.Exists(v => v.Audio);
            if (!wanted)
            {
                if (audioTap != null) UnityEngine.Object.DestroyImmediate(audioTap);
                if (unpaused && EditorApplication.isPlaying && !InternalEditorUtility.isApplicationActive) AudioListener.pause = true;
                unpaused = false;
                return;
            }
            double now = EditorApplication.timeSinceStartup;
            // Many games pause all sound when they lose focus, which is the normal state here. Undo it only around
            // that moment, so pauses the game makes on purpose later still work.
            bool active = InternalEditorUtility.isApplicationActive;
            if (audioTap == null || (wasActive && !active)) unpauseUntil = now + 1;
            wasActive = active;
            if (!active && now < unpauseUntil && AudioListener.pause) { AudioListener.pause = false; unpaused = true; }
            if (now < nextTapCheck) return;
            nextTapCheck = now + 0.5; // scene changes replace the listener
            audioRate = AudioSettings.outputSampleRate;
            if (audioTap != null && audioTap.isActiveAndEnabled && audioTap.TryGetComponent<AudioListener>(out var current) && current.isActiveAndEnabled) return;
            if (audioTap != null) UnityEngine.Object.DestroyImmediate(audioTap);
            foreach (var listener in UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            {
                if (!listener.isActiveAndEnabled) continue;
                audioTap = listener.gameObject.AddComponent<RemotePlayerAudioTap>();
                audioTap.hideFlags = HideFlags.HideAndDontSave;
                break;
            }
        }

        static void OnSamples(float[] data, int channels)
        {
            var blocks = audioBlocks;
            if (blocks == null || blocks.IsAddingCompleted) return;
            var block = new byte[AudioHeader + data.Length * 2];
            block[0] = 1;
            block[1] = (byte)channels;
            BitConverter.TryWriteBytes(new Span<byte>(block, 4, 4), audioRate);
            for (int i = 0, o = AudioHeader; i < data.Length; i++, o += 2)
            {
                short s = (short)(Math.Clamp(data[i], -1f, 1f) * 32767f);
                block[o] = (byte)s;
                block[o + 1] = (byte)(s >> 8);
            }
            try { blocks.TryAdd(block); } catch (InvalidOperationException) { } // the server stopped meanwhile
        }
    }
}
