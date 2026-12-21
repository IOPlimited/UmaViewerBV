using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private readonly List<(StoryTimelineCharaEnvClipData Clip, int Start)> lightingKeys =
            new List<(StoryTimelineCharaEnvClipData, int)>();
        private StoryTimelineTypes.TimelineKeyCharacterColorData lightingColor;
        private readonly StoryTimelineTypes.DirectionalLightParam lightingDirection = new StoryTimelineTypes.DirectionalLightParam();

        private void InitializeLighting()
        {
            int start = 0;
            foreach (var block in resources.Timeline.BlockList)
            {
                var actor = block.RuntimeCharacterTracks.FirstOrDefault(value => value.GroupIndex == GroupIndex);
                var sequence = actor?.StoryTimelineCharacterEnvTrackData;
                if (actor?.Enable == true && sequence?.Enable == true && sequence.ClipList != null)
                    foreach (var clip in sequence.ClipList.OfType<StoryTimelineCharaEnvClipData>()
                        .Where(value => value && value.IsEnableClip).OrderBy(value => value.StartFrame))
                        lightingKeys.Add((clip, start + clip.StartFrame));
                start += block.BlockLength;
            }
        }

        internal void UpdateLighting(float frame)
        {
            float absoluteFrame = windBlockStart + frame;
            int index = lightingKeys.FindLastIndex(value => value.Start <= absoluteFrame);
            var current = index >= 0 ? lightingKeys[index] : default;
            // ChangeEnvProcess copies the new background into every actor.
            // A held, non-interpolating key from before that point must not reapply.
            if (current.Clip && current.Start < scene.LightingEnvironmentStart && current.Clip.Lerp != 1)
                current = default;
            bool changed = current.Clip != previousEnvironment;
            if (changed)
            {
                previousEnvironment = current.Clip;
                // A private copy keeps interpolation from changing the loaded Timeline asset.
                lightingColor = current.Clip && current.Clip.CharacterColorData != null
                    ? JsonUtility.FromJson<StoryTimelineTypes.TimelineKeyCharacterColorData>(JsonUtility.ToJson(current.Clip.CharacterColorData)) : null;
            }
            var next = index + 1 < lightingKeys.Count ? lightingKeys[index + 1] : default;
            // JP StoryTimelineCharaEnvClipData.UpdateClipData 0x53b22d0
            // interpolates only Lerp == 1, using absolute key start frames.
            bool interpolate = current.Clip && current.Clip.IsControl && current.Clip.Lerp == 1 && next.Clip;
            if (interpolate)
            {
                float amount = Mathf.Clamp01((absoluteFrame - current.Start) / (next.Start - current.Start));
                LerpLighting(current.Clip.CharacterColorData, next.Clip.CharacterColorData, lightingColor, amount);
                var a = current.Clip.DirectionalLightParam;
                var b = next.Clip.DirectionalLightParam;
                lightingDirection.LightProbeColor = Color.Lerp(a.LightProbeColor, b.LightProbeColor, amount);
                lightingDirection.LightProbeShadowColor = Color.Lerp(a.LightProbeShadowColor, b.LightProbeShadowColor, amount);
                lightingDirection.LightRotation = Vector3.Lerp(a.LightRotation, b.LightRotation, amount);
            }
            // StartClipData owns the override until another key or background arrives;
            // an empty track at the next block boundary does not restore default light.
            if (changed || interpolate || lightingRevision != scene.LightingRevision)
                scene.ApplyLighting(this, current.Clip, interpolate ? lightingColor : null,
                    interpolate ? lightingDirection : null);
            lightingRevision = scene.LightingRevision;
        }

        internal static void LerpLighting(StoryTimelineTypes.TimelineKeyCharacterColorData a,
            StoryTimelineTypes.TimelineKeyCharacterColorData b,
            StoryTimelineTypes.TimelineKeyCharacterColorData result, float amount)
        {
            if (a == null || b == null || result == null) return;
            if (a.LightDir != null && b.LightDir != null)
                result.LightDir._value = Vector3.Lerp(a.LightDir._value, b.LightDir._value, amount);
            if (a.RimColor != null && b.RimColor != null)
                result.RimColor._value = Color.Lerp(a.RimColor._value, b.RimColor._value, amount);
            if (a.RimStep != null && b.RimStep != null)
                result.RimStep._value = Mathf.Lerp(a.RimStep._value, b.RimStep._value, amount);
            if (a.RimFeather != null && b.RimFeather != null)
                result.RimFeather._value = Mathf.Lerp(a.RimFeather._value, b.RimFeather._value, amount);
            if (a.RimSpecRate != null && b.RimSpecRate != null)
                result.RimSpecRate._value = Mathf.Lerp(a.RimSpecRate._value, b.RimSpecRate._value, amount);
            if (a.GlobalRimShadowRate != null && b.GlobalRimShadowRate != null)
                result.GlobalRimShadowRate._value = Mathf.Lerp(a.GlobalRimShadowRate._value, b.GlobalRimShadowRate._value, amount);
            if (a.RimHorizonOffset != null && b.RimHorizonOffset != null)
                result.RimHorizonOffset._value = Mathf.Lerp(a.RimHorizonOffset._value, b.RimHorizonOffset._value, amount);
            if (a.RimVerticalOffset != null && b.RimVerticalOffset != null)
                result.RimVerticalOffset._value = Mathf.Lerp(a.RimVerticalOffset._value, b.RimVerticalOffset._value, amount);
            if (a.RimHorizonOffset2 != null && b.RimHorizonOffset2 != null)
                result.RimHorizonOffset2._value = Mathf.Lerp(a.RimHorizonOffset2._value, b.RimHorizonOffset2._value, amount);
            if (a.RimVerticalOffset2 != null && b.RimVerticalOffset2 != null)
                result.RimVerticalOffset2._value = Mathf.Lerp(a.RimVerticalOffset2._value, b.RimVerticalOffset2._value, amount);
            if (a.RimColor2 != null && b.RimColor2 != null)
                result.RimColor2._value = Color.Lerp(a.RimColor2._value, b.RimColor2._value, amount);
            if (a.RimStep2 != null && b.RimStep2 != null)
                result.RimStep2._value = Mathf.Lerp(a.RimStep2._value, b.RimStep2._value, amount);
            if (a.RimFeather2 != null && b.RimFeather2 != null)
                result.RimFeather2._value = Mathf.Lerp(a.RimFeather2._value, b.RimFeather2._value, amount);
            if (a.RimSpecRate2 != null && b.RimSpecRate2 != null)
                result.RimSpecRate2._value = Mathf.Lerp(a.RimSpecRate2._value, b.RimSpecRate2._value, amount);
            if (a.GlobalRimShadowRate2 != null && b.GlobalRimShadowRate2 != null)
                result.GlobalRimShadowRate2._value = Mathf.Lerp(a.GlobalRimShadowRate2._value, b.GlobalRimShadowRate2._value, amount);
            if (a.CharaColor != null && b.CharaColor != null)
                result.CharaColor._value = Color.Lerp(a.CharaColor._value, b.CharaColor._value, amount);
            if (a.ColorPower != null && b.ColorPower != null)
                result.ColorPower._value = Mathf.Lerp(a.ColorPower._value, b.ColorPower._value, amount);
            if (a.ToonDarkColor != null && b.ToonDarkColor != null)
                result.ToonDarkColor._value = Color.Lerp(a.ToonDarkColor._value, b.ToonDarkColor._value, amount);
            if (a.ToonBrightColor != null && b.ToonBrightColor != null)
                result.ToonBrightColor._value = Color.Lerp(a.ToonBrightColor._value, b.ToonBrightColor._value, amount);
            if (a.VertexColorToonPower != null && b.VertexColorToonPower != null)
                result.VertexColorToonPower._value = Mathf.Lerp(a.VertexColorToonPower._value, b.VertexColorToonPower._value, amount);
            if (a.OutlineWidthPower != null && b.OutlineWidthPower != null)
                result.OutlineWidthPower._value = Mathf.Lerp(a.OutlineWidthPower._value, b.OutlineWidthPower._value, amount);
            if (a.CharacterShadowColor != null && b.CharacterShadowColor != null)
                result.CharacterShadowColor._value = Color.Lerp(a.CharacterShadowColor._value, b.CharacterShadowColor._value, amount);
            if (a.OutlineColor != null && b.OutlineColor != null)
                result.OutlineColor._value = Color.Lerp(a.OutlineColor._value, b.OutlineColor._value, amount);
        }
    }
}
