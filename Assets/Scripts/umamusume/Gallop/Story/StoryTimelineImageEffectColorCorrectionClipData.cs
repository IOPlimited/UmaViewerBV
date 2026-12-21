using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineImageEffectColorCorrectionClipData : StoryTimelineClipData
    {
        public bool IsEnable;
        public float Saturation;
        public AnimationCurve RedChannel, GreenChannel, BlueChannel;
    }
}
