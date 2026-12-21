using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public abstract partial class StoryTimelineMotionClipDataBase : StoryTimelineClipData
    {
        public string MotionName;
        public string OutGameMotionClipPath;
        public int Category;
        public int StateType;
        public float BlendTime;
        public int OriginalClipLength;
        public float MotionSpeed;
        public int PauseStartFrame;
        public int PauseLength;
        public AnimationCurve Curve;
        public bool SavedUsePoseMotion;
        public float SavedPoseBlendRate;
        public bool AllowFKApplyIK;
        public int AlternativeCharaId;
        public bool IsUpdateMotionAtBlockStartFrame;
    }
}
