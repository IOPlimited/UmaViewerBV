using System;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;
using LightKey = Gallop.StoryRaceTypes.CourseLightParam;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateLight samples once for all 24 slots.
    // Unlike the character color track, both directions interpolate as rotations.
    internal readonly struct StoryRaceLight
    {
        internal readonly bool Enabled;
        internal readonly Quaternion Rotation;
        internal readonly int FaceMode;
        internal readonly Vector3 FaceAngles;
        internal readonly float Until;
        internal readonly Color? ProbeColor;
        internal readonly StoryRaceTrack<LightKey> Track;
        internal readonly int Index;
        internal readonly float Weight;

        internal static float Blend(LightKey key, LightKey next, float frame) =>
            next == null || next.InterpolationType <= 0 ? 0f :
                StoryRaceInterpolation.Evaluate(frame, key._startDistance, next._startDistance,
                    next.InterpolationType, next.InterpolationCurve);

        internal StoryRaceLight(StoryRaceTrack<LightKey> track, float frame, bool rebuild)
        {
            this = default;
            // AlterUpdate passes _currentFrame to UpdateLight. Other tracks
            // such as dirt and prefabs still use _currentFrameDecimal.
            frame = Mathf.Floor(frame);
            int index = track.LastIndex(frame);
            var key = track.At(index);
            // UpdateLight still samples probe color when direction is disabled.
            var next = track.At(index + 1);
            float t = key == null ? 0f : Blend(key, next, frame);
            // Keep the authored interval even if direction seeks back below.
            Track = track;
            Index = index;
            Weight = t;
            if (key?.isEnabledProbeColor == true)
                ProbeColor = next == null ? key.ProbeColor : Color.Lerp(key.ProbeColor, next.ProbeColor, t);
            // A disabled light does not write. On seek, reconstruct the last
            // enabled interval at its end, before subsequent character keys.
            Until = float.PositiveInfinity;
            while (rebuild && key != null && !key.isEnabledLight)
            {
                frame = Until = key._startDistance;
                do { --index; } while (index >= 0 && track.At(index)._startDistance == frame);
                key = track.At(index);
            }
            if (key == null || !key.isEnabledLight) return;
            Enabled = true;
            Rotation = key.lightRotation;
            FaceMode = key.UseFaceDirectionalLight;
            FaceAngles = key.FaceDirectionalLightAngle;
            if (rebuild && Until < float.PositiveInfinity)
            {
                next = track.At(index + 1);
                t = Blend(key, next, frame);
            }
            if (next == null || next.InterpolationType <= 0) return;
            Rotation = Quaternion.Slerp(Rotation, next.lightRotation, t);
            FaceAngles = Quaternion.Slerp(Quaternion.Euler(FaceAngles),
                Quaternion.Euler(next.FaceDirectionalLightAngle), t).eulerAngles;
        }
    }

    // RaceModelController's Toon context and retained facial cache. Rendering
    // uses Live's existing material classification and head-light geometry.
    internal sealed class StoryRaceToonController : IDisposable
    {
        private readonly UmaContainerCharacter model;
        private readonly Renderer[] renderers;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly LiveCharacterLightingRuntime lighting = new LiveCharacterLightingRuntime();
        private readonly Vector3 baseOffsets;
        private Color bright, dark;
        private Color environmentBright = new Color(1f, 1f, 1f, 0f);
        private Color environmentDark = new Color(1f, 1f, 1f, 0f);
        private float environmentNose = .775f;
        private float vertexPower, saturation;
        private bool disposed;

        internal StoryRaceToonController(UmaContainerCharacter model, Renderer[] renderers, bool audience = false)
        {
            this.model = model;
            // Audience offsets own their Toon colors. Share head geometry and
            // direction updates without overwriting those property blocks.
            this.renderers = audience ? Array.Empty<Renderer>() : renderers;
            // RaceModelController leaves the face pass's hair direction intact.
            // SimpleModelController runs the base hair pass for audience models.
            lighting.HairFollowsFaceLight = !audience;
            // The builder has established model-owned instances.
            // Binding here must not allocate another untracked material set.
            lighting.Bind(renderers, instantiateMaterials: false);
            baseOffsets = UmaContainerCharacter.ReadLiveHeadLightingBaseOffsets(
                model.Head ? model.Head.GetComponent<AssetHolder>() : null,
                new Vector3(.074f, .0089f, .0089f));
            Reset();
            model.StoryRaceFinalLighting += Apply;
        }

        // UpdateMaterialPropertyBlockFromCharacterParam stores environment
        // fallback separately from authored per-frame Toon overrides.
        internal void SetEnvironment(CoursePostFilmSetGroup.CharacterParam value)
        {
            bool enabled = value != null && value.IsEnableToon;
            environmentBright = enabled ? value.ToonBrightColor : new Color(1f, 1f, 1f, 0f);
            environmentDark = enabled ? value.ToonDarkColor : new Color(1f, 1f, 1f, 0f);
            environmentNose = enabled ? value.NosePretenseThreshold : .775f;
            bright = environmentBright; dark = environmentDark;
            var state = lighting.Facial;
            state.NosePretenseThreshold = environmentNose;
            lighting.SetFacial(ref state);
        }

        internal void Reset()
        {
            lighting.UseGlobalDirection = false;
            lighting.GlobalRotation = Quaternion.identity;
            // Matching ModelController ctor, not Live timeline channel defaults.
            var state = new FacialToonUpdateInfo {
                CheekPretenseThreshold = .5f, NosePretenseThreshold = environmentNose,
                HairNormalBlend = 1f, EyeToonStep = .4f, EyeToonFeather = .1f,
                EyeSaturation = 1f };
            lighting.SetFacial(ref state);
            bright = environmentBright; dark = environmentDark;
            vertexPower = saturation = 1f;
        }

        internal void Consume(StoryRaceTypes.CourseCharacterColorParam value, StoryRaceLight light)
        {
            if (disposed || (value == null && !light.Enabled)) return;
            var state = lighting.Facial;
            if (light.Enabled)
            {
                lighting.SetGlobal(light.Rotation);
                state.UseOriginalDirectionalLight = (LiveTimelineDefine.FacialToonLightType)light.FaceMode;
                state.OriginalDirectionalLightDir = light.FaceAngles;
            }
            if (value != null && value.isEnabledToon)
            {
                bright = value.toonBrightColor; dark = value.toonDarkColor;
                vertexPower = value.vertexColorToonPower;
                state.CheekPretenseThreshold = value.cheekPretenseThreshold;
                state.NosePretenseThreshold = value.nosePretenseThreshold;
                state.CylinderBlend = value.cylinderBlend;
                state.HairNormalBlend = value.hairNormalBlend;
                state.EyeToonStep = value.EyeToonStep;
                state.EyeToonFeather = value.EyeToonFeather;
                // SetSaturation writes an unclamped, renderer-wide MPB float.
                // Its precedence over the eye's material value is intentional.
                saturation = value.Saturation;
                // Race does not write ModelController._eyeSaturation. The
                // shared eye-local cache retains its constructor value of 1.
                if (value.IsEnabledFaceDirectionalLight)
                {
                    state.UseOriginalDirectionalLight = (LiveTimelineDefine.FacialToonLightType)value.useOriginalDirectionalLight;
                    state.OriginalDirectionalLightDir = value.originalDirectionalLightDir;
                }
            }
            else if (value != null)
            {
                bright = environmentBright; dark = environmentDark;
                vertexPower = 1f;
                state.NosePretenseThreshold = environmentNose;
                // Keep the shared light direction and retained facial scalars.
            }
            lighting.SetFacial(ref state);
        }

        internal void Apply()
        {
            if (disposed || !model) return;
            var node = model.HeadToonBaseTransform ? model.HeadToonBaseTransform :
                model.HeadBone ? model.HeadBone.transform : null;
            if (node)
            {
                var offsets = baseOffsets * model.BodyScale;
                lighting.Apply(node.position, node.up, node.forward, node.rotation, offsets);
            }
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                renderer.GetPropertyBlock(block);
                LiveCharacterColorBlock.WriteToon(block, bright, dark, vertexPower, lighting.Facial.NosePretenseThreshold);
                block.SetFloat("_Saturation", saturation);
                renderer.SetPropertyBlock(block);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (model) model.StoryRaceFinalLighting -= Apply;
            lighting.Bindings.Clear();
        }
    }
}
