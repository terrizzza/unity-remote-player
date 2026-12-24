using System;
using UnityEngine;

namespace Terrizzza.RemotePlayer
{
    // Sits next to the AudioListener during Play and hands over the final mix. Unity rejects components from Editor
    // assemblies, so it lives here; the assembly's UNITY_EDITOR constraint keeps it out of builds.
    [AddComponentMenu("")]
    public class RemotePlayerAudioTap : MonoBehaviour
    {
        public static Action<float[], int> Samples; // called on the audio thread

        void OnAudioFilterRead(float[] data, int channels) => Samples?.Invoke(data, channels);
    }
}
