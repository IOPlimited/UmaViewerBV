using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using ObjectTrack = Gallop.StoryTimelineTypes.StoryTimelineObjectControlTrackData;

namespace Gallop
{
    public sealed partial class StoryTimelineScene
    {
        private sealed class StoryObject
        {
            public bool PlayingSound;
            public bool Spotlight;
            public Renderer SpotlightRenderer;
            public GameObject Instance;
            public string Path;
            public ParticleSystem[] Particles;
            public (Renderer Renderer, int Order)[] Renderers;
            public StoryTimelineObjectControlClipData Clip;
        }

        private Camera worldEffectCamera, uiEffectCamera;
        private readonly StoryTimelineAudio objectAudio;
        private readonly Dictionary<int, StoryObject> objects = new Dictionary<int, StoryObject>();
        private readonly HashSet<StoryTimelineClipData> objectKeys = new HashSet<StoryTimelineClipData>();

        internal static string ObjectPath(ObjectTrack track, StoryTimelineObjectControlClipData clip)
        {
            int eventId = track.RefType == 0 ? track.EventStoryId : clip.EventStoryId;
            int scenarioId = track.RefType == 0 ? track.ScenarioId : clip.ScenarioId;
            int objectId = track.RefType == 0 ? track.ObjectId : clip.ObjectId;
            switch (track.Category)
            {
                case 0: return $"3d/effect/gachastory/pfb_eff_gacha_story_{objectId:D3}";
                case 1: return $"3d/effect/training/00_prologue/pfb_eff_tra_prologue_{objectId:D2}";
                case 2: return $"3d/effect/story/storyevent/{eventId:D2}/pfb_eff_storyevent_{eventId:D2}_{objectId:D3}";
                case 3: return $"3d/effect/charaemotion/pfb_eff_chr_emo_nosebleed_{objectId:D3}";
                case 4: return $"3d/effect/story/prologue/{scenarioId:D2}/pfb_eff_story_prologue_{scenarioId:D2}_{objectId:D3}";
                default: throw new NotSupportedException("Story object category: " + track.Category);
            }
        }

        internal static IEnumerable<(StoryTimelineObjectControlClipData Clip, string Path)> ObjectKeys(StoryTimelineData timeline)
        {
            foreach (var block in timeline.BlockList)
                foreach (var track in block.ObjectControlTrackList ?? Enumerable.Empty<ObjectTrack>())
                    if (track.Enable && track.ClipList != null)
                        foreach (var clip in track.ClipList.OfType<StoryTimelineObjectControlClipData>())
                            if (clip && clip.IsEnableClip && clip.IsShowObject)
                                yield return (clip, ObjectPath(ObjectHeadTrack(timeline, track), clip));
        }

        private static ObjectTrack ObjectHeadTrack(StoryTimelineData timeline,
            ObjectTrack track) =>
            timeline.BlockList[0].ObjectControlTrackList?.FirstOrDefault(head => head.GroupIndex == track.GroupIndex) ?? track;

        // A show key can outlive its block. Keep it until its matching hide key,
        // even when speed changes suppress both the effect and its sound.
        private readonly Dictionary<int, (ObjectTrack Head, StoryTimelineObjectControlClipData Clip)> speedEffects = new();
        private bool objectHighSpeed;

        private void SampleObjects(float frame, bool highSpeed)
        {
            bool restore = objectHighSpeed && !highSpeed;
            if (!objectHighSpeed && highSpeed)
                foreach (int group in speedEffects.Keys) DestroyObject(group);
            objectHighSpeed = highSpeed;
            foreach (var track in block.ObjectControlTrackList ?? Enumerable.Empty<ObjectTrack>())
            {
                if (!track.Enable || track.ClipList == null)
                    continue;
                // A seek samples just the current key. IsForceUpdate only refreshes
                // the object, whose per-frame update is empty. SE starts on key change.
                var clip = StoryTimelineActor.Latest<StoryTimelineObjectControlClipData>(track.ClipList, frame);
                if (!clip || !objectKeys.Add(clip)) continue;
                var head = ObjectHeadTrack(resources.Timeline, track);
                if (head.HideEventStoryEffectHighSpeed)
                {
                    if (clip.IsShowObject) speedEffects[track.GroupIndex] = (head, clip);
                    else speedEffects.Remove(track.GroupIndex);
                    if (highSpeed || restore) continue;
                }
                if (clip.IsShowObject) ShowObject(head, clip);
                else DestroyObject(track.GroupIndex);
            }
            // Process any hide key due this frame before restarting an effect or its SE.
            if (restore)
                foreach (var item in speedEffects.Values) ShowObject(item.Head, item.Clip);
        }

        private void ShowObject(ObjectTrack head, StoryTimelineObjectControlClipData clip)
        {
            Transform parent = root.transform;
            if (!clip.IsWorld)
            {
                if (clip.IsAttachChara || clip.IsAttachProp)
                {
                    var actor = actors.FirstOrDefault(item => item.CharacterId == clip.CharaId);
                    parent = clip.IsAttachProp ? actor?.PropAttachment(clip.AttachPropIdAndSubId, clip.PropAttachNode, clip.AttachNode) :
                        actor?.Model.GetComponentsInChildren<Transform>(true).FirstOrDefault(node => node.name == clip.AttachNode);
                    if (!parent)
                    {
                        DestroyObject(head.GroupIndex);
                        return;
                    }
                }
                else
                    parent = Camera.transform;
            }
            string path = ObjectPath(head, clip);
            if (!UmaViewerMain.Instance.AbList.ContainsKey(path)) return;
            if (!objects.TryGetValue(head.GroupIndex, out var state) || state.Path != path)
            {
                DestroyObject(head.GroupIndex);
                var instance = UnityEngine.Object.Instantiate(resources.Load<GameObject>(path), parent, false);
                state = new StoryObject { Instance = instance, Path = path };
                objects[head.GroupIndex] = state;
                state.Particles = instance.GetComponentsInChildren<ParticleSystem>(true)
                    .Where(particle => !particle.transform.parent ||
                        !particle.transform.parent.GetComponentInParent<ParticleSystem>()).ToArray();
                state.Renderers = instance.GetComponentsInChildren<Renderer>(true)
                    .Select(renderer => (renderer, renderer.sortingOrder)).ToArray();
                foreach (var particle in state.Particles)
                {
                    particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    particle.useAutoRandomSeed = false;
                    if (particle.randomSeed == 0)
                        particle.randomSeed = 1;
                }
            }
            if (state.PlayingSound) objectAudio.StopObjectSound(head.GroupIndex, state.Clip);
            var transform = state.Instance.transform;
            transform.SetParent(parent, false);
            transform.localPosition = clip.Position;
            transform.localRotation = Quaternion.Euler(clip.Rotation);
            transform.localScale = clip.Scale;
            // JP gives explicit overrides precedence over post-process exclusion and track UI.
            bool afterPost = !clip.IsOverrideLayer && clip.IsDrawEffectAfterPostProcess;
            bool ui = clip.IsOverrideLayer ? clip.OverrideLayerIndex == 1 : !afterPost && head.SetUILayer;
            int layer = afterPost ? PlaybackEffectCamera.WorldLayer : ui ? PlaybackEffectCamera.UiLayer : CharacterLayer;
            if (state.Instance.layer != layer || state.Clip == null)
                foreach (var node in state.Instance.GetComponentsInChildren<Transform>(true))
                    node.gameObject.layer = layer;
            int order = ui ? (clip.IsOverrideLayer ? clip.OverrideOrderInLayer : head.OrderInLayer) :
                !clip.IsOverrideLayer && !afterPost && clip.ShowParticleWithLayeredBg ? 0 : -1;
            foreach (var item in state.Renderers)
                item.Renderer.sortingOrder = order == -1 ? item.Order : order;
            state.Clip = clip;
            state.Spotlight = head.IsSpotLight;
            if (state.Spotlight)
            {
                ApplySpotlightColor(state);
                AimSpotlight(state);
            }
            state.PlayingSound = objectAudio?.PlayObjectSound(head, clip) == true;
            if (clip.IsNeedPlayPartilce)
                foreach (var particle in state.Particles)
                {
                    particle.Play(true);
                    particle.Pause(true);
                }
        }

        private readonly MaterialPropertyBlock spotlightColor = new();

        private void ApplySpotlightColor(StoryObject state)
        {
            // StoryTimelineSpotlight.SetPropertyColor uses the first renderer with a material.
            if (!state.SpotlightRenderer)
                state.SpotlightRenderer = state.Renderers.FirstOrDefault(item => item.Renderer.sharedMaterial).Renderer;
            var renderer = state.SpotlightRenderer;
            if (!renderer) return;
            renderer.GetPropertyBlock(spotlightColor);
            spotlightColor.SetColor("_Color", state.Clip.SpotlightColor);
            renderer.SetPropertyBlock(spotlightColor);
        }

        private void AimSpotlight(StoryObject state)
        {
            var key = state.Clip;
            if (!key.IsFollow || key.FollowCharaId < 1000 || key.FollowCharaId > 9999) return;
            // JP targets the visible model's HipBone, keeping the emitter at the authored origin.
            foreach (var actor in actors)
            {
                if (actor.CharacterId != key.FollowCharaId || !actor.Model.gameObject.activeInHierarchy) continue;
                var hip = actor.SpotlightHip;
                if (!hip) continue;
                Vector3 delta = key.Position - hip.position;
                var node = state.Instance.transform;
                Vector3 angles = node.localEulerAngles;
                angles.z = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90f;
                node.localEulerAngles = angles;
                return;
            }
        }

        internal void AdvanceObjects(float deltaTime)
        {
            if (deltaTime <= 0f)
                return;
            foreach (var pair in objects)
            {
                var state = pair.Value;
                if (state.Spotlight) AimSpotlight(state);
                if (state.Clip.IsNeedPlayPartilce)
                    foreach (var particle in state.Particles)
                        particle.Simulate(deltaTime, true, false, state.Clip.IsSimulate && state.Clip.IsSimulateFixedTimeStep);
                if (state.PlayingSound && state.Particles.Length > 0 && !state.Particles.Any(p => p.IsAlive(true)))
                {
                    objectAudio.StopObjectSound(pair.Key, state.Clip);
                    state.PlayingSound = false;
                }
            }
        }

        private void SampleObjectCameras()
        {
            if (objects.Count == 0 && !worldEffectCamera && !uiEffectCamera) return;
            bool world = false, ui = false;
            foreach (var state in objects.Values)
            {
                world |= state.Instance.layer == PlaybackEffectCamera.WorldLayer;
                ui |= state.Instance.layer == PlaybackEffectCamera.UiLayer;
            }
            PlaybackEffectCamera.Sample(Camera, ref worldEffectCamera, PlaybackEffectCamera.WorldLayer, world,
                false, "Story unprocessed effects", 0);
            PlaybackEffectCamera.Sample(Camera, ref uiEffectCamera, PlaybackEffectCamera.UiLayer, ui,
                true, "Story 3D UI effects", worldEffectCamera ? 1 : 0);
        }

        private void DestroyObject(int group)
        {
            if (!objects.TryGetValue(group, out var state))
                return;
            if (state.PlayingSound) objectAudio.StopObjectSound(group, state.Clip);
            state.Instance.SetActive(false);
            UnityEngine.Object.Destroy(state.Instance);
            objects.Remove(group);
        }

        private void DisposeObjects()
        {
            // The cameras are children of the scene camera and die with its root.
            if (worldEffectCamera) Camera.GetUniversalAdditionalCameraData().cameraStack.Remove(worldEffectCamera);
            if (uiEffectCamera) Camera.GetUniversalAdditionalCameraData().cameraStack.Remove(uiEffectCamera);
            foreach (int group in objects.Keys.ToArray())
                DestroyObject(group);
        }
    }
}
