using UnityEngine;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateCharacterColor (matching RVA 0x4307C90).
    // This samples the context, leaving model caches and material ownership to
    // the shared consumers. Inactive numeric fields are intentionally not a
    // model reset: native Rim/Outline writes are gated separately.
    internal sealed class StoryRaceCharacterColorTrack
    {
        private readonly StoryRaceTrack<StoryRaceTypes.CourseCharacterColorParam> track;
        private readonly StoryRaceTypes.CourseCharacterColorParam value = new StoryRaceTypes.CourseCharacterColorParam();

        internal StoryRaceCharacterColorTrack(EpisodeCourseEventTable table, int slot)
        {
            var groups = table.characterColorParam;
            var keys = slot >= 0 && slot < (groups?.Length ?? 0) ? groups[slot]?.colorParam : null;
            track = new StoryRaceTrack<StoryRaceTypes.CourseCharacterColorParam>(keys, key => key._startDistance);
        }

        internal int Count => track.Count;
        internal StoryRaceTypes.CourseCharacterColorParam KeyAt(int index) => track.At(index);

        // Returned storage is owned by this track and is reused next sample.
        // Null means no authored key; callers must retain their native caches.
        internal StoryRaceTypes.CourseCharacterColorParam Sample(float frame)
        {
            // UpdateCharacterColor uses the whole frame, including on seek.
            frame = Mathf.Floor(frame);
            return SampleAt(track.LastIndex(frame), frame);
        }

        private StoryRaceTypes.CourseCharacterColorParam SampleAt(int index, float frame)
        {
            var key = track.At(index);
            if (key == null) return null;
            value._startDistance = key._startDistance;
            value.InterpolationType = key.InterpolationType;
            value.InterpolationCurve = key.InterpolationCurve;
            value.isEnabledProbeColor = key.isEnabledProbeColor;
            value.ProbeColor = key.ProbeColor;
            value.IsTransparent = key.IsTransparent;
            value.isEnabledRim = key.isEnabledRim;
            value.isUsePostFilmSetRim = key.isUsePostFilmSetRim;
            value.isEnabledRim1 = key.isEnabledRim1;
            value.globalRimShadowRate = key.globalRimShadowRate;
            value.rimColor = key.rimColor;
            value.rimStep = key.rimStep;
            value.rimFeather = key.rimFeather;
            value.rimSpecRate = key.rimSpecRate;
            value.rimHorizonOffset = key.rimHorizonOffset;
            value.rimVerticalOffset = key.rimVerticalOffset;
            value.isEnabledRim2 = key.isEnabledRim2;
            value.globalRimShadowRate2 = key.globalRimShadowRate2;
            value.rimColor2 = key.rimColor2;
            value.rimStep2 = key.rimStep2;
            value.rimFeather2 = key.rimFeather2;
            value.rimSpecRate2 = key.rimSpecRate2;
            value.rimHorizonOffset2 = key.rimHorizonOffset2;
            value.rimVerticalOffset2 = key.rimVerticalOffset2;
            value.isEnabledToon = key.isEnabledToon;
            value.IsEnabledFaceDirectionalLight = key.IsEnabledFaceDirectionalLight;
            value.toonBrightColor = key.toonBrightColor;
            value.toonDarkColor = key.toonDarkColor;
            value.vertexColorToonPower = key.vertexColorToonPower;
            value.cheekPretenseThreshold = key.cheekPretenseThreshold;
            value.nosePretenseThreshold = key.nosePretenseThreshold;
            value.cylinderBlend = key.cylinderBlend;
            value.hairNormalBlend = key.hairNormalBlend;
            value.useOriginalDirectionalLight = key.useOriginalDirectionalLight;
            value.originalDirectionalLightDir = key.originalDirectionalLightDir;
            value.EyeToonStep = key.EyeToonStep;
            value.EyeToonFeather = key.EyeToonFeather;
            value.Saturation = key.Saturation;
            value.IsEnabledOutline = key.IsEnabledOutline;
            value.OutlineWidthPower = key.OutlineWidthPower;
            value.OutlineColor = key.OutlineColor;
            value.OutlineColorBlend = key.OutlineColorBlend;
            value.IsEnableEmissiveColor = key.IsEnableEmissiveColor;
            value.EmissiveColor = key.EmissiveColor;
            value.EmissiveScrollTimeScale = key.EmissiveScrollTimeScale;
            value.EmissiveScrollEnergyScale = key.EmissiveScrollEnergyScale;
            var next = track.At(index + 1);
            float ratio = next == null || next.InterpolationType <= 0 ? 0f :
                StoryRaceInterpolation.Evaluate(frame, key._startDistance, next._startDistance,
                    next.InterpolationType, next.InterpolationCurve);
            // Native tests t > 0 before calling the clamped Unity Lerps.
            // A negative custom curve keeps the current authored value.
            bool interpolate = next != null && ratio > 0f;
            float Scalar(float from, float to) => interpolate ? Mathf.Lerp(from, to, ratio) : from;
            Color ColorValue(Color from, Color to) => interpolate ? Color.Lerp(from, to, ratio) : from;
            Vector3 VectorValue(Vector3 from, Vector3 to) => interpolate ? Vector3.Lerp(from, to, ratio) : from;
            // A self endpoint also avoids inspecting a missing next key.
            next = next ?? key;
            if (key.isEnabledProbeColor)
                value.ProbeColor = ColorValue(key.ProbeColor, next.ProbeColor);
            else
            {
                value.ProbeColor = Color.white;
                value.IsTransparent = false;
            }
            if (key.isEnabledRim && !key.isUsePostFilmSetRim)
            {
                if (key.isEnabledRim1)
                {
                    value.globalRimShadowRate = Scalar(key.globalRimShadowRate, next.globalRimShadowRate);
                    value.rimColor = ColorValue(key.rimColor, next.rimColor);
                    value.rimStep = Scalar(key.rimStep, next.rimStep);
                    value.rimFeather = Scalar(key.rimFeather, next.rimFeather);
                    value.rimSpecRate = Scalar(key.rimSpecRate, next.rimSpecRate);
                    value.rimHorizonOffset = Scalar(key.rimHorizonOffset, next.rimHorizonOffset);
                    value.rimVerticalOffset = Scalar(key.rimVerticalOffset, next.rimVerticalOffset);
                }
                if (key.isEnabledRim2)
                {
                    value.globalRimShadowRate2 = Scalar(key.globalRimShadowRate2, next.globalRimShadowRate2);
                    value.rimColor2 = ColorValue(key.rimColor2, next.rimColor2);
                    value.rimStep2 = Scalar(key.rimStep2, next.rimStep2);
                    value.rimFeather2 = Scalar(key.rimFeather2, next.rimFeather2);
                    value.rimSpecRate2 = Scalar(key.rimSpecRate2, next.rimSpecRate2);
                    value.rimHorizonOffset2 = Scalar(key.rimHorizonOffset2, next.rimHorizonOffset2);
                    value.rimVerticalOffset2 = Scalar(key.rimVerticalOffset2, next.rimVerticalOffset2);
                }
            }
            if (key.isEnabledToon)
            {
                value.toonBrightColor = ColorValue(key.toonBrightColor, next.toonBrightColor);
                value.toonDarkColor = ColorValue(key.toonDarkColor, next.toonDarkColor);
                value.vertexColorToonPower = Scalar(key.vertexColorToonPower, next.vertexColorToonPower);
                value.cheekPretenseThreshold = Scalar(key.cheekPretenseThreshold, next.cheekPretenseThreshold);
                value.nosePretenseThreshold = Scalar(key.nosePretenseThreshold, next.nosePretenseThreshold);
                value.cylinderBlend = Scalar(key.cylinderBlend, next.cylinderBlend);
                value.hairNormalBlend = Scalar(key.hairNormalBlend, next.hairNormalBlend);
                value.EyeToonStep = Scalar(key.EyeToonStep, next.EyeToonStep);
                value.EyeToonFeather = Scalar(key.EyeToonFeather, next.EyeToonFeather);
                value.Saturation = Scalar(key.Saturation, next.Saturation);
                if (key.IsEnabledFaceDirectionalLight)
                    value.originalDirectionalLightDir = VectorValue(key.originalDirectionalLightDir, next.originalDirectionalLightDir);
            }
            if (key.IsEnabledOutline)
            {
                value.OutlineWidthPower = Scalar(key.OutlineWidthPower, next.OutlineWidthPower);
                value.OutlineColor = ColorValue(key.OutlineColor, next.OutlineColor);
            }
            if (key.IsEnableEmissiveColor)
            {
                value.EmissiveColor = ColorValue(key.EmissiveColor, next.EmissiveColor);
                value.EmissiveScrollTimeScale = Scalar(key.EmissiveScrollTimeScale, next.EmissiveScrollTimeScale);
                value.EmissiveScrollEnergyScale = Scalar(key.EmissiveScrollEnergyScale, next.EmissiveScrollEnergyScale);
            }
            else
            {
                // Matching native Constant.COLOR_BLACK (+0x60) and scroll 0/0.
                value.EmissiveColor = Color.black;
                value.EmissiveScrollTimeScale = value.EmissiveScrollEnergyScale = 0f;
            }
            return value;
        }

        internal static bool HidesEyebrows(StoryRaceTypes.CourseCharacterColorParam sample) =>
            sample != null && sample.IsEnabledOutline && sample.OutlineWidthPower < 1e-6f;
    }
}
