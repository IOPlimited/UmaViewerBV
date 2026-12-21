using System;
using System.Linq;
using Gallop.Live.Cutt;
using Gallop.RenderPipeline;
using UnityEngine;
using Bloom = Gallop.StoryRaceTypes.CourseBloomParam;
using BlendMode = Gallop.ImageEffect.DofDiffusionBloomOverlayParam.BloomScreenBlendMode;
using Chromatic = Gallop.StoryRaceTypes.CourseChromaticAberrationParam;
using Correction = Gallop.StoryRaceTypes.CourseCollectionParam;
using Dof = Gallop.StoryRaceTypes.CourseDOFParam;
using Exposure = Gallop.StoryRaceTypes.CourseExposureParam;
using Fog = Gallop.StoryRaceTypes.CourseGlobalFogParam;
using Lens = Gallop.StoryRaceTypes.CourseLensDistortionParam;
using Film = Gallop.StoryRaceTypes.CoursePostFilmParam;
using FilmMode = Gallop.ImageEffect.ScreenOverlay.Overlay.PostFilmMode;
using Fluctuation = Gallop.StoryRaceTypes.CourseFlucturationParam;
using Grading = Gallop.StoryRaceTypes.CourseColorGradingParam;
using Hatching = Gallop.StoryRaceTypes.CourseHatchingParam;
using Radial = Gallop.StoryRaceTypes.CourseRadialBlurParam;
using Sun = Gallop.StoryRaceTypes.CourseSunShaftsParam;
using Tilt = Gallop.StoryRaceTypes.CourseTiltShiftParam;
using Tone = Gallop.StoryRaceTypes.CourseToneCurveParam;
using Transmitted = Gallop.StoryRaceTypes.CourseTransmittedLightParam;

namespace Gallop
{
    internal sealed class StoryRacePostEffects : IDisposable
    {
        // JP ApplyImageEffectParamToCamera writes common first, then the camera
        // override. Keep the incoming key on the same track as the winning key.
        private sealed class Tracks<T> where T : class
        {
            internal readonly StoryRaceTrack<T> Common, Camera;
            private readonly Func<T, bool> overrides;
            internal bool Empty => Common.Count == 0 && Camera.Count == 0;

            internal Tracks(T[] common, T[] camera, Func<T, float> start, Func<T, bool> overrides)
            {
                Common = new StoryRaceTrack<T>(common, start);
                Camera = new StoryRaceTrack<T>(camera, start);
                this.overrides = overrides;
            }

            internal bool Select(float frame, out T key, out T next)
            {
                return Select(Camera, frame, out key, out next) || Select(Common, frame, out key, out next);
            }

            internal bool Select(StoryRaceTrack<T> track, float frame, out T key, out T next)
            {
                int index = track.LastIndex(frame);
                key = track.At(index);
                next = track.At(index + 1);
                return key != null && overrides(key);
            }
        }

        private readonly Tracks<Exposure> exposure;
        private readonly Tracks<Chromatic> chromatic;
        private readonly Tracks<Lens> lens;
        private readonly Tracks<Fog> fog;
        private readonly Tracks<Bloom> bloom;
        private readonly Tracks<Radial> radial;
        private readonly Tracks<Tilt> tilt;
        private readonly Tracks<Dof> dof;
        private readonly Tracks<Film> film;
        private readonly Tracks<Correction> correction;
        private readonly Tracks<Grading> grading;
        private readonly Tracks<Tone> tone;
        private readonly Tracks<Fluctuation> fluctuation;
        private readonly StoryRaceTrack<Hatching> hatching;
        private readonly StoryRaceTrack<Sun> sun;
        private readonly StoryRaceTrack<Transmitted> transmitted;
        private readonly StoryRaceTypes.SettingSunShaftsParam sunSettings;
        private readonly float maxFocalSize;
        private readonly Func<int, Transform> focalTarget;
        private readonly PostImageEffectFeature.Parameter render;
        private readonly StoryRaceCameraCorrection cameraCorrection;

        private readonly StoryRaceResources resources;

        internal StoryRacePostEffects(Camera camera, StoryRaceResources resources, Func<int, Transform> focalTarget,
            bool fade = false, int multi = -1)
        {
            this.resources = resources;
            var table = resources.Performance;
            bool hasFluctuationNoise = resources.HasFluctuationNoise;
            T Group<T>(T[] groups) where T : class =>
                multi >= 0 && multi < (groups?.Length ?? 0) ? groups[multi] : null;

            exposure = new Tracks<Exposure>(table.ExposureParamArray,
                multi >= 0 ? Group(table.MultiCameraExposureParamArray)?.CourseExposureParamArray :
                fade ? table.FadeCameraExposureParamArray : table.CameraExposureParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            chromatic = new Tracks<Chromatic>(table.ChromaticAberrationParamArray,
                multi >= 0 ? Group(table.MultiCameraChromaticAberrationParamArray)?.CourseChromaticAberrationParamArray :
                fade ? table.FadeCameraChromaticAberrationParamArray : table.CameraChromaticAberrationParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            lens = new Tracks<Lens>(table.LensDistortionParamArray,
                multi >= 0 ? Group(table.MultiCameraLensDistortionParamArray)?.CourseLensDistortionParamArray :
                fade ? table.FadeCameraLensDistortionParamArray : table.CameraLensDistortionParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            fog = new Tracks<Fog>(table.GlobalFogParamArray,
                multi >= 0 ? Group(table.MultiCameraGlobalFogParamArray)?.CourseGlobalFogParamArray :
                fade ? table.FadeCameraGlobalFogParamArray : table.CameraGlobalFogParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            bloom = new Tracks<Bloom>(table.bloomParam,
                multi >= 0 ? Group(table.MultiCameraBloomParamArray)?.CourseBloomParamArray :
                fade ? table.FadeCameraBloomParamArray : table.CameraBloomParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            radial = new Tracks<Radial>(table.radialBlurParam,
                multi >= 0 ? Group(table.MultiCameraRadialBlurParamArray)?.CourseRadialBlurParamArray :
                fade ? table.FadeCameraRadialBlurParamArray : table.CameraRadialBlurParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            tilt = new Tracks<Tilt>(table.TiltShiftParamArray,
                multi >= 0 ? Group(table.MultiCameraTiltShiftParamArray)?.CourseTiltShiftParamArray :
                fade ? table.FadeCameraTiltShiftParamArray : table.CameraTiltShiftParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            dof = new Tracks<Dof>(table.dofParam,
                multi >= 0 ? Group(table.MultiCameraDofParamArray)?.CourseDOFParamArray :
                fade ? table.FadeCameraDofParamArray : table.CameraDofParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            film = new Tracks<Film>(table.postFilmParam,
                multi >= 0 ? Group(table.MultiCameraPostFilmParamArray)?.CoursePostFilmParamArray :
                fade ? table.FadeCameraPostFilmParamArray : table.CameraPostFilmParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            // CameraColorCollectionParamArray belongs to the separate masked camera.
            if (table.runtimeSetting?.IsEnableColorCorrectionCamera == true)
            {
                var keys = multi >= 0 ? Group(table.MultiCameraColorCollectionParamArray)?.CameraColorCollectionParamArray :
                    fade ? table.FadeCameraColorCollectionParamArray : table.CameraColorCollectionParamArray;
                if (keys != null && Array.Exists(keys, k => k.IsEnable))
                    cameraCorrection = new StoryRaceCameraCorrection(camera, keys, focalTarget);
            }
            correction = new Tracks<Correction>(table.colorCollectionParam,
                multi >= 0 ? Group(table.MultiCameraColorCollection2ParamArray)?.CourseColorCollectionParamArray :
                fade ? table.FadeCameraColorCollection2ParamArray : table.CameraColorCollection2ParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            grading = new Tracks<Grading>(table.ColorGradingParamArray,
                multi >= 0 ? Group(table.MultiCameraColorGradingParamArray)?.CourseColorGradingParamArray :
                fade ? table.FadeCameraColorGradingParamArray : table.CameraColorGradingParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            tone = new Tracks<Tone>(table.ToneCurveParamArray,
                multi >= 0 ? Group(table.MultiCameraToneCurveParamArray)?.CourseToneCurveParamArray :
                fade ? table.FadeCameraToneCurveParamArray : table.CameraToneCurveParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            fluctuation = new Tracks<Fluctuation>(hasFluctuationNoise ? table.FlucturationParamArray : null,
                !hasFluctuationNoise ? null : multi >= 0 ? Group(table.MultiCameraFlucturationParamArray)?.CourseFlucturationParamArray :
                fade ? table.FadeCameraFlucturationParamArray : table.CameraFlucturationParamArray,
                k => k._startDistance, k => k.IsOverrideCommonParam);
            maxFocalSize = table.runtimeSetting?.maxFocalSize ?? 0f;
            this.focalTarget = focalTarget;
            hatching = new StoryRaceTrack<Hatching>(table.hatchingParam, k => k._startDistance);
            sun = new StoryRaceTrack<Sun>(table.SunShaftsParamArray, k => k._startDistance);
            transmitted = new StoryRaceTrack<Transmitted>(table.TransmittedLightParamArray, k => k._startDistance);
            sunSettings = table.runtimeSetting?.SettingSunShaftsParam;
            if (exposure.Empty && chromatic.Empty && lens.Empty && fog.Empty &&
                bloom.Empty && radial.Empty && tilt.Empty && dof.Empty && film.Empty &&
                correction.Empty && grading.Empty && tone.Empty && fluctuation.Empty &&
                hatching.Count == 0 && sun.Count == 0 && transmitted.Count == 0 &&
                (fade || !hasFluctuationNoise || table.CharacterAuraParamArray?.Any(g =>
                    g?.AuraParamArray?.Any(k => k.IsEnable && k.IndexMultiCamera == multi) == true) != true)) return;
            render = camera.gameObject.AddComponent<GallopImageEffect>().RenderParameter;
            render.TargetCamera = camera;
            camera.GetComponent<CameraData>().IsStoryRendering = true;
        }

        internal void SetPrefabs(StoryRacePrefabController prefabs)
        {
            if (cameraCorrection != null) cameraCorrection.Prefabs = prefabs;
        }

        internal AuraPass.AuraParam BindAura(int slot)
        {
            if (render == null) return null;
            var value = new AuraPass.AuraParam { CharacterCamera = render.TargetCamera };
            render.Aura.AuraParamDic.Add(slot, value);
            return value;
        }

        public void Dispose()
        {
            cameraCorrection?.Dispose();
            if (render != null) render.Aura.AuraParamDic.Clear();
        }

        internal void Sample(float frame, PostImageEffectFeature.Parameter cut = null)
        {
            // Image effects and per-camera correction use the whole event frame,
            // even when the camera pose is sampled between frames.
            if (cut == null) frame = Mathf.Floor(frame);
            cameraCorrection?.Sample(frame);
            if (render == null) return;
            ApplyExposure(frame);
            ApplyChromatic(frame);
            ApplyLens(frame);
            ApplyFog(frame);
            ApplyBloom(frame);
            ApplyRadial(frame);
            ApplyTilt(frame);
            ApplyDof(frame);
            ApplyFilm(frame);
            ApplyCorrection(frame);
            ApplyGrading(frame);
            ApplyTone(frame);
            ApplyFluctuation(frame);
            ApplyHatching(frame);
            ApplySun(frame);
            ApplyTransmitted(frame);
            // AfterCameraLateUpdateForCommercialRace copies only these four
            // values. The event camera retains depth, radial blur and bloom.
            if (cut != null)
            {
                ref var target = ref render.DofDiffuionBloomOverlay;
                target.Overlay1 = cut.DofDiffuionBloomOverlay.Overlay1;
                target.Overlay2 = cut.DofDiffuionBloomOverlay.Overlay2;
                target.Overlay3 = cut.DofDiffuionBloomOverlay.Overlay3;
                render.ColorCorrection = cut.ColorCorrection;
            }
            render.IsEnable = render.Aura.IsValidity || render.OnPrepareScreenMakeup != null || render.ExposureParam.IsEnable ||
                render.ChromaticAberration.IsEnable ||
                LensDistortionPass.LocalValidity(render.LensDistortion) || render.GlobalFog.IsValidity ||
                render.DofDiffuionBloomOverlay.IsEnableBloom || render.RadialBlur.IsValid ||
                render.TiltShift.Mode != 0 || render.DofDiffuionBloomOverlay.IsEnableDof ||
                render.DofDiffuionBloomOverlay.IsEnableOverlay || render.ColorCorrection.Enabled ||
                render.ColorGrading.IsEnable || render.ToneCurveParam.IsEnable || render.Fluctuation.IsEnable ||
                render.Hatching.IsValidity || render.SunShafts.IsEnable || render.TransmittedLight.IsEnable;
        }

        private void ApplyExposure(float frame)
        {
            var target = render.ExposureParam;
            if (!exposure.Select(frame, out var key, out var next))
            {
                target.Set(false, 0f, 0f, 0f, 0f, 0f);
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.Set(key.IsEnable, Mathf.Lerp(key.DepthMask, next.DepthMask, t),
                Mathf.Lerp(key.Gain, next.Gain, t), Mathf.Lerp(key.Lift, next.Lift, t),
                Mathf.Lerp(key.MaskGain, next.MaskGain, t), Mathf.Lerp(key.MaskLift, next.MaskLift, t));
        }

        private void ApplyChromatic(float frame)
        {
            ref var target = ref render.ChromaticAberration;
            ChromaticAberrationUpdateInfo info = default;
            if (chromatic.Select(frame, out var key, out var next))
            {
                next ??= key;
                float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                    next._startDistance, next.InterpolationType, next.InterpolationCurve);
                info.isEnable = key.IsEnable;
                info.type = (LiveTimelineKeyChromaticAberrationData.ChromaticAberrationType)key.Type;
                info.redOffset = Vector2.Lerp(key.RedOffset, next.RedOffset, t);
                info.greenOffset = Vector2.Lerp(key.GreenOffset, next.GreenOffset, t);
                info.blueOffset = Vector2.Lerp(key.BlueOffset, next.BlueOffset, t);
                info.power = Mathf.Lerp(key.Power, next.Power, t);
                info.clip = Mathf.Lerp(key.Clip, next.Clip, t);
            }
            LiveChromaticAberrationTimeline.Apply(ref target, ref info);
        }

        private void ApplyLens(float frame)
        {
            ref var target = ref render.LensDistortion;
            if (!lens.Select(frame, out var key, out var next))
            {
                target = LensDistortionPass.Parameter.Default();
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.Intensity = Mathf.Lerp(key.Intensity, next.Intensity, t);
            target.IntensityX = Mathf.Lerp(key.IntensityX, next.IntensityX, t);
            target.IntensityY = Mathf.Lerp(key.IntensityY, next.IntensityY, t);
            target.CenterX = Mathf.Lerp(key.CenterX, next.CenterX, t);
            target.CenterY = Mathf.Lerp(key.CenterY, next.CenterY, t);
            target.Scale = Mathf.Lerp(key.Scale, next.Scale, t);
        }

        private void ApplyFog(float frame)
        {
            ref var target = ref render.GlobalFog;
            if (!fog.Select(frame, out var key, out var next))
            {
                target = GlobalFogPass.Parameter.Default();
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.TargetCamera = render.TargetCamera;
            // The race RT uses the camera's actual vertical FOV without a display crop.
            target.CameraFovFactor = 1f;
            target.IsDistanceFog = key.DistanceFog;
            target.IsHeightFog = key.HeightFog;
            target.IsUseRadialDistance = key.UseRadialDistance;
            target.SceneFogMode = (FogMode)key.SceneFogMode;
            target.FogHeight = Mathf.Lerp(key.FogHeight, next.FogHeight, t);
            target.FogHeightDensity = Mathf.Lerp(key.FogHeightDensity, next.FogHeightDensity, t);
            target.StartDistance = Mathf.Lerp(key.StartDistance, next.StartDistance, t);
            target.FogColor = Color.Lerp(key.FogColor, next.FogColor, t);
            target.SceneFogDensity = Mathf.Lerp(key.SceneFogDensity, next.SceneFogDensity, t);
            target.SceneFogStart = Mathf.Lerp(key.SceneFogStart, next.SceneFogStart, t);
            target.SceneFogEnd = Mathf.Lerp(key.SceneFogEnd, next.SceneFogEnd, t);
        }

        private void ApplyBloom(float frame)
        {
            if (bloom.Empty) return;
            ref var target = ref render.DofDiffuionBloomOverlay;
            if (!bloom.Select(frame, out var key, out var next))
            {
                // DOF and overlays share this block and have independent tracks.
                var defaults = DofDiffusionBloomOverlayPass.Parameter.Default();
                target.CopyFrom_Bloom(defaults);
                target.IsEnableDiffusion = defaults.IsEnableDiffusion;
                target.DiffusionBlurSize = defaults.DiffusionBlurSize;
                target.DiffusionBright = defaults.DiffusionBright;
                target.DiffusionSaturation = defaults.DiffusionSaturation;
                target.DiffusionContrast = defaults.DiffusionContrast;
                target.DiffusionThreshold = defaults.DiffusionThreshold;
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.IsEnableBloom = key.isEnable;
            target.IsEnableDiffusion = key.isDiffution;
            target.BloomBlendMode = (BlendMode)key.BloomBlendMode;
            target.BloomIntensity = Mathf.Lerp(key.BloomIntensity, next.BloomIntensity, t);
            target.BloomThreshold = Mathf.Lerp(key.BloomThreshold, next.BloomThreshold, t);
            target.BloomBlurSize = Mathf.Lerp(key.BloomBlurSize, next.BloomBlurSize, t);
            target.BloomDofWeight = Mathf.Lerp(key.BloomDofWeight, next.BloomDofWeight, t);
            target.DiffusionBlurSize = Mathf.Lerp(key.DiffutionBlurSize, next.DiffutionBlurSize, t);
            target.DiffusionBright = Mathf.Lerp(key.DiffutionBright, next.DiffutionBright, t);
            target.DiffusionSaturation = Mathf.Lerp(key.DiffutionSaturation, next.DiffutionSaturation, t);
            target.DiffusionContrast = Mathf.Lerp(key.DiffutionContrast, next.DiffutionContrast, t);
            target.DiffusionThreshold = Mathf.Lerp(key.DiffutionThreshold, next.DiffutionThreshold, t);
        }

        private void ApplyRadial(float frame)
        {
            ref var target = ref render.RadialBlur;
            target = RadialBlurPass.Parameter.Default();
            if (!radial.Select(frame, out var key, out var next)) return;
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.Type = key.blurType;
            target.Downsample = key.downsample;
            target.Iteration = key.blurIteration;
            target.Power = Mathf.Lerp(key.BlurPower, next.BlurPower, t);
            target.StartArea = Mathf.Lerp(key.BlurStartArea, next.BlurStartArea, t);
            target.EndArea = Mathf.Lerp(key.BlurEndArea, next.BlurEndArea, t);
            target.Offset = Vector2.Lerp(key.CenterOffset, next.CenterOffset, t);
            if (key.blurType == 4 || key.blurType == 5)
                target.EllipseDir = Vector2.Lerp(key.EllipseDirScale, next.EllipseDirScale, t);
            if (key.blurType == 5)
                target.RollEulerAngles = Mathf.Lerp(key.RollEulerAngles, next.RollEulerAngles, t);
            target.IsEnabledDepth = key.isEnabledDepth;
            if (!target.IsEnabledDepth) return;
            target.IsEnabledDepthCancelRect = key.isEnabledDepthCancelRect;
            target.IsExpandDepthCancelRect = key.isExpandDepthCancelRect;
            target.DepthPowerFront = Mathf.Lerp(key.DepthPowerFront, next.DepthPowerFront, t);
            target.DepthPowerBack = Mathf.Lerp(key.DepthPowerBack, next.DepthPowerBack, t);
            target.DepthCancelRect = Vector4.Lerp(key.DepthCancelRect, next.DepthCancelRect, t);
            target.DepthCancelBlendLength = Mathf.Lerp(key.DepthCancelBlendLength, next.DepthCancelBlendLength, t);
        }

        private void ApplyTilt(float frame)
        {
            ref var target = ref render.TiltShift;
            if (!tilt.Select(frame, out var key, out var next))
            {
                target = TiltShiftPass.Parameter.Default();
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.Mode = key.Mode;
            target.Quality = key.Quality;
            target.Downsample = key.Downsample;
            target.BlurArea = Mathf.Lerp(key.BlurArea, next.BlurArea, t);
            target.MaxBlurSize = Mathf.Lerp(key.MaxBlurSize, next.MaxBlurSize, t);
            target.Offset = Vector2.Lerp(key.Offset, next.Offset, t);
            target.Roll = Mathf.Lerp(key.Roll, next.Roll, t);
        }

        private void ApplyDof(float frame)
        {
            ref var target = ref render.DofDiffuionBloomOverlay;
            target.DofFocalTransfrom = null;
            if (!dof.Select(frame, out var key, out var next))
            {
                target.IsEnableDof = false;
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.IsEnableDof = key.useDOF;
            target.DofQualityType = (DepthBlurAndBloom.DofQuality)key.DofQuality;
            target.DofBlurType = (DepthBlurAndBloom.DofBlur)key.DofBlurType;
            target.DofFocalType = (DepthBlurAndBloom.DofFocalType)key.DofFocalType;
            target.DofMaxFocalSize = maxFocalSize;
            switch (target.DofFocalType)
            {
                case DepthBlurAndBloom.DofFocalType.Transform:
                    target.DofFocalTransfrom = focalTarget(key.DofFocalTargetType);
                    if (!target.DofFocalTransfrom) target.IsEnableDof = false;
                    break;
                case DepthBlurAndBloom.DofFocalType.Position:
                    target.DofFocalPosition = Vector3.Lerp(key.DofFocalPosition, next.DofFocalPosition, t);
                    break;
                case DepthBlurAndBloom.DofFocalType.Point:
                    target.DofFocalPoint = Mathf.Lerp(key.DofFocalDistance, next.DofFocalDistance, t);
                    break;
            }
            target.DofFocalSize = Mathf.Lerp(key.DofFocalSize, next.DofFocalSize, t);
            target.DofMaxBlurSpread = Mathf.Lerp(key.DofMaxBlurSpread, next.DofMaxBlurSpread, t);
            target.DofSmoothness = Mathf.Lerp(key.DofSmoothness, next.DofSmoothness, t);
            target.DofForegroundSize = Mathf.Lerp(key.DofForegroundSize, next.DofForegroundSize, t);
        }

        private void ApplyFilm(float frame)
        {
            if (film.Empty) return;
            ref var block = ref render.DofDiffuionBloomOverlay;
            block.Overlay1 = block.Overlay2 = block.Overlay3 = ScreenOverlayRender.Parameter.Default();
            // A two-layer camera key leaves the third common layer intact.
            ApplyLayers(film.Common, frame);
            ApplyLayers(film.Camera, frame);
        }

        private void ApplyLayers(StoryRaceTrack<Film> track, float frame)
        {
            if (!film.Select(track, frame, out var key, out var next)) return;
            next ??= key;
            var layers = key.screenOverlayParam;
            var incoming = next.screenOverlayParam;
            int count = Mathf.Min(layers?.Length ?? 0, incoming?.Length ?? 0);
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            ref var block = ref render.DofDiffuionBloomOverlay;
            if (count > 0) ApplyLayer(ref block.Overlay1, layers[0], incoming[0], t);
            if (count > 1) ApplyLayer(ref block.Overlay2, layers[1], incoming[1], t);
            if (count > 2) ApplyLayer(ref block.Overlay3, layers[2], incoming[2], t);
        }

        private static void ApplyLayer(ref ScreenOverlayRender.Parameter target,
            StoryRaceTypes.ScreenOverlayParam key, StoryRaceTypes.ScreenOverlayParam next, float t)
        {
            target.PostFilmMode = (FilmMode)key.postFilmMode;
            target.InverseVignette = key.inverseVignette;
            target.PostFilmPower = Mathf.Lerp(key.PostFilmPower, next.PostFilmPower, t);
            target.DepthPower = Mathf.Lerp(key.DepthPower, next.DepthPower, t);
            target.DepthClip = Mathf.Lerp(key.DepthClip, next.DepthClip, t);
            target.PostFilmOffsetParam = Vector2.Lerp(key.PostFilmOffsetParam, next.PostFilmOffsetParam, t);
            target.PostFilmOptionParam = Vector4.Lerp(key.PostFilmOptionParam, next.PostFilmOptionParam, t);
            target.PostFilmColor0 = Color.Lerp(key.PostFilmColor[0], next.PostFilmColor[0], t);
            target.PostFilmColor1 = Color.Lerp(key.PostFilmColor[1], next.PostFilmColor[1], t);
            target.PostFilmColor2 = Color.Lerp(key.PostFilmColor[2], next.PostFilmColor[2], t);
            target.PostFilmColor3 = Color.Lerp(key.PostFilmColor[3], next.PostFilmColor[3], t);
            target.SetRollAngle(Mathf.Lerp(key.RollAngle, next.RollAngle, t));
            target.SetScale(Vector2.Lerp(key.FilmScale, next.FilmScale, t));
        }

        private void ApplyCorrection(float frame)
        {
            ref var target = ref render.ColorCorrection;
            target = default;
            if (!correction.Select(frame, out var key, out var next)) return;
            float t = next == null ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.Enabled = key.useColorCorrection;
            target.Saturation = Mathf.Lerp(key.ColorCorrectionSaturation,
                next?.ColorCorrectionSaturation ?? key.ColorCorrectionSaturation, t);
            target.Red = key.colorCorrectionRedChannel;
            target.Green = key.colorCorrectionGreenChannel;
            target.Blue = key.colorCorrectionBlueChannel;
            if (t > 0f && next.IsBlendColorChannel)
            {
                target.NextRed = next.colorCorrectionRedChannel;
                target.NextGreen = next.colorCorrectionGreenChannel;
                target.NextBlue = next.colorCorrectionBlueChannel;
                target.CurveBlend = t;
            }
        }

        private void ApplyGrading(float frame)
        {
            ref var target = ref render.ColorGrading;
            if (!grading.Select(frame, out var key, out var next))
            {
                target = ColorGradingPass.Parameter.Default();
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.Lut = key.IsEnable ? resources.GradingTexture(key.LookupTexture) : key.LookupTexture;
            target.IsEnable = key.IsEnable && target.Lut;
            target.Rate = Mathf.Lerp(key.LutRate, next.LutRate, t);
        }

        private void ApplyTone(float frame)
        {
            var target = render.ToneCurveParam;
            if (!tone.Select(frame, out var key, out var next))
            {
                target.IsEnable = false;
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.IsEnable = key.IsEnable;
            target.ToneCurve = key.ToneAnimationCurve;
            target.MaskToneCurve = key.MaskToneCurve;
            target.DepthMask = Mathf.Lerp(key.DepthMask, next.DepthMask, t);
            target.MinCorrectionLevel = Color.Lerp(key.MinCorrectionLevel, next.MinCorrectionLevel, t);
            target.MaxCorrectionLevel = Color.Lerp(key.MaxCorrectionLevel, next.MaxCorrectionLevel, t);
            target.MaskMinCorrectionLevel = Color.Lerp(key.MaskMinCorrectionLevel, next.MaskMinCorrectionLevel, t);
            target.MaskMaxCorrectionLevel = Color.Lerp(key.MaskMaxCorrectionLevel, next.MaskMaxCorrectionLevel, t);
        }

        private void ApplyFluctuation(float frame)
        {
            ref var target = ref render.Fluctuation;
            if (!fluctuation.Select(frame, out var key, out var next))
            {
                target = FluctuationPass.Parameter.Default();
                return;
            }
            next ??= key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.IsEnable = key.IsEnable;
            target.MoveDirection = Vector2.Lerp(key.MoveDirection, next.MoveDirection, t);
            target.Power = Mathf.Lerp(key.Power, next.Power, t);
            target.DepthClip = Mathf.Lerp(key.DepthClip, next.DepthClip, t);
            // JP supplies an absolute phase. The pass must not advance it on each render.
            target.MovePower = 0f;
            target.MovePosition = target.MoveDirection * Mathf.Lerp(key.MovePower, next.MovePower, t) * frame;
        }

        private void ApplyHatching(float frame)
        {
            ref var target = ref render.Hatching;
            int index = hatching.LastIndex(frame);
            var key = hatching.At(index);
            if (key == null || !key.IsOverrideCommonParam)
            {
                target = HatchingPass.Parameter.Default();
                return;
            }
            var next = hatching.At(index + 1) ?? key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.BlendMode = key.BlendMode;
            target.NoiseTexture = key.NoiseTexture;
            target.BlendAlpha = Mathf.Lerp(key.BlendAlpha, next.BlendAlpha, t);
            target.StrokeTiling = Mathf.Lerp(key.StrokeTiling, next.StrokeTiling, t);
            target.StrokeHeight = Mathf.Lerp(key.StrokeHeight, next.StrokeHeight, t);
            target.StrokeAngle = Mathf.Lerp(key.StrokeAngle, next.StrokeAngle, t);
            target.StrokeLength = Mathf.Lerp(key.StrokeLength, next.StrokeLength, t);
            target.CircleMaskOffset = Vector2.Lerp(key.CircleMaskOffset, next.CircleMaskOffset, t);
            target.CircleMaskSize = Mathf.Lerp(key.CircleMaskSize, next.CircleMaskSize, t);
            target.CircleMaskStretchRatio = Vector2.Lerp(key.CircleMaskStretchRatio, next.CircleMaskStretchRatio, t);
            target.CircleMaskAngle = Mathf.Lerp(key.CircleMaskAngle, next.CircleMaskAngle, t);
            target.CircleMaskInnerRatio = Mathf.Lerp(key.CircleMaskInnerRatio, next.CircleMaskInnerRatio, t);
            target.CircleMaskInnerEffect = Mathf.Lerp(key.CircleMaskInnerEffect, next.CircleMaskInnerEffect, t);
        }

        private void ApplySun(float frame)
        {
            if (sun.Count == 0) return;
            ref var target = ref render.SunShafts;
            int index = sun.LastIndex(frame);
            var key = sun.At(index);
            if (key == null || !key.IsOverrideCommonParam || sunSettings == null)
            {
                target = SunShaftsPass.Parameter.Default();
                return;
            }
            var next = sun.At(index + 1) ?? key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.TargetCamera = render.TargetCamera;
            target.IsEnable = key.IsEnable;
            target.IsEnabledBorderClear = key.IsEnabledBorderClear;
            target.IsEnabledBlurAlpha = key.IsEnabledBlurAlpha;
            target.KomorebiRate = key.KomorebiRate;
            target.ColorLerpRate = key.ColorLerpRate;
            target.Resolution = sunSettings.Resolution;
            target.ScreenBlendMode = sunSettings.ScreenBlendMode;
            target.CenterBrightness = sunSettings.CenterBrightness;
            target.CenterMultiplex = sunSettings.CenterMultiplex;
            target.Intensity = sunSettings.SunShaftIntensity;
            target.BlackLevel = sunSettings.BlackLevel;
            target.BlurIterations = sunSettings.BlurIterations;
            target.SunPosition = Vector3.Lerp(key.SunPosition, next.SunPosition, t);
            target.SunColor = Color.Lerp(key.SunColor, next.SunColor, t);
            target.BlurRadius = Mathf.Lerp(key.SunShaftBlurRadius, next.SunShaftBlurRadius, t);
            target.ScreenColorPower = Mathf.Lerp(key.ScreenColorPower, next.ScreenColorPower, t);
            target.EffectColorPower = Mathf.Lerp(key.EffectColorPower, next.EffectColorPower, t);
            // ApplySunShaftsParam reads Power (+0x4c), not the adjacent SunPower.
            target.SunPower = Mathf.Lerp(key.Power, next.Power, t);
            if (!target.IsEnable) return;
            var view = render.TargetCamera.transform;
            target.SunPower *= target.Intensity;
            target.SunPower *= Live.LiveVolumeLightController.CalculateSunShaftsRate(
                view.forward, target.SunPosition, view.position, sunSettings.FadeStart, sunSettings.FadeMix);
        }

        private void ApplyTransmitted(float frame)
        {
            ref var target = ref render.TransmittedLight;
            int index = transmitted.LastIndex(frame);
            var key = transmitted.At(index);
            if (key == null || !key.IsOverrideCommonParam)
            {
                // Keep TargetCamera and TargetCameraData for the next depth mask.
                target.IsEnable = false;
                return;
            }
            var next = transmitted.At(index + 1) ?? key;
            float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            target.IsEnable = key.IsEnable;
            target.Iterations = key.Iterations;
            target.BlendMode = key.BlendMode;
            target.Intensity = Mathf.Lerp(key.Intensity, next.Intensity, t);
            target.Threshold = Mathf.Lerp(key.Threshold, next.Threshold, t);
            target.BlurSpread = Mathf.Lerp(key.BlurSpread, next.BlurSpread, t);
        }
    }
}
