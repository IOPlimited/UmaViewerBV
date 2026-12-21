using System;
using System.Collections.Generic;
using Gallop.RenderPipeline;
using UnityEngine;
using UnityEngine.Rendering;
using Key = Gallop.StoryRaceTypes.CourseGrassParam;

namespace Gallop
{
    internal sealed class StoryRaceCourseShadow : IDisposable
    {
        internal readonly StoryRaceTrack<Key> Track;
        private readonly List<CameraData> cameras = new();
        private readonly List<Material> ground = new();
        private readonly List<Material> grass = new();
        private readonly CoursePostFilmSetGroup.DirectionalLightParam light;
        private float intensity;
        private Vector4 offset;
        private bool soft;
        private static readonly Vector3 RaceAngles =
            new Quaternion(.78934693f, -.35542849f, .23945326f, .43961823f).eulerAngles;
        private readonly Light sun;
        private Light previousSun;
        private bool realtime;
        private int rendering;

        internal StoryRaceCourseShadow(StoryRaceResources resources, Transform root)
        {
            Track = new StoryRaceTrack<Key>(resources.Performance.GrassParamArray, k => k._startDistance);
            light = resources.PostFilmSet?.DirectionalLightParam;
            intensity = light?.ShadowIntensity ?? 1f;
            sun = new GameObject("Story race shadow light").AddComponent<Light>();
            sun.enabled = false;
            sun.transform.SetParent(root, false);
            sun.type = LightType.Directional;
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        internal void AddCamera(Camera camera) => cameras.Add(camera.GetCameraData());

        private void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!realtime || !camera.TryGetComponent<CameraData>(out var data) || !cameras.Contains(data)) return;
            if (rendering++ != 0) return;
            previousSun = RenderSettings.sun;
            sun.enabled = true;
            RenderSettings.sun = sun;
        }

        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (rendering == 0 || !camera.TryGetComponent<CameraData>(out var data) || !cameras.Contains(data)) return;
            if (--rendering == 0) RestoreSun();
        }

        private void RestoreSun()
        {
            if (RenderSettings.sun == sun) RenderSettings.sun = previousSun;
            previousSun = null;
            if (sun) sun.enabled = false;
        }

        internal void BindGround(GameObject course)
        {
            var shader = ShaderManager.GetShader(ShaderManager.ShaderKinds.BgLightmapColorFogShadow);
            if (!shader || !shader.isSupported) return;
            // The independent fur meshes use LightmapColorFogFur. Only the course
            // surface meshes switch from the plain lightmapped shader.
            foreach (var renderer in course.GetComponentsInChildren<MeshRenderer>(true))
            {
                var name = renderer.name;
                if (!name.StartsWith("turf_lm", StringComparison.Ordinal) &&
                    !name.StartsWith("dirt_lm", StringComparison.Ordinal) &&
                    !name.StartsWith("base_lm", StringComparison.Ordinal)) continue;
                var material = new Material(renderer.sharedMaterial) { shader = shader };
                renderer.sharedMaterial = material;
                renderer.receiveShadows = true;
                InitializeShadowFade(material);
                ground.Add(material);
            }
        }

        internal bool IsCourseInstance(Material material) => ground.Contains(material) || grass.Contains(material);

        // CourseBaseObject.InitShadowDistanceFadeForDynamicCamera (432e1b0)
        // disables the material's short distance fade on the ground and fur.
        // The camera still uses the distance authored on the grass track.
        private static void InitializeShadowFade(Material material)
        {
            material.SetFloat("_ShadowFadeStart", 10000f);
            material.SetFloat("_ShadowFadeLength", 1f);
        }

        internal void AddGrass(Material material)
        {
            // Added ground can be created after the current key has already been sampled.
            InitializeShadowFade(material);
            grass.Add(material);
            Apply(material);
        }

        internal void Sample(float frame)
        {
            int index = Track.LastIndex(frame);
            var key = Track.At(index);
            var next = Track.At(index + 1);
            float t = key == null || next == null ? 0f : StoryRaceInterpolation.Evaluate(frame,
                key._startDistance, next._startDistance, next.InterpolationType, next.InterpolationCurve);
            float distance = key == null ? 0f : Mathf.Lerp(key.ShadowDistance, next?.ShadowDistance ?? key.ShadowDistance, t);
            foreach (var camera in cameras) camera.MaxShadowDistance = distance;
            soft = key?.IsSoftShadow == true;
            realtime = key?.IsUseRealTimeShadow == true;
            sun.shadows = !realtime ? LightShadows.None : soft ? LightShadows.Soft : LightShadows.Hard;
            if (realtime)
            {
                // UpdateRealTimeShadow adds Euler angles after interpolating the authored rotation.
                var rotation = Quaternion.Lerp(key.DirRotation, next?.DirRotation ?? key.DirRotation, t);
                sun.transform.rotation = Quaternion.Euler(RaceAngles + rotation.eulerAngles);
            }
            intensity = key?.IsEnabledShadowIntensity == true
                ? next?.IsEnabledShadowIntensity == true ? Mathf.Lerp(key.ShadowIntensity, next.ShadowIntensity, t)
                    : key.ShadowIntensity
                : light?.ShadowIntensity ?? 1f;
            // CourseBaseObject.ApplyShadowOffset converts the current key's centimetres.
            offset = (key?.ShadowOffset ?? Vector2.zero) / 100f;
            foreach (var material in ground) Apply(material);
            foreach (var material in grass) Apply(material);
        }

        private void Apply(Material material)
        {
            material.SetInt("_IsBinarization", soft ? 0 : 1);
            if (light != null) material.SetColor("_DirShadowColor", light.ShadowColor);
            material.SetFloat("_DirShadowIntensity", intensity);
            material.SetVector("_ShadowOffset", offset);
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            if (rendering != 0) RestoreSun();
            if (sun) UnityEngine.Object.Destroy(sun.gameObject);
            foreach (var material in ground) UnityEngine.Object.Destroy(material);
            ground.Clear();
            grass.Clear();
        }
    }
}
