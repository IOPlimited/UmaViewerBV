using UnityEngine;
using Comparison = Gallop.Model.Component.EyeHighlightController.TimeComparisonType;

namespace Gallop
{
    // RaceModelController.SetFaceFromContext and FaceShadowController.
    internal sealed class StoryRaceFacialEffectController
    {
        private readonly StoryRaceFacialEffectTrack track;
        private readonly Live.LiveMiniCheekRuntime cheek;
        private readonly Live.LiveEyeHighlightController highlight;
        private Live.LiveSweatRuntime sweat;
        private readonly Renderer leftTear, rightTear;
        private bool showTears;
        private float tearAlpha;
        private readonly int frameRate;
        private readonly Live.LiveFaceShadowController shadow;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        internal StoryRaceFacialEffectController(EpisodeCourseEventTable table, int slot, UmaContainerCharacter model)
        {
            track = new StoryRaceFacialEffectTrack(table, slot);
            frameRate = table.framePerSec;
            if (track.Count == 0) return;
            highlight = model.LiveEyeHighlight;
            if (model.StaticTear_L && model.StaticTear_R)
            {
                leftTear = model.StaticTear_L.GetComponent<Renderer>();
                rightTear = model.StaticTear_R.GetComponent<Renderer>();
            }
            var controls = model.FaceDrivenKeyTarget?.DrivenKeyLocator;
            // MergeModel reparents the head meshes to the actor root.
            var blush = model.transform.Find("M_Cheek");
            if (blush && controls && model.CheekTex_0 && model.CheekTex_1)
            {
                // Reuse the shared CheekController writer on the cheek mesh
                // alone. SetFaceFromContext supplies the rate, not the locator.
                var holder = new Live.LiveRendererHolder();
                holder.OnInitialize(blush);
                cheek = new Live.LiveMiniCheekRuntime(controls, drivenKeyControl: false);
                cheek.Initialize(holder, blush.gameObject, model.CheekTex_0, model.CheekTex_1);
            }
            shadow = new Live.LiveFaceShadowController(model);
        }

        internal void BindSweat(UmaContainerCharacter model, StoryRaceResources resources)
        {
            if (!model.HeadBone || !model.Head) return;
            for (int i = 0; i < track.Count; ++i)
            {
                var key = track.KeyAt(i);
                if (!key.EnableSweat || !System.Array.Exists(key.IsShowSweat, shown => shown)) continue;
                if (model.LiveSweat == null)
                    resources.LoadTracked(() => model.InstallCutInSweat(model.gameObject.layer));
                sweat = model.LiveSweat;
                return;
            }
        }

        private void ApplySweat(StoryRaceFacialEffectTrack.State state)
        {
            for (int i = 0; i < 5; ++i)
            {
                bool shown = state != null && i < state.IsShowSweat.Length && state.IsShowSweat[i];
                if (!shown)
                {
                    if (sweat.Model(i).activeSelf) sweat.Model(i).SetActive(false);
                    continue;
                }
                var part = state.SweatParamArray[i];
                sweat.ApplyCutInLocator(i, true, part.Offset, part.Color, part.ColorPower, part.Strength, part.Threshold);
            }
        }

        internal void Sample(float previousFrame, float frame, bool seek)
        {
            if (track.Count == 0) return;
            bool rebuild = seek || previousFrame < 0f || frame < previousFrame;
            if (rebuild)
            {
                track.Reset();
                highlight?.SampleWithoutLocator(0f, reset: true);
                shadow.SetVisible(false, true);
                shadow.Color = Color.white;
                // Rebuild the last visibility edge, not the last color key.
                for (int i = 0; i < track.Count; ++i)
                {
                    var key = track.KeyAt(i);
                    if (key._startDistance > frame) break;
                    float end = i + 1 < track.Count ? track.KeyAt(i + 1)._startDistance : float.PositiveInfinity;
                    if (end == key._startDistance) continue;
                    if (highlight != null)
                    {
                        PlayHighlight(key.EyeHighlightType, key.EyeHighlightPlaySpeed, key.TwinkleTimeComparisonType);
                        highlight.SampleWithoutLocator((Mathf.Min(end, frame) - key._startDistance) / frameRate,
                            restoreHeld: true);
                    }
                    shadow.SetVisible(key.FaceShadowVisible, age: (frame - key._startDistance) / frameRate);
                    if (key.FaceShadowVisible) shadow.Color = key.FaceShadowColor;
                }
            }
            var current = track.Sample(frame);
            // RaceModelController.OnInitEnd disables TearController's own fade.
            showTears = current?.TearVisible == true;
            if (showTears) tearAlpha = current.TearWeight;
            if (cheek != null)
            {
                int index = current?.CheekVisibleIndex ?? 0;
                cheek.SetVisible(index > 0, Mathf.Max(0, index - 1));
                if (index > 0) cheek.SetCheekRate(current.CheekWeight);
            }
            if (current == null)
            {
                if (sweat != null && rebuild) ApplySweat(null);
                return;
            }
            if (!rebuild && highlight != null)
                PlayHighlight(current.EyeHighlightType, current.EyeHighlightPlaySpeed, current.TwinkleTimeComparisonType);
            shadow.SetVisible(current.FaceShadowVisible);
            if (current.FaceShadowVisible) shadow.Color = current.FaceShadowColor;
            // A disabled group keeps the last visible slots. Restore it last
            // because the track reuses its sampled state.
            if (sweat != null)
            {
                if (current.EnableSweat) ApplySweat(current);
                else if (rebuild) ApplySweat(track.LastEnabledSweat(frame));
            }
        }

        private void PlayHighlight(int type, float speed, int comparison)
        {
            highlight.ComparisonType = (Comparison)comparison;
            highlight.Play(type, speed: speed);
        }

        // AlterLateUpdatePost uses Time.deltaTime or zero while paused.
        internal void Advance(float delta)
        {
            shadow?.Advance(delta);
            highlight?.SampleWithoutLocator(delta);
        }

        internal void Apply()
        {
            if (leftTear && rightTear)
            {
                ApplyTear(leftTear, showTears, tearAlpha, block);
                ApplyTear(rightTear, showTears, tearAlpha, block);
            }
            shadow?.Apply(block);
        }

        internal static void ApplyTear(Renderer renderer, bool showTears, float tearAlpha, MaterialPropertyBlock block)
        {
            if (renderer.gameObject.activeSelf != showTears) renderer.gameObject.SetActive(showTears);
            if (!showTears) return;
            renderer.GetPropertyBlock(block);
            block.SetVector("_TexScrollParam", new Vector4(0f, 0f, 0f, tearAlpha));
            renderer.SetPropertyBlock(block);
        }
    }
}
