using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineLoopSeClipData : StoryTimelineClipData
    {
        public string CueName;
        public string SheetName;
        public float Volume;
        public bool IsEditPitchDetail;
        public float Pitch;
        public float TimeStretch;
        public float PitchShift;
        public bool IsStop;
        public float FadeInTime;
        public float FadeOutTime;
        public int FadeCurveId;
        public float SeStartTimeOffset;
        public float Pan3dAngle;
    }
}
