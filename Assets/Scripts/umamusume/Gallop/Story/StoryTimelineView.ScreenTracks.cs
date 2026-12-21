using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private RectTransform dialogueFrame, dialogueHost;
        private Image fadeSurface, blinkSurface, filterSurface, filterFrame;
        private RawImage stillSurface;
        private Image videoTint, videoFrame;
        private RawImage pictureSurface;
        private StoryTimelineScreenEffectClipData pictureKey;
        private int pictureCursor;
        private Image[] videoFrameImages;
        private StoryTimelineScreenEffectClipData videoKey;
        private StoryTimelineTypes.StoryTimelineBlockData screenBlock;
        private StoryTimelineScreenEffectClipData lastFade;
        private bool fadeAllowsMotionSe;

        // The final sample can be one frame short of the authored fade endpoint.
        internal Color? ClosingFade => fadeSurface && fadeSurface.color.a >= .9f && (!lastFade || lastFade.IsFadeOut)
            ? fadeSurface.color : (Color?)null;

        private readonly List<StoryTimelineScreenEffectClipData> screenKeys = new List<StoryTimelineScreenEffectClipData>();
        private Image circleWipe;
        private Material circleMaterial;
        private Vector2 circleCenter;
        private TweenAnimationTimelineComponent shaderWipe;
        private Material shaderWipeMaterial;
        private GameObject wipeInstance;
        private FlashPlayer wipePlayer;
        private StoryTimelineWipeClipData wipeKey;
        private Camera wipeCamera;
        private RawImage wipeSurface;
        private RenderTexture wipeTexture;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest wipeRenderRequest;
        private Material wipeComposite;
        private float lastWipeTime = -1f;
        private readonly Dictionary<string, FlashPlayer> preparedWipes = new Dictionary<string, FlashPlayer>();
        private double wipeWaitTime = -1;
        private bool wipePlayingOut;
        private int lastShakeFrame = -1;
        private Vector3 textShake;
        private bool sceneShaking;

        private bool BlocksWipeTap => (wipePlayer != null || activeMovie != null || shaderWipe || circleWipe && circleWipe.enabled) && !session.Playback.IsHoldingFrame &&
            (wipeKey.Type != 3 || session.Playback.BlockFrame - wipeKey.StartFrame < 25);

        private static string WipePath(StoryTimelineWipeClipData clip)
        {
            if (clip.Type == 0)
                return $"uianimation/flash/story/pf_fl_{(clip.IsVertical ? "vertical_" : "")}story_wipe_{clip.WipeId:D2}_{clip.SubId:D2}";
            if (clip.Type == 3)
                return $"uianimation/flash/singlemode/pf_fl_singlemode_spevent{clip.WipeId:D2}_{clip.SubId:D2}";
            return null;
        }

        private static string ShaderWipePath(StoryTimelineWipeClipData clip) =>
            $"uianimation/shadertat/story/pf_sh_story_wipe_{clip.WipeId:D2}_{clip.SubId:D2}";

        internal static IEnumerable<string> WipeResourcePaths(StoryTimelineData timeline)
        {
            foreach (var block in timeline.BlockList)
                if (block.WipeTrack?.Enable == true && block.WipeTrack.ClipList != null)
                    foreach (var clip in block.WipeTrack.ClipList.OfType<StoryTimelineWipeClipData>())
                        if (clip && clip.IsEnableClip)
                        {
                            string path = clip.Type == 8 ? ShaderWipePath(clip) : WipePath(clip);
                            if (path != null && UmaViewerMain.Instance.AbList.ContainsKey(path))
                                yield return path;
                        }
        }

        private RectTransform ClippedScreenLayer(string objectName, Transform parent, int order)
        {
            // Keep the clip inside the sorting canvas: an ancestor mask cannot cross overrideSorting.
            var node = new GameObject(objectName, typeof(RectTransform), typeof(Canvas), typeof(RectMask2D));
            node.layer = root.layer;
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var canvas = node.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = order;
            return rect;
        }

        private Image ScreenImage(string objectName, int order)
        {
            var node = new GameObject(objectName, typeof(RectTransform), typeof(Canvas), typeof(Image));
            node.layer = root.layer;
            var rect = (RectTransform)node.transform;
            rect.SetParent(root.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var canvas = node.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = order;
            var image = node.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = Color.clear;
            return image;
        }

        private static void SetSurface(Image image, Color color, float alpha, int order)
        {
            color.a *= Mathf.Clamp01(alpha);
            image.color = color;
            image.GetComponent<Canvas>().sortingOrder = order;
        }

        private void UpdateScreenTracks()
        {
            if (disposed || session.Playback.Block == null)
                return;
            // The playlist still presents the outgoing frame while it fades.
            // Keep its still, wipe and overlays until the view is disposed.
            if (session.Playback.State == StoryPlaybackState.Finished && FollowingLiveSetId == 0)
            {
                activeMovie?.Advance(true);
                trainingPlayer?.SetAudioPaused(true);
                return;
            }
            bool ended = session.Playback.State == StoryPlaybackState.Finished || session.Playback.State == StoryPlaybackState.Stopped;
            if (!ended)
            {
                trainingPlayer?.SetAudioPaused(session.Playback.Paused);
                if (session.Playback.Paused) return;
            }
            var still = session.Scene.StillTexture;
            if (still && !stillSurface)
            {
                var node = new GameObject("Story Still", typeof(RectTransform), typeof(Canvas), typeof(RawImage));
                node.layer = root.layer;
                var rect = (RectTransform)node.transform;
                rect.SetParent(root.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var canvas = node.GetComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = 0;
                stillSurface = node.GetComponent<RawImage>();
                stillSurface.raycastTarget = false;
            }
            if (stillSurface)
            {
                stillSurface.texture = still;
                stillSurface.enabled = still && session.Playback.State != StoryPlaybackState.Finished && session.Playback.State != StoryPlaybackState.Stopped;
            }
            if (ended)
            {
                UpdateCameraTransition(0f);
                ReleaseManga();
                ReleaseTraining();
                if (streamingFilter) streamingFilter.SetActive(false);
                ReleaseStreamingComments();
                ReleaseStreamingStamps();
                ReleaseUIAnimations();
                if (cutoutBase) cutoutBase.gameObject.SetActive(false);
                ClearWipe();
                StopSceneShake();
                UpdateColorFilter(null);
                UpdateVideoFilter(null);
                ResetTelops();
                if (pictureSurface) pictureSurface.enabled = false;
                return;
            }
            var block = session.Playback.Block;
            UpdateCameraTransition(session.Scene.CameraTransitionRate);
            int frame = session.Playback.BlockFrame;
            UpdateManga(block, frame);
            UpdateStreaming();
            UpdateTraining();
            if (screenBlock != block)
            {
                lastShakeFrame = -1;
                if (lastFade && fadeSurface)
                    SetSurface(fadeSurface, lastFade.EffectColor, lastFade.IsFadeOut ? 1f : 0f,
                        lastFade.KeepWindow ? 100 : 1000);
                lastFade = null;
                screenBlock = block;
                pictureCursor = 0;
                BeginTelopBlock();
                pictureKey = null;
                screenKeys.Clear();
                if (block.ScreenEffectTrackList != null)
                    foreach (var track in block.ScreenEffectTrackList.Where(track => track.Enable && track.ClipList != null))
                        foreach (var clip in track.ClipList.OfType<StoryTimelineScreenEffectClipData>())
                            if (clip && clip.IsEnableClip)
                            {
                                screenKeys.Add(clip);
                                if (clip.Type == 7) AddTelopKey(track.GroupIndex, clip);
                            }
                screenKeys.Sort((left, right) => left.StartFrame.CompareTo(right.StartFrame));
                ClearWipe();
            }
            var active = screenKeys.Where(clip => clip.StartFrame <= frame);
            var fade = active.LastOrDefault(clip => clip.Type == 0);
            if (fade)
            {
                lastFade = fade;
                fadeAllowsMotionSe = fade.IsPlayMotionSe;
                if (!fadeSurface) fadeSurface = ScreenImage("Story fade", 1000);
                float progress = Mathf.Clamp01((frame - fade.StartFrame) / (float)Mathf.Max(1, fade.ClipLength));
                SetSurface(fadeSurface, fade.EffectColor, fade.IsFadeOut ? progress : 1f - progress, fade.KeepWindow ? 100 : 1000);
            }
            var blink = active.LastOrDefault(clip => clip.Type == 1);
            if (blink)
            {
                if (!blinkSurface) blinkSurface = ScreenImage("Story blink", 1010);
                int age = frame - blink.StartFrame;
                float alpha = age < 3 ? age / 3f : 1f - Mathf.Clamp01((age - 3) / 3f);
                SetSurface(blinkSurface, blink.EffectColor, alpha, blink.KeepWindow ? 110 : 1010);
            }
            else if (blinkSurface)
                blinkSurface.color = Color.clear;
            var filter = active.LastOrDefault(clip => clip.Type == 2 && frame < clip.StartFrame + clip.ClipLength);
            UpdateColorFilter(filter);
            UpdateVideoFilter(active.LastOrDefault(clip => clip.Type == 8 && frame < clip.StartFrame + clip.ClipLength));
            UpdatePicture(frame);
            UpdateTelops(frame);
            bool hideText = active.Any(clip => clip.Type == 4 && frame < clip.StartFrame + clip.ClipLength);
            if (dialogueFrame) dialogueFrame.gameObject.SetActive(!hideText);
            if (dialogueHost) dialogueHost.gameObject.SetActive(!hideText);
            UpdateTextShake(active.LastOrDefault(clip => clip.Type == 3 && frame < clip.StartFrame + clip.ClipLength), frame);
            UpdateWipe(block, frame);
            session.MotionSeEnabled = (!fadeSurface || fadeSurface.color.a <= 0f || fadeAllowsMotionSe) &&
                (wipePlayer == null || wipeKey.IsPlayMotionSe);
            UpdateUIAnimations(block, frame);
            UpdateFaceCutout(block, frame);
        }

        private void UpdatePicture(int frame)
        {
            while (pictureCursor < screenKeys.Count && screenKeys[pictureCursor].StartFrame <= frame)
            {
                var clip = screenKeys[pictureCursor++];
                if (clip.Type != 6) continue;
                pictureKey = clip;
                if (clip.IsFadeOut)
                {
                    if (pictureSurface && frame > clip.StartFrame + clip.ClipLength) pictureSurface.enabled = false;
                    continue;
                }
                string id = clip.PictureFileId.ToString("D9");
                string path = $"story/texture/{id.Substring(0, 2)}/{id.Substring(2, 4)}/{id}/tex_story_{id}_{clip.PictureSequenceNumber:D3}";
                if (!UmaViewerMain.Instance.AbList.ContainsKey(path)) continue;
                var texture = resources.Load<Texture2D>(path);
                if (!pictureSurface)
                {
                    var layer = ClippedScreenLayer("Story picture layer", root.transform, 200);
                    var node = new GameObject("ScreenEffectTexture", typeof(RectTransform), typeof(RawImage));
                    node.layer = root.layer;
                    node.transform.SetParent(layer, false);
                    pictureSurface = node.GetComponent<RawImage>();
                    pictureSurface.raycastTarget = false;
                }
                pictureSurface.texture = texture;
                pictureSurface.color = clip.EffectColor;
                var rect = pictureSurface.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                rect.sizeDelta = clip.PictureSize;
                rect.localScale = Vector3.one;
                rect.anchoredPosition = clip.PicturePos;
                pictureSurface.enabled = true;
            }
            if (!pictureKey || !pictureSurface) return;
            float progress = Mathf.Clamp01((frame - pictureKey.StartFrame) / (float)Mathf.Max(1, pictureKey.ClipLength));
            var color = pictureSurface.color;
            color.a = pictureKey.IsFadeOut ? 1f - progress : progress;
            pictureSurface.color = color;
        }

        private void UpdateColorFilter(StoryTimelineScreenEffectClipData clip)
        {
            if (!clip)
            {
                if (filterSurface && filterSurface.gameObject.activeSelf) filterSurface.gameObject.SetActive(false);
                return;
            }
            if (!filterSurface)
            {
                var layout = JArray.Parse(Resources.Load<TextAsset>("Story/effects").text)
                    .Children<JObject>().Single(node => (string)node["name"] == "ColorFilterImg");
                var rect = Build(layout, root.transform);
                var canvas = rect.gameObject.AddComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = 90;
                filterSurface = rect.GetComponent<Image>();
                filterFrame = rect.Find("ColorFilterFrame").GetComponent<Image>();
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            }
            if (!filterSurface.gameObject.activeSelf) filterSurface.gameObject.SetActive(true);
            filterSurface.color = clip.EffectColor;
            filterFrame.color = clip.FrameColor;
            SizeFilterRect(filterSurface.rectTransform, ((RectTransform)root.transform).rect.size);
        }

        private void SizeFilterRect(RectTransform rect, Vector2 viewport)
        {
            if (viewport.x <= 0f || viewport.y <= 0f) return;
            // The host already fits the native portrait/landscape canvas to the window.
            // Overlay coordinates are relative to that complete viewport.
            rect.sizeDelta = viewport;
            rect.anchoredPosition = Vector2.zero;
        }

        private void UpdateVideoFilter(StoryTimelineScreenEffectClipData clip)
        {
            if (!clip)
            {
                if (videoKey)
                {
                    videoTint.enabled = false;
                    foreach (var image in videoFrameImages) image.enabled = false;
                    videoKey = null;
                }
                return;
            }
            if (!videoTint)
            {
                var layout = JObject.Parse(Resources.Load<TextAsset>("Story/videoshootingstylefilter").text);
                var holder = Build(layout, root.transform);
                videoFrameImages = holder.GetComponentsInChildren<Image>(true);
                videoFrame = holder.Find("VideoShootingStyleFilterFrame").GetComponent<Image>();
                videoTint = ScreenImage("VideoShootingStyleFilterImg", 95);
                var rect = videoTint.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            }
            if (clip != videoKey)
            {
                videoKey = clip;
                videoTint.color = clip.EffectColor;
                videoTint.enabled = true;
                videoFrame.sprite = Sprite("Story", clip.ShowRecordingMark ? "utx_frm_videoframe_00_sl" : "utx_frm_videoframe_02_sl");
                foreach (var image in videoFrameImages)
                {
                    image.color = clip.FrameColor;
                    image.enabled = true;
                }
            }
            var viewport = ((RectTransform)root.transform).rect.size;
            if (viewport.x <= 0f || viewport.y <= 0f) return;
            float overlayHeight = viewport.y;
            SizeFilterRect(videoTint.rectTransform, viewport);
            float aspectFactor = Mathf.InverseLerp(16f / 9f, 13f / 6f, overlayHeight / viewport.x);
            videoFrame.rectTransform.sizeDelta = new Vector2(972f + 30f * aspectFactor, 862f + 88f * aspectFactor);
        }

        private void UpdateTextShake(StoryTimelineScreenEffectClipData clip, int frame)
        {
            if (lastShakeFrame == session.Playback.FrameCount)
                return;
            lastShakeFrame = session.Playback.FrameCount;
            float remaining = clip ? clip.KeepShake ? 1f : 1f - Mathf.Clamp01((frame - clip.StartFrame) /
                (float)Mathf.Max(1, clip.ClipLength)) : 0f;
            if (clip && (clip.Target == 0 || clip.Target == 2 || clip.Target == 3))
            {
                session.Scene.SetScreenShake(clip.Target == 2 ? 0f : .1f * remaining, clip.CharacterShakeIntensity * remaining);
                sceneShaking = true;
            }
            else StopSceneShake();
            if (!dialogueFrame) return;
            dialogueFrame.localPosition -= textShake;
            if (dialogueHost) dialogueHost.localPosition -= textShake;
            textShake = Vector3.zero;
            if (clip && clip.Target != 3)
            {
                textShake = Random.insideUnitSphere * (20f * remaining);
                textShake.z = 0f;
            }
            dialogueFrame.localPosition += textShake;
            if (dialogueHost) dialogueHost.localPosition += textShake;
        }

        private static readonly Unity.Profiling.ProfilerMarker WipeUpdateMarker = new Unity.Profiling.ProfilerMarker("Story.Wipe.Update");
        private static readonly Unity.Profiling.ProfilerMarker WipeCreateMarker = new Unity.Profiling.ProfilerMarker("Story.Wipe.Create");
        private static readonly Unity.Profiling.ProfilerMarker WipeRenderMarker = new Unity.Profiling.ProfilerMarker("Story.Wipe.Render");

        private void UpdateWipe(StoryTimelineTypes.StoryTimelineBlockData block, int frame)
        {
            using var profile = WipeUpdateMarker.Auto();
            var clip = block.WipeTrack?.Enable == true
                ? StoryTimelineActor.Latest<StoryTimelineWipeClipData>(block.WipeTrack.ClipList, frame) : null;
            if (clip && frame >= clip.StartFrame + clip.ClipLength)
                clip = null;
            if (clip != wipeKey)
            {
                ClearWipe();
                if (clip)
                {
                    wipeKey = clip;
                    string path = WipePath(clip);
                    if (clip.Type == 1)
                        BeginCircleWipe(clip);
                    else if (clip.Type == 8)
                    {
                        var asset = resources.Load<GameObject>(ShaderWipePath(clip));
                        var node = UnityEngine.Object.Instantiate(asset, root.transform, false);
                        shaderWipe = node.GetComponent<TweenAnimationTimelineComponent>();
                        var graphic = node.GetComponent<Image>();
                        var canvas = node.GetComponent<Canvas>();
                        canvas.overrideSorting = true;
                        if (clip.IsOverrideSortingOrder) canvas.sortingOrder = clip.SortingOrder;
                        var rect = graphic.rectTransform;
                        rect.anchorMin = rect.offsetMin = Vector2.zero;
                        rect.anchorMax = Vector2.one;
                        rect.offsetMax = Vector2.zero;
                        graphic.raycastTarget = false;
                        graphic.material = shaderWipeMaterial = new Material(graphic.material);
                        node.SetActive(true);
                    }
                    else if (movieWipes.TryGetValue(clip, out activeMovie))
                        activeMovie.Start();
                    else if (path != null && UmaViewerMain.Instance.AbList.ContainsKey(path))
                        CreateWipe(path);
                    else if (path != null)
                        Debug.LogWarning("Story Wipe is missing from the game index: " + path);
                }
            }
            if (clip && clip.Type == 1) SampleCircleWipe(clip);
            if (shaderWipe)
                shaderWipe.SampleWipe(shaderWipeMaterial, (session.Playback.PresentationFrame - clip.StartFrame) /
                    StoryTimelinePlayback.FramesPerSecond);
            if (wipePlayer == null)
                return;
            var motion = string.IsNullOrEmpty(wipeKey.MotionName) ? wipePlayer.Root.RootMotion :
                wipePlayer.Root.FindMotion("MOT_" + wipeKey.MotionName) ?? wipePlayer.Root.RootMotion;
            bool waiting = session.Playback.IsHoldingFrame;
            double waitTime = session.Playback.WaitingCurrentTime;
            if (waiting && wipeWaitTime >= 0)
            {
                if (waitTime > wipeWaitTime)
                    RenderWipe((float)(waitTime - wipeWaitTime));
                wipeWaitTime = waitTime;
                return;
            }
            if (!waiting && wipeWaitTime >= 0)
            {
                wipeWaitTime = -1;
                wipePlayingOut = motion.Play("out");
                wipePlayer.Pause(!wipePlayingOut);
            }
            float elapsed = Mathf.Max(0f, session.Playback.PresentationFrame - wipeKey.StartFrame);
            if (wipeKey.MiniModelMotionStart > 0 && wipeKey.MiniModelMotionEnd > wipeKey.MiniModelMotionStart)
                elapsed = elapsed > wipeKey.MiniModelMotionEnd ? elapsed - wipeKey.OffsetLength :
                    Mathf.Min(elapsed, wipeKey.MiniModelMotionStart);
            if (!waiting && !wipePlayingOut && wipeKey.Type == 0 && wipeKey.IsVertical && wipeKey.verticalExtendWipeFrame > 0)
            {
                // TimelineWipeController.ExtendFrame truncates both label times to frames.
                // This clock samples Story at 30 Hz independently of the desktop render rate.
                var labels = motion.Parameter._labelParamList;
                var hold = labels.FirstOrDefault(label => label._name == "in_end");
                var exit = labels.FirstOrDefault(label => label._name == "out");
                if (hold != null && exit != null)
                {
                    const float interval = 1f / StoryTimelinePlayback.FramesPerSecond;
                    int endFrame = (int)(hold._timeRange.y / interval);
                    int outFrame = (int)(exit._timeRange.x / interval);
                    if (elapsed > endFrame)
                        elapsed = elapsed < outFrame + wipeKey.verticalExtendWipeFrame
                            ? endFrame : elapsed - wipeKey.verticalExtendWipeFrame;
                }
            }
            float time = elapsed / StoryTimelinePlayback.FramesPerSecond;
            if (time == lastWipeTime && !waiting)
            {
                // The background holds while the Mini motion and its Flash label continue.
                SampleWipeMini();
                return;
            }
            float delta = lastWipeTime < 0f ? 0f : Mathf.Max(0f, time - lastWipeTime);
            if (!wipePlayingOut)
            {
                // Keep the original absolute in+offset phase (including out labels),
                // while letting nested Flash clocks advance between label changes.
                var entry = motion.Parameter._labelParamList.FirstOrDefault(label => label._name == "in");
                float seek = (entry?._timeRange.x ?? 0f) + time;
                var phase = motion.Parameter._labelParamList.FirstOrDefault(label => label._timeRange.x <= seek && seek < label._timeRange.y)
                    ?? motion.Parameter._labelParamList[0];
                if (lastWipeTime < 0f || time < lastWipeTime || waiting || phase._name != motion.Clock.LabelName)
                {
                    if (!motion.Play("in", time, !waiting)) motion.PlayAtTime(time, !waiting);
                }
                else
                {
                    motion.Clock.CurrentTime = seek;
                    motion.Clock.State = 1;
                }
            }
            lastWipeTime = time;
            wipePlayer.Pause(false);
            if (waiting) wipeWaitTime = waitTime;
            RenderWipe(delta);
        }

        private void BeginCircleWipe(StoryTimelineWipeClipData clip)
        {
            if (!circleWipe)
            {
                circleWipe = ScreenImage("Story Circle Wipe", 400);
                // StoryView uses Gallop/2D/WipeCircle, not the vertex-color UI circle.
                circleMaterial = new Material(Resources.Load<Shader>("Story/StoryCircleWipe"));
                circleWipe.material = circleMaterial;
                circleWipe.color = Color.black;
                circleMaterial.SetFloat("_Aspect", landscape ? 16f / 9f : 9f / 16f);
            }
            circleWipe.enabled = true;
            circleMaterial.SetFloat("_EdgeWidth", clip.EdgeWidth);
            circleCenter = new Vector2(.5f, .75f);
            var actor = session.Actors.FirstOrDefault(a => a.IsAtStation(clip.Position, session.Playback.BlockFrame));
            if (actor == null) return;
            var camera = session.Scene.Camera;
            var model = actor.Model;
            var offset = camera.transform.rotation * new Vector3(clip.OffsetX, clip.OffsetY, 0f);
            // StoryCharacter3D.IsEnabled checks object references, not activeInHierarchy.
            if (!model)
            {
                var origin = actor.TimelineParent.position;
                origin.y = 0f;
                circleCenter = camera.WorldToViewportPoint(origin + offset);
                return;
            }
            if (!model.HeadBone)
            {
                circleWipe.enabled = false;
                Debug.LogWarning($"[Story] Circle wipe {clip.Position} 缺少头部节点，未实现，已跳过");
                return;
            }
            float fov = camera.fieldOfView;
            try
            {
                camera.fieldOfView = fov * session.Scene.StoryFovFactor(camera);
                circleCenter = camera.WorldToViewportPoint(model.HeadBone.transform.position + offset);
            }
            finally
            {
                camera.fieldOfView = fov;
            }
        }

        private void SampleCircleWipe(StoryTimelineWipeClipData clip)
        {
            // SetupWipeCircle creates two zero-tangent curves. Only the outer
            // radius closes after RestartTime. Both hold during the stop.
            float t = (session.Playback.PresentationFrame - clip.StartFrame) / Mathf.Max(1, clip.ClipLength);
            float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, clip.StopTime, t));
            float radius = Mathf.Lerp(1f, clip.Radius, u);
            float close = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(clip.RestartTime, 1f, t));
            circleMaterial.SetVector("_Params", new Vector4(circleCenter.x, circleCenter.y, radius, radius * close));
        }

        private void RenderWipe(float deltaTime)
        {
            using var profile = WipeRenderMarker.Auto();
            var size = WipeRenderSize();
            if (wipeTexture.width != size.x || wipeTexture.height != size.y)
            {
                wipeTexture.Release();
                wipeTexture.width = size.x;
                wipeTexture.height = size.y;
                wipeTexture.Create();
                FitWipeViewport();
            }
            wipePlayer.Root.Evaluate(deltaTime);
            SampleWipeMini();
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(wipeCamera, wipeRenderRequest);
        }

        private Vector2Int WipeRenderSize()
        {
            // Nested UI occupies the fitted story region, not the full desktop canvas.
            var rect = ((RectTransform)Canvas.transform).rect;
            if (rect.width <= 0f || rect.height <= 0f)
                return landscape ? new Vector2Int(1920, 1080) : new Vector2Int(1080, 1920);
            float scale = 1920f / Mathf.Max(rect.width, rect.height);
            return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(rect.width * scale)),
                Mathf.Max(1, Mathf.RoundToInt(rect.height * scale)));
        }

        private void FitWipeViewport()
        {
            float aspect = (float)wipeTexture.width / wipeTexture.height;
            wipeCamera.aspect = aspect;
            wipeCamera.orthographicSize = landscape ? 5f : 5f * (1080f / 1920f) / aspect;
            SetFlashViewport(wipePlayer, wipeCamera, wipeInstance.transform.localScale.y);
            if (!emotionCamera) return;
            if (emotionTexture.width != wipeTexture.width || emotionTexture.height != wipeTexture.height)
            {
                emotionTexture.Release();
                emotionTexture.width = wipeTexture.width;
                emotionTexture.height = wipeTexture.height;
                emotionTexture.Create();
            }
            emotionCamera.aspect = aspect;
            emotionCamera.orthographicSize = wipeCamera.orthographicSize;
            SetFlashViewport(emotionPlayer, emotionCamera, emotionPlayer.Root.transform.localScale.y);
        }

        private void ApplyWipeCharaColor(FlashPlayer player)
        {
            var data = trainingCharacterId > 0 ? UmaDatabaseController.Instance.CharaData
                .FirstOrDefault(row => System.Convert.ToInt32(row["id"]) == trainingCharacterId) : null;
            Color Palette(int index, Color32 fallback) => data != null &&
                ColorUtility.TryParseHtmlString("#" + data["ui_wipe_color_" + index], out var color) ? color : fallback;
            // JP UIUtil.ApplyWipeCharaColor uses the palette in reverse order.
            var outer = Palette(3, new Color32(249, 255, 247, 255));
            var middle = Palette(2, new Color32(230, 255, 178, 255));
            var inner = Palette(1, new Color32(175, 244, 102, 255));
            for (int i = 0; i <= 7; i++)
            {
                Tint("OBJ_clr_oval00_" + i, outer);
                if (i > 5) continue;
                Tint("PLN_clr_oval01_" + i, middle);
                Tint("PLN_clr_oval02_" + i, inner);
            }

            void Tint(string name, Color color)
            {
                var node = player.Root.FindObject(name);
                if (node != null) node.State.MultiplyColor = color;
            }
        }

        private void CreateWipe(string path)
        {
            using var profile = WipeCreateMarker.Auto();
            if (!wipeTexture)
                CreateFlashSurface("Story Wipe", 400, -3000f, out wipeCamera, out wipeSurface, out wipeTexture, out wipeRenderRequest, out wipeComposite, WipeRenderSize());
            if (!preparedWipes.TryGetValue(path, out wipePlayer))
            {
                var instance = UnityEngine.Object.Instantiate(resources.Load<GameObject>(path), wipeCamera.transform, false);
                wipePlayer = new FlashPlayer(instance);
                preparedWipes.Add(path, wipePlayer);
                if (path == "uianimation/flash/story/pf_fl_vertical_story_wipe_01_01")
                    ApplyWipeCharaColor(wipePlayer);
                FitFlash(instance, wipePlayer, wipeCamera);
            }
            wipeInstance = wipePlayer.Root.gameObject;
            wipeInstance.SetActive(true);
            wipePlayer.Pause(true);
            wipePlayer.Root.Clock.CurrentTime = wipePlayer.Root.Clock.DeltaTime = 0f;
            wipePlayer.Root.RootMotion.PlayAtTime(0f, true, true);
            FitWipeViewport();
            wipeSurface.gameObject.SetActive(true);
            wipeSurface.enabled = true;
            BeginWipeMini();
        }

        private void PrepareWipes()
        {
            PrepareWipeMinis();
            // Pay prefab, mesh and first-render shader costs while the story loads,
            // rather than on the first frame of a short transition.
            foreach (string path in WipeResourcePaths(session.Timeline).Distinct())
            {
                if (path.StartsWith("uianimation/shadertat/") || !UmaViewerMain.Instance.AbList.ContainsKey(path)) continue;
                CreateWipe(path);
                RenderWipe(0f);
                ClearWipe();
            }
        }

        private void CreateFlashSurface(string name, int order, float depth, out Camera camera, out RawImage surface,
            out RenderTexture texture, out UnityEngine.Rendering.RenderPipeline.StandardRequest request, out Material composite, Vector2Int size = default)
        {
            if (size == default) size = landscape ? new Vector2Int(1920, 1080) : new Vector2Int(1080, 1920);
            StoryFlashSurface.Create(root.transform, session.Root, name, order, depth,
                out camera, out surface, out texture, out request, out composite, size);
        }

        internal static void FitFlash(GameObject instance, FlashPlayer player, Camera camera)
        {
            var reference = player.Root._parameter._baseScreenSize;
            if (reference.x <= 0f || reference.y <= 0f)
                reference = player.Root._parameter._baseScreenFixSize;
            float scale = 10f / Mathf.Max(1f, reference.y);
            instance.transform.localPosition = Vector3.forward * 10f;
            instance.transform.localScale = Vector3.one * scale;
            SetFlashViewport(player, camera, scale);
            foreach (var node in instance.GetComponentsInChildren<Transform>(true))
                node.gameObject.layer = 30;
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material && material.HasProperty("_BlendSecondSrc"))
                    {
                        material.SetInt("_BlendSecondSrc", (int)UnityEngine.Rendering.BlendMode.One);
                        material.SetInt("_BlendSecondDst", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    }
        }

        private static void SetFlashViewport(FlashPlayer player, Camera camera, float scale)
        {
            var reference = player.Root._parameter._baseScreenSize;
            if (reference.x <= 0f || reference.y <= 0f)
                reference = player.Root._parameter._baseScreenFixSize;
            float height = camera.orthographicSize * 2f / scale;
            player.Root.SetViewportSize(new Vector2(height * camera.aspect, height), reference);
        }

        private void ClearWipe()
        {
            ClearWipeMini();
            if (shaderWipe)
            {
                shaderWipe.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(shaderWipe.gameObject);
                shaderWipe = null;
            }
            if (shaderWipeMaterial) UnityEngine.Object.Destroy(shaderWipeMaterial);
            shaderWipeMaterial = null;
            if (circleWipe) circleWipe.enabled = false;
            activeMovie?.Hide();
            activeMovie = null;
            if (wipeInstance)
            {
                wipeInstance.SetActive(false);
            }
            if (wipeSurface)
            {
                wipeSurface.enabled = false;
                wipeSurface.gameObject.SetActive(false);
            }
            wipeInstance = null;
            wipePlayer = null;
            wipeKey = null;
            lastWipeTime = -1f;
            wipeWaitTime = -1;
            wipePlayingOut = false;
        }

        private void DisposeScreenTracks()
        {
            session.MotionSeEnabled = true;
            ReleaseStreamingStamps();
            ReleaseStreamingComments();
            ReleaseTraining();
            foreach (var movie in movieWipes.Values) movie.Dispose();
            movieWipes.Clear();
            if (circleMaterial) UnityEngine.Object.Destroy(circleMaterial);
            DisposePreparedTraining();
            if (trainingPresentation) UnityEngine.Object.Destroy(trainingPresentation);
            ReleaseManga();
            DisposeFaceCutout();
            ReleaseUIAnimations();
            ReleaseCameraTransition();
            StopSceneShake();
            ClearWipe();
            foreach (var player in preparedWipes.Values)
                UnityEngine.Object.Destroy(player.Root.gameObject);
            preparedWipes.Clear();
            ReleaseWipeMinis();
            if (wipeTexture)
            {
                wipeTexture.Release();
                UnityEngine.Object.Destroy(wipeTexture);
            }
            if (wipeComposite)
                UnityEngine.Object.Destroy(wipeComposite);
            if (wipeCamera)
                UnityEngine.Object.Destroy(wipeCamera.gameObject);
        }

        private void StopSceneShake()
        {
            if (!sceneShaking) return;
            session.Scene.SetScreenShake(0f, 0f);
            sceneShaking = false;
        }
    }
}
