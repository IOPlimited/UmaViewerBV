using System;
using System.Collections.Generic;
using Gallop.RenderPipeline;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Key = Gallop.StoryRaceTypes.CourseCameraCollectionParam;
using Owner = Gallop.RenderPipeline.CameraData;

namespace Gallop
{
    // RaceEpisodeCameraEvent.CameraColorCollection.Updater. The camera correction
    // precedes normal post effects, including the independent ColorCollection2.
    internal sealed class StoryRaceCameraCorrection : IDisposable
    {
        private const uint Excluded = 1u << 31;
        private const int Event = 498; // RenderUtils event 499 - 1
        private static readonly int Temporary = Shader.PropertyToID("_StoryRaceCameraCorrection");
        private readonly StoryRaceTrack<Key> track;
        private readonly Camera camera;
        private readonly Func<int, Transform> resolve;
        private readonly Dictionary<int, Renderer[]> actors = new();
        private readonly List<(Renderer Renderer, uint Mask)> saved = new();
        private readonly SimpleColorCorrectionPass correction = new();
        private readonly GallopDrawPass opaque = new(true, Event);
        private readonly GallopDrawPass transparent = new(false, Event);
        private Owner owner;
        private int reservation = -1;
        private uint? savedDepthMask;
        private Key current;
        private float power;
        private Vector2 offset, scale;
        private Vector4 option;
        private float angle;

        internal StoryRaceCameraCorrection(Camera camera, Key[] keys, Func<int, Transform> resolve)
        {
            this.camera = camera;
            this.resolve = resolve;
            track = new StoryRaceTrack<Key>(keys, k => k._startDistance);
            opaque.Setup(Excluded);
            transparent.Setup(Excluded);
        }

        internal void Sample(float frame)
        {
            int index = track.LastIndex(frame);
            var key = track.At(index);
            if (key?.IsEnable != true || !GraphicSettings.IsColorCorrection)
            {
                Disable();
                return;
            }

            var next = track.At(index + 1) ?? key;
            float t = key == next ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            bool blend = t > 0f && next.IsBlendColorChannel;
            var parameter = new SimpleColorCorrectionPass.Parameter
            {
                Enabled = true, Red = key.RedChannel, Green = key.GreenChannel, Blue = key.BlueChannel,
                Saturation = Mathf.Lerp(key.Saturation, next.Saturation, t),
                NextRed = blend ? next.RedChannel : null, NextGreen = blend ? next.GreenChannel : null,
                NextBlue = blend ? next.BlueChannel : null, CurveBlend = blend ? t : 0f
            };
            if (!correction.Setup(parameter, null))
            {
                Disable();
                return;
            }
            current = key;
            power = Mathf.Lerp(key.MaskPower, next.MaskPower, t);
            offset = Vector2.Lerp(key.MaskOffset, next.MaskOffset, t);
            angle = Mathf.Lerp(key.MaskRollAngle, next.MaskRollAngle, t);
            scale = Vector2.Lerp(key.MaskScale, next.MaskScale, t);
            option = key.MaskType == 1 ? Vector4.Lerp(key.MaskCornerPower, next.MaskCornerPower, t) :
                Vector4.Lerp(key.MaskVignetteOption, next.MaskVignetteOption, t);
            if (reservation >= 0) return;
            owner = camera.GetCameraData();
            ref var pass = ref owner.GetCustomRenderParameter(out reservation);
            if (reservation < 0) return;
            pass.IsEnable = true;
            pass.RenderPassEvent = (RenderPassEvent)Event;
            pass.OnExecute = Execute;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        internal StoryRacePrefabController Prefabs { private get; set; }

        // Move excluded renderers out of this camera's normal draws, retaining depth.
        private void Exclude(Renderer[] renderers)
        {
            foreach (var renderer in renderers)
            {
                if (!renderer || (renderer.renderingLayerMask & owner.RenderingLayerMask) == 0) continue;
                saved.Add((renderer, renderer.renderingLayerMask));
                // The depth prepass filters separately from the opaque/transparent
                // passes. Keep excluded foreground in the sampled camera depth.
                if (!savedDepthMask.HasValue && (renderer.renderingLayerMask & owner.ShadowCasterRenderingLayerMask) != 0)
                {
                    savedDepthMask = owner.ShadowCasterRenderingLayerMask;
                    owner.ShadowCasterRenderingLayerMask |= Excluded;
                }
                renderer.renderingLayerMask = Excluded;
            }
        }

        private void Begin(ScriptableRenderContext context, Camera cam)
        {
            if (cam != camera) return;
            if (Prefabs != null)
                foreach (var group in Prefabs.IgnoreCorrection) Exclude(group);
            var ignore = current.IgnoreCharacterArray;
            for (int i = 0; i < (ignore?.Length ?? 0); ++i)
            {
                if (!ignore[i]) continue;
                if (!actors.TryGetValue(i, out var renderers))
                {
                    var model = resolve?.Invoke(i);
                    if (!model) continue;
                    actors[i] = renderers = model.GetComponentsInChildren<Renderer>(true);
                }
                Exclude(renderers);
            }
        }

        private void End(ScriptableRenderContext context, Camera cam)
        {
            if (cam != camera) return;
            foreach (var item in saved)
                if (item.Renderer) item.Renderer.renderingLayerMask = item.Mask;
            saved.Clear();
            if (savedDepthMask.HasValue && owner) owner.ShadowCasterRenderingLayerMask = savedDepthMask.Value;
            savedDepthMask = null;
        }

        private void Execute(CustomRenderPass pass, ScriptableRenderContext context, ref RenderingData data)
        {
            var renderer = data.cameraData.renderer;
            var color = renderer.cameraColorTargetHandle.nameID;
            var depth = renderer.cameraDepthTargetHandle.nameID;
            var desc = data.cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
            desc.msaaSamples = 1;
            desc.bindMS = desc.useMipMap = desc.autoGenerateMips = false;
            var cmd = CommandBufferPool.Get("Story race camera correction");
            try
            {
                if (current.MaskType != 0)
                {
                    cmd.SetGlobalVector("_PostFilmOffsetParam", offset);
                    cmd.SetGlobalVector("_PostFilmOptionParam", option);
                    cmd.SetGlobalVector("_PostFilmRollParameter", new Vector4(Gallop.Math.Sinf(angle),
                        Gallop.Math.Cosf(angle), (float)desc.width / desc.height, 0f));
                    bool zero = Mathf.Approximately(scale.x, 0) || Mathf.Approximately(scale.y, 0);
                    cmd.SetGlobalVector("_PostFilmScaleParameter", new Vector4(zero ? 1e-7f : 1f / scale.x,
                        zero ? 1e-7f : 1f / scale.y, 1f, 1f));
                    cmd.SetGlobalFloat("_PostFilmIsInverseVignette", current.IsInverseMaskVignette ? 1f : 0f);
                }
                var input = color;
                if (renderer is GallopRenderer gallop && gallop.ColorSurface && gallop.ColorSurface.bindTextureMS)
                {
                    cmd.ResolveAntiAliasedSurface(gallop.ColorSurface, gallop.OutputSurface);
                    input = gallop.OutputSurface;
                }
                cmd.GetTemporaryRT(Temporary, desc, FilterMode.Bilinear);
                correction.RenderCamera(cmd, input, Temporary, current.MaskType, power);
                cmd.Blit(Temporary, color);
                cmd.SetRenderTarget(color, depth);
                cmd.ReleaseTemporaryRT(Temporary);
                context.ExecuteCommandBuffer(cmd);
                if (saved.Count > 0)
                {
                    opaque.Execute(context, ref data);
                    Prefabs?.Projectors?.DrawLayers(context, ref data, Excluded);
                    transparent.Execute(context, ref data);
                }
            }
            finally { CommandBufferPool.Release(cmd); }
        }

        private void Disable()
        {
            if (reservation < 0) return;
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            End(default, camera);
            if (owner) owner.ReleaseCustomRenderParameter(ref reservation);
            reservation = -1;
            current = null;
        }

        public void Dispose()
        {
            Disable();
            correction.Dispose();
            Prefabs = null;
            actors.Clear();
        }
    }
}
