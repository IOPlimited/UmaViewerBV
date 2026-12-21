using System;
using System.Collections.Generic;
using Gallop.RenderPipeline;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Owner = Gallop.RenderPipeline.CameraData;
using Key = Gallop.StoryRaceTypes.CoursePrefabParam;

namespace Gallop
{
    // SequencePrefab.UpdateDrawOrder. Each split is rendered into its own
    // surface before StoryRaceView composites it through the 200 + slot mask.
    internal sealed class StoryRacePrefabDraw : IDisposable
    {
        internal const int SplitCameraCount = 5;
        private const int Event = 998;
        private const uint WithDepth = 1u << 29, Overlay = 1u << 30;
        private readonly GallopDrawPass opaque = new(true, Event);
        private readonly GallopDrawPass transparent = new(false, Event);
        private readonly Dictionary<Owner, (int reservation, uint depth)> cameras = new();
        private readonly StoryRacePrefabController prefabs;
        private Camera stencilCamera;
        private Camera fadeMain, fadeSource;
        private Material fadeBlend;
        private float fadeWeight;
        private Camera overlayCamera, overlayMain;
        private RenderTexture stencilSource;
        private int sceneMask;

        // JP OnAfterImageEffectRender (42e4f40) draws depth-free effects once
        // from the effect camera after every split, even with the main camera
        // disabled. Reuse the target that is free after the final composite.
        internal RenderTexture UpdateSplitOverlay(Camera main, StoryRaceTypes.CourseCameraSwitchParam key,
            RenderTexture target)
        {
            if (key == null || !target || (prefabs.ActiveLayers & Overlay) == 0)
            {
                DisableSplitOverlay();
                return main.targetTexture;
            }
            if (!overlayCamera)
            {
                overlayCamera = new GameObject("Story race split effects", typeof(Camera)).GetComponent<Camera>();
                overlayCamera.transform.SetParent(main.transform, false);
                overlayCamera.GetCameraData().IsSkipDrawObjectsPass = true;
                Add(overlayCamera);
            }
            overlayMain = main;
            overlayCamera.CopyFrom(main);
            // JP UpdateEffectCamera (42ec6a0). The viewer uses a 1:1 FOV factor.
            if (key.IsEffectCameraOrthographic && key.EffectCameraOrthographicSize > 0f)
            {
                overlayCamera.orthographic = true;
                overlayCamera.orthographicSize = key.EffectCameraOrthographicSize;
            }
            if (stencilCamera) overlayCamera.cullingMask = sceneMask;
            // The stencil composite already runs after all split cameras. Reserve
            // the split slots only once so capture sees the completed overlay.
            overlayCamera.depth = main.depth + (stencilCamera ? 1 : SplitCameraCount + 1);
            overlayCamera.targetTexture = target;
            overlayCamera.enabled = true;
            return target;
        }

        internal void DisableSplitOverlay()
        {
            if (!overlayMain) return;
            overlayMain = null;
            overlayCamera.enabled = false;
            overlayCamera.targetTexture = null;
        }

        internal void SetStencilSource(Camera main, RenderTexture source, int mask)
        {
            stencilCamera = main;
            stencilSource = source;
            sceneMask = mask;
        }

        internal StoryRacePrefabDraw(StoryRacePrefabController prefabs)
        {
            this.prefabs = prefabs;
        }

        internal void BindFade(Camera main, Camera source)
        {
            fadeMain = main;
            fadeSource = source;
            Add(source);
            var shader = ShaderManager.GetShader(ShaderManager.ShaderKinds.MultiCameraOneShotFade);
            if (shader) fadeBlend = CoreUtils.CreateEngineMaterial(shader);
        }

        internal bool SetFade(float weight)
        {
            if (!fadeBlend) return false;
            fadeWeight = weight;
            if (weight <= 0f) return false;
            fadeBlend.SetFloat("_FadeValue", weight);
            return true;
        }

        internal static uint Mask(Key key)
        {
            if (!key.IsDrawOrder || !key.IsDrawPostEffectAfter) return 1u;
            if (!key.IsDrawPostEffectAfterAndEnableDepth) return Overlay;
            if (!key.IsMultiCameraDepth) return WithDepth;
            return SlotMask(key.DepthMultiCameraIndex);
        }

        private static uint SlotMask(int index) => index >= 0 && index < SplitCameraCount ? 1u << (index + 10) : 0u;

        internal void Add(Camera camera, int slot = -1)
        {
            var owner = camera.GetCameraData();
            ref var pass = ref owner.GetCustomRenderParameter(out int reservation);
            if (reservation < 0) throw new InvalidOperationException("No free StoryRace prefab render pass.");
            cameras.Add(owner, (reservation, WithDepth | SlotMask(slot)));
            pass.IsEnable = true;
            pass.RenderPassEvent = (RenderPassEvent)Event;
            pass.OnExecute = Execute;
        }

        private void Draw(uint mask, ScriptableRenderContext context, ref RenderingData data)
        {
            opaque.Setup(mask);
            transparent.Setup(mask);
            opaque.Execute(context, ref data);
            transparent.Execute(context, ref data);
        }

        private void Execute(CustomRenderPass pass, ScriptableRenderContext context, ref RenderingData data)
        {
            var camera = data.cameraData.camera;
            // During a blend the main camera owns late effects. A fade-only
            // shot still needs these passes on the source camera.
            if (camera == fadeSource && fadeWeight > 0f) return;
            uint layers = cameras[pass.CameraData].depth;
            bool final = stencilCamera && camera == stencilCamera;
            bool split = stencilCamera && (layers & ~WithDepth) != 0;
            uint depth = prefabs.ActiveLayers & (split ? layers & ~WithDepth : layers);
            bool compositeOverlay = camera == overlayCamera;
            bool deferOverlay = overlayMain && (camera == overlayMain || (layers & ~WithDepth) != 0);
            bool overlay = !split && !deferOverlay && (prefabs.ActiveLayers & Overlay) != 0;
            if (compositeOverlay) depth = 0;
            bool fade = camera == fadeMain && fadeWeight > 0f;
            if (!final && depth == 0 && !overlay && !fade) return;

            // StoryRaceEffectCameraRender culls from the main camera, including
            // effects that borrow a split depth surface. Keep the scene cull intact.
            var drawData = data;
            if ((final || split) && (depth != 0 || overlay))
            {
                if (stencilCamera.TryGetCullingParameters(out var cp))
                {
                    cp.cullingMask = (uint)sceneMask;
                    cp.cullingOptions &= ~(CullingOptions)10;
                    drawData.cullResults = context.Cull(ref cp);
                }
            }

            var renderer = (GallopRenderer)data.cameraData.renderer;
            var output = renderer.OutputSurface;
            var msaa = renderer.MultisampleSurface;
            var cmd = CommandBufferPool.Get("Story race prefab layers");
            try
            {
                if (final) cmd.Blit(stencilSource, output);
                if (compositeOverlay) cmd.Blit(overlayMain.targetTexture, output);
                // JP 42e972c registers OnFadeRender before OnAfterImageEffectRender.
                if (fade) cmd.Blit(fadeSource.targetTexture, output, fadeBlend);
                if (depth != 0)
                {
                    // Gallop resolves color at event 549. The scene depth is
                    // still on the original draw surface until FinishRendering.
                    if (msaa) cmd.Blit(output, msaa);
                    cmd.SetRenderTarget(msaa ? msaa : output, renderer.DepthSurface);
                    if (split)
                        cmd.SetViewProjectionMatrices(stencilCamera.worldToCameraMatrix, stencilCamera.projectionMatrix);
                    context.ExecuteCommandBuffer(cmd);
                    cmd.Clear();
                    Draw(depth, context, ref drawData);
                    if (split) cmd.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                    if (msaa)
                    {
                        if (msaa.bindTextureMS) cmd.ResolveAntiAliasedSurface(msaa, output);
                        else cmd.Blit(msaa, output);
                    }
                }
                if (overlay)
                {
                    cmd.SetRenderTarget(output, BuiltinRenderTextureType.None);
                    context.ExecuteCommandBuffer(cmd);
                    cmd.Clear();
                    Draw(Overlay, context, ref drawData);
                }
                cmd.SetRenderTarget(output);
                context.ExecuteCommandBuffer(cmd);
            }
            finally { CommandBufferPool.Release(cmd); }
        }

        public void Dispose()
        {
            foreach (var pair in cameras)
            {
                int reservation = pair.Value.reservation;
                if (pair.Key) pair.Key.ReleaseCustomRenderParameter(ref reservation);
            }
            cameras.Clear();
            CoreUtils.Destroy(fadeBlend);
        }
    }
}
