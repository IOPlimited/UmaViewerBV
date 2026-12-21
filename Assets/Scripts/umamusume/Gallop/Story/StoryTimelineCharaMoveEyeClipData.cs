using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaMoveEyeClipData : StoryTimelineClipData
    {
        public int Type;
        public string Target;
        public Vector3 EyeTargetOffset;
        public int Direction;
        public Vector3 DirectionOffset;
        public bool UseDirectionOffset;
        public string EyeTargetName;
        public Vector3 EyeTargetPosition;
        public bool IsLocalEyeTarget;
        public bool IsImmediate;
        public bool IsImmediateSkipBlink;
        public bool IsUseRequestBlinkOverRidePaddock;
        public float VerticalRate;
        public float HorizontalRate;
        public Vector3 TargetPosition;
    }
}
