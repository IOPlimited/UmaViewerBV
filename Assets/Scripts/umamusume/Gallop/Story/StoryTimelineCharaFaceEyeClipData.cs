using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaFaceEyeClipData : StoryTimelineClipData
    {
        public AnimationCurve Curve;
        public bool UseTransitionCurve;
        public bool IsImmediate;
        public List<StoryTimelineTypes.FaceInfo> FaceInfoList1;
        public List<StoryTimelineTypes.FaceInfo> FaceInfoList2;
        public bool IsEyeBlinkEnabled;
        public bool AutoBlink;
        public bool KeepBlinkDisabled;
        public bool IsPupli;
        public bool IsOverrideFromDrivenKey;
    }
}
