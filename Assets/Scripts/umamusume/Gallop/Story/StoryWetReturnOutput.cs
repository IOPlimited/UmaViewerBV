using System;
using UnityEngine;

namespace Gallop
{
    // Unity calls this for the block currently entering its DSP graph. A
    // streaming AudioClip PCM reader runs ahead and cannot be a live return.
    public sealed class StoryWetReturnOutput : MonoBehaviour
    {
        internal Action<float[], int> Read;
        private void OnAudioFilterRead(float[] data, int channels) => Read?.Invoke(data, channels);
    }
}
