using System;
using System.Collections.Generic;
using Gallop.RenderPipeline;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Key = Gallop.StoryRaceTypes.CourseCameraSwitchParam;
using Owner = Gallop.RenderPipeline.CameraData;

namespace Gallop
{
    internal sealed class StoryRaceTransparentScreen : IDisposable
    {
        private static readonly int Temporary = Shader.PropertyToID("_StoryRaceTransparentScreen");
        private static readonly List<ShaderTagId> Forward = new()
        {
            new("PreUniversalForward"), new("UniversalForward"), new("AfterUniversalForward"),
            new("UniversalForwardOnly"), new("Outline")
        };
        private readonly Camera camera;
        private readonly Owner owner;
        private readonly StoryRaceTrack<Key> switches;
        private readonly Material blend;
        private readonly int mask = GraphicSettings.GetCullingLayer(GraphicSettings.LayerIndex.LayerCharacter3D_0);
        private int reservation = -1;
        private readonly int originalLayer;

        internal StoryRaceTransparentScreen(Camera camera, StoryRaceTrack<Key> switches)
        {
            this.camera = camera;
            this.switches = switches;
            originalLayer = camera.cullingMask & mask;
            owner = camera.GetCameraData();
            var shader = ShaderManager.GetShader(ShaderManager.ShaderKinds.BlendAlpha);
            if (!shader) return;
            blend = CoreUtils.CreateEngineMaterial(shader);
            // Actors can switch layer before the first alpha key. Leave that
            // layer out of the main scene even while its blend pass is idle.
            camera.cullingMask &= ~mask;
        }

        // A disabled entry leaves the previous ramp running in that region.
        // Resolve from the switch history so a seek has no dependency on the last frame drawn.
        private float Alpha(int index, int region, float frame)
        {
            for (; index >= 0; index--)
            {
                var key = switches.At(index);
                var values = key.TransparentParamArray;
                if (values == null || region >= values.Length || values[region]?.Enable != true) continue;
                var value = values[region];
                if (value.InterpolationFrame <= 0) return value.EndAlpha;
                float t = StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                    key._startDistance + value.InterpolationFrame, value.InterpolationType + 1, null);
                return Mathf.Lerp(value.StartAlpha, value.EndAlpha, t);
            }
            return 0f;
        }

        internal void Sample(int index, float frame)
        {
            var key = switches.At(index);
            if (!blend || key?.EnableTransparentCamera != true)
            {
                Disable();
                return;
            }
            int columns = Mathf.Clamp(key.TransparentSplitScreenType + 1, 1, 3);
            Vector4 alpha = Vector4.zero;
            for (int i = 0; i < columns; i++) alpha[i] = Alpha(index, i, frame);
            blend.SetInt("_SplitScreenVerticalNum", columns);
            blend.SetInt("_SplitScreenHorizontalNum", 1);
            blend.SetVector("_AlphaArray", alpha);
            if (reservation >= 0) return;
            ref var pass = ref owner.GetCustomRenderParameter(out reservation);
            if (reservation < 0) return;
            pass.IsEnable = true;
            // JP composites before image effects. In this renderer the last
            // scene-color event precedes MSAA resolve (549) and bloom (550).
            pass.RenderPassEvent = (RenderPassEvent)548;
            pass.OnExecute = Execute;
        }

        private void Execute(CustomRenderPass pass, ScriptableRenderContext context, ref RenderingData data)
        {
            if (!camera.TryGetCullingParameters(out var cp)) return;
            cp.cullingMask = (uint)mask;
            cp.cullingOptions &= ~(CullingOptions)10;
            var visible = context.Cull(ref cp);
            var filter = new FilteringSettings(RenderQueueRange.all, mask);
            var desc = data.cameraData.cameraTargetDescriptor;
            desc.msaaSamples = 1;
            desc.bindMS = false;
            desc.depthBufferBits = 24;
            var renderer = (GallopRenderer)data.cameraData.renderer;
            var output = renderer.ColorSurface;
            var cmd = CommandBufferPool.Get("Story race transparent actors");
            try
            {
                cmd.GetTemporaryRT(Temporary, desc, FilterMode.Bilinear);
                cmd.SetRenderTarget(Temporary);
                cmd.ClearRenderTarget(true, true, Color.clear);
                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                var drawing = pass.CreateDrawingSettings(new ShaderTagId("SRPDefaultUnlit"),
                    ref data, SortingCriteria.CommonOpaque);
                context.DrawRenderers(visible, ref drawing, ref filter);
                drawing = pass.CreateDrawingSettings(Forward, ref data, SortingCriteria.CommonOpaque);
                context.DrawRenderers(visible, ref drawing, ref filter);
                cmd.Blit(Temporary, output, blend);
                cmd.SetRenderTarget(output, renderer.DepthSurface);
                cmd.ReleaseTemporaryRT(Temporary);
                context.ExecuteCommandBuffer(cmd);
            }
            finally { CommandBufferPool.Release(cmd); }
        }

        private void Disable()
        {
            if (reservation < 0) return;
            if (owner) owner.ReleaseCustomRenderParameter(ref reservation);
        }

        public void Dispose()
        {
            Disable();
            if (camera) camera.cullingMask = (camera.cullingMask & ~mask) | originalLayer;
            CoreUtils.Destroy(blend);
        }
    }
}
