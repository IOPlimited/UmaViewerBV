using System.Collections.Generic;
using System.Linq;
using Spine.Unity;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineScene
    {
        private const int StillLayer = 28;
        private GameObject stillStage;
        private SkeletonAnimation[] stillSkeletons;
        private StoryStill.StoryStillSpineController[] stillControllers;
        private readonly Dictionary<StoryTimelineTypes.StoryTimelineStillCharaSkinTrackData, StoryTimelineStillCharaSkinClipData> stillSkinKeys =
            new Dictionary<StoryTimelineTypes.StoryTimelineStillCharaSkinTrackData, StoryTimelineStillCharaSkinClipData>();
        private readonly List<StillLayerPlayer> stillPlayers = new List<StillLayerPlayer>();
        private sealed class StillLayerPlayer
        {
            internal Transform Root;
            internal StoryStill.StoryStillPlayer Player;
            internal StoryTimelineStillCharaAlphaClipData AlphaKey;
            internal int AlphaStart;
            internal readonly List<(Renderer renderer, StoryTimelineStillCharaAlphaClipData.AlphaInfo info)> AlphaTargets =
                new List<(Renderer, StoryTimelineStillCharaAlphaClipData.AlphaInfo)>();
            internal ParticleSystemRenderer[] Particles;
            internal StoryTimelineStillAnimationClipData Key;
            internal float Start;
            internal float Alpha = float.NaN;
        }
        private static readonly int StillColor = Shader.PropertyToID("_Color");
        private readonly MaterialPropertyBlock stillParticleBlock = new MaterialPropertyBlock();
        private int stillGroup = -1;
        private float previousStillClock;
        private float stillPlaybackClock;
        private StoryTimelineStillClipData stillKey;
        private StoryTimelineStillSkinClipData stillGroupSkinKey;
        private readonly Dictionary<int, StoryTimelineStillObjectControlClipData> stillObjectKeys =
            new Dictionary<int, StoryTimelineStillObjectControlClipData>();
        private StoryTimelineStillCameraClipData stillCameraKey;
        private int stillGroupStart, stillCameraStart;
        private Camera stillCamera;
        private readonly List<GameObject> stillImageEmitters = new(4);
        private readonly List<ParticleSystem> stillImageSystems = new();

        private void SampleStillParticles()
        {
            // The layered illustration is composited from the still camera only.
            Vector3 point = stillCamera.transform.position + stillCamera.transform.forward * (stillCamera.nearClipPlane + 1f);
            if (stillImageEmitters.Count == 0)
                CreateImageParticles(stillCamera, stillCamera.transform.parent, point, StillLayer, stillImageEmitters, stillImageSystems);
            else
                for (int i = 0; i < stillImageEmitters.Count; i++)
                    stillImageEmitters[i].transform.position = ImageParticlePosition(stillCamera, point, i);
        }
        private RenderTexture stillTexture;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest stillRequest;
        internal Texture StillTexture => stillSkeletons?.Length > 0 ? stillTexture : null;
        internal bool StillVoicePlaying { private get; set; }
        internal double StillVoiceTime { private get; set; }
        private StoryTimelineTextClipData stillLipText;
        private int stillLipBlock;
        private readonly Dictionary<int, LipSyncDataFile> stillLipFiles = new Dictionary<int, LipSyncDataFile>();

        internal void StartStillLipSync(StoryTimelineTextClipData text, Dictionary<int, LipSyncDataFile> files)
        {
            stillLipText = text;
            stillLipBlock = block.BlockIndex;
            stillLipFiles.Clear();
            foreach (var file in files) stillLipFiles.Add(file.Key, file.Value);
            if (stillControllers == null) return;
            foreach (var controller in stillControllers)
                if (controller is StoryStill.StoryStillSpineControllerMouth mouth)
                    mouth.StartLipSync(stillLipFiles.TryGetValue(mouth.CharaId, out var file) ? file : null);
        }

        private void SampleStillLipSync()
        {
            double elapsedFrames = StillVoiceTime * StoryTimelinePlayback.FramesPerSecond;
            bool finished = !stillLipText || block.BlockIndex != stillLipBlock || !StillVoicePlaying ||
                (stillLipText.VoiceLength >= 0 && elapsedFrames > stillLipText.VoiceLength);
            if (finished)
            {
                stillLipText = null;
                stillLipFiles.Clear();
            }
            foreach (var controller in stillControllers)
            {
                if (!(controller is StoryStill.StoryStillSpineControllerMouth mouth)) continue;
                if (finished) mouth.StopLipSync();
                else if (mouth.isActiveAndEnabled)
                    mouth.SampleLipSync((float)StillVoiceTime);
            }
        }

        private void ReleaseStillTexture()
        {
            if (!stillTexture) return;
            stillTexture.Release();
            Object.Destroy(stillTexture);
            stillTexture = null;
            stillRequest = null;
        }

        private void SampleStill(float frame, int eventFrame)
        {
            var track = block.StillTrack;
            var key = track?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineStillClipData>(track.ClipList, frame) : null;
            float absolute = imageBlockStart + frame;
            if (key && key != stillKey)
            {
                stillKey = key;
                int group = key.IsVisible ? key.StoryStillGroupId : -1;
                if (group != stillGroup || !key.UseCommonParticle || !key.IsVisible)
                    ClearImageParticles(stillImageEmitters, stillImageSystems);
                if (group != stillGroup)
                {
                    if (stillStage)
                    {
                        stillStage.SetActive(false);
                        Object.Destroy(stillStage);
                        stillStage = null;
                    }
                    stillGroup = group;
                    stillGroupStart = imageBlockStart + key.StartFrame;
                    stillCameraKey = null;
                    stillSkeletons = null;
                    stillControllers = null;
                    stillSkinKeys.Clear();
                    stillGroupSkinKey = null;
                    stillObjectKeys.Clear();
                    stillPlayers.Clear();
                    if (group > 0)
                    {
                        var paths = UmaDatabaseController.Instance.ReadStoryStillPaths(group);
                        foreach (string path in paths)
                        {
                            if (!UmaViewerMain.Instance.AbList.ContainsKey(path))
                            {
                                stillPlayers.Add(null);
                                continue;
                            }
                            if (!stillStage)
                            {
                                stillStage = new GameObject("Story Still " + group);
                                stillStage.transform.SetParent(root.transform.Find("3D/StoryStillRoot/StoryStillParent"), false);
                            }
                            var player = Object.Instantiate(resources.Load<GameObject>(path), stillStage.transform, false);
                            stillPlayers.Add(new StillLayerPlayer {
                                Root = player.transform, Player = player.GetComponent<StoryStill.StoryStillPlayer>(),
                                Particles = player.GetComponentsInChildren<ParticleSystemRenderer>(true)
                            });
                            foreach (var child in player.GetComponentsInChildren<Transform>(true))
                                child.gameObject.layer = StillLayer;
                        }
                        if (stillStage && stillStage.activeSelf)
                        {
                            stillSkeletons = stillStage.GetComponentsInChildren<SkeletonAnimation>(true);
                            stillControllers = stillStage.GetComponentsInChildren<StoryStill.StoryStillSpineController>(true);
                            foreach (var skeleton in stillSkeletons)
                            {
                                skeleton.Initialize(false);
                                skeleton.enabled = false;
                            }
                            foreach (var controller in stillControllers)
                                if (controller is StoryStill.StoryStillSpineControllerMouth mouth)
                                    mouth.StartLipSync(stillLipFiles.TryGetValue(mouth.CharaId, out var file) ? file : null);
                        }
                    }
                    objectAudio?.ChangeStillSound(key, block.BlockIndex, stillStage && stillStage.activeSelf);
                    previousStillClock = stillPlaybackClock;
                }
            }
            if (track?.StillObjectControlTrackArray != null)
                foreach (var objectTrack in track.StillObjectControlTrackArray)
                {
                    if (objectTrack?.Enable != true) continue;
                    var objectKey = StoryTimelineActor.Latest<StoryTimelineStillObjectControlClipData>(objectTrack.ClipList, eventFrame);
                    if (!objectKey || (stillObjectKeys.TryGetValue(objectTrack.GroupIndex, out var previous) && previous == objectKey)) continue;
                    stillObjectKeys[objectTrack.GroupIndex] = objectKey;
                    objectKey.Apply(stillStage ? stillStage.transform : null);
                }
            if (stillSkeletons == null || stillSkeletons.Length == 0) return;
            SampleStillLayers(track, frame, absolute);
            SampleStillGroupSkin(track, eventFrame);
            SampleStillCharaSkins(track, frame);
            if (track?.StillCharaTrackArray != null)
                foreach (var slot in track.StillCharaTrackArray)
                {
                    var eyeTrack = slot?.EyeTrackData;
                    if (eyeTrack?.Enable == true)
                    {
                        var eyeKey = StoryTimelineActor.Latest<StoryTimelineStillCharaEyeClipData>(eyeTrack.ClipList, eventFrame);
                        if (eyeKey && imageBlockStart + eyeKey.StartFrame >= stillGroupStart)
                            FindStillSpine<StoryStill.StoryStillSpineControllerEye>(eyeKey.StoryStillOrderSubId)?.Apply(eyeKey);
                    }
                    var mouthTrack = slot?.MouthTrackData;
                    if (mouthTrack?.Enable != true) continue;
                    var mouthKey = StoryTimelineActor.Latest<StoryTimelineStillCharaMouthClipData>(mouthTrack.ClipList, eventFrame);
                    if (!mouthKey || imageBlockStart + mouthKey.StartFrame < stillGroupStart) continue;
                    FindStillSpine<StoryStill.StoryStillSpineControllerMouth>(mouthKey.StoryStillOrderSubId)?.Apply(mouthKey);
                }
            // Spine has its own playback clock: authored transforms can hold at a
            // text boundary while idle eyes, mouths and ears continue animating.
            float elapsed = Mathf.Max(0f, stillPlaybackClock - previousStillClock);
            previousStillClock = stillPlaybackClock;
            SampleStillLipSync();
            foreach (var controller in stillControllers)
                if (controller is StoryStill.StoryStillSpineControllerEye eye && eye.isActiveAndEnabled)
                    eye.SampleIdle(stillPlaybackClock);
            foreach (var skeleton in stillSkeletons)
            {
                if (!skeleton.gameObject.activeInHierarchy) continue;
                skeleton.Update(elapsed);
                skeleton.LateUpdate();
            }
            SampleStillAlpha(track, eventFrame);
            if (!stillCamera)
            {
                stillCamera = new GameObject("Story Still Camera").AddComponent<Camera>();
                stillCamera.transform.SetParent(root.transform.Find("3D/StoryStillRoot"), false);
                stillCamera.cullingMask = 1 << StillLayer;
                stillCamera.enabled = false;
                stillCamera.orthographic = true;
                stillCamera.clearFlags = CameraClearFlags.SolidColor;
                stillCamera.backgroundColor = Color.black;
                stillCamera.allowHDR = false;
                stillCamera.allowMSAA = false;
            }
            int width = Mathf.Max(1, Camera.pixelWidth), height = Mathf.Max(1, Camera.pixelHeight);
            if (!stillTexture || stillTexture.width != width || stillTexture.height != height)
            {
                ReleaseStillTexture();
                stillTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                stillTexture.Create();
                stillRequest = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = stillTexture };
            }
            stillCamera.aspect = Camera.aspect;
            SampleStillCamera(track, frame, absolute, width, height);
            if (stillKey && stillKey.UseCommonParticle) SampleStillParticles();
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(stillCamera, stillRequest);
        }

        private T FindStillSpine<T>(string subId) where T : StoryStill.StoryStillSpineController
        {
            if (subId?.Length != 15) return null;
            foreach (var layer in stillPlayers)
            {
                var spines = layer?.Player?.Spines;
                if (spines == null) continue;
                foreach (var spine in spines)
                {
                    if (spine is T target && target.SkeletonDataAsset &&
                        string.CompareOrdinal(target.SkeletonDataAsset.name, 6, subId, 0, 15) == 0) return target;
                }
            }
            return null;
        }

        private readonly List<Material> stillAlphaMaterials = new List<Material>();
        private void SampleStillAlpha(StoryTimelineTypes.StoryTimelineStillTrackData track, int frame)
        {
            if (track?.StillCharaTrackArray != null)
                foreach (var slot in track.StillCharaTrackArray)
                {
                    var alphaTrack = slot?.AlphaTrackData;
                    if (alphaTrack?.Enable != true) continue;
                    var key = StoryTimelineActor.Latest<StoryTimelineStillCharaAlphaClipData>(alphaTrack.ClipList, frame);
                    if (!key || key.RefCharaTrackIndex < 0 || imageBlockStart + key.StartFrame < stillGroupStart) continue;
                    string prefix = $"still_{resources.Timeline.StoryId}_{key.RefCharaTrackIndex:00}";
                    foreach (var layer in stillPlayers)
                    {
                        if (layer?.Player == null || !layer.Player.name.StartsWith(prefix, System.StringComparison.Ordinal)) continue;
                        if (layer.AlphaKey == key) break;
                        layer.AlphaKey = key;
                        layer.AlphaStart = imageBlockStart + key.StartFrame;
                        layer.AlphaTargets.Clear();
                        var spines = layer.Player.Spines;
                        for (int index = 0; spines != null && index < spines.Count; index++)
                        {
                            var spine = spines[index];
                            if (!spine || !spine.SkeletonRenderer) continue;
                            string name = index.ToString() + spine.name;
                            var info = key.AlphaInfoList?.Find(entry => entry?.StillSpineName == name);
                            if (info?.IsEnable == true) layer.AlphaTargets.Add((spine.SkeletonRenderer, info));
                        }
                        break;
                    }
                }
            foreach (var layer in stillPlayers)
            {
                if (layer?.AlphaKey == null) continue;
                foreach (var target in layer.AlphaTargets)
                {
                    float alpha = target.info.At(imageBlockStart + frame - layer.AlphaStart, layer.AlphaKey.ClipLength);
                    target.renderer.GetSharedMaterials(stillAlphaMaterials);
                    for (int index = 0; index < stillAlphaMaterials.Count; index++)
                    {
                        var mat = stillAlphaMaterials[index];
                        if (!mat || !mat.HasProperty(StillColor)) continue;
                        target.renderer.GetPropertyBlock(stillParticleBlock, index);
                        var color = stillParticleBlock.HasColor(StillColor) ? stillParticleBlock.GetColor(StillColor) : mat.GetColor(StillColor);
                        if (color.a == alpha) continue;
                        color.a = alpha;
                        stillParticleBlock.SetColor(StillColor, color);
                        target.renderer.SetPropertyBlock(stillParticleBlock, index);
                    }
                }
            }
        }

        private void SampleStillGroupSkin(StoryTimelineTypes.StoryTimelineStillTrackData track, int frame)
        {
            var skinTrack = track?.StoryTimelineStillSkinTrackData;
            if (skinTrack?.Enable != true) return;
            var key = StoryTimelineActor.Latest<StoryTimelineStillSkinClipData>(skinTrack.ClipList, frame);
            if (!key || key == stillGroupSkinKey || key.StoryStillGroupId != stillGroup ||
                imageBlockStart + key.StartFrame < stillGroupStart || string.IsNullOrEmpty(key.SkinName)) return;
            stillGroupSkinKey = key;
            foreach (var controller in stillControllers)
                ApplyStillSkin(controller, key.SkinName);
        }

        private static void ApplyStillSkin(StoryStill.StoryStillSpineController controller, string name)
        {
            if (!controller.Skeleton) return;
            var skeleton = controller.Skeleton.Skeleton;
            var skin = skeleton?.Data.FindSkin(name);
            if (skin != null) skeleton.SetSkin(skin);
        }

        private void SampleStillCharaSkins(StoryTimelineTypes.StoryTimelineStillTrackData track, float frame)
        {
            if (track?.StillCharaTrackArray == null) return;
            foreach (var slot in track.StillCharaTrackArray)
            {
                var skinTrack = slot?.SkinTrackData;
                if (skinTrack?.Enable != true) continue;
                var key = StoryTimelineActor.Latest<StoryTimelineStillCharaSkinClipData>(skinTrack.ClipList, frame);
                if (!key || key.StoryStillGroupId != stillGroup || imageBlockStart + key.StartFrame < stillGroupStart ||
                    string.IsNullOrEmpty(key.SkinName) || (stillSkinKeys.TryGetValue(skinTrack, out var previous) && previous == key)) continue;
                stillSkinKeys[skinTrack] = key;
                foreach (var controller in stillControllers)
                {
                    if (controller.CharaId == key.CharaId) ApplyStillSkin(controller, key.SkinName);
                }
            }
        }

        private void SampleStillCamera(StoryTimelineTypes.StoryTimelineStillTrackData track, float frame, float absolute, int width, int height)
        {
            var cameraTrack = track?.StoryTimelineStillCameraTrackData;
            var key = cameraTrack?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineStillCameraClipData>(cameraTrack.ClipList, frame) : null;
            if (key && key != stillCameraKey && imageBlockStart + key.StartFrame >= stillGroupStart)
            {
                stillCameraKey = key;
                stillCameraStart = imageBlockStart + key.StartFrame;
            }
            bool legacy = resources.Timeline.IsLegacyFittingMode;
            float maxFov = legacy ? 4.3875f : 3.6f;
            float maxSize = StillMaxSize(legacy, width, height, stillCamera.aspect);
            var curves = stillCameraKey ? stillCameraKey.CameraAnimation : null;
            float seconds = Mathf.Max(0f, absolute - stillCameraStart) / StoryTimelinePlayback.FramesPerSecond;
            stillCamera.transform.localPosition = new Vector3(Evaluate(curves?.CurveX, seconds, 0f), Evaluate(curves?.CurveY, seconds, 0f), Evaluate(curves?.CurveZ, seconds, 0f));
            stillCamera.transform.localEulerAngles = new Vector3(Evaluate(curves?.CurveRotX, seconds, 0f), Evaluate(curves?.CurveRotY, seconds, 0f), Evaluate(curves?.CurveRotZ, seconds, 0f));
            stillCamera.orthographicSize = Mathf.Lerp(1f, maxSize, Mathf.InverseLerp(1f, maxFov, Evaluate(curves?.CurveFov, seconds, maxFov)));
        }

        private float StillMaxSize(bool legacy, int width, int height, float aspect)
        {
            if (!Landscape) return legacy ? 4.39f : 3.6f;
            if (width == 1560 && height == 960) return 4.8f;
            if (legacy) return aspect >= 16f/9f ? 7.8f / aspect : Mathf.Lerp(4.76f, 4.36f, Mathf.InverseLerp(4f/3f, 16f/9f, aspect));
            if (aspect > 21f/9f) return 7.8f / aspect;
            if (aspect > 19.5f/9f) return Mathf.Lerp(3.6f, 3.3428574f, Mathf.InverseLerp(19.5f/9f, 21f/9f, aspect));
            return Mathf.Lerp(4.8f, 3.6f, Mathf.InverseLerp(4f/3f, 16f/9f, aspect));
        }

        private void SampleStillLayers(StoryTimelineTypes.StoryTimelineStillTrackData track, float frame, float absolute)
        {
            var layers = track?.StillAnimationTrackArray;
            for (int index = 0; index < stillPlayers.Count; index++)
            {
                var player = stillPlayers[index];
                if (player == null) continue;
                var layer = layers != null && index < layers.Count ? layers[index] : null;
                var key = layer?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineStillAnimationClipData>(layer.ClipList, frame) : null;
                if (key && key != player.Key)
                {
                    player.Key = key;
                    player.Start = imageBlockStart + key.StartFrame;
                }
                if (!player.Key || player.Key.Animation == null) continue;
                var curves = player.Key.Animation;
                float seconds = Mathf.Max(0f, absolute - player.Start) / StoryTimelinePlayback.FramesPerSecond;
                player.Root.localPosition = new Vector3(Evaluate(curves.CurveX, seconds, 0f), Evaluate(curves.CurveY, seconds, 0f), Evaluate(curves.CurveZ, seconds, 0f));
                player.Root.localEulerAngles = new Vector3(Evaluate(curves.CurveRotX, seconds, 0f), Evaluate(curves.CurveRotY, seconds, 0f), Evaluate(curves.CurveRotZ, seconds, 0f));
                float alpha = Evaluate(curves.CurveParticleAlpha, seconds, 1f);
                if (player.Alpha == alpha) continue;
                player.Alpha = alpha;
                foreach (var particle in player.Particles)
                {
                    var materials = particle.sharedMaterials;
                    for (int slot = 0; slot < materials.Length; slot++)
                    {
                        var material = materials[slot];
                        if (!material || !material.HasProperty(StillColor)) continue;
                        particle.GetPropertyBlock(stillParticleBlock, slot);
                        var color = stillParticleBlock.HasColor(StillColor) ? stillParticleBlock.GetColor(StillColor) : material.GetColor(StillColor);
                        color.a = alpha;
                        stillParticleBlock.SetColor(StillColor, color);
                        particle.SetPropertyBlock(stillParticleBlock, slot);
                    }
                }
            }
        }
    }
}
