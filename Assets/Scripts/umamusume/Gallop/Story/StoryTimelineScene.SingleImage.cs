using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Gallop
{
    public sealed partial class StoryTimelineScene
    {
        private StoryTimelineSingleImageClipData singleImage;
        private MeshRenderer singleImageRenderer;
        private int imageBlockStart, imageShowFrame, scaleStart, offsetStart;
        private StoryTimelineSingleImageScaleClipData imageScaleKey;
        private StoryTimelineSingleImageOffsetClipData imageOffsetKey;
        private const string SingleImageParticlePath = "uianimation/uieffect/singlemode/pfb_uieff_single_still00";
        private readonly List<GameObject> singleImageEmitters = new List<GameObject>(4);
        private readonly List<ParticleSystem> singleImageSystems = new List<ParticleSystem>();
        private Transform singleStillPlane;
        private Camera singleImageParticleCamera;

        private static string SingleImagePath(StoryTimelineSingleImageClipData clip)
        {
            string name = clip._imageFile._fileName;
            if (string.IsNullOrEmpty(name)) return null;
            var parts = name.Split('_');
            string story = parts[2];
            return $"{parts[0]}/{parts[1]}/{story.Substring(0, 2)}/{story.Substring(2, 4)}/{story}/{name}";
        }

        private static IEnumerable<string> SingleImageResourcePaths(StoryTimelineData timeline)
        {
            foreach (var block in timeline.BlockList)
                if (block.SingleImageTrack?.Enable == true)
                    foreach (var clip in block.SingleImageTrack.ClipList?.OfType<StoryTimelineSingleImageClipData>() ?? Enumerable.Empty<StoryTimelineSingleImageClipData>())
                        if (clip && clip.IsEnableClip && clip._isShow)
                        {
                            string path = SingleImagePath(clip);
                            if (path != null)
                            {
                                if (UmaViewerMain.Instance.AbList.ContainsKey(path.ToLowerInvariant()))
                                    yield return path;
                                else
                                    Debug.LogWarning($"[Story] SingleImage 缺少 JP 索引，未实现，已跳过 {path}");
                            }
                            if (clip._isShowCommonParticle) yield return SingleImageParticlePath;
                        }
        }

        private void SampleSingleImage(int eventFrame, float frame)
        {
            var track = block.SingleImageTrack;
            var clip = track?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineSingleImageClipData>(track.ClipList, eventFrame) : null;
            if (clip && clip != singleImage)
            {
                singleImage = clip;
                imageShowFrame = imageBlockStart + clip.StartFrame;
                imageScaleKey = null;
                imageOffsetKey = null;
                if (clip._isShow)
                {
                    if (!singleImageRenderer)
                    {
                        var surface = GameObject.CreatePrimitive(PrimitiveType.Quad);
                        UnityEngine.Object.Destroy(surface.GetComponent<Collider>());
                        surface.name = "Story single image";
                        surface.layer = CharacterLayer;
                        surface.transform.SetParent(Camera.transform, false);
                        singleImageRenderer = surface.GetComponent<MeshRenderer>();
                        var material = new Material(Shader.Find("Unlit/Texture")) { renderQueue = 2010 };
                        materials.Add(material);
                        singleImageRenderer.sharedMaterial = material;
                        singleImageRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        singleImageRenderer.receiveShadows = false;
                    }
                    string path = SingleImagePath(clip);
                    singleImageRenderer.sharedMaterial.mainTexture = path == null ||
                        !UmaViewerMain.Instance.AbList.ContainsKey(path.ToLowerInvariant()) ? null : resources.Load<Texture2D>(path);
                }
                if (singleImageRenderer)
                    singleImageRenderer.enabled = clip._isShow && singleImageRenderer.sharedMaterial.mainTexture;
            }
            bool hasImage = singleImageRenderer && singleImageRenderer.enabled;
            SetSingleImageParticles(hasImage ? singleImage._isShowCommonParticle :
                background && (background.Category == 1 || background.UseCommonParticle));
            PositionSingleImageParticles();
            if (!hasImage) return;
            var scaleKey = StoryTimelineActor.Latest<StoryTimelineSingleImageScaleClipData>(track?._scaleTrack?.ClipList, frame);
            if (scaleKey && imageBlockStart + scaleKey.StartFrame >= imageShowFrame)
            {
                imageScaleKey = scaleKey;
                scaleStart = imageBlockStart + scaleKey.StartFrame;
            }
            var offsetKey = StoryTimelineActor.Latest<StoryTimelineSingleImageOffsetClipData>(track?._offsetTrack?.ClipList, frame);
            if (offsetKey && imageBlockStart + offsetKey.StartFrame >= imageShowFrame)
            {
                imageOffsetKey = offsetKey;
                offsetStart = imageBlockStart + offsetKey.StartFrame;
            }
            float scale = imageScaleKey ? imageScaleKey.Evaluate(imageBlockStart + frame - scaleStart) : 1f;
            Vector2 offset = imageOffsetKey ? imageOffsetKey.Evaluate(imageBlockStart + frame - offsetStart) : Vector2.zero;
            Vector2 image = singleImage._imageFile._imageSize.Size;
            Vector2 viewport = singleImage._viewportSize.Size;
            Vector2 core = singleImage._viewportSize.CoreSize;
            float aspect = Camera.aspect;
            // JP NoSpineStillRenderState.CalcMainTexST (0x4e77840). Offsets can
            // cross a whole UV tile, so keep the quad fixed and use the texture's wrap mode.
            Vector2 visible = SingleImageFitSize(core, viewport, aspect) / scale;
            var imageMaterial = singleImageRenderer.sharedMaterial;
            imageMaterial.mainTextureScale = visible / image;
            imageMaterial.mainTextureOffset = offset + (viewport - visible) * .5f / image;
            float distance = Camera.nearClipPlane + .01f;
            float worldHeight = Camera.orthographic ? Camera.orthographicSize * 2f :
                2f * distance * Mathf.Tan(Camera.fieldOfView * Mathf.Deg2Rad * .5f);
            var transform = singleImageRenderer.transform;
            transform.localPosition = new Vector3(0f, 0f, distance);
            transform.localRotation = Quaternion.identity;
            transform.localScale = new Vector3(worldHeight * aspect, worldHeight, 1f);
        }

        private void SetSingleImageParticles(bool show)
        {
            if (show == (singleImageEmitters.Count != 0)) return;
            if (!show)
            {
                ClearImageParticles(singleImageEmitters, singleImageSystems);
                Camera.GetUniversalAdditionalCameraData().cameraStack.Remove(singleImageParticleCamera);
                singleImageParticleCamera.enabled = false;
                Object.Destroy(singleImageParticleCamera.gameObject);
                singleImageParticleCamera = null;
                return;
            }
            singleStillPlane = root.transform.Find("3D/CameraNode/SingleStillOffset/SingleStillImage");
            // The viewer draws the illustration at its near clip plane. Clear that depth for
            // the original world-space emitters without changing their scale or shader.
            int layer = LayerMask.NameToLayer("EFFECT");
            var nodeCamera = new GameObject("Story single image particles");
            nodeCamera.transform.SetParent(Camera.transform, false);
            singleImageParticleCamera = nodeCamera.AddComponent<Camera>();
            singleImageParticleCamera.CopyFrom(Camera);
            // The camera stack supplies the target. CopyFrom would retain a
            // reference to the outgoing segment even after its camera detaches.
            singleImageParticleCamera.targetTexture = null;
            singleImageParticleCamera.cullingMask = 1 << layer;
            singleImageParticleCamera.clearFlags = CameraClearFlags.Depth;
            var data = singleImageParticleCamera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Overlay;
            data.renderShadows = false;
            Camera.GetUniversalAdditionalCameraData().cameraStack.Add(singleImageParticleCamera);
            CreateImageParticles(Camera, singleStillPlane, singleStillPlane.position, layer, singleImageEmitters, singleImageSystems);
        }

        private static void ClearImageParticles(List<GameObject> emitters, List<ParticleSystem> systems)
        {
            foreach (var emitter in emitters)
            {
                emitter.SetActive(false);
                Object.Destroy(emitter);
            }
            emitters.Clear();
            systems.Clear();
        }

        private void CreateImageParticles(Camera camera, Transform parent, Vector3 planePoint, int layer,
            List<GameObject> emitters, List<ParticleSystem> systems)
        {
            var prefab = resources.Load<GameObject>(SingleImageParticlePath);
            for (int index = 0; index < 4; index++)
            {
                var emitter = Object.Instantiate(prefab, ImageParticlePosition(camera, planePoint, index),
                    Quaternion.AngleAxis(index * 90f, Vector3.forward), parent);
                foreach (var node in emitter.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = layer;
                emitters.Add(emitter);
                foreach (var system in emitter.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (system.transform.parent.GetComponentInParent<ParticleSystem>()) continue;
                    system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    system.Play(true);
                    system.Pause(true);
                    systems.Add(system);
                }
            }
        }

        private static Vector3 ImageParticlePosition(Camera camera, Vector3 planePoint, int index)
        {
            float angle = index * Mathf.PI * .5f;
            var ray = camera.ViewportPointToRay(new Vector3((Mathf.Sin(angle) + 1f) * .5f, (Mathf.Cos(angle) + 1f) * .5f, 0f));
            var plane = new Plane(Vector3.back, planePoint);
            plane.Raycast(ray, out float distance);
            return ray.GetPoint(distance);
        }

        private void PositionSingleImageParticles()
        {
            if (!singleImageParticleCamera) return;
            singleImageParticleCamera.projectionMatrix = Camera.projectionMatrix;
            for (int index = 0; index < singleImageEmitters.Count; index++)
                singleImageEmitters[index].transform.position = ImageParticlePosition(Camera, singleStillPlane.position, index);
        }

        internal void AdvanceSingleImageParticles(float deltaTime)
        {
            foreach (var system in singleImageSystems) system.Simulate(deltaTime, true, false, false);
            foreach (var system in stillImageSystems) system.Simulate(deltaTime, true, false, false);
        }

        private static Vector2 SingleImageFitSize(Vector2 minimum, Vector2 maximum, float aspect)
        {
            bool vertical = aspect < 1f;
            float standard = vertical ? .5625f : 1.7777778f;
            if (aspect >= standard)
            {
                float amount = vertical ? (aspect - .46153846f) / .100961536f : (aspect - standard) / .38888896f;
                float width = Mathf.Lerp(minimum.x, maximum.x, Mathf.Clamp01(amount));
                float height = width / aspect;
                if (height > maximum.y)
                    return new Vector2(maximum.y * aspect, maximum.y);
                return new Vector2(width, height);
            }
            else
            {
                float amount = vertical ? (aspect - .75f) / -.1875f : (aspect - 1.3333334f) / .44444442f;
                float height = Mathf.Lerp(maximum.y, minimum.y, Mathf.Clamp01(amount));
                float width = height * aspect;
                if (width > maximum.x)
                    return new Vector2(maximum.x, maximum.x / aspect);
                return new Vector2(width, height);
            }
        }
    }
}
