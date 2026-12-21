using UnityEngine;

namespace Gallop
{
    // JP CourseBaseParamInterp.Evaluate. The incoming key owns easing;
    // only type 5 reads its AnimationCurve, whose output may exceed [0, 1].
    public static class StoryRaceInterpolation
    {
        public static float Evaluate(float frame, float start, float end, int type, AnimationCurve curve)
        {
            if (type <= 0) return 0f;
            float span = end - start;
            if (span < 1e-6f) return 1f;
            float value = Mathf.Clamp01((frame - start) / span);
            const float halfPi = 1.5707964f;
            switch (type)
            {
                case 1: return value;
                case 2: return 1f - Mathf.Cos(value * halfPi);
                case 3: return Mathf.Sin(value * halfPi);
                case 4:
                    float twice = value + value;
                    return twice < 1f ? (1f - Mathf.Cos(twice * halfPi)) * .5f :
                        Mathf.Sin((twice - 1f) * halfPi) * .5f + .5f;
                case 5: return curve == null ? value : curve.Evaluate(value);
                default: return 0f;
            }
        }
    }
}
