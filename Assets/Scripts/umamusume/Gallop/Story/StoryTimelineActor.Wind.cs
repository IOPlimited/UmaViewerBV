using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private readonly List<(StoryTimelineCharaWindClipData Clip, int Start)> windKeys = new List<(StoryTimelineCharaWindClipData, int)>();
        private readonly CySpringWindParam interpolatedWind = new CySpringWindParam();
        private StoryTimelineCharaWindClipData windKey;
        private int windBlockStart;

        private void InitializeWind()
        {
            int start = 0;
            foreach (var block in resources.Timeline.BlockList)
            {
                var actorTrack = block.RuntimeCharacterTracks.FirstOrDefault(value => value.GroupIndex == GroupIndex);
                var wind = actorTrack?.StoryTimelineCharaWindTrackData;
                if (actorTrack?.Enable == true && wind?.Enable == true && wind.ClipList != null)
                    foreach (var clip in wind.ClipList.OfType<StoryTimelineCharaWindClipData>().Where(value => value && value.IsEnableClip).OrderBy(value => value.StartFrame))
                        windKeys.Add((clip, start + clip.StartFrame));
                start += block.BlockLength;
            }
        }

        private void SampleWind(float frame)
        {
            var sequence = track?.StoryTimelineCharaWindTrackData;
            var latest = track?.Enable == true && sequence?.Enable == true
                ? Latest<StoryTimelineCharaWindClipData>(sequence.ClipList, frame) : null;
            if (latest)
                windKey = latest;
            if (!windKey || !windKey.ForceWind)
                return;
            int index = windKeys.FindIndex(value => value.Clip == windKey);
            var current = windKeys[index];
            var next = index + 1 < windKeys.Count ? windKeys[index + 1] : default;
            Model.SetLiveWind(true, windKey.Evaluate(next.Clip, windBlockStart + frame - current.Start,
                next.Start - current.Start, interpolatedWind));
        }

        private void ApplyMotionWind(int layer, float weight)
        {
            // JP OnPlayBaseMotion reconstructs Race (1) / Story (2) cloth
            // before applying the motion wind, including motion blends.
            if (Model.UsesStoryCloth && Model.LiveClothAssets != null)
                for (int port = 0; port <= 2; port += 2)
                {
                    var input = inputs[layer, port];
                    string name = port == 2 && input?.Data is StoryTimelineCharaMotionClipData body ? body.MixMotionName : input?.Data.MotionName;
                    int category = resolver.MotionClothCategory(name);
                    if (category >= 0 && (int)Model.LiveClothAssets.ClothCategory != category)
                        Model.ReconstructLiveCySpring(category);
                }
            var spring = Model.LiveCySpringController;
            if (!spring || windKey && windKey.ForceWind)
                return;
            float current = Mathf.Max(MotionWindRate(inputs[layer, 0], false), MotionWindRate(inputs[layer, 2], true));
            float previous = Mathf.Max(MotionWindRate(inputs[layer, 1], false), MotionWindRate(inputs[layer, 3], true));
            float rate = (1f - weight) * previous + current * weight;
            spring.SetHasWindAll(rate > 0f);
            spring.SetEnableCySpringDummyWind(rate > 0f, (turnPosition ? turnPosition.localRotation : Quaternion.identity) * Vector3.forward);
            spring.WindPowerRate = rate;
            for (int part = 0; part < 3; part++)
                spring.WindPowerScaleArrayRate[part] = rate;
        }

        private float MotionWindRate(MotionInput input, bool mixed)
        {
            if (input == null)
                return 0f;
            string name = mixed && input.Data is StoryTimelineCharaMotionClipData body ? body.MixMotionName : input.Data.MotionName;
            return resolver.WindPowerRate(name);
        }
    }
}
