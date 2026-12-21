using System;
using Gallop.RenderPipeline;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Owner = Gallop.RenderPipeline.CameraData;

namespace Gallop
{
    // CourseWeatherEffectController.SetupDefaultWeatherEffect, slot 0.
    // RaceEnvEffect has its own projection and draws over the finished race.
    internal sealed class StoryRaceWeather : IDisposable
    {
        private const uint WeatherMask = 1u << 28;
        private const int Event = 999;
        private readonly GallopDrawPass transparent = new(false, Event);
        private readonly Camera camera;
        private readonly Owner owner;
        private readonly Animator[] animators;
        private readonly float fps;
        private int reservation;

        internal StoryRaceWeather(StoryRaceResources resources, Camera main)
            : this(resources.WeatherPrefab, resources.CourseEnvironment.courseEffectOffset, resources.Performance.framePerSec, main) { }

        internal StoryRaceWeather(GameObject prefab, Vector3 offset, float framesPerSecond, Camera main)
        {
            fps = framesPerSecond;
            camera = new GameObject("RaceEnvEffect", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            camera.transform.SetParent(main.transform.parent, false);
            camera.allowHDR = camera.allowMSAA = camera.allowDynamicResolution = false;
            camera.useOcclusionCulling = false;
            camera.clearFlags = CameraClearFlags.Nothing;
            camera.aspect = (float)main.targetTexture.width / main.targetTexture.height;
            int layer = LayerMask.NameToLayer("TransparentFX");
            camera.cullingMask = 1 << layer;

            var effect = UnityEngine.Object.Instantiate(prefab, camera.transform, false);
            effect.transform.localPosition = offset;
            foreach (var child in effect.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = layer;
            // Keep the mesh out of regular scene and monitor draws, including
            // other TransparentFX content that shares the same Unity layer.
            foreach (var renderer in effect.GetComponentsInChildren<Renderer>(true))
                renderer.renderingLayerMask = WeatherMask;
            animators = StoryRaceCourseEffect.BindAnimators(effect.transform);
            transparent.Setup(WeatherMask);

            owner = main.GetCameraData();
            ref var pass = ref owner.GetCustomRenderParameter(out reservation);
            if (reservation < 0) throw new InvalidOperationException("No free StoryRace weather render pass.");
            pass.IsEnable = true;
            pass.RenderPassEvent = (RenderPassEvent)Event;
            pass.OnExecute = Execute;
        }

        // InitCourseEffectRace only applies the course rate to slots 1 and 2.
        internal void Sample(float previous, float frame, bool seek)
        {
            bool reset = seek || previous < 0f || frame < previous;
            StoryRaceCourseEffect.StepAnimators(animators, (reset ? frame : frame - previous) / fps, reset);
        }

        internal void Advance(float delta) => StoryRaceCourseEffect.StepAnimators(animators, delta, false);

        private void Execute(CustomRenderPass pass, ScriptableRenderContext context, ref RenderingData data)
        {
            if (!camera.TryGetCullingParameters(out var parameters)) return;
            var weather = data;
            weather.cullResults = context.Cull(ref parameters);
            weather.cameraData.camera = camera;
            var main = data.cameraData.camera;
            var output = ((GallopRenderer)data.cameraData.renderer).OutputSurface;
            var cmd = CommandBufferPool.Get("Story race weather");
            try
            {
                cmd.SetRenderTarget(output, BuiltinRenderTextureType.None);
                cmd.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                transparent.Execute(context, ref weather);
            }
            finally
            {
                cmd.SetViewProjectionMatrices(main.worldToCameraMatrix, main.projectionMatrix);
                cmd.SetRenderTarget(output);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }

        public void Dispose()
        {
            if (owner) owner.ReleaseCustomRenderParameter(ref reservation);
            if (camera) UnityEngine.Object.Destroy(camera.gameObject);
        }
    }
}
