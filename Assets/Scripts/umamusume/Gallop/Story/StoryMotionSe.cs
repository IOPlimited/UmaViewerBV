using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    internal static class StoryMotionSe
    {
        internal const string CommonDressPath = "3d/animator/ast_motion_se_common_dress_id";
        internal const string CommonSheet = "snd_sfx_fc_common";

        private static readonly string[] Materials =
        {
            null, "flooring", "concrete", "tunnel", "beach", "asphalt", "soil", "grass", "turf", "dirt",
            "asphalt_w", "soil_w", "grass_w", "turf_w", "dirt_w", "snow", "snow_d", "water"
        };

        internal static string PathForMotion(string path)
        {
            const string prefix = "3d/motion/";
            if (string.IsNullOrEmpty(path) || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return null;
            string sidecar = "3d/motionse/" + path.Substring(prefix.Length).ToLowerInvariant();
            if (sidecar.EndsWith(".anim", StringComparison.Ordinal))
                sidecar = sidecar.Substring(0, sidecar.Length - 5);
            return UmaViewerMain.Instance.AbList.ContainsKey(sidecar) ? sidecar : null;
        }

        internal static string CharacterSheet(int character) => $"snd_sfx_fc_{character:D5}";

        internal static string DynamicCueName(int soundType, int dress, int material)
        {
            string type = soundType switch
            {
                101 => "foot_dash",
                103 => "foot_run_start",
                104 => "foot_run",
                105 => "foot_run_end",
                106 => "foot_walk_start",
                107 => "foot_walk",
                108 => "foot_walk_end",
                109 => "foot_idle_start",
                110 => "foot_idle",
                200 => "move_fast_long",
                201 => "move_fast_medium",
                202 => "move_fast_short",
                203 => "move_moderate_long",
                204 => "move_moderate_medium",
                205 => "move_moderate_short",
                206 => "move_slow_long",
                207 => "move_slow_medium",
                208 => "move_slow_short",
                _ => null
            };
            if (type == null)
                return null;
            if (soundType >= 200)
                return $"{dress:D6}_{type}";
            return material > 0 && material < Materials.Length ? $"{dress:D6}_{type}_{Materials[material]}" : null;
        }

        internal static float CameraGain(float angle, float fov, Vector2 range)
        {
            float fade = Mathf.Lerp(range.x, range.y, fov / 60f);
            float distance = Mathf.Abs(angle) - fov;
            return distance <= 0f ? 1f : fade > 0f ? 1f - Mathf.Clamp01(distance / fade) : 0f;
        }

        internal static float PanAngle(Camera camera, Vector3 position)
        {
            Vector3 direction = position - camera.transform.position;
            Vector3 forward = camera.transform.forward;
            direction.y = forward.y = 0f;
            return Vector3.SignedAngle(forward, direction, Vector3.up);
        }

        internal static int CheckKeyframe(SoundEffectTimeline.Keyframe[] keys, float elapsedMs, float lengthMs, bool loop,
            ref float previousMs)
        {
            float currentMs = loop && lengthMs > 0f ? elapsedMs % lengthMs : elapsedMs;
            int current = LastKey(keys, currentMs);
            int previous = LastKey(keys, previousMs);
            if (currentMs < previousMs)
            {
                if (loop && elapsedMs > lengthMs && previous >= 0 && previous < keys.Length - 1)
                    current = keys.Length - 1;
                previous = -1;
            }
            previousMs = currentMs;
            return current == previous ? -1 : current;
        }

        private static int LastKey(SoundEffectTimeline.Keyframe[] keys, float time)
        {
            int index = 0;
            while (index < keys.Length && keys[index].TimeMs <= time)
                index++;
            return index - 1;
        }

        internal static float Interpolation<T>(List<StoryTimelineClipData> clips, T current, float frame, out T next)
            where T : StoryTimelineClipData
        {
            next = null;
            if (current.Lerp == 0)
                return 0f;
            foreach (var item in clips)
                if (item is T clip && clip && clip.IsEnableClip && clip.StartFrame > current.StartFrame &&
                    (!next || clip.StartFrame < next.StartFrame))
                    next = clip;
            return next ? Mathf.Clamp01((frame - current.StartFrame) / (next.StartFrame - current.StartFrame)) : 0f;
        }
    }
}
