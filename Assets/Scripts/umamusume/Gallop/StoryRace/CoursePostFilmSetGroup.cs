using System;
using UnityEngine;

namespace Gallop
{
    // Serialized JP Race/PostFilmSet/ast_postfilmset contract.
    public sealed class CoursePostFilmSetGroup : ScriptableObject
    {
        public PostFilmParamSet[] _filmGroup;

        // Matching SearchPostFilmSet 0x434D900: explicit race IDs take
        // precedence over climate; both searches run from the last group.
        internal PostFilmParamSet Select(int raceInstanceId, int season, int time, int weather, int subWeather = 0)
        {
            if (_filmGroup == null) throw new InvalidOperationException("PostFilmSet has no film group array.");
            if (raceInstanceId != -1)
                for (int i = _filmGroup.Length - 1; i >= 0; --i)
                    if (Array.IndexOf(_filmGroup[i]._timeData.RaceInstanceIdArray ?? Array.Empty<int>(), raceInstanceId) >= 0)
                        return _filmGroup[i];
            for (int i = _filmGroup.Length - 1; i >= 0; --i)
            {
                var at = _filmGroup[i]._timeData;
                if ((at._season & (1 << season)) != 0 && (at._time & (1 << time)) != 0 &&
                    (at._weather & (1 << (subWeather == 0 ? weather : subWeather))) != 0)
                    return _filmGroup[i];
            }
            return null;
        }

        [Serializable] public struct TimeData
        {
            public int _season, _time, _weather;
            public int[] RaceInstanceIdArray;
        }
        [Serializable] public sealed class PostFilmParamSet
        {
            public TimeData _timeData;
            public PostFilmParam[] _filmParam;
            public BloomParam _bloomParam;
            public DiffusionParam DiffusionParam;
            public DirectionalLightParam DirectionalLightParam;
            public CharacterParam CharacterParam;
        }
        [Serializable] public sealed class PostFilmParam
        {
            public int _blendMode;
            public Color[] _color;
        }
        [Serializable] public sealed class BloomParam
        {
            public bool _isEnable;
            public float _bloomThreshold, _bloomIntensity, _bloomBlurSize, _bloomDofWeight;
            public int BloomBlendMode;
        }
        [Serializable] public sealed class DiffusionParam
        {
            public bool IsEnable;
            public float DiffusionBlurSize, DiffusionBright, DiffusionThreshold, DiffusionSaturation, DiffusionContrast;
        }
        [Serializable] public sealed class DirectionalLightParam
        {
            public Vector3[] LocalAngleArray;
            public Color ShadowColor;
            public float ShadowIntensity;
        }
        [Serializable] public sealed class CharacterParam
        {
            public bool IsEnableRim;
            public float GlobalRimShadowRate;
            public Color RimColor;
            public float RimStep, RimFeather, RimSpecRate, RimHorizonOffset, RimVerticalOffset;
            public bool IsEnableRim2;
            public float GlobalRimShadowRate2;
            public Color RimColor2;
            public float RimStep2, RimFeather2, RimSpecRate2, RimHorizonOffset2, RimVerticalOffset2;
            public bool IsEnableToon;
            public Color ToonBrightColor, ToonDarkColor;
            public float NosePretenseThreshold;
            public int UseFaceDirectionalLight;
            public Vector3[] FaceDirectionalLightLocalAngleArray;
            public Color CharaColor;
        }
    }
}
