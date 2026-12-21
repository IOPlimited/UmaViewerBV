using System;
using UnityEngine;

namespace Gallop
{
    public sealed class CourseWeatherData : ScriptableObject
    {
        internal const string Path = "race/weatherdata/ast_weatherdata";

        [Serializable]
        public sealed class WeatherParam
        {
            public Vector3 EulerMin, EulerMax;
        }

        public WeatherParam RainParamPortrait, RainParamLandscape, SnowParamPortrait, SnowParamLandscape;

        internal Quaternion LotteryEuler(int weather, bool landscape, int seed)
        {
            var param = weather switch
            {
                3 => landscape ? RainParamLandscape : RainParamPortrait,
                4 => landscape ? SnowParamLandscape : SnowParamPortrait,
                _ => throw new ArgumentOutOfRangeException(nameof(weather))
            };
            if (param == null) throw new InvalidOperationException($"Missing weather parameters: {Path} ({weather})");
            var random = new System.Random(seed);
            float Axis(float min, float max) => min + random.Next(0, (int)((max - min) * 1000f)) * .001f;
            var lo = param.EulerMin;
            var hi = param.EulerMax;
            return Quaternion.Euler(Axis(lo.x, hi.x), Axis(lo.y, hi.y), Axis(lo.z, hi.z));
        }
    }
}
