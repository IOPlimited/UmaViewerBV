using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineImageEffectTiltShiftClipData : StoryTimelineClipData
    {
        public int Mode, Quality;
        public float BlurArea, MaxBlurSize;
        public int Downsample;
        public Vector2 Offset;
        public float Roll;
    }
}
