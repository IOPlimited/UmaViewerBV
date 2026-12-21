using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private readonly HashSet<StoryTimelineClipData> faceEffectKeys = new HashSet<StoryTimelineClipData>();
        private readonly List<UmaDatabaseEntry> faceEffectLoads = new List<UmaDatabaseEntry>();
        private StoryTimelineCharaFaceEffectClipData cheek;
        private int cheekType;
        private float cheekWeight, cheekStartWeight;

        private int tearyAction, twinkleAction;
        private bool resumeTeary, tearVisible;
        private float tearOpacity;
        private Renderer leftTear, rightTear;
        private int mangaAction = -1;
        private Live.LiveFaceShadowController shadow;

        internal static IEnumerable<StoryTimelineCharaFaceEffectClipData> FaceEffects(StoryTimelineTypes.StoryTimelineCharaTrackData track)
        {
            var sequences = new[] { track.StoryTimelineCharaFaceEffect1TrackData, track.StoryTimelineCharaFaceEffect2TrackData,
                track.StoryTimelineCharaFaceEffect3TrackData, track.StoryTimelineCharaFaceEffect4TrackData, track.StoryTimelineCharaFaceEffect5TrackData };
            return sequences.Where(sequence => sequence?.Enable == true && sequence.ClipList != null)
                .SelectMany(sequence => sequence.ClipList).OfType<StoryTimelineCharaFaceEffectClipData>()
                .Where(value => value && value.IsEnableClip);
        }

        private void SampleFaceEffects(float frame)
        {
            foreach (var clip in FaceEffects(track).Where(value => value.StartFrame <= frame).OrderBy(value => value.StartFrame))
            {
                if (!faceEffectKeys.Add(clip)) continue;
                var omit = Model.Head.GetComponent<AssetHolder>()?.Get<CharaHeadModelOmitSetting>("omit_setting");
                if (omit && (clip.EffectType switch
                {
                    1 => omit.IsCheek,
                    2 or 3 => omit.IsEyeHighlightAnimation,
                    4 => omit.IsTearModel,
                    5 => omit.IsSweat,
                    6 => omit.IsMangame,
                    7 => omit.IsShade,
                    8 => omit.IsTearAnimation,
                    _ => false
                })) continue;
                if (clip.EffectType == 1)
                {
                    cheekStartWeight = clip.Action > 0 && cheekType != clip.Action ? 0f : cheekWeight;
                    if (clip.Action > 0) cheekType = clip.Action;
                    cheek = clip;
                    continue;
                }
                if (clip.EffectType == 2 || clip.EffectType == 3)
                {
                    SetHighlight(clip);
                    continue;
                }
                if (clip.EffectType == 4)
                {
                    if (!leftTear && Model.StaticTear_L && Model.StaticTear_R)
                    {
                        leftTear = Model.StaticTear_L.GetComponent<Renderer>();
                        rightTear = Model.StaticTear_R.GetComponent<Renderer>();
                    }
                    tearVisible = clip.Action > 0;
                    continue;
                }
                if (clip.EffectType == 6)
                {
                    if (mangaAction == clip.Action) continue;
                    mangaAction = clip.Action;
                    if (mangaAction >= 0)
                    {
                        // Stop the two in-flight eye transitions until the next eye key.
                        heldEye = previousEye;
                        faceStates.Remove(2);
                        faceStates.Remove(3);
                    }
                    Model.FaceDrivenKeyTarget.SetStoryMangame(mangaAction);
                    continue;
                }
                if (clip.EffectType == 7)
                {
                    shadow ??= new Live.LiveFaceShadowController(Model);
                    shadow.SetVisible(clip.Action == 1, clip.IsImmediate);
                    continue;
                }
                if (clip.EffectType == 8)
                {
                    // JP PlayFacialEffectTearDrop: two slots per resource, pattern 0 addresses both.
                    for (int side = 0; side < 2; side++)
                    {
                        if (clip.Pattern != 0 && clip.Pattern != side + 1) continue;
                        int slot = clip.ResourceId * 2 + side;
                        if ((uint)slot >= Model.TearControllers.Count) continue;
                        Model.TearControllers[slot].SetStoryDrop(clip.ResourceId, side, clip.Action != 0, clip.Alpha, clip.Speed);
                    }
                    continue;
                }
                if (clip.EffectType != 5) continue;
                GameObject prefab = null;
                if (clip.Action > 0)
                    UmaAssetManager.LoadTracked(faceEffectLoads,
                        () => prefab = Model.PrepareStorySweat(clip.ResourceId, RenderLayer));
                if (clip.Action > 0 && !prefab) continue;
                var sweat = Model.LiveSweat;
                if (sweat == null) continue;
                int target = clip.Action > 0 ? clip.Action - 1 : ~clip.Action;
                for (int index = 0; index < 5; index++)
                    if (clip.Action == 0 || clip.Action == 100 || target == index)
                    {
                        if (prefab) sweat.ReplaceStoryModel(index, prefab, RenderLayer);
                        sweat.ApplyCutInLocator(index, clip.Action > 0, Vector3.zero, Color.white, fadeAlpha, 1f, 0f);
                    }
            }
            if (cheek)
            {
                float progress = cheek.IsImmediate || cheek.FadeFrame <= 0 ? 1f :
                    Mathf.Clamp01((frame - cheek.StartFrame) / cheek.FadeFrame);
                if (cheek.FadeCurve == 1) progress = 1f - Mathf.Cos(progress * Mathf.PI * .5f);
                else if (cheek.FadeCurve == 2) progress = Mathf.Sin(progress * Mathf.PI * .5f);
                else if (cheek.FadeCurve == 3) progress = .5f - .5f * Mathf.Cos(progress * Mathf.PI);
                cheekWeight = Mathf.Lerp(cheekStartWeight, cheek.Action > 0 ? 1f : 0f, progress);
                Model.FaceDrivenKeyTarget.SetStoryCheek(cheekType, cheekWeight);
                if (progress >= 1f) cheek = null;
            }
        }

        private void SetHighlight(StoryTimelineCharaFaceEffectClipData clip)
        {
            var highlight = Model.LiveEyeHighlight;
            if (highlight == null) return;
            bool twinkle = clip.EffectType == 3;
            ref int action = ref (twinkle ? ref twinkleAction : ref tearyAction);
            if (action == clip.Action) return;
            action = clip.Action;
            if (action == 0)
            {
                if (!twinkle) resumeTeary = false;
                if (highlight.State == (twinkle ? 2 : 1)) highlight.Stop();
                return;
            }
            resumeTeary = twinkle && highlight.State == 1;
            highlight.ComparisonType = (Gallop.Model.Component.EyeHighlightController.TimeComparisonType)clip.TwinkleTimeComparisonType;
            highlight.Play(twinkle ? 2 : 1, clip.IsImmediate);
        }

        private void UpdateEyeEffects(float delta)
        {
            var highlight = Model.LiveEyeHighlight;
            if (highlight != null)
            {
                highlight.PupilScale = previousEye && !previousEye.IsPupli ? 0f : 1f;
                highlight.SampleWithoutLocator(delta);
                if (resumeTeary && highlight.State == 0)
                {
                    resumeTeary = false;
                    highlight.Play(1, true);
                }
            }
            if (mangaAction >= 0) Model.FaceDrivenKeyTarget.ChangeMorphEye();
            shadow?.Advance(delta);
            shadow?.Apply(fadeBlock);
            foreach (var tear in Model.TearControllers)
                tear.SampleStoryDrop(delta, Model.LiveEyeBlink?.IsBlinking == true);
            if (!leftTear || !rightTear) return;
            tearOpacity = Mathf.MoveTowards(tearOpacity, tearVisible ? 1f : 0f, delta / .2f);
            StoryRaceFacialEffectController.ApplyTear(leftTear, tearVisible || tearOpacity > 0f, tearOpacity, fadeBlock);
            StoryRaceFacialEffectController.ApplyTear(rightTear, tearVisible || tearOpacity > 0f, tearOpacity, fadeBlock);
        }

        private void ResetFaceEffects()
        {
            if (cheekType != 0) Model.FaceDrivenKeyTarget.SetStoryCheek(0, 0f);
            cheek = null;
            cheekType = 0;
            cheekWeight = cheekStartWeight = 0f;
            Model.ReleaseLiveSweat();
            if (mangaAction >= 0) Model.FaceDrivenKeyTarget.SetStoryMangame(-1);
            mangaAction = -1;
            shadow?.SetVisible(false, true);
            shadow?.Apply(fadeBlock);
            shadow = null;
            foreach (var tear in Model.TearControllers) tear.ResetStoryDrop();
            Model.LiveEyeHighlight?.SampleWithoutLocator(0, reset: true);
            tearyAction = twinkleAction = 0;
            resumeTeary = tearVisible = false;
            tearOpacity = 0f;
            if (leftTear) leftTear.gameObject.SetActive(false);
            if (rightTear) rightTear.gameObject.SetActive(false);
            leftTear = rightTear = null;
        }
    }
}
