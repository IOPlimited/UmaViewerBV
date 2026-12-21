using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineBgOffsetClipData : StoryTimelineClipData
    {
        public Vector3 Position;
        public Vector3 Rotation;
        public Vector3 Scale;
        public bool IsHorizontalFlip;
        public bool ApplyEnvParamOnFlipBg;
    }
}
