using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaLowerMotionClipData : StoryTimelineMotionClipDataBase
    {
        public float StartBlendTime;
        public float EndBlendTime;
        public bool HipBlend;
        public float HipBlendRate;
        public StoryTimelineTypes.StoryTimelineIKData LeftAnkle;
        public StoryTimelineTypes.StoryTimelineIKData RightAnkle;
    }
}
