using UnityEngine;
using Key = Gallop.StoryRaceTypes.CourseCharacterFacialParamEffect;
using Sweat = Gallop.StoryRaceTypes.SweatParam;

namespace Gallop
{
    // Matching RaceEpisodeCameraEvent.UpdateCharacterFacialEffect 0x4309680.
    // These are sampled context values; component clocks and renderer ownership
    // belong to their consumers, not this producer.
    internal sealed class StoryRaceFacialEffectTrack
    {
        internal sealed class State
        {
            internal bool EnableSweat;
            internal bool[] IsShowSweat;
            internal readonly Sweat[] SweatParamArray = new Sweat[5];
            internal int CheekVisibleIndex, EyeHighlightType, TwinkleTimeComparisonType;
            internal float CheekWeight, TearWeight, EyeHighlightPlaySpeed;
            internal bool TearVisible, FaceShadowVisible;
            internal Color FaceShadowColor;
        }

        private readonly StoryRaceTrack<Key> track;
        private readonly State value = new State();

        internal StoryRaceFacialEffectTrack(EpisodeCourseEventTable table, int slot)
        {
            var groups = table.CharacterFacialEffectArray;
            var keys = slot >= 0 && slot < (groups?.Length ?? 0) ? groups[slot]?.EffectParamArray : null;
            track = new StoryRaceTrack<Key>(keys, key => key._startDistance);
            Reset();
        }

        internal int Count => track.Count;
        internal Key KeyAt(int index) => track.At(index);

        internal void Reset()
        {
            // CharacterParameter ctor allocates five SweatParameter structs;
            // SweatParameter.Reset: white, power/strength 1, threshold/offset 0.
            for (int i = 0; i < value.SweatParamArray.Length; ++i)
                value.SweatParamArray[i] = new Sweat { Color = Color.white, ColorPower = 1f, Strength = 1f };
        }

        // Returned storage is reused. Inactive sweat numeric slots retain their
        // context values, matching the native producer's IsShowSweat gates.
        internal State Sample(float frame) => SampleAt(track.LastIndex(frame), frame);

        // Restore the last submitted five-slot mask and values when seeking
        // into an interval where the model's sweat writer is disabled.
        internal State LastEnabledSweat(float frame)
        {
            for (int i = track.LastIndex(frame); i >= 0; --i)
            {
                var key = track.At(i);
                var next = track.At(i + 1);
                if (!key.EnableSweat || next?._startDistance == key._startDistance) continue;
                return SampleAt(i, Mathf.Min(frame, next?._startDistance ?? frame));
            }
            return null;
        }

        private State SampleAt(int index, float frame)
        {
            // Only the native context values use whole frames. Highlight and
            // shadow fade timers remain on the component clock.
            frame = Mathf.Floor(frame);
            var key = track.At(index);
            if (key == null) return null;
            var next = track.At(index + 1);
            value.EnableSweat = key.EnableSweat;
            value.IsShowSweat = key.IsShowSweat;
            int count = Mathf.Min(value.SweatParamArray.Length,
                Mathf.Min(key.IsShowSweat.Length, key.SweatParamArray.Length));
            float ratio = next == null ? 0f : StoryRaceInterpolation.Evaluate(frame,
                key._startDistance, next._startDistance, next.InterpolationType, next.InterpolationCurve);
            int blendCount = next == null || next.InterpolationType <= 0 ? 0 :
                Mathf.Min(count, Mathf.Min(next.IsShowSweat.Length, next.SweatParamArray.Length));
            for (int i = 0; i < count; ++i)
            {
                if (!key.IsShowSweat[i]) continue;
                var from = key.SweatParamArray[i];
                var to = i < blendCount && next.IsShowSweat[i] ? next.SweatParamArray[i] : from;
                var result = value.SweatParamArray[i];
                result.Color = Color.Lerp(from.Color, to.Color, ratio);
                result.ColorPower = Mathf.Lerp(from.ColorPower, to.ColorPower, ratio);
                result.Strength = Mathf.Lerp(from.Strength, to.Strength, ratio);
                result.Threshold = Mathf.Lerp(from.Threshold, to.Threshold, ratio);
                result.Offset = Vector3.Lerp(from.Offset, to.Offset, ratio);
            }
            float localFrame = frame - key._startDistance;
            value.CheekVisibleIndex = key.CheekVisibleIndex;
            value.CheekWeight = SimpleWeight(key.CheekInterpolation, localFrame);
            value.TearVisible = key.TearVisible;
            value.TearWeight = SimpleWeight(key.TearInterpolation, localFrame);
            value.EyeHighlightType = key.EyeHighlightType;
            value.EyeHighlightPlaySpeed = key.EyeHighlightPlaySpeed;
            value.TwinkleTimeComparisonType = key.TwinkleTimeComparisonType;
            value.FaceShadowVisible = key.FaceShadowVisible;
            value.FaceShadowColor = next != null && key.FaceShadowInterpolation._time > 0f ?
                Color.Lerp(key.FaceShadowColor, next.FaceShadowColor,
                    SimpleWeight(key.FaceShadowInterpolation, localFrame)) : key.FaceShadowColor;
            return value;
        }

        // InterpolationParamSimple.Evaluate has different rules from the
        // incoming-key interpolation: type 0/unknown is linear, and its local
        // start/duration are performance frames. The effect caller uses 1 when
        // duration <= 0, bypassing Evaluate entirely.
        internal static float SimpleWeight(StoryRaceTypes.InterpolationParamSimple param, float frame)
        {
            if (param._time <= 0f) return 1f;
            if (frame < param._startTime || Mathf.Approximately(param._time, 0f)) return 0f;
            if (frame > param._startTime + param._time) return 1f;
            float t = (frame - param._startTime) / param._time;
            const float halfPi = 1.5707964f;
            switch (param._type)
            {
                case 2: return 1f - Mathf.Cos(t * halfPi);
                case 3: return Mathf.Sin(t * halfPi);
                case 4:
                    float twice = t + t;
                    return twice < 1f ? (1f - Mathf.Cos(twice * halfPi)) * .5f :
                        Mathf.Sin((twice - 1f) * halfPi) * .5f + .5f;
                default: return t;
            }
        }
    }
}
