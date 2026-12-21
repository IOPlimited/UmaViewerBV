using UnityEngine;
using Gallop.RenderPipeline;

namespace Gallop
{
    public sealed class StoryTimelineImageEffectDofClipData : StoryTimelineClipData
    {
        public bool IsEnableDof, IsOverrideCameraClip;
        public float DofFocalSize, DofMaxBlurSpread;
        public DepthBlurAndBloom.DofBlur DofBlurType;
        public DepthBlurAndBloom.DofQuality DofQualityType;
        public DepthBlurAndBloom.DofFocalType DofFocalType;
        public float DofForegroundSize, DofSmoothness, DofFocalPoint;
        public Vector3 DofFocalPosition;
        public string TargetPosition;
    }
}
