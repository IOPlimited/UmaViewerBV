using Gallop.Live.Cutt;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineCharaWindClipData : StoryTimelineClipData
    {
        public bool ForceWind;
        public CySpringWindParam WindParam = new CySpringWindParam();

        internal CySpringWindParam Evaluate(StoryTimelineCharaWindClipData next, float age, float duration, CySpringWindParam temporary)
        {
            if (!next || !next.ForceWind || Lerp <= 0)
                return WindParam;
            float amount = age / duration;
            if (Lerp == 3)
                amount = AnimationCurve.Evaluate(amount);
            else if (Lerp == 2)
                amount = LiveTimelineEasing.GetValue((LiveTimelineEasing.Type)EasingType, age, 0f, 1f, duration);
            CySpringWindParam.SetInterp(WindParam, next.WindParam, temporary, amount);
            return temporary;
        }
    }
}
