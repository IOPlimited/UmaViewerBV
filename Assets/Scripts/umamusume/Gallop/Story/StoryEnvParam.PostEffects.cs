using System;
using Gallop.ImageEffect;
using Gallop.RenderPipeline;
using UnityEngine;
using RenderParameters = Gallop.RenderPipeline.PostImageEffectFeature.Parameter;

namespace Gallop
{
    public sealed partial class StoryEnvParam
    {
        public FogSettings GlobalFogParam = new FogSettings();
        public SunSettings SunShaftsParam = new SunSettings();
        public TiltSettings TiltShiftParam = new TiltSettings();
        public ShaftSettings IndirectLightShaftsParam = new ShaftSettings();
        public RadialSettings RadialBlurParam = new RadialSettings();
        public LensSettings LensDistortionParam = new LensSettings();
        public ColorSettings ColorCorrectionParam = new ColorSettings();
        public ChromaticSettings ChromaticAberrationParam = new ChromaticSettings();
        public ToneSettings ToneCurveParam = new ToneSettings();
        public ExposureSettings ExposureParam = new ExposureSettings();
        public RainSplashParam RainSplashParam = new RainSplashParam();

        internal void ApplyImageEffects(RenderParameters target)
        {
            GlobalFogParam.Apply(ref target.GlobalFog);
            SunShaftsParam.Apply(ref target.SunShafts);
            TiltShiftParam.Apply(ref target.TiltShift);
            IndirectLightShaftsParam.Apply(ref target.LightShafts);
            RadialBlurParam.Apply(ref target.RadialBlur);
            if (DofDiffusionBloomOverlayParam != null)
                target.DofDiffuionBloomOverlay.Setup(DofDiffusionBloomOverlayParam);
            LensDistortionParam.Apply(ref target.LensDistortion);
            var fluctuation = FluctuationPass.Parameter.Default();
            fluctuation.CameraDepthTexture = target.Fluctuation.CameraDepthTexture;
            fluctuation.DisableGraphicSettings = target.Fluctuation.DisableGraphicSettings;
            fluctuation.RenderPassEvent = target.Fluctuation.RenderPassEvent;
            target.Fluctuation = fluctuation;
            ColorCorrectionParam.Apply(ref target.ColorCorrection);
            ChromaticAberrationParam.Apply(ref target.ChromaticAberration);
            ToneCurveParam.Apply(target.ToneCurveParam);
            ExposureParam.Apply(target.ExposureParam);
            target.RainSplash.Setup(RainSplashParam);
        }

        [Serializable]
        public sealed class FogSettings
        {
            public bool DistanceFog, UseRadialDistance, HeightFog;
            public float FogHeight, FogHeightDensity, StartDistance;
            public Color FogColor;
            public FogMode SceneFogMode;
            public float SceneFogDensity, SceneFogStart, SceneFogEnd;

            internal void Apply(ref GlobalFogPass.Parameter target)
            {
                target.IsDistanceFog = DistanceFog; target.IsUseRadialDistance = UseRadialDistance; target.IsHeightFog = HeightFog;
                target.FogHeight = FogHeight; target.FogHeightDensity = FogHeightDensity; target.StartDistance = StartDistance;
                target.FogColor = FogColor; target.SceneFogMode = SceneFogMode;
                target.SceneFogDensity = SceneFogDensity; target.SceneFogStart = SceneFogStart; target.SceneFogEnd = SceneFogEnd;
            }
        }

        [Serializable]
        public sealed class SunSettings
        {
            public bool IsEnable, IsEnabledBorderClear, IsEnabledBlurAlpha;
            public Vector3 SunPosition;
            public Color SunColor;
            public int ScreenBlendMode;
            public float SunShaftBlurRadius, SunPower, CenterBrightness, CenterMultiplex, KomorebiRate;
            public float ColorLerpRate, ScreenColorPower, EffectColorPower, BlackLevel;

            internal void Apply(ref SunShaftsPass.Parameter target)
            {
                target.IsEnable = IsEnable; target.IsEnabledBorderClear = IsEnabledBorderClear; target.IsEnabledBlurAlpha = IsEnabledBlurAlpha;
                target.SunPosition = SunPosition; target.SunColor = SunColor; target.ScreenBlendMode = ScreenBlendMode;
                target.BlurRadius = SunShaftBlurRadius; target.SunPower = SunPower; target.CenterBrightness = CenterBrightness;
                target.CenterMultiplex = CenterMultiplex; target.KomorebiRate = KomorebiRate; target.ColorLerpRate = ColorLerpRate;
                target.ScreenColorPower = ScreenColorPower; target.EffectColorPower = EffectColorPower; target.BlackLevel = BlackLevel;
            }
        }

        [Serializable]
        public sealed class TiltSettings
        {
            public bool UnlinkCutt;
            public int Mode, Quality, Downsample;
            public float BlurArea, MaxBlurSize, Roll;
            public Vector2 Offset;

            internal void Apply(ref TiltShiftPass.Parameter target)
            {
                target.UnlinkCutt = UnlinkCutt; target.Mode = Mode; target.Quality = Quality; target.Downsample = Downsample;
                target.BlurArea = BlurArea; target.MaxBlurSize = MaxBlurSize; target.Roll = Roll; target.Offset = Offset;
            }
        }

        [Serializable]
        public sealed class ShaftSettings
        {
            public bool IsEnable;
            public int Type;
            public Vector4 Speed, Offset, Angle, Alpha, Alpha2, MaskAlpha;
            public float Scale;

            internal void Apply(ref IndirectLightShaftsPass.Parameter target)
            {
                target.IsEnable = IsEnable; target.ShaftType = Type;
                target.Speed = Speed; target.Offset = Offset; target.Angle = Angle; target.Scale = Scale;
                target.Alpha = Alpha; target.Alpha2 = Alpha2; target.MaskAlpha = MaskAlpha;
            }
        }

        [Serializable]
        public sealed class RadialSettings
        {
            public int Type, RadialBlurDownsample, RadialBlurIteration;
            public Vector2 RadialBlurOffset, RadialBlurEllipseDir;
            public float RadialBlurStartArea, RadialBlurEndArea, RadialBlurPower, RadialBlurRollEulerAngles;
            public bool IsEnabledDepth, IsEnabledDepthCancelRect, IsExpandDepthCancelRect;
            public float DepthPowerFront, DepthPowerBack, DepthCancelBlendLength;
            public Vector4 DepthCancelRect;

            internal void Apply(ref RadialBlurPass.Parameter target)
            {
                target.Type = Type; target.Downsample = RadialBlurDownsample; target.Iteration = RadialBlurIteration;
                target.Offset = RadialBlurOffset; target.EllipseDir = RadialBlurEllipseDir;
                target.StartArea = RadialBlurStartArea; target.EndArea = RadialBlurEndArea; target.Power = RadialBlurPower;
                target.RollEulerAngles = RadialBlurRollEulerAngles; target.IsEnabledDepth = IsEnabledDepth;
                target.IsEnabledDepthCancelRect = IsEnabledDepthCancelRect; target.IsExpandDepthCancelRect = IsExpandDepthCancelRect;
                target.DepthPowerFront = DepthPowerFront; target.DepthPowerBack = DepthPowerBack;
                target.DepthCancelBlendLength = DepthCancelBlendLength; target.DepthCancelRect = DepthCancelRect;
            }
        }

        [Serializable]
        public sealed class LensSettings
        {
            public float Intensity, IntensityX, IntensityY, CenterX, CenterY, Scale;

            internal void Apply(ref LensDistortionPass.Parameter target)
            {
                target.Intensity = Intensity; target.IntensityX = IntensityX; target.IntensityY = IntensityY;
                target.CenterX = CenterX; target.CenterY = CenterY; target.Scale = Scale;
            }
        }

        [Serializable]
        public sealed class ColorSettings
        {
            public bool IsEnable, IsSelectiveCc;
            public AnimationCurve RedChannel, GreenChannel, BlueChannel;
            public AnimationCurve ZCurve, DepthRedChannel, DepthGreenChannel, DepthBlueChannel;
            public Color SelectiveFromColor, SelectiveToColor;
            public float Saturation;
            public int Mode;

            internal void Apply(ref SimpleColorCorrectionPass.Parameter target)
            {
                target.Enabled = IsEnable; target.Saturation = Saturation;
                target.Red = RedChannel; target.Green = GreenChannel; target.Blue = BlueChannel;
                target.NextRed = null; target.NextGreen = null; target.NextBlue = null; target.CurveBlend = 0f;
            }
        }

        [Serializable]
        public sealed class ChromaticSettings
        {
            public bool IsEnable;
            public Vector4 ColorOffsetX, ColorOffsetY, Parmeter;
            public int Type;

            internal void Apply(ref ChromaticAberrationPass.Parameter target)
            {
                target.IsEnable = IsEnable; target.ColorOffsetX = ColorOffsetX; target.ColorOffsetY = ColorOffsetY;
                target.MixParameter = Parmeter; target.Type = Type;
            }
        }

        [Serializable]
        public sealed class ToneSettings
        {
            public bool IsEnable;
            public AnimationCurve ToneAnimationCurve, MaskToneCurve;
            public Color MinCorrectionLevel, MaxCorrectionLevel, MaskMinCorrectionLevel, MaskMaxCorrectionLevel;
            public float DepthMask;

            internal void Apply(ToneCurveParam target)
            {
                target.IsEnable = IsEnable; target.ToneCurve = ToneAnimationCurve; target.MaskToneCurve = MaskToneCurve;
                target.MinCorrectionLevel = MinCorrectionLevel; target.MaxCorrectionLevel = MaxCorrectionLevel;
                target.MaskMinCorrectionLevel = MaskMinCorrectionLevel; target.MaskMaxCorrectionLevel = MaskMaxCorrectionLevel;
                target.DepthMask = DepthMask;
            }
        }

        [Serializable]
        public sealed class ExposureSettings
        {
            public bool IsEnable;
            public Vector4 ExposureParameter;
            public float DepthMask;

            internal void Apply(ExposureParam target) => target.Set(IsEnable, DepthMask,
                ExposureParameter.x, ExposureParameter.y, ExposureParameter.z, ExposureParameter.w);
        }
    }
}
