using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Gallop
{
    internal sealed class StoryCustomLoad : IDisposable
    {
        private const string ModelPath = "3d/chara/prop/prop1686_00/pfb_chr_prop1686_00";
        private readonly StoryTimelineResources resources = new StoryTimelineResources();
        private GameObject root, model;
        private Camera camera;
        private RawImage surface;
        private RenderTexture texture;
        private Material material;
        private AnimationClip intro, loop, ending;
        private float clock;
        private const string TapFlash = "uianimation/flash/story/pf_fl_story_specialtap_btn00";
        private const string TapParticles = "uianimation/uieffect/story/pfb_uieff_story_specialtap_btn00";
        private const string TapSound = "snd_sfx_story_special_tap_00";
        private Camera tapCamera;
        private RawImage tapSurface;
        private Image mask;
        private RenderTexture tapTexture;
        private Material composite;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest request;
        private FlashPlayer tap;
        private StoryTimelineAudio tapAudio;
        private GameObject particles;

        internal IEnumerator Prepare(Transform parent, UmaDatabaseController.StoryMenuEntry entry,
            Action<int, int, string> progress, bool landscape)
        {
            int pattern = entry.CustomLoadEffect;
            string parameter = "3d/envparam/story/ast_prm_mainstory_load_" + entry.CustomLoadImage;
            string particle = "3d/effect/story/storyevent/19/pfb_eff_storyevent_19_" + (pattern == 1 ? "200" : "201");
            string motion = $"3d/motion/outgame/loading/prop/anm_loa_type00_001_{pattern:D2}_";
            var paths = new List<string> { parameter, ModelPath, particle,
                motion + "s_prop", motion + "loop_prop", motion + "e_prop" };
            if (entry.WaitForTap)
                paths.AddRange(new[] { TapFlash, TapParticles, "sound/s/" + TapSound + ".acb", "sound/s/" + TapSound + ".awb" });
            yield return StoryTimelineResources.PreparePaths(paths, Config.Instance.CanDownloadMissingResources, progress);
            var settings = resources.Load<MainStoryCustomLoadParameter>(parameter);
            intro = resources.Load<AnimationClip>(motion + "s_prop");
            loop = resources.Load<AnimationClip>(motion + "loop_prop");
            ending = resources.Load<AnimationClip>(motion + "e_prop");
            root = new GameObject("Story loading effect");
            root.transform.position = Vector3.back * 5000f;
            model = Object.Instantiate(resources.Load<GameObject>(ModelPath), root.transform, false);
            model.GetComponent<Animator>().enabled = false;
            var renderer = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            renderer.forceMatrixRecalculationPerRender = true;
            material = renderer.material;
            material.SetFloat("_EmissiveIntensity", settings._emissiveIntensity);
            Object.Instantiate(resources.Load<GameObject>(particle), model.transform.Find("Root"), false);
            foreach (var node in model.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;

            // MainStoryCustomLoad3dController.CreateEffectModelCamera, 0x5eb7720.
            texture = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            texture.Create();
            camera = new GameObject("CustomLoadEffectCamera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            camera.transform.localPosition = settings._cameraPosition._isValid ? settings._cameraPosition._value : Vector3.zero;
            camera.transform.localEulerAngles = settings._cameraRotation._isValid ? settings._cameraRotation._value : Vector3.up * 180f;
            camera.fieldOfView = settings._cameraFov._isValid ? settings._cameraFov._value : 26f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 100f;
            camera.cullingMask = 1 << 30;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.white;
            camera.targetTexture = texture;
            camera.GetUniversalAdditionalCameraData().SetRenderer(0);
            camera.gameObject.AddComponent<GallopImageEffect>().RenderParameter.CopyFromGallopImageEffect(settings);
            surface = new GameObject("Story butterfly", typeof(RectTransform), typeof(RawImage),
                typeof(AspectRatioFitter)).GetComponent<RawImage>();
            surface.transform.SetParent(parent, false);
            surface.raycastTarget = false;
            surface.texture = texture;
            var fitter = surface.GetComponent<AspectRatioFitter>();
            fitter.aspectRatio = 16f / 9f;
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            intro.SampleAnimation(model, 0f);
            if (entry.WaitForTap) PrepareTap(parent, landscape);
        }

        private void PrepareTap(Transform parent, bool landscape)
        {
            int order = parent.GetComponent<Canvas>().sortingOrder + 1;
            StoryFlashSurface.Create(parent, root.transform, "Story special TAP", order, -7000f,
                out tapCamera, out tapSurface, out tapTexture, out request, out composite,
                landscape ? new Vector2Int(1920, 1080) : new Vector2Int(1080, 1920));
            var fitter = tapSurface.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectRatio = (float)tapTexture.width / tapTexture.height;
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            tapSurface.gameObject.SetActive(false);
            var instance = Object.Instantiate(resources.Load<GameObject>(TapFlash), tapCamera.transform, false);
            tap = new FlashPlayer(instance);
            // PartsStoryTapWaitMask.StartTapWait (0x4ed2901) uses the current screen orientation.
            if (landscape) tapCamera.orthographicSize = 5f * 1080f / 1920f;
            StoryTimelineView.FitFlash(instance, tap, tapCamera);
            instance.transform.localPosition += Vector3.down * ((landscape ? 328f : 805f) * instance.transform.localScale.y);
            particles = Object.Instantiate(resources.Load<GameObject>(TapParticles), instance.transform, false);
            foreach (var node in particles.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
            particles.SetActive(false);
            tapAudio = new StoryTimelineAudio(root.transform);
            tapAudio.PrepareSequenceCue("s", TapSound, TapSound);
            tap.Root.RootMotion.Play("in");
            tapSurface.gameObject.SetActive(true);
        }

        private void RenderTap(float delta)
        {
            tap.Root.Evaluate(delta);
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(tapCamera, request);
            tapAudio.Advance(delta);
            tapAudio.Synchronize();
        }

        internal IEnumerator WaitForTap()
        {
            var motion = tap.Root.RootMotion;
            while (motion.Clock.LabelName == "in")
            {
                Advance(Time.unscaledDeltaTime);
                yield return null;
            }
            motion.Play("tap_in");
            do
            {
                Advance(Time.unscaledDeltaTime);
                yield return null;
            } while (!TapBegan());
            motion.Play("tap_out");
            particles.SetActive(true);
            foreach (var system in particles.GetComponentsInChildren<ParticleSystem>()) system.Play(false);
            tapAudio.PlaySequenceCue("se/tap", "s", TapSound, TapSound, 0f);
        }

        private static bool TapBegan()
        {
            if (Input.GetMouseButtonDown(0)) return true;
            for (int i = 0; i < Input.touchCount; i++)
                if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
            return false;
        }

        internal void Advance(float delta)
        {
            clock += delta;
            if (clock < intro.length) intro.SampleAnimation(model, clock);
            else loop.SampleAnimation(model, Mathf.Repeat(clock - intro.length, loop.length));
            if (tap != null) RenderTap(delta);
        }

        internal IEnumerator PlayIn()
        {
            while (clock < intro.length)
            {
                yield return null;
                Advance(Time.unscaledDeltaTime);
            }
        }

        internal IEnumerator PlayOut()
        {
            for (float t = 0; t < ending.length; t += Time.unscaledDeltaTime)
            {
                ending.SampleAnimation(model, t);
                if (tap != null) RenderTap(Time.unscaledDeltaTime);
                yield return null;
            }
            ending.SampleAnimation(model, ending.length);
            if (tap == null) yield break;

            // OnClickTapWaitMask waits for the ending clip, then fades over both surfaces.
            // CreateFadeBg (0x5eb9ce9) sets pattern 2 to black.
            mask = new GameObject("Story TAP fade", typeof(RectTransform), typeof(Canvas), typeof(Image)).GetComponent<Image>();
            var rect = mask.rectTransform;
            rect.SetParent(tapSurface.transform.parent, false);
            var canvas = mask.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = tapSurface.GetComponent<Canvas>().sortingOrder + 1;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            const float duration = .67f;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                mask.color = new Color(0f, 0f, 0f, t / duration);
                RenderTap(Time.unscaledDeltaTime);
                yield return null;
            }
            mask.color = Color.black;
        }

        internal void Hide()
        {
            root.SetActive(false);
            surface.gameObject.SetActive(false);
            if (tapSurface) tapSurface.gameObject.SetActive(false);
            if (mask) mask.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            tapAudio?.Dispose();
            if (mask) Object.Destroy(mask.gameObject);
            if (tapSurface) { tapSurface.texture = null; Object.Destroy(tapSurface.gameObject); }
            if (tapTexture) { tapTexture.Release(); Object.Destroy(tapTexture); }
            if (composite) Object.Destroy(composite);
            if (camera) { camera.enabled = false; camera.targetTexture = null; }
            if (surface) { surface.texture = null; Object.Destroy(surface.gameObject); }
            if (texture) { texture.Release(); Object.Destroy(texture); }
            if (material) Object.Destroy(material);
            if (root) Object.Destroy(root);
            resources.Dispose();
        }
    }
}
