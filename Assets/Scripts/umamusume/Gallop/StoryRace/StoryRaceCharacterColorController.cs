using System;
using Gallop.Live.Cutt;
using UnityEngine;

namespace Gallop
{
    // RaceModelController.UpdateMaterialPropertyBlockFromCharacterParameter:
    // context flags are transient; the model Rim and Outline caches survive
    // disabled groups. Probe color is resolved at the model's current position.
    internal sealed class StoryRaceCharacterColorController : IDisposable
    {
        private readonly StoryRaceCharacterColorTrack track;
        private readonly Renderer[] renderers, shadowRenderers;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly Action<bool> setMayuAllowed;
        private StoryRaceEmissiveController emissive;
        private StoryRaceToonController toon;
        internal struct Rim
        {
            internal Color Color;
            internal float Step, Feather, Spec, Horizon, Vertical, Shadow;
            internal void Write(MaterialPropertyBlock target, bool second, bool writeShadow)
            {
                // Runners keep their initial shadow rates. Audience models
                // also take the two shadow rates from each lighting update.
                LiveCharacterColorBlock.WriteRim(target, second, Color, Step, Feather, Spec, Horizon, Vertical);
                if (writeShadow)
                    target.SetFloat(second ? "_RimShadowRate2" : "_RimShadowRate", Shadow);
            }
        }
        private static Rim DefaultFirst() => new Rim { Color = new Color(1f, 1f, 1f, .392f), Step = .4f, Feather = .1f };
        private static Rim DefaultSecond() => new Rim { Color = Color.white, Step = .1f, Feather = .01f, Spec = .5f };
        private Rim environmentFirst = DefaultFirst(), environmentSecond = DefaultSecond();
        private Rim first, second;
        private bool hasEnvironment;
        private bool transparent;
        // The preview builder can leave tear meshes on Default until the first switch.
        private bool? appliedTransparent;
        private static readonly Vector3[] ProbeDirections = { Vector3.up };
        private readonly Color[] probeSample = new Color[1];
        private StoryTimelineTypes.DirectionalLightParam probeColors;
        private bool missingCourseProbe;
        private LightProbeData probes;
        private Transform probeTarget;
        private int probeCell = -1;
        private Color probeColor = Color.white;
        internal Color ProbeColor => probeColor;
        private Color outline;
        private float width;
        internal bool UsesPostFilmRim { get; private set; }
        internal bool HidesEyebrows { get; private set; }

        internal StoryRaceCharacterColorController(EpisodeCourseEventTable table, int slot,
            Renderer[] renderers, Renderer[] shadowRenderers, Action<bool> setMayuAllowed)
        {
            track = new StoryRaceCharacterColorTrack(table, slot);
            this.renderers = renderers;
            this.shadowRenderers = shadowRenderers ?? Array.Empty<Renderer>();
            this.setMayuAllowed = setMayuAllowed;
            Reset();
        }

        internal LiveModelEmissiveSink BindEmissive(UmaContainerCharacter model)
        {
            emissive = new StoryRaceEmissiveController(model);
            try { toon = new StoryRaceToonController(model, renderers); }
            catch { emissive.Dispose(); throw; }
            return emissive.MaterialSink;
        }

        internal void BindProbes(Transform target, CourseEnvParam environment, LightProbeData data)
        {
            probeTarget = target;
            probeColors = environment ? environment.DirectionalLightParam : null;
            missingCourseProbe = !data && environment && environment.lightProbeId > 0;
            probes = data;
            probeCell = -1;
        }

        private Color SampleProbe(StoryRaceTypes.CourseCharacterColorParam current, bool rebuild)
        {
            if (rebuild) probeCell = -1;
            // A character override supplies BOTH ends of the probe blend.
            if (current != null && current.isEnabledProbeColor) return current.ProbeColor;
            if (probeColors == null) return Color.white;
            // The preview scene can be unlit. If a requested bake is missing,
            // use the course's lit endpoint, as in the shipped StoryRace grids.
            if (missingCourseProbe) return probeColors.LightProbeColor;
            var sh = probes ? probes.Interpolate(probeTarget.position, ref probeCell) : RenderSettings.ambientProbe;
            sh.Evaluate(ProbeDirections, probeSample);
            float red = Mathf.Max(0f, probeSample[0].r);
            float weight = Mathf.Clamp01(1.055f * Mathf.Pow(red, 1f / 2.4f) - .055f);
            return Color.Lerp(probeColors.LightProbeShadowColor, probeColors.LightProbeColor, weight);
        }

        internal static void GetEnvironmentRims(CoursePostFilmSetGroup.CharacterParam value,
            out Rim environmentFirst, out Rim environmentSecond)
        {
            environmentFirst = DefaultFirst();
            environmentSecond = DefaultSecond();
            if (value != null)
            {
                if (value.IsEnableRim)
                    environmentFirst = new Rim { Color = value.RimColor, Step = value.RimStep,
                        Feather = value.RimFeather, Spec = value.RimSpecRate, Horizon = value.RimHorizonOffset,
                        Vertical = value.RimVerticalOffset, Shadow = value.GlobalRimShadowRate };
                if (value.IsEnableRim2)
                    environmentSecond = new Rim { Color = value.RimColor2, Step = value.RimStep2,
                        Feather = value.RimFeather2, Spec = value.RimSpecRate2, Horizon = value.RimHorizonOffset2,
                        Vertical = value.RimVerticalOffset2, Shadow = value.GlobalRimShadowRate2 };
            }
        }

        internal void SetEnvironment(CoursePostFilmSetGroup.CharacterParam value)
        {
            // ReflectEnvParamToModel calls the native environment writer once
            // before the author context. Each disabled Rim uses ctor defaults.
            hasEnvironment = value != null;
            GetEnvironmentRims(value, out environmentFirst, out environmentSecond);
            first = environmentFirst;
            second = environmentSecond;
            toon?.SetEnvironment(value);
            if (hasEnvironment) ApplyColorBlock(includeOutline: false, initializeEnvironment: true);
        }

        internal void SetRunning(bool running) => emissive?.SetRunning(running);
        internal void Advance(float mainDelta) => emissive?.Advance(mainDelta);
        public void Dispose()
        {
            SetTransparentLayer(false);
            probes = null;
            probeTarget = null;
            probeColors = null;
            toon?.Dispose();
            emissive?.Dispose();
        }

        private void Reset()
        {
            // Matching ModelController ctor + StaticVariableDefine.CG3D
            // defaults. These model values are independent of material assets.
            first = environmentFirst;
            second = environmentSecond;
            outline = new Color(32f / 255f, 12f / 255f, 0f, 50f / 255f); width = .325f;
            UsesPostFilmRim = true;
            transparent = false;
            HidesEyebrows = false;
            toon?.Reset();
        }

        private void Consume(StoryRaceTypes.CourseCharacterColorParam value, StoryRaceLight light = default)
        {
            toon?.Consume(value, light);
            if (value == null) return;
            // RaceModelController.UpdateLayer leaves the last layer in place
            // when Probe is disabled, regardless of the reset context flag.
            if (value.isEnabledProbeColor) transparent = value.IsTransparent;
            if (value.isEnabledRim)
            {
                UsesPostFilmRim = value.isUsePostFilmSetRim;
                if (!UsesPostFilmRim)
                {
                    if (value.isEnabledRim1)
                        first = new Rim { Color = value.rimColor, Step = value.rimStep, Feather = value.rimFeather,
                            Spec = value.rimSpecRate, Horizon = value.rimHorizonOffset, Vertical = value.rimVerticalOffset,
                            Shadow = value.globalRimShadowRate };
                    if (value.isEnabledRim2)
                        second = new Rim { Color = value.rimColor2, Step = value.rimStep2, Feather = value.rimFeather2,
                            Spec = value.rimSpecRate2, Horizon = value.rimHorizonOffset2, Vertical = value.rimVerticalOffset2,
                            Shadow = value.globalRimShadowRate2 };
                }
            }
            if (value.IsEnabledOutline)
            {
                outline = LiveCharacterColorBlock.EncodeOutlineColor(value.OutlineColor, value.OutlineColorBlend);
                width = value.OutlineWidthPower * .325f;
            }
        }

        internal void Sample(float previousFrame, float frame, bool seek, StoryRaceLight light)
        {
            bool rebuild = seek || previousFrame < 0f || frame < previousFrame;
            if (rebuild) Reset();
            // A disabled channel retains the last value the model received.
            // Rebuild from the preceding whole frame, never the curve endpoint
            // on the frame the writer is disabled.
            if (rebuild)
                for (int i = 0; i < track.Count; ++i)
                {
                    float at = Mathf.Ceil(track.KeyAt(i)._startDistance);
                    if (at > frame) break;
                    if (i + 1 < track.Count && track.KeyAt(i + 1)._startDistance <= at) continue;
                    if (light.Enabled && light.Until <= at)
                    {
                        toon?.Consume(null, light);
                        light = default;
                    }
                    Consume(track.Sample(at - 1f));
                    Consume(track.Sample(at));
                }
            var current = track.Sample(frame);
            probeColor = SampleProbe(current, rebuild);
            Consume(current, light);
            emissive?.Sample(current);
            HidesEyebrows = StoryRaceCharacterColorTrack.HidesEyebrows(current);
            setMayuAllowed?.Invoke(!HidesEyebrows);
            Apply();
            SetTransparentLayer(transparent);
        }

        private void SetTransparentLayer(bool enabled)
        {
            if (appliedTransparent == enabled) return;
            int layer = GraphicSettings.GetLayer(enabled ? GraphicSettings.LayerIndex.LayerCharacter3D_0 :
                GraphicSettings.LayerIndex.LayerCHAR);
            foreach (var renderer in renderers)
                if (renderer) renderer.gameObject.layer = layer;
            // JP 3B2F448 also moves the shadow, without applying body materials to it.
            foreach (var renderer in shadowRenderers)
                if (renderer) renderer.gameObject.layer = layer;
            appliedTransparent = enabled;
        }

        internal void ApplyLighting() => toon?.Apply();

        internal void Apply()
        {
            emissive?.Apply();
            toon?.Apply();
            if (track.Count == 0 && !hasEnvironment && probeColors == null) return;
            ApplyColorBlock(includeOutline: track.Count != 0);
        }

        private void ApplyColorBlock(bool includeOutline, bool initializeEnvironment = false)
        {
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                renderer.GetPropertyBlock(block);
                if (track.Count != 0 || hasEnvironment)
                {
                    first.Write(block, false, initializeEnvironment);
                    second.Write(block, true, initializeEnvironment);
                }
                if (!initializeEnvironment && (probeColors != null || track.Count != 0))
                    block.SetColor("_LightProbeColor", probeColor);
                // The environment writer owns Rim/Toon, never Outline.
                if (includeOutline)
                    LiveCharacterColorBlock.WriteOutlineParameters(block, width, outline, colorAsVector: true);
                renderer.SetPropertyBlock(block);
            }
        }
    }
}
