using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCySpringResetClipData : StoryTimelineClipData
    {
        public bool IsResetSpring;
        public float CySpringRate;
        public bool IsControlCySpringBone;
        public List<bool> TargetBoneEnabledArray;
        public List<string> TargetBoneNameArray;
        public bool IsHeadCySptingBoneControl;
        public bool EnableHeadCySpringBone;
        public bool IsBodyOverrideCySptingBoneControl;
    }
}
