using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Gallop.RenderPipeline;

namespace Gallop
{
    // CourseBaseObject.InitMonitor and RaceImageEffect.OnRenderImagePrepareScreenMakeup.
    internal sealed class StoryRaceMonitor : IDisposable
    {
        internal readonly Camera Camera;
        internal readonly List<Renderer[]> HiddenActors = new();
        private readonly List<Renderer> screens;
        private readonly List<Renderer> hidden = new();
        private readonly RenderTexture texture;
        private readonly PostImageEffectFeature.Parameter mainEffects;
        private readonly MaterialPropertyBlock block = new();
        private float intensity = 1f;
        private Vector2? grain;

        internal static StoryRaceMonitor Create(Transform root, Camera main, EpisodeCourseEventTable table)
        {
            var screens = new List<Renderer>();
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name.Contains("monitor") && renderer.sharedMaterial &&
                    renderer.sharedMaterial.HasProperty("_MainTex")) screens.Add(renderer);
            if (screens.Count == 0) return null;
            float ratio = table.runtimeSetting?.MonitorTexSizeRatio ?? .5f;
            return new StoryRaceMonitor(main, screens, ratio > 0f ? ratio : .5f);
        }

        private StoryRaceMonitor(Camera main, List<Renderer> screens, float ratio)
        {
            this.screens = screens;
            texture = new RenderTexture(Mathf.Max(1, (int)(main.pixelWidth * ratio)),
                Mathf.Max(1, (int)(main.pixelHeight * ratio)), 24) { name = "Story race monitor" };
            texture.Create();
            var previous = RenderTexture.active;
            Graphics.Blit(Texture2D.blackTexture, texture);
            RenderTexture.active = previous;
            // CourseBaseObject.SetMonitorTextureSize crops the central 16:9 area.
            float aspect = (float)texture.width / texture.height;
            const float screenAspect = 16f / 9f;
            float x = Mathf.Min(1f, screenAspect / aspect), y = Mathf.Min(1f, aspect / screenAspect);
            foreach (var screen in screens)
            {
                screen.GetPropertyBlock(block, 0);
                block.SetTexture("_MainTex", texture);
                block.SetVector("_MainTex_ST", new Vector4(x, y, (1f - x) * .5f, (1f - y) * .5f));
                screen.SetPropertyBlock(block, 0);
            }

            Camera = new GameObject("Story race monitor camera", typeof(Camera)).GetComponent<Camera>();
            Camera.transform.SetParent(main.transform.parent, false);
            Camera.CopyFrom(main);
            Camera.depth = main.depth - 2f;
            Camera.targetTexture = texture;
            Camera.enabled = false;
            if (!main.TryGetComponent(out GallopImageEffect effect))
            {
                effect = main.gameObject.AddComponent<GallopImageEffect>();
                main.GetComponent<CameraData>().IsStoryRendering = true;
            }
            mainEffects = effect.RenderParameter;
            mainEffects.OnPrepareScreenMakeup = CopyMain;
            mainEffects.IsEnable = true;
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        internal void SetAppearance(float value, Vector2? tiling)
        {
            if (intensity == value && grain == tiling) return;
            intensity = value;
            grain = tiling;
            foreach (var screen in screens)
            {
                screen.GetPropertyBlock(block, 0);
                block.SetFloat("_MonitorColorIntensity", value);
                var material = screen.sharedMaterial;
                var scale = tiling ?? material.GetTextureScale("_FilmGrainTex");
                var offset = material.GetTextureOffset("_FilmGrainTex");
                block.SetVector("_FilmGrainTex_ST", new Vector4(scale.x, scale.y, offset.x, offset.y));
                screen.SetPropertyBlock(block, 0);
            }
        }

        private void CopyMain(ScriptableRenderContext context,
            ref UnityEngine.Rendering.Universal.RenderingData data,
            RenderTargetIdentifier source, RenderTargetIdentifier destination)
        {
            if (Camera.enabled) return;
            var cmd = CommandBufferPool.Get("StoryRace.Monitor");
            try
            {
                cmd.Blit(source, texture);
                context.ExecuteCommandBuffer(cmd);
            }
            finally { CommandBufferPool.Release(cmd); }
        }

        // As in Live's StageMonitorCameraDriver, suppress feedback only during capture.
        private void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != Camera) return;
            foreach (var screen in screens) Hide(screen);
            foreach (var renderers in HiddenActors)
                foreach (var renderer in renderers) Hide(renderer);
        }

        private void Hide(Renderer renderer)
        {
            if (!renderer || renderer.forceRenderingOff) return;
            hidden.Add(renderer);
            renderer.forceRenderingOff = true;
        }

        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != Camera) return;
            foreach (var renderer in hidden) if (renderer) renderer.forceRenderingOff = false;
            hidden.Clear();
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            EndCamera(default, Camera);
            mainEffects.OnPrepareScreenMakeup = null;
            if (Camera)
            {
                Camera.enabled = false;
                Camera.targetTexture = null;
            }
            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
    }
}
