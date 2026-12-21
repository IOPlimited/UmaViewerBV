using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineImageEffectRadialBlurClipData : StoryTimelineClipData
    {
        public int Type;
        public Vector2 RadialBlurOffset;
        public int RadialBlurDownsample;
        public float RadialBlurStartArea, RadialBlurEndArea, RadialBlurPower;
        public int RadialBlurIteration;
        public Vector2 RadialBlurEllipseDir;
        public float RadialBlurRollEulerAngles;
        public bool IsEnabledDepth;
        public float DepthPowerFront, DepthPowerBack;
        public bool IsEnabledDepthCancelRect;
        public float DepthCancelRectX, DepthCancelRectY, DepthCancelRectWidth, DepthCancelRectHeight;
        public float DepthCancelBlendLength;
        public bool IsExpandDepthCancelRect;
    }
}
