using System.Collections.Generic;
using System.Linq;
using Gallop.Live;
using Gallop.RenderPipeline;
using UnityEngine;
using Key = Gallop.StoryRaceTypes.CourseCharacterAuraParam;

namespace Gallop
{
    internal sealed class StoryRaceAura
    {
        private readonly StoryRaceTrack<Key> keys;
        private readonly List<Renderer> normal = new(), eyes = new();
        private readonly Dictionary<int, AuraPass.AuraParam> targets = new();
        private readonly LiveEyeHighlightController highlight;
        private readonly Material eye;
        private AuraPass.AuraParam active;
        private float environmentOffset, environmentSpeed;

        internal StoryRaceAura(Key[] source, Renderer[] renderers, LiveEyeHighlightController highlight)
        {
            keys = new(source, k => k._startDistance);
            this.highlight = highlight;
            eye = highlight?.TargetMaterials.FirstOrDefault();
            foreach (var renderer in renderers)
            {
                string name = renderer.name;
                if (name is "M_Body" or "M_Face" or "M_Hair" or "M_Tail" or "M_Attach" or "M_Eye" ||
                    name.Contains("M_Body_Prop") || name.Contains("M_Hair_Prop") ||
                    LiveModelRenderQueue.TryAlpha(name, out _, out _))
                    normal.Add(renderer);
                if (name != "M_Face" && name != "M_Eye") continue;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material || !material.HasProperty("_High0Tex")) continue;
                    eye ??= material;
                    eyes.Add(renderer);
                    break;
                }
            }
        }

        internal void Bind(int slot, int cameraIndex, StoryRacePostEffects effects)
        {
            for (int i = 0; i < keys.Count; ++i)
            {
                var key = keys.At(i);
                if (!key.IsEnable || key.IndexMultiCamera != cameraIndex) continue;
                var target = effects.BindAura(slot);
                if (target == null) return;
                // The episode writer leaves AuraWidth at the render parameter default.
                targets.Add(cameraIndex, target);
                if (cameraIndex >= 0) target.StencilId = 200 + cameraIndex;
                if (eye)
                {
                    target.EyeHighlightTexture0 = eye.GetTexture("_High0Tex");
                    target.EyeHighlightTexture1 = eye.GetTexture("_High1Tex");
                    target.EyeHighlightTexture2 = eye.GetTexture("_High2Tex");
                    if (highlight != null) target.EyeHighlightMaterialApplier = highlight.ApplyToMaterial;
                }
                return;
            }
        }

        private static bool UsesEnvironment(Key key) => key?.IsEnable == true && key.IndexMultiCamera < 0 &&
            !key.IsDrawMainCamera && key.AuraMode == (int)AuraPass.AuraMode.Normal;

        private static float Blend(Key key, Key next, float frame) => next == key ? 0f :
            StoryRaceInterpolation.Evaluate(Mathf.Floor(frame), key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);

        private float RestoreOffset(StoryRacePlayback playback, float frame)
        {
            // Reconstruct the late update at each authored tick. The arriving
            // key owns that tick's delta. Batch intervals with constant speed.
            float result = 0f;
            int stop = Mathf.FloorToInt(frame);
            for (int i = 0; i < keys.Count; ++i)
            {
                var key = keys.At(i);
                if (key._startDistance > stop) break;
                if (!UsesEnvironment(key)) continue;
                var next = keys.At(i + 1);
                int start = Mathf.Max(0, Mathf.CeilToInt(key._startDistance) - 1);
                int end = next == null ? stop : Mathf.Min(stop, Mathf.CeilToInt(next._startDistance) - 1);
                if (end <= start) continue;
                if (next == null || next.InterpolationType == 0 || next.Speed == key.Speed)
                    result = (result + playback.ScaledSeconds(start, end) * key.Speed) % 1f;
                else
                    for (int tick = start + 1; tick <= end; ++tick)
                    {
                        float speed = Mathf.Lerp(key.Speed, next.Speed, Blend(key, next, tick));
                        result = (result + playback.ScaledSeconds(tick - 1, tick) * speed) % 1f;
                    }
            }
            return result;
        }

        // A looping choice holds the performance frame but keeps MainDelta running.
        internal void Advance(float delta)
        {
            if (environmentSpeed == 0f) return;
            environmentOffset = (environmentOffset + delta * environmentSpeed) % 1f;
            if (active != null) active.DistortionParam.x = environmentOffset;
        }

        internal void Sample(StoryRacePlayback playback, float previous, float frame, bool seek, bool visible)
        {
            if (active != null) active.IsEnable = false;
            active = null;
            var index = keys.LastIndex(frame);
            var key = keys.At(index);
            var next = keys.At(index + 1) ?? key;
            float t = key == null ? 0f : Blend(key, next, frame);
            bool environment = UsesEnvironment(key);
            float speed = key == null ? 0f : Mathf.Lerp(key.Speed, next.Speed, t);
            environmentSpeed = environment ? speed : 0f;
            // RaceCameraManager advances only RaceImageEffect, even when the
            // viewer shares one render pass for the environment and main camera.
            if (seek || previous < 0f || frame < previous)
            {
                environmentOffset = RestoreOffset(playback, frame);
                previous = Mathf.Floor(frame);
            }
            if (environment) Advance(playback.ScaledSeconds(previous, frame));
            if (!visible || key?.IsEnable != true || !targets.TryGetValue(key.IndexMultiCamera, out active)) return;
            active.CurrentAuraMode = (AuraPass.AuraMode)key.AuraMode;
            active.RendererList = active.CurrentAuraMode == AuraPass.AuraMode.EyeHighlight ? eyes : normal;
            active.IsEnable = active.RendererList.Count != 0;
            active.Fresnel = Mathf.Lerp(key.Fresnel, next.Fresnel, t);
            active.LuminousParam = new Vector4(Mathf.Lerp(key.Threshold, next.Threshold, t),
                Mathf.Lerp(key.Intensity, next.Intensity, t), Mathf.Lerp(key.Spread, next.Spread, t), 0f);
            active.DistortionParam = active.CurrentAuraMode == AuraPass.AuraMode.Normal
                ? new Vector4(environment ? environmentOffset : 0f, Mathf.Lerp(key.Distortion, next.Distortion, t),
                    Mathf.Lerp(key.Fluctuation, next.Fluctuation, t), speed) : Vector4.zero;
            active.AuraColor = Color.Lerp(key.Color, next.Color, t);
            active.OffsetViewDir = Vector3.Lerp(key.OffsetViewDir, next.OffsetViewDir, t);
        }
    }
}
