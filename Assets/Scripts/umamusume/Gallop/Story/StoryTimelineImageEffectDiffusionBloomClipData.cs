using UnityEngine;
using Gallop.ImageEffect;

namespace Gallop
{
    public sealed class StoryTimelineImageEffectDiffusionBloomClipData : StoryTimelineClipData
    {
        public bool IsBloom;
        public float BloomThreshHold, BloomIntensity, BloomBlurSize, BloomDofWeight;
        public DofDiffusionBloomOverlayParam.BloomScreenBlendMode BloomBlendMode;
        public bool IsDiffusion;
        public float DiffusionContrast, DiffusionSaturation, DiffusionBright, DiffusionBlurSize, DiffusionThreshold;
        public bool IsResetForBgEnvParam;
    }
}
