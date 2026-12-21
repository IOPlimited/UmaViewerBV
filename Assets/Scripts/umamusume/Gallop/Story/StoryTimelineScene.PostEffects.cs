using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.ImageEffect;
using Gallop.RenderPipeline;
using UnityEngine;
using CameraTrack = Gallop.StoryTimelineTypes.StoryTimelineImageEffectTiltShiftTrackData;
using RenderParameters = Gallop.RenderPipeline.PostImageEffectFeature.Parameter;

namespace Gallop
{
    public sealed partial class StoryTimelineScene
    {
        private readonly List<Action<int>> postSamplers = new List<Action<int>>();

        internal void PreparePostEffects(StoryTimelinePlayback playback)
        {
            var blocks = resources.Timeline.BlockList;
            foreach (var block in blocks)
            {
                if (block.ScreenEffectTrackList == null) continue;
                var keys = block.ScreenEffectTrackList.Where(track => track.Enable && track.ClipList != null)
                    .SelectMany(track => track.ClipList.OfType<StoryTimelineScreenEffectClipData>())
                    .Where(key => key && key.IsEnableClip && key.Type == 9 && key.NoiseEffectData != null)
                    .OrderBy(key => key.StartFrame).ToArray();
                if (keys.Length != 0) noiseKeys[block.BlockIndex] = keys;
            }
            RegisterCamera(Camera, -1);
            if (FadeCamera && resources.Timeline.MultiCameraCount > 0)
                RegisterCamera(FadeCamera, 0);
            ApplyEnvironmentPostEffects();

            void RegisterCamera(Camera camera, int multiIndex)
            {
                var effect = camera.GetComponent<GallopImageEffect>();
                if (!effect) effect = camera.gameObject.AddComponent<GallopImageEffect>();
                RenderParameters render = effect.RenderParameter;
                render.TargetCamera = camera;
                if (multiIndex < 0) loopRender = render;
                var data = camera.GetComponent<RenderPipeline.CameraData>();
                data.IsStoryRendering = true;
                if (homeShadows.Count > 0) data.Projectors = homeShadows;
                CameraTrack Track(int index) => multiIndex < 0 ? blocks[index].ImageEffectTrack :
                    blocks[index].MultiCameraImageEffectTrackList?.ElementAtOrDefault(multiIndex);
                postSamplers.Add(frame =>
                {
                    var shot = multiIndex < 0 ? previousCamera : previousMultiCamera;
                    if (!shot || shot.PresetType != 0 && shot.PresetType != 4) return;
                    float minimum = shot.PresetType == 0 ? shot.SelectCameraAnimation.MinSmoothness : shot.PresetCameraParameter.MinSmoothness;
                    int easing = shot.PresetType == 0 ? shot.SelectCameraAnimation.BlurInterpolationType : shot.PresetCameraParameter.BlurInterpolationType;
                    bool forced = shot.PresetType == 0 ? shot.SelectCameraAnimation.ForcedBlur : shot.PresetCameraParameter.ForcedBlur;
                    float power = shot.PresetType == 0 ? shot.SelectCameraAnimation.ForcedBlurPower : shot.PresetCameraParameter.ForcedBlurPower;
                    ref var depth = ref render.DofDiffuionBloomOverlay;
                    depth.IsEnableDofAutoDisable = false;
                    depth.DofQualityType = DepthBlurAndBloom.DofQuality.OnlyBackground;
                    depth.DofFocalTransfrom = null;
                    depth.DofFocalType = DepthBlurAndBloom.DofFocalType.Point;
                    depth.DofFocalPoint = 20f;
                    depth.DofFocalSize = 10f;
                    depth.DofForegroundSize = .1f;
                    depth.DofMaxBlurSpread = 1.75f;
                    depth.DofBlurType = DepthBlurAndBloom.DofBlur.Disc;
                    depth.IsEnableDof = forced || camera.fieldOfView < 13f;
                    float fraction = Mathf.Clamp01((camera.fieldOfView - 5f) / 8f);
                    if (easing == 1) fraction = fraction * fraction * fraction;
                    else if (easing == 2) fraction = 1f - Mathf.Pow(1f - fraction, 3f);
                    depth.DofSmoothness = forced ? 10f - 9f * Mathf.Clamp01(power) : Mathf.Lerp(minimum, 10f, fraction * fraction);
                });
                void Register<T>(Func<CameraTrack, List<StoryTimelineClipData>> clips, Action<RenderParameters, T, T, float> apply,
                    Action<RenderParameters> noPrevious = null)
                    where T : StoryTimelineClipData
                {
                    var entries = new Dictionary<int, T[]>();
                    for (int index = 0; index < blocks.Count; index++)
                    {
                        var track = Track(index);
                        if (track == null || clips(track) is not List<StoryTimelineClipData> keys) continue;
                        entries[blocks[index].BlockIndex] = keys.OfType<T>().Where(key => key && key.IsEnableClip)
                            .OrderBy(key => key.StartFrame).ToArray();
                    }
                    if (!entries.Values.Any(keys => keys.Length > 0) && noPrevious == null) return;
                    postSamplers.Add(frame =>
                    {
                        entries.TryGetValue(playback.Block.BlockIndex, out var ordered);
                        ordered ??= Array.Empty<T>();
                        int low = 0, high = ordered.Length;
                        while (low < high)
                        {
                            int middle = low + (high - low) / 2;
                            if (ordered[middle].StartFrame <= playback.BlockFrame) low = middle + 1;
                            else high = middle;
                        }
                        if (low == 0)
                        {
                            for (int index = playback.PlayedBlocks.Count - 2; index >= 0; index--)
                                if (playback.PlayedBlocks[index] < playback.Block.BlockIndex &&
                                    entries.TryGetValue(playback.PlayedBlocks[index], out var previous) && previous.Length > 0)
                                {
                                    var held = previous[previous.Length - 1];
                                    apply(render, held, held, 0f);
                                    return;
                                }
                            noPrevious?.Invoke(render);
                            return;
                        }
                        var current = ordered[low - 1];
                        bool interpolate = current.Lerp == 1 && low < ordered.Length;
                        var next = interpolate ? ordered[low] : current;
                        float weight = interpolate ? (float)(playback.BlockFrame - current.StartFrame) / (next.StartFrame - current.StartFrame) : 0f;
                        apply(render, current, next, weight);
                    });
                }
                Register<StoryTimelineImageEffectOverlayClipData>(track => track.StoryTimelineImageEffectOverlayTrackData?.ClipList, ApplyOverlay);
                Register<StoryTimelineImageEffectDiffusionBloomClipData>(track => track.StoryTimelineImageEffectDiffusionBloomTrackData?.ClipList, ApplyBloom);
                bool withSimpleCamera = Track(0)?.StoryTimelineImageEffectDofTrackData?.UseWithSimpleCamera == true;
                Register<StoryTimelineImageEffectDofClipData>(track => track.StoryTimelineImageEffectDofTrackData?.ClipList,
                    (state, key, next, weight) => { if (!withSimpleCamera || key.IsOverrideCameraClip) ApplyDof(state, key, next, weight); },
                    !homeCameraEffect && Track(0)?.Enable == true && Track(0).StoryTimelineImageEffectDofTrackData?.Enable == true
                        ? state => state.DofDiffuionBloomOverlay.IsEnableDof = false : null);
                Register<StoryTimelineImageEffectColorCorrectionClipData>(track => track.StoryTimelineImageEffectColorCorrectionTrackData?.ClipList,
                    (state, key, next, weight) =>
                    {
                        ref var color = ref state.ColorCorrection;
                        color.Enabled = key.IsEnable;
                        if (!key.IsEnable) return;
                        color.Saturation = Mathf.Lerp(key.Saturation, next.Saturation, weight);
                        color.Red = key.RedChannel; color.Green = key.GreenChannel; color.Blue = key.BlueChannel;
                        color.NextRed = next.RedChannel; color.NextGreen = next.GreenChannel; color.NextBlue = next.BlueChannel;
                        color.CurveBlend = weight;
                    });
                Register<StoryTimelineImageEffectTiltShiftClipData>(track => track.ClipList, (state, key, next, weight) =>
                {
                    ref var tilt = ref state.TiltShift;
                    tilt.Mode = key.Mode; tilt.Quality = key.Quality; tilt.Downsample = key.Downsample;
                    tilt.BlurArea = Mathf.Lerp(key.BlurArea, next.BlurArea, weight);
                    tilt.MaxBlurSize = Mathf.Lerp(key.MaxBlurSize, next.MaxBlurSize, weight);
                    tilt.Offset = Vector2.Lerp(key.Offset, next.Offset, weight); tilt.Roll = Mathf.Lerp(key.Roll, next.Roll, weight);
                }, Track(0)?.Enable == true ? state => state.TiltShift.Mode = 0 : null);
                Register<StoryTimelineImageEffectRadialBlurClipData>(track => track.StoryTimelineImageEffectRadialBlurTrackData?.ClipList,
                    (state, key, next, weight) =>
                    {
                        ref var blur = ref state.RadialBlur;
                        blur.Type = key.Type; blur.Offset = key.RadialBlurOffset; blur.Downsample = key.RadialBlurDownsample;
                        blur.StartArea = key.RadialBlurStartArea; blur.EndArea = key.RadialBlurEndArea; blur.Power = key.RadialBlurPower;
                        blur.Iteration = key.RadialBlurIteration; blur.EllipseDir = key.RadialBlurEllipseDir; blur.RollEulerAngles = key.RadialBlurRollEulerAngles;
                        blur.IsEnabledDepth = key.IsEnabledDepth; blur.DepthPowerFront = key.DepthPowerFront; blur.DepthPowerBack = key.DepthPowerBack;
                        blur.IsEnabledDepthCancelRect = key.IsEnabledDepthCancelRect; blur.IsExpandDepthCancelRect = key.IsExpandDepthCancelRect;
                        blur.DepthCancelRect = new Vector4(key.DepthCancelRectX, key.DepthCancelRectY, key.DepthCancelRectWidth, key.DepthCancelRectHeight);
                        blur.DepthCancelBlendLength = key.DepthCancelBlendLength;
                    });
                Register<StoryTimelineImageEffectFluctuationClipData>(track => track.StoryTimelineImageEffectFluctuationTrackData?.ClipList,
                    (state, key, next, weight) =>
                    {
                        ref var fluctuation = ref state.Fluctuation;
                        fluctuation.IsEnable = key.IsEnable;
                        if (!key.IsEnable) return;
                        fluctuation.MoveDirection = key.MoveDirection;
                        fluctuation.MovePower = key.MovePower; fluctuation.DepthClip = key.DepthClip; fluctuation.Power = key.Power;
                    });
                Register<StoryTimelineImageEffectChromaticAberrationClipData>(track => track.StoryTimelineImageEffectChromaticAberrationTrackData?.ClipList,
                    (state, key, next, weight) =>
                    {
                        ref var chromatic = ref state.ChromaticAberration;
                        chromatic.IsEnable = key.IsEnable; chromatic.Type = key.EffectType;
                        chromatic.ColorOffsetX = new Vector4(key.RedOffset.x, key.GreenOffset.x, key.BlueOffset.x, 0f) * .01f;
                        chromatic.ColorOffsetY = new Vector4(key.RedOffset.y, key.GreenOffset.y, key.BlueOffset.y, 0f) * .01f;
                        chromatic.MixParameter.z = key.Power; chromatic.MixParameter.w = key.Clip;
                    });
                Register<StoryTimelineImageEffectLensDistortionClipData>(track => track.StoryTimelineImageEffectLensDistortionTrackData?.ClipList,
                    (state, key, next, weight) =>
                    {
                        ref var lens = ref state.LensDistortion;
                        lens.Intensity = key.Intensity; lens.IntensityX = key.IntensityX; lens.IntensityY = key.IntensityY;
                        lens.CenterX = key.CenterX; lens.CenterY = key.CenterY; lens.Scale = key.Scale;
                    });
            }
        }

        private RenderParameters loopRender;
        private bool loopBlurActive;
        private RadialBlurPass.Parameter previousBlur;

        private void SampleLoopBlur(float frame)
        {
            if (loopRender == null) return;
            if (!loopBlurActive && (!background || background.RadialBlurPower <= 0f)) return;
            ref var blur = ref loopRender.RadialBlur;
            if (!background || background.Category == 1 || background.RadialBlurPower <= 0f ||
                background.BgInfoList?.FirstOrDefault()?.IsLoop != true || !backgrounds[0].enabled)
            {
                if (loopBlurActive) blur = previousBlur;
                loopBlurActive = false;
                return;
            }
            if (!loopBlurActive) previousBlur = blur;
            loopBlurActive = true;
            float power = background.RadialBlurPower;
            if (loopTarget)
                power = Mathf.Lerp(power, loopTarget.RadialBlurPower,
                    Mathf.InverseLerp(background.StartFrame, loopTarget.StartFrame, frame));
            // StoryTimelineBgClipData initializes the depth-masked blur before explicit effect tracks.
            blur = new RadialBlurPass.Parameter
            {
                Type = 2, Downsample = 1, Iteration = 2, Power = power, EllipseDir = Vector2.one,
                IsEnabledDepth = true, DepthPowerBack = 10f
            };
        }

        private void SamplePostEffects(int frame)
        {
            foreach (var sample in postSamplers) sample(frame);
        }

        private readonly Dictionary<int, StoryTimelineScreenEffectClipData[]> noiseKeys =
            new Dictionary<int, StoryTimelineScreenEffectClipData[]>();
        private StoryTimelineScreenEffectClipData noiseKey;
        private UnityEngine.Random.State noiseRandom;
        private int noiseFrame;
        private RenderParameters noiseTarget;
        private FilmRollPass.Parameter savedRoll, sampledRoll;
        private ChromaticAberrationPass.Parameter savedChromatic, sampledChromatic;
        private bool savedColorEnabled, savedDiffusion;
        private float savedSaturation, savedContrast, sampledSaturation, sampledContrast;

        // Undo just the previous overlay before sampling background and camera keys.
        // Those tracks can also change while a noise key is on screen.
        private void RestoreScreenNoise()
        {
            if (noiseTarget == null) return;
            noiseTarget.FilmRoll = savedRoll;
            noiseTarget.ChromaticAberration = savedChromatic;
            noiseTarget.ColorCorrection.Enabled = savedColorEnabled;
            noiseTarget.ColorCorrection.Saturation = savedSaturation;
            noiseTarget.DofDiffuionBloomOverlay.IsEnableDiffusion = savedDiffusion;
            noiseTarget.DofDiffuionBloomOverlay.DiffusionContrast = savedContrast;
            noiseTarget = null;
        }

        private void SampleScreenNoise(int frame, float presentationFrame)
        {
            StoryTimelineScreenEffectClipData key = null;
            if (noiseKeys.TryGetValue(block.BlockIndex, out var keys))
                foreach (var candidate in keys)
                    if (candidate.StartFrame <= frame && frame < candidate.StartFrame + candidate.ClipLength)
                        key = candidate;
            if (!key) { noiseKey = null; return; }
            var data = key.NoiseEffectData;
            var render = noiseTarget = Camera.GetComponent<GallopImageEffect>().RenderParameter;
            savedRoll = render.FilmRoll;
            savedChromatic = render.ChromaticAberration;
            savedColorEnabled = render.ColorCorrection.Enabled;
            savedSaturation = render.ColorCorrection.Saturation;
            savedDiffusion = render.DofDiffuionBloomOverlay.IsEnableDiffusion;
            savedContrast = render.DofDiffuionBloomOverlay.DiffusionContrast;
            if (noiseKey != key || noiseFrame != frame)
            {
                var previous = UnityEngine.Random.state;
                try
                {
                    // Use the clip's own Unity random stream, once per timeline frame.
                    if (noiseKey != key || frame < noiseFrame) UnityEngine.Random.InitState((int)data.Seed);
                    else UnityEngine.Random.state = noiseRandom;
                    noiseKey = key;
                    noiseFrame = frame;
                    int age = frame - key.StartFrame, left = key.ClipLength - age;
                    float fade = 1f;
                    if (data.FadeIn && data.FadeInTime > 0 && age <= data.FadeInTime)
                        fade = data.FadeInCurve.Evaluate((float)age / data.FadeInTime);
                    else if (data.FadeOut && data.FadeOutTime > 0 && left <= data.FadeOutTime)
                        fade = data.FadeOutCurve.Evaluate((float)left / data.FadeOutTime);
                    float Range(float a, float b) => UnityEngine.Random.Range(a * fade, b * fade);
                    sampledRoll = savedRoll;
                    sampledRoll.IsEnable = sampledRoll.IsNoiseRandom = true;
                    if (data.UseRollPos) sampledRoll.RollPosition = new Vector2(
                        Range(data.RollPosX_MinValue, data.RollPosX_MaxValue), Range(data.RollPosY_MinValue, data.RollPosY_MaxValue));
                    if (data.UseNoiseRange) sampledRoll.NoiseRange = new Vector2(
                        Range(data.NoiseRangeMinValue, data.NoiseRangeMaxValue), Range(data.NoiseRangeMinValue, data.NoiseRangeMaxValue));
                    sampledRoll.NoisePower = data.NoisePowerValue * fade;
                    if (data.UseScanLineSize) sampledRoll.ScanLineSize = Range(data.ScanLineSizeMinValue, data.ScanLineSizeMaxValue);
                    if (data.UseScanBlurSize) sampledRoll.ScanlineBlurSize = new Vector2(
                        Range(data.ScanlineBlurSizeXMinValue, data.ScanlineBlurSizeXMaxValue),
                        Range(data.ScanlineBlurSizeYMinValue, data.ScanlineBlurSizeYMaxValue));
                    sampledSaturation = data.UseSaturation ? Range(data.SaturationMinValue, data.SaturationMaxValue) : savedSaturation;
                    sampledChromatic = savedChromatic;
                    sampledChromatic.IsEnable = true;
                    if (data.UseAberrationPower) sampledChromatic.MixParameter.z = Range(data.AberrationPowerMinValue, data.AberrationPowerMaxValue);
                    sampledChromatic.ColorOffsetX = new Vector4(data.ROffsetValue.x, data.GOffsetValue.x, data.BOffsetValue.x, 0) * .01f;
                    sampledChromatic.ColorOffsetY = new Vector4(data.ROffsetValue.y, data.GOffsetValue.y, data.BOffsetValue.y, 0) * .01f;
                    sampledChromatic.Type = data.ChromaticAberrationType;
                    sampledContrast = data.UseDiffusionContrast ?
                        UnityEngine.Random.Range(data.DiffusionContrastMinValue, data.DiffusionContrastMaxValue) : savedContrast;
                    noiseRandom = UnityEngine.Random.state;
                }
                finally { UnityEngine.Random.state = previous; }
            }
            sampledRoll.Time = (imageBlockStart + presentationFrame) / StoryTimelinePlayback.FramesPerSecond;
            render.FilmRoll = sampledRoll;
            render.ChromaticAberration = sampledChromatic;
            render.ColorCorrection.Enabled = true;
            render.ColorCorrection.Saturation = sampledSaturation;
            render.DofDiffuionBloomOverlay.IsEnableDiffusion = true;
            render.DofDiffuionBloomOverlay.DiffusionContrast = sampledContrast;
        }

        private void ApplyEnvironmentPostEffects()
        {
            var effect = Camera.GetComponent<GallopImageEffect>();
            if (loopBlurActive)
            {
                loopRender.RadialBlur = previousBlur;
                loopBlurActive = false;
            }
            if (homeCameraEffect && effect) effect.RenderParameter.CopyFromGallopImageEffect(homeCameraEffect);
            else if (environment && effect) environment.ApplyImageEffects(effect.RenderParameter);
        }

        private void ApplyDof(RenderParameters state, StoryTimelineImageEffectDofClipData key, StoryTimelineImageEffectDofClipData next, float weight)
        {
            ref var depth = ref state.DofDiffuionBloomOverlay;
            depth.IsEnableDof = key.IsEnableDof;
            if (!key.IsEnableDof) return;
            depth.IsEnableDofAutoDisable = false;
            depth.DofQualityType = key.DofQualityType; depth.DofBlurType = key.DofBlurType;
            depth.DofFocalSize = Mathf.Lerp(key.DofFocalSize, next.DofFocalSize, weight);
            depth.DofMaxBlurSpread = Mathf.Lerp(key.DofMaxBlurSpread, next.DofMaxBlurSpread, weight);
            depth.DofForegroundSize = Mathf.Lerp(key.DofForegroundSize, next.DofForegroundSize, weight);
            depth.DofSmoothness = Mathf.Lerp(key.DofSmoothness, next.DofSmoothness, weight);
            if (key.DofFocalType == DepthBlurAndBloom.DofFocalType.Transform)
            {
                var target = actors.FirstOrDefault(actor => IsAtStation(actor, key.TargetPosition));
                if (target == null) return;
                depth.DofFocalTransfrom = target.TimelineParent;
            }
            else
            {
                depth.DofFocalTransfrom = null;
                if (key.DofFocalType == DepthBlurAndBloom.DofFocalType.Point)
                    depth.DofFocalPoint = Mathf.Lerp(key.DofFocalPoint, next.DofFocalPoint, weight);
                else depth.DofFocalPosition = Vector3.Lerp(key.DofFocalPosition, next.DofFocalPosition, weight);
            }
            depth.DofFocalType = key.DofFocalType;
        }

        private void ApplyBloom(RenderParameters state, StoryTimelineImageEffectDiffusionBloomClipData key, StoryTimelineImageEffectDiffusionBloomClipData next, float weight)
        {
            ref var bloom = ref state.DofDiffuionBloomOverlay;
            if (key.IsResetForBgEnvParam && key == next)
            {
                var source = environment?.DofDiffusionBloomOverlayParam;
                if (source != null) { bloom.SetupBloom(source); bloom.SetupDiffusion(source); }
                return;
            }
            bloom.IsEnableBloom = key.IsBloom; bloom.IsEnableDiffusion = key.IsDiffusion;
            if (!key.IsBloom) return;
            bloom.BloomBlendMode = key.BloomBlendMode;
            bloom.BloomBlurSize = Mathf.Lerp(key.BloomBlurSize, next.BloomBlurSize, weight);
            bloom.BloomIntensity = Mathf.Lerp(key.BloomIntensity, next.BloomIntensity, weight);
            bloom.BloomDofWeight = Mathf.Lerp(key.BloomDofWeight, next.BloomDofWeight, weight);
            bloom.BloomThreshold = Mathf.Lerp(key.BloomThreshHold, next.BloomThreshHold, weight);
            if (!key.IsDiffusion) return;
            bloom.DiffusionThreshold = Mathf.Lerp(key.DiffusionThreshold, next.DiffusionThreshold, weight);
            bloom.DiffusionContrast = Mathf.Lerp(key.DiffusionContrast, next.DiffusionContrast, weight);
            bloom.DiffusionSaturation = Mathf.Lerp(key.DiffusionSaturation, next.DiffusionSaturation, weight);
            bloom.DiffusionBright = Mathf.Lerp(key.DiffusionBright, next.DiffusionBright, weight);
            bloom.DiffusionBlurSize = Mathf.Lerp(key.DiffusionBlurSize, next.DiffusionBlurSize, weight);
        }

        private void ApplyOverlay(RenderParameters state, StoryTimelineImageEffectOverlayClipData key, StoryTimelineImageEffectOverlayClipData next, float weight)
        {
            ref var film = ref state.DofDiffuionBloomOverlay;
            if (key.IsResetForBgEnvParam && key == next)
            {
                var source = environment?.DofDiffusionBloomOverlayParam?.ScreenOverlay;
                if (source != null)
                {
                    film.Overlay1.Setup(source.Overlay1); film.Overlay2.Setup(source.Overlay2); film.Overlay3.Setup(source.Overlay3);
                }
                return;
            }
            film.Overlay1.PostFilmMode = key.OL1BlendMode;
            film.Overlay1.InverseVignette = key.OL1InverseVignette;
            film.Overlay1.DepthPower = Mathf.Lerp(key.OL1DepthPower, next.OL1DepthPower, weight);
            film.Overlay1.DepthClip = Mathf.Lerp(key.OL1DepthClip, next.OL1DepthClip, weight);
            film.Overlay1.PostFilmPower = Mathf.Lerp(key.OL1PostFilmPower, next.OL1PostFilmPower, weight);
            film.Overlay1.PostFilmOffsetParam = Vector2.Lerp(key.OL1PostFilmOffsetParam, next.OL1PostFilmOffsetParam, weight);
            film.Overlay1.PostFilmOptionParam = Vector4.Lerp(key.OL1PostFilmOptionParam, next.OL1PostFilmOptionParam, weight);
            film.Overlay1.PostFilmColor0 = Color.Lerp(key.OL1Color0, next.OL1Color0, weight);
            film.Overlay1.PostFilmColor1 = Color.Lerp(key.OL1Color1, next.OL1Color1, weight);
            film.Overlay1.PostFilmColor2 = Color.Lerp(key.OL1Color2, next.OL1Color2, weight);
            film.Overlay1.PostFilmColor3 = Color.Lerp(key.OL1Color3, next.OL1Color3, weight);
            film.Overlay2.PostFilmMode = key.OL2BlendMode;
            film.Overlay2.InverseVignette = key.OL2InverseVignette;
            film.Overlay2.DepthPower = Mathf.Lerp(key.OL2DepthPower, next.OL2DepthPower, weight);
            film.Overlay2.DepthClip = Mathf.Lerp(key.OL2DepthClip, next.OL2DepthClip, weight);
            film.Overlay2.PostFilmPower = Mathf.Lerp(key.OL2PostFilmPower, next.OL2PostFilmPower, weight);
            film.Overlay2.PostFilmOffsetParam = Vector2.Lerp(key.OL2PostFilmOffsetParam, next.OL2PostFilmOffsetParam, weight);
            film.Overlay2.PostFilmOptionParam = Vector4.Lerp(key.OL2PostFilmOptionParam, next.OL2PostFilmOptionParam, weight);
            film.Overlay2.PostFilmColor0 = Color.Lerp(key.OL2Color0, next.OL2Color0, weight);
            film.Overlay2.PostFilmColor1 = Color.Lerp(key.OL2Color1, next.OL2Color1, weight);
            film.Overlay2.PostFilmColor2 = Color.Lerp(key.OL2Color2, next.OL2Color2, weight);
            film.Overlay2.PostFilmColor3 = Color.Lerp(key.OL2Color3, next.OL2Color3, weight);
            film.Overlay3.PostFilmMode = key.OL3BlendMode;
            film.Overlay3.InverseVignette = key.OL3InverseVignette;
            film.Overlay3.DepthPower = Mathf.Lerp(key.OL3DepthPower, next.OL3DepthPower, weight);
            film.Overlay3.DepthClip = Mathf.Lerp(key.OL3DepthClip, next.OL3DepthClip, weight);
            film.Overlay3.PostFilmPower = Mathf.Lerp(key.OL3PostFilmPower, next.OL3PostFilmPower, weight);
            film.Overlay3.PostFilmOffsetParam = Vector2.Lerp(key.OL3PostFilmOffsetParam, next.OL3PostFilmOffsetParam, weight);
            film.Overlay3.PostFilmOptionParam = Vector4.Lerp(key.OL3PostFilmOptionParam, next.OL3PostFilmOptionParam, weight);
            film.Overlay3.PostFilmColor0 = Color.Lerp(key.OL3Color0, next.OL3Color0, weight);
            film.Overlay3.PostFilmColor1 = Color.Lerp(key.OL3Color1, next.OL3Color1, weight);
            film.Overlay3.PostFilmColor2 = Color.Lerp(key.OL3Color2, next.OL3Color2, weight);
            film.Overlay3.PostFilmColor3 = Color.Lerp(key.OL3Color3, next.OL3Color3, weight);
        }
    }
}
