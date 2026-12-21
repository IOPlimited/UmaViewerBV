using UnityEngine;
using Gallop.ImageEffect;

namespace Gallop
{
    public sealed class StoryTimelineImageEffectOverlayClipData : StoryTimelineClipData
    {
        public bool IsResetForBgEnvParam;
        public ScreenOverlay.Overlay.PostFilmMode OL1BlendMode, OL2BlendMode, OL3BlendMode;
        public Color OL1Color0, OL1Color1, OL1Color2, OL1Color3;
        public float OL1DepthPower, OL1DepthClip, OL1PostFilmPower;
        public Vector2 OL1PostFilmOffsetParam;
        public Vector4 OL1PostFilmOptionParam;
        public bool OL1InverseVignette;
        public Color OL2Color0, OL2Color1, OL2Color2, OL2Color3;
        public float OL2DepthPower, OL2PostFilmPower, OL2DepthClip;
        public Vector2 OL2PostFilmOffsetParam;
        public Vector4 OL2PostFilmOptionParam;
        public bool OL2InverseVignette;
        public Color OL3Color0, OL3Color1, OL3Color2, OL3Color3;
        public float OL3DepthPower, OL3DepthClip, OL3PostFilmPower;
        public Vector2 OL3PostFilmOffsetParam;
        public Vector4 OL3PostFilmOptionParam;
        public bool OL3InverseVignette;
    }
}
