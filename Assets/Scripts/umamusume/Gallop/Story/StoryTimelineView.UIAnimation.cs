using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private sealed class FlashSlot
        {
            internal string Path;
            internal StoryTimelineUIAnimationClipData Key;
            internal FlashActionPlayer Action;
            internal bool NonStop, Ended;
            internal int Start;
        }
        private readonly Dictionary<int, FlashSlot> uiAnimations = new Dictionary<int, FlashSlot>();
        private Camera uiFlashCamera;
        private RawImage uiFlashSurface;
        private RenderTexture uiFlashTexture;
        private Material uiFlashComposite;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest uiFlashRequest;

        internal static IEnumerable<string> UIAnimationPaths(StoryTimelineData timeline)
        {
            foreach (var block in timeline.BlockList)
                if (block.UIAnimationTrackList != null)
                    foreach (var track in block.UIAnimationTrackList)
                        if (track?.Enable == true && track.ClipList != null)
                            foreach (var key in track.ClipList.OfType<StoryTimelineUIAnimationClipData>())
                                if (key && key.IsEnableClip && !key.IsHide && !string.IsNullOrEmpty(key.FilePath))
                                    yield return key.FilePath.ToLowerInvariant();
        }

        private void UpdateUIAnimations(StoryTimelineTypes.StoryTimelineBlockData block, int frame)
        {
            if (block.UIAnimationTrackList != null)
                foreach (var track in block.UIAnimationTrackList)
                {
                    if (track?.Enable != true) continue;
                    var key = StoryTimelineActor.Latest<StoryTimelineUIAnimationClipData>(track.ClipList, frame);
                    if (!key) continue;
                    uiAnimations.TryGetValue(track.GroupIndex, out var slot);
                    if (slot?.Key == key) continue;
                    string path = key.FilePath?.ToLowerInvariant();
                    if (!key.IsHide && !string.IsNullOrEmpty(path) && (slot == null || slot.Path != path))
                    {
                        if (!uiFlashCamera)
                            CreateFlashSurface("Story UI Animation", 200, -3100f, out uiFlashCamera, out uiFlashSurface,
                                out uiFlashTexture, out uiFlashRequest, out uiFlashComposite);
                        if (slot != null)
                        {
                            slot.Action.gameObject.SetActive(false);
                            Object.Destroy(slot.Action.gameObject);
                        }
                        var instance = Object.Instantiate(resources.Load<GameObject>(path), uiFlashCamera.transform, false);
                        var action = instance.GetComponent<FlashActionPlayer>();
                        action.LoadFlashPlayer(name => resources.Load<GameObject>(name.ToLowerInvariant()));
                        FitFlash(instance, action.FlashPlayer, uiFlashCamera);
                        foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
                            renderer.sortingOrder += track.GroupIndex + 1;
                        var labels = action.FlashPlayer.Root.RootMotion.Parameter._labelParamList;
                        slot = new FlashSlot { Action = action, Path = path,
                            NonStop = labels.Any(item => item._name == "end") && !labels.Any(item => item._name == "in_end") };
                        uiAnimations[track.GroupIndex] = slot;
                    }
                    if (slot == null) continue;
                    slot.Key = key;
                    slot.Start = session.Playback.FrameCount - frame + key.StartFrame;
                    slot.Ended = false;
                    var flash = slot.Action.FlashPlayer;
                    var motion = flash.Root.RootMotion;
                    if (!key.IsHide || motion.Clock.LabelName != "end")
                    {
                        foreach (var child in flash.Root.Motions) child.Clock.Speed = key.MotionSpeed;
                        motion.Play(key.IsHide ? "out" : motion.Parameter._labelParamList[0]._name);
                    }
                }
            foreach (var slot in uiAnimations.Values)
            {
                if (slot.Ended || session.Playback.FrameCount < slot.Start + slot.Key.ClipLength || !(slot.Key.IsHide || slot.NonStop)) continue;
                slot.Action.FlashPlayer.Root.RootMotion.Play("end");
                slot.Ended = true;
            }
            if (uiFlashCamera)
            {
                foreach (var slot in uiAnimations.Values) slot.Action.FlashPlayer.Root.Evaluate(0f);
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(uiFlashCamera, uiFlashRequest);
            }
        }

        private void ReleaseUIAnimations()
        {
            uiAnimations.Clear();
            if (uiFlashCamera)
            {
                uiFlashCamera.gameObject.SetActive(false);
                Object.Destroy(uiFlashCamera.gameObject);
            }
            if (uiFlashSurface) Object.Destroy(uiFlashSurface.gameObject);
            if (uiFlashTexture)
            {
                uiFlashTexture.Release();
                Object.Destroy(uiFlashTexture);
            }
            if (uiFlashComposite) Object.Destroy(uiFlashComposite);
            uiFlashCamera = null;
            uiFlashSurface = null;
            uiFlashTexture = null;
            uiFlashComposite = null;
        }
    }
}
