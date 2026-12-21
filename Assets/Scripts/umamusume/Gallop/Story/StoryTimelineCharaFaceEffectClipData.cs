using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaFaceEffectClipData : StoryTimelineClipData
    {
        public int EffectType;
        public int Action;
        public int ResourceId;
        public int Pattern;
        public float Alpha;
        public float Speed;
        public bool IsImmediate;
        public int FadeFrame;
        public int FadeCurve;
        public int TwinkleTimeComparisonType;
    }
}
