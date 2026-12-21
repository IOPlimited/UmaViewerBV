using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineImageEffectChromaticAberrationClipData : StoryTimelineClipData
    {
        public bool IsEnable;
        public Vector2 RedOffset, GreenOffset, BlueOffset;
        public float Power, Clip;
        public int EffectType;
    }
}
