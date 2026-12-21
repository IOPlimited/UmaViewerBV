using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaTurnClipData : StoryTimelineClipData
    {
        public int StartAngle;
        public int EndAngle;
        public bool WithMotion;
        public bool WithHead;
        public string TurnLeftMotionName;
        public string TurnRightMotionName;
        public float Weight;
        public AnimationCurve TurnAnimationCurve;
    }
}
