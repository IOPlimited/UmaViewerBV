using System.Collections.Generic;
using System.Linq;
using AnimateToUnity;
using Gallop.Live;
using UnityEngine;
using UnityEngine.UI;
using static Gallop.StoryTimelineResources;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private sealed class WipeMini
        {
            internal readonly UmaContainerCharacter Model;
            internal readonly AnimationClip Motion;
            internal readonly bool Run;
            private readonly GameObject faceLocator, earLocator;
            private readonly DrivenKeyAnimation face, ear;
            private readonly LiveMiniFacialRuntime facial;
            private readonly LiveMiniEarWeightRuntime earWeights;
            private readonly LiveMiniEarTargetRuntime earTarget;

            internal WipeMini(StoryTimelineResources resources, UmaContainerCharacter model, bool run)
            {
                Model = model;
                Run = run;
                Motion = resources.Load<AnimationClip>(run ? RunMotion : ItemMotion);
                // JP places the model at y=-.15 and its sibling camera at (0,.55,-1).
                model.transform.localPosition = new Vector3(0f, -.7f, 1f);
                model.transform.localRotation = Quaternion.Euler(0f, run ? -90f : -180f, 0f);
                var renderers = model.GetComponentsInChildren<Renderer>(true);
                if (run)
                {
                    var properties = new MaterialPropertyBlock();
                    properties.SetTexture("_MainTex", Texture2D.whiteTexture);
                    properties.SetColor("_CharaColor", new Color32(164, 237, 145, 255));
                    properties.SetFloat("_OutlineWidth", 0f);
                    foreach (var renderer in renderers) renderer.SetPropertyBlock(properties);
                    return;
                }

                faceLocator = Object.Instantiate(resources.Load<GameObject>(FaceLocator), model.transform, false);
                earLocator = Object.Instantiate(resources.Load<GameObject>(EarLocator), model.transform, false);
                face = resources.Load<DrivenKeyAnimation>(ItemFace);
                ear = resources.Load<DrivenKeyAnimation>(ItemEar);
                Material Mat(string name) => renderers.Single(r => r.name == name).material;
                facial = new LiveMiniFacialRuntime(Mat("M_Mayu_L"), Mat("M_Mayu_R"), Mat("M_Eye"), Mat("M_Mouth"),
                    faceLocator.transform, null, null);
                earWeights = new LiveMiniEarWeightRuntime(earLocator.transform);
                var holder = model.GetComponentsInChildren<AssetHolder>(true).Single(h => h.Get<DrivenKeyTarget>("ear_target") != null);
                earTarget = new LiveMiniEarTargetRuntime(holder.Get<DrivenKeyTarget>("ear_target"),
                    holder.GetValue("ear_target_scale"), model.transform);
                var hand = model.GetComponentsInChildren<Transform>(true).First(t => t.name == "Hand_Attach_R");
                var prop = Object.Instantiate(resources.Load<GameObject>(ItemProp), hand, false);
                foreach (var node in prop.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = model.gameObject.layer;
            }

            internal void Sample(float time, float delta)
            {
                time = Run ? Mathf.Repeat(time, Motion.length) : Mathf.Min(time, Motion.length);
                Motion.SampleAnimation(Model.gameObject, time);
                if (!Run)
                {
                    face.clip.SampleAnimation(faceLocator, time);
                    facial.AfterApplyDrivenKey();
                    ear.clip.SampleAnimation(earLocator, time);
                    earWeights.UpdateAnimation(ear);
                    earTarget.Calculate(earWeights);
                    earTarget.ApplyForce();
                }
                if (delta > 0f) Model.EvaluateLiveMiniPhysics(delta);
            }
        }

        private readonly Dictionary<(int, int, int, bool), WipeMini> wipeMinis = new();
        private Camera miniCamera, emotionCamera;
        private RenderTexture miniTexture, emotionTexture;
        private RawImage miniImage, emotionImage;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest miniRequest, emotionRequest;
        private Material emotionComposite;
        private WipeMini wipeMini;
        private AnObjectInstance runnerAnchor, runnerAlpha;
        private float runnerStartX, lastMiniFrame;
        private FlashPlayer emotionPlayer;
        private AnMotionInstance emotionMotion;
        private int emotionStart, emotionEnd;

        private void PrepareWipeMinis()
        {
            if (resources.WipeMinis.Count == 0) return;
            int size = resources.WipeMinis.Values.First().Run ? 256 : 1024;
            StoryFlashSurface.Create(root.transform, session.Root, "Story Wipe Mini", 500, -3800f,
                out miniCamera, out miniImage, out miniTexture, out miniRequest, out _, new Vector2Int(size, size), false);
            miniCamera.cullingMask = 1 << 29;
            miniImage.rectTransform.anchorMin = miniImage.rectTransform.anchorMax = new Vector2(.5f, .5f);
            miniImage.enabled = false;
            foreach (var key in resources.WipeMinis.Values.Distinct())
            {
                var model = resources.CreateMini(miniCamera.transform, key.Chara, key.Dress, key.Head, 29, true);
                if (!model) continue;
                model.gameObject.SetActive(false);
                wipeMinis.Add(key, new WipeMini(resources, model, key.Run));
            }
            if (!resources.WipeMinis.Keys.Any(clip => clip.UseEmotion)) return;
            CreateFlashSurface("Story Wipe Emotion", 510, -3900f, out emotionCamera, out emotionImage,
                out emotionTexture, out emotionRequest, out emotionComposite, WipeRenderSize());
            var instance = Object.Instantiate(resources.Load<GameObject>(WipeEmotion), emotionCamera.transform, false);
            emotionPlayer = new FlashPlayer(instance);
            FitFlash(instance, emotionPlayer, emotionCamera);
            emotionImage.enabled = false;
        }

        private void BeginWipeMini()
        {
            if (!wipeKey || !resources.WipeMinis.TryGetValue(wipeKey, out var key) ||
                !wipeMinis.TryGetValue(key, out wipeMini)) return;
            int size = key.Run ? 256 : 1024;
            if (size != miniTexture.width)
            {
                miniTexture.Release();
                miniTexture.width = miniTexture.height = size;
                miniTexture.Create();
            }
            miniCamera.orthographicSize = key.Run ? .7f : .875f;
            miniCamera.backgroundColor = key.Run ? new Color32(164, 237, 145, 0) : Color.clear;
            miniImage.rectTransform.sizeDelta = new Vector2(size, size);
            miniImage.rectTransform.anchoredPosition = Vector2.zero;
            miniImage.color = Color.white;
            lastMiniFrame = -1f;
            if (key.Run)
            {
                runnerAnchor = wipePlayer.Root.FindObject("OBJ_spine_root");
                runnerAlpha = wipePlayer.Root.FindObject("OBJ_object4");
                if (runnerAnchor != null) runnerStartX = runnerAnchor.Transform.position.x;
            }
            if (wipeKey.UseEmotion && emotionPlayer != null && int.TryParse(wipeKey.EmotionLabelStart, out emotionStart) &&
                int.TryParse(wipeKey.EmotionLabelEnd, out emotionEnd))
            {
                emotionPlayer.Reset();
                emotionMotion = emotionPlayer.Root.FindMotion("MOT_mc_emotion_" + wipeKey.EmotionLabel);
                if (emotionMotion != null) emotionMotion.Transform.localPosition = new Vector3(275f, 200f, 0f);
            }
        }

        private void SampleWipeMini()
        {
            if (wipeMini == null) return;
            float frame = session.Playback.PresentationFrame - wipeKey.StartFrame;
            if (frame == lastMiniFrame) return;
            float previous = lastMiniFrame;
            lastMiniFrame = frame;
            int start = wipeKey.MiniModelMotionStart;
            var model = wipeMini.Model;
            bool visible = frame >= start && (wipeKey.MiniModelMotionEnd <= 0 || frame < wipeKey.MiniModelMotionEnd);
            if (!visible)
            {
                if (model.gameObject.activeSelf) model.gameObject.SetActive(false);
                miniImage.enabled = false;
                if (emotionImage) emotionImage.enabled = false;
                return;
            }
            if (!model.gameObject.activeSelf)
            {
                model.gameObject.SetActive(true);
                model.LiveCySpringController?.RestartSimulation();
            }
            miniImage.enabled = true;
            if (runnerAnchor != null && runnerAlpha != null)
            {
                float alpha = runnerAlpha.State.CurrentColor.a;
                miniImage.enabled = alpha > .001f && runnerAlpha.VisibleInHierarchy;
                miniImage.color = new Color(1f, 1f, 1f, alpha * alpha);
                float ratio = Mathf.InverseLerp(runnerStartX, -runnerStartX, runnerAnchor.Transform.position.x);
                miniImage.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(400f, -400f, ratio), 0f);
            }
            const float fps = StoryTimelinePlayback.FramesPerSecond;
            wipeMini.Sample((frame - start) / fps, previous < start ? 0f : Mathf.Max(0f, frame - previous) / fps);
            if (miniImage.enabled) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(miniCamera, miniRequest);
            if (emotionMotion == null) return;
            emotionImage.enabled = frame >= emotionStart && frame < emotionEnd;
            if (!emotionImage.enabled) return;
            if (previous < emotionStart || previous > frame)
            {
                emotionMotion.Play("in");
                previous = emotionStart;
            }
            emotionPlayer.Root.Evaluate((frame - previous) / fps);
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(emotionCamera, emotionRequest);
        }

        private void ClearWipeMini()
        {
            if (wipeMini != null) wipeMini.Model.gameObject.SetActive(false);
            if (miniImage) miniImage.enabled = false;
            if (emotionImage) emotionImage.enabled = false;
            wipeMini = null;
            emotionMotion = null;
            runnerAnchor = runnerAlpha = null;
        }

        private void ReleaseWipeMinis()
        {
            wipeMinis.Clear();
            if (emotionComposite) Object.Destroy(emotionComposite);
            Release(miniImage, miniCamera, miniTexture);
            Release(emotionImage, emotionCamera, emotionTexture);

            static void Release(RawImage image, Camera camera, RenderTexture texture)
            {
                if (image) image.texture = null;
                if (camera) Object.Destroy(camera.gameObject);
                if (!texture) return;
                texture.Release();
                Object.Destroy(texture);
            }
        }
    }
}
