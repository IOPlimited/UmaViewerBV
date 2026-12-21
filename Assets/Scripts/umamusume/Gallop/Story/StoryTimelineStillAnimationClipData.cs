using System;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineStillAnimationClipData : StoryTimelineClipData
    {
        public StillAnimation Animation;

        [Serializable]
        public sealed class StillAnimation
        {
            public float Duration;
            public int StartCameraPositionOrigin, EndCameraPositionOrigin, InterpolationType;
            public AnimationCurve CurveX, CurveY, CurveZ, CurveRotX, CurveRotY, CurveRotZ, CurveParticleAlpha;
        }
    }
}
