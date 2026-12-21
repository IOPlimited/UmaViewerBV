using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaUpperMotionClipData : StoryTimelineMotionClipDataBase
    {
        public float StartBlendTime;
        public float EndBlendTime;
        public bool HipBlend;
        public float HipBlendRate;
        public StoryTimelineTypes.StoryTimelineIKData LeftWrist;
        public StoryTimelineTypes.StoryTimelineIKData RightWrist;
    }
}
