using System;
using System.Collections.Generic;
using Gallop.RenderPipeline;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Still = Gallop.StoryRaceTypes.CourseStillParam;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateStill and RaceStillCamera. One opaque plane
    // blends the two stills, then the viewport blends that result with the race.
    internal sealed class StoryRaceStillController : IDisposable
    {
        private readonly StoryRaceTrack<Still> track;
        private readonly IReadOnlyDictionary<int, Texture2D> textures;
        private readonly Func<int, Transform> target;
        private readonly Camera main, camera;
        private readonly RenderTexture output;
        private readonly Material material;
        private readonly PostImageEffectFeature.Parameter sourceEffects, stillEffects;
        private readonly RawImage layer;
        private readonly MeshRenderer plane;
        private readonly int planeLayer = GraphicSettings.GetLayer(GraphicSettings.LayerIndex.Layer3DUI);

        internal StoryRaceStillController(Still[] keys, IReadOnlyDictionary<int, Texture2D> textures,
            Camera main, Transform viewport, Func<int, Transform> target)
        {
            track = new StoryRaceTrack<Still>(keys, k => k._startDistance);
            this.textures = textures;
            this.main = main;
            this.target = target;
            material = new Material(Resources.Load<Shader>("Story/StoryRaceStill"));
            output = new RenderTexture(main.targetTexture.descriptor) { name = "Story race still" };
            camera = new GameObject("Story race still camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(main.transform, false);
            camera.targetTexture = output;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.depth = main.depth + 1f;
            var effects = main.GetComponent<GallopImageEffect>();
            if (effects)
            {
                sourceEffects = effects.RenderParameter;
                stillEffects = camera.gameObject.AddComponent<GallopImageEffect>().RenderParameter;
                camera.GetComponent<CameraData>().IsStoryRendering = true;
            }
            camera.enabled = false;
            var surface = new GameObject("Story race still plane", typeof(MeshFilter), typeof(MeshRenderer));
            surface.layer = planeLayer;
            surface.transform.SetParent(camera.transform, false);
            surface.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            plane = surface.GetComponent<MeshRenderer>();
            plane.sharedMaterial = material;
            plane.shadowCastingMode = ShadowCastingMode.Off;
            plane.receiveShadows = false;
            plane.enabled = false;
            layer = new GameObject("Story race still", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            layer.transform.SetParent(viewport, false);
            layer.rectTransform.anchorMin = layer.rectTransform.offsetMin = Vector2.zero;
            layer.rectTransform.anchorMax = Vector2.one;
            layer.rectTransform.offsetMax = Vector2.zero;
            layer.raycastTarget = false;
            layer.texture = output;
            layer.enabled = false;
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        internal void Sample(float frame)
        {
            frame = Mathf.Floor(frame);
            int index = track.LastIndex(frame);
            var key = track.At(index);
            var next = track.At(index + 1);
            bool interpolate = next != null && next.InterpolationType > 0;
            if (key == null || (!key.IsVisible && !(interpolate && next.IsVisible)) ||
                !textures.TryGetValue(key.Id, out var image) || !image)
            {
                camera.enabled = layer.enabled = false;
                return;
            }

            float t = interpolate ? Mathf.Clamp01(StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve)) : 0f;
            float alpha = !key.IsVisible ? t : interpolate && !next.IsVisible ? 1f - t : 1f;
            camera.enabled = layer.enabled = alpha > 0f;
            layer.color = new Color(1f, 1f, 1f, alpha);
            if (!camera.enabled) return;

            // The still has its own render target. Apply the sampled image effects
            // before presentation without repeating the main camera's callbacks.
            if (stillEffects != null)
            {
                stillEffects.ShallowCopyParameters(sourceEffects);
                stillEffects.TargetCamera = camera;
                stillEffects.IsEnable = sourceEffects.IsEnable;
            }
            camera.fieldOfView = main.fieldOfView;
            camera.nearClipPlane = main.nearClipPlane;
            camera.cullingMask = 1 << planeLayer;
            float distance = camera.nearClipPlane + 1f;
            if (key.IsCharaBack)
            {
                camera.cullingMask |= 1 << GraphicSettings.GetLayer(GraphicSettings.LayerIndex.LayerCHAR);
                var actor = target(key.TargetIndex);
                // SetStillDrawPos_Queue places the plane 30 units beyond the target Z delta.
                distance = Mathf.Max(distance, 30f + (actor ? main.transform.position.z - actor.position.z : 0f));
            }
            camera.farClipPlane = Mathf.Max(main.farClipPlane, distance + 1f);
            float height = 2f * distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            plane.transform.localPosition = Vector3.forward * distance;
            plane.transform.localScale = new Vector3(height * output.width / output.height, height, 1f);

            bool transform = interpolate && key.Id == next.Id;
            Texture2D incoming = null;
            bool cross = interpolate && key.IsVisible && next.IsVisible && !transform &&
                textures.TryGetValue(next.Id, out incoming) && incoming;
            var end = transform ? next : key;
            camera.backgroundColor = cross ? next.BackGroundColor : Color.Lerp(key.BackGroundColor, end.BackGroundColor, t);
            material.SetColor("_Background", camera.backgroundColor);
            material.SetTexture("_MainTex", image);
            material.SetVector("_Crop", Crop(Vector2.Lerp(key.Offset, end.Offset, t), Mathf.Lerp(key.Scale, end.Scale, t)));
            material.SetColor("_PaddingColor", Color.Lerp(key.PaddingColor, end.PaddingColor, t));
            material.SetFloat("_VerticalPadding", Mathf.Lerp(key.Padding, end.Padding, t));
            material.SetFloat("_Mix", cross ? t : 0f);
            material.SetTexture("_NextTex", cross ? incoming : image);
            if (cross)
            {
                material.SetVector("_NextCrop", Crop(next.Offset, next.Scale));
                material.SetColor("_NextPaddingColor", next.PaddingColor);
                material.SetFloat("_NextPadding", next.Padding);
            }
        }

        private Vector4 Crop(Vector2 offset, float scale)
        {
            // JP viewport bounds (938 x 528 .. 1144 x 704) at the two fixed race RT aspects.
            float aspect = (float)output.width / output.height;
            float width = aspect >= 1f ? 938f : 1144f;
            float height = Mathf.Min(704f, width / aspect);
            width = Mathf.Min(width, height * aspect);
            float x = width / (1144f * Mathf.Max(scale, .0001f));
            float y = height / (704f * Mathf.Max(scale, .0001f));
            return new Vector4(x, y, (1f - x) * .5f + offset.x, (1f - y) * .5f + offset.y);
        }

        private void BeginCamera(ScriptableRenderContext context, Camera current)
        {
            if (current == camera) plane.enabled = true;
        }

        private void EndCamera(ScriptableRenderContext context, Camera current)
        {
            if (current == camera) plane.enabled = false;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            if (camera) { camera.enabled = false; camera.targetTexture = null; UnityEngine.Object.Destroy(camera.gameObject); }
            if (layer) { layer.enabled = false; UnityEngine.Object.Destroy(layer.gameObject); }
            output.Release();
            UnityEngine.Object.Destroy(output);
            UnityEngine.Object.Destroy(material);
        }
    }
}
