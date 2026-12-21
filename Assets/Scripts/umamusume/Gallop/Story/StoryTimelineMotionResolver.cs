using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineMotionResolver
    {
        private readonly Dictionary<string, DataRow> commands = new Dictionary<string, DataRow>();
        private readonly Dictionary<(int Character, int Dress), Dictionary<string, EventSwapMotionData.SwapMotionData[]>> swaps =
            new Dictionary<(int, int), Dictionary<string, EventSwapMotionData.SwapMotionData[]>>();
        private EventSwapMotionData swapData;
        private readonly Dictionary<string, float> windPowerRates = new Dictionary<string, float>(StringComparer.Ordinal);

        internal void InitializeWind(EventMotionWindPowerRate data)
        {
            windPowerRates.Clear();
            foreach (var command in data.DataArray)
                windPowerRates.Add(command.Name, command.Rate);
        }

        internal int MotionClothCategory(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            if (name.EndsWith("_mirror", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 7);
            var command = Command(name, false);
            return command == null ? -1 : Convert.ToInt32(command["category"]) == 1 ? 1 : 2;
        }

        internal float WindPowerRate(string name)
        {
            if (string.IsNullOrEmpty(name))
                return 0f;
            if (name.EndsWith("_mirror", StringComparison.Ordinal))
                name = name.Substring(0, name.Length - 7);
            return windPowerRates.TryGetValue(name, out float rate) ? rate : 0f;
        }

        public void Initialize(EventSwapMotionData data)
        {
            swapData = data;
            swaps.Clear();
        }

        public string Resolve(int characterId, int subId, StoryTimelineMotionClipDataBase clip, int layer = 0, int dressId = 0)
        {
            if (!clip)
                throw new ArgumentNullException(nameof(clip));
            return ResolveNamed(characterId, subId, clip, layer, dressId, clip.MotionName, clip.StateType, clip.OutGameMotionClipPath);
        }

        public float PoseWeight(StoryTimelineMotionClipDataBase clip)
        {
            if (!clip || !clip.SavedUsePoseMotion || clip.StateType != 1 ||
                !(clip is StoryTimelineCharaMotionClipData || clip is StoryTimelineCharaUpperMotionClipData || clip is StoryTimelineCharaLowerMotionClipData))
                return 0f;
            string name = clip.MotionName;
            if (string.IsNullOrEmpty(name))
                return 0f;
            var command = Command(name, false);
            if (command == null && name.EndsWith("_mirror", StringComparison.Ordinal))
                command = Command(name.Substring(0, name.Length - 7), false);
            return command != null && Convert.ToInt32(command["pose_blend"]) != 0 ? clip.SavedPoseBlendRate : 0f;
        }

        public string ResolvePose(int characterId, int subId, StoryTimelineMotionClipDataBase clip, int layer = 0, int dressId = 0) =>
            PoseWeight(clip) == 0f ? null : ResolveNamed(characterId, subId, clip, layer, dressId, clip.MotionName, 4, clip.OutGameMotionClipPath);

        internal static string TurnMotionName(StoryTimelineCharaTurnClipData clip)
        {
            int angle = clip.EndAngle - clip.StartAngle;
            return clip.WithMotion && System.Math.Abs(angle) > 20
                ? angle > 0 ? clip.TurnLeftMotionName : clip.TurnRightMotionName : null;
        }

        internal string ResolveTurn(string name)
        {
            var command = Command(name, true);
            bool mirror = command == null && name.EndsWith("_mirror", StringComparison.Ordinal);
            if (mirror)
                command = Command(name.Substring(0, name.Length - 7), true);
            if (command == null)
                throw new InvalidDataException("Story turn motion command is not present in master data: " + name);
            return RequireIndexed("3d/motion/event/body/type00/plus/anm_eve_type00_" +
                Convert.ToString(command["base_state_name"]) + (mirror ? "_mirror" : ""));
        }

        public string ResolveMix(int characterId, int subId, StoryTimelineMotionClipDataBase clip, int layer = 0, int dressId = 0)
        {
            if (clip is StoryTimelineCharaMotionClipData pair && pair.Category == 2)
                return RequireIndexed(PairPath(pair, pair.StateType, true));
            if (!(clip is StoryTimelineCharaMotionClipData body) || string.IsNullOrEmpty(body.MixMotionName) ||
                body.MixMotionName == body.MotionName || body.StateType == 3)
                return null;
            if (body.Category == 3)
            {
                if (body.MixMotionType != 1 || string.IsNullOrEmpty(body.OutGameMixMotionPath))
                    return null;
            }
            else
            {
                var command = Command(body.MixMotionName, false);
                if (command == null && body.MixMotionName.EndsWith("_mirror", StringComparison.Ordinal))
                    command = Command(body.MixMotionName.Substring(0, body.MixMotionName.Length - 7), false);
                if (command == null)
                    return null;
            }
            return ResolveNamed(characterId, subId, clip, layer, dressId, body.MixMotionName, body.StateType, body.OutGameMixMotionPath);
        }

        private string ResolveNamed(int characterId, int subId, StoryTimelineMotionClipDataBase clip, int layer, int dressId,
            string motionName, int stateType, string outGamePath)
        {
            if (!clip)
                throw new ArgumentNullException(nameof(clip));
            if (UmaDatabaseController.Instance.CharaData.Any(row => Convert.ToInt32(row["id"]) == clip.AlternativeCharaId))
                characterId = clip.AlternativeCharaId;
            string path = ResolvePath(characterId, subId, clip, layer, motionName, stateType, outGamePath);
            if (string.IsNullOrEmpty(path))
                return null;
            if (swapData && !string.IsNullOrEmpty(motionName))
            {
                var replacements = Swaps(characterId, dressId);
                if (replacements.TryGetValue(motionName, out var replacement))
                    path = path.Replace(replacement[0].MotionName, replacement[0].SwapMotionName);
            }
            return RequireIndexed(path);
        }

        private string ResolvePath(int characterId, int subId, StoryTimelineMotionClipDataBase clip, int layer,
            string motionName, int stateType, string outGamePath)
        {
            if (clip.Category == 2)
                return PairPath(clip, stateType, false);
            if (clip.Category == 3)
                return "3d/motion/outgame/" + outGamePath;
            if (string.IsNullOrEmpty(motionName))
                return null;
            if (clip is StoryTimelineCharaOverrideMotionClipData)
                return layer >= 16
                    ? $"3d/motion/event/body/chara/chr{characterId:D4}_{subId:D2}/override/anm_eve_chr{characterId:D4}_{subId:D2}_{motionName}"
                    : "3d/motion/event/body/type00/anm_eve_type00_" + motionName;
            bool additive = clip is StoryTimelineCharaAddMotionClipData || clip is StoryTimelineCharaLowerMotionClipData ||
                clip is StoryTimelineCharaTailMotionClipData;
            var command = Command(motionName, additive);
            if (command == null && additive)
                command = Command(motionName, false);
            bool mirrored = false;
            if (command == null && motionName.EndsWith("_mirror", StringComparison.Ordinal))
            {
                command = Command(motionName.Substring(0, motionName.Length - 7), false);
                mirrored = command != null;
            }
            if (command == null)
                throw new InvalidDataException("Story motion command is not present in master data: " + motionName);
            string baseName = Convert.ToString(command["base_state_name"]);
            bool plus = command.Table.Columns.Contains("layer_index");
            if (plus)
            {
                bool tail = Convert.ToInt32(command["layer_index"]) == 3;
                return "3d/motion/event/body/type00/" + (tail ? "tail/" : "plus/") + "anm_eve_type00_" + baseName;
            }
            int category = Convert.ToInt32(command["category"]);
            if (category == 1)
            {
                if (mirrored)
                    baseName = baseName.Replace("_L", "_R");
                int personality = UmaDatabaseController.Instance.ReadRaceMotionPersonality(characterId, 1);
                return $"3d/motion/racemain/body/type{personality:D2}/anm_rac_type{personality:D2}_{baseName}";
            }
            if (category != 0)
                throw new NotSupportedException("Story race/pair motion requires its native identity context: " + motionName);
            if (mirrored)
                baseName += "_mirror";
            int temper = Convert.ToInt32(command["type"]);
            string prefix;
            if (temper == -2)
                prefix = $"3d/motion/event/body/chara/chr{characterId:D4}_{subId:D2}/anm_eve_chr{characterId:D4}_{subId:D2}_";
            else if (temper == 0)
                prefix = "3d/motion/event/body/type00/anm_eve_type00_";
            else
                throw new NotSupportedException("Story motion temperament requires native character selection: " + temper);
            string mirror = baseName.EndsWith("_mirror", StringComparison.OrdinalIgnoreCase) ? "_mirror" : "";
            if (mirror.Length != 0)
                baseName = baseName.Substring(0, baseName.Length - mirror.Length);
            return prefix + baseName + StateSuffix(stateType, baseName) + mirror;
        }

        private string PairPath(StoryTimelineMotionClipDataBase clip, int stateType, bool mix)
        {
            // StoryMotionInfo.CreateMotionPathStoryTimeline appends the mirror tag after the state.
            const string mirror = "_mirror";
            bool mirrored = clip.MotionName.EndsWith(mirror, StringComparison.Ordinal);
            string motion = mirrored ? clip.MotionName.Substring(0, clip.MotionName.Length - mirror.Length) : clip.MotionName;
            var command = Command(motion, false);
            if (command == null || Convert.ToInt32(command["category"]) != 2)
                throw new InvalidDataException("Unknown pair motion: " + clip.MotionName);
            // Non-body tracks use GetMotionPathStoryTimeline's default position (0x4ea12a7).
            int side = clip is StoryTimelineCharaMotionClipData body ? body.PairPosition : 0;
            string position = side == 0 ? "A" : side == 1 ? "B" :
                throw new InvalidDataException("Invalid pair position: " + side);
            string name = Convert.ToString(command["base_state_name"]);
            string size = mix ? "L" : "S";
            return $"3d/motion/event/body/type00/pair/anm_eve_type00_{name}_{position}_{size}" +
                StateSuffix(stateType, name) + (mirrored ? mirror : "");
        }

        private static string StateSuffix(int stateType, string baseName)
        {
            string suffix;
            switch (stateType)
            {
                case -1:
                case 3: suffix = ""; break;
                case 0: suffix = "_S"; break;
                case 1: suffix = "_loop"; break;
                case 2: suffix = "_E"; break;
                case 4: suffix = "_pose"; break;
                default: throw new InvalidDataException("Unknown Story motion state: " + stateType);
            }
            if (baseName.Contains("_SL"))
                suffix = "";
            return suffix;
        }

        private Dictionary<string, EventSwapMotionData.SwapMotionData[]> Swaps(int characterId, int dressId)
        {
            var key = (characterId, dressId);
            if (swaps.TryGetValue(key, out var result))
                return result;
            result = new Dictionary<string, EventSwapMotionData.SwapMotionData[]>(StringComparer.Ordinal);
            foreach (var group in swapData.SwapDataArray.Where(group => group.DressId == dressId))
                foreach (var motion in group.MotionDataArray)
                    if (MatchesSwap(motion, characterId))
                        AddSwap(result, motion);
            foreach (var group in swapData.SwapDataArray.Where(group => group.DressId == -1))
                foreach (var motion in group.MotionDataArray)
                    if (MatchesSwap(motion, characterId) && !result.ContainsKey(motion.MotionName))
                        AddSwap(result, motion);
            swaps.Add(key, result);
            return result;
        }

        private static bool MatchesSwap(EventSwapMotionData.SwapMotionData motion, int characterId) =>
            (motion.CharaId == -1 || motion.CharaId == characterId) &&
            (motion.HeightId == -1 || motion.HeightId == 0) &&
            (motion.BodyShapeId == -1 || motion.BodyShapeId == 0) &&
            (motion.BustId == -1 || motion.BustId == 0) && motion.SwapScene != uint.MaxValue;

        private static int SwapPriority(EventSwapMotionData.SwapMotionData motion) =>
            (motion.CharaId == -1 ? 0 : 100) + (motion.HeightId == -1 ? 0 : 1) +
            (motion.BodyShapeId == -1 ? 0 : 1) + (motion.BustId == -1 ? 0 : 1);

        private static void AddSwap(Dictionary<string, EventSwapMotionData.SwapMotionData[]> target, EventSwapMotionData.SwapMotionData motion)
        {
            if (target.TryGetValue(motion.MotionName, out var current))
            {
                if (SwapPriority(motion) > SwapPriority(current[0]))
                    current[0] = motion;
                return;
            }
            var value = new[] { motion };
            target.Add(motion.MotionName, value);
            if ((motion.SwapScene & 4) == 0)
                target.Add(motion.MotionName + "_mirror", value);
        }

        public static float FixedTime(StoryTimelineMotionClipDataBase clip, float localFrame)
        {
            float elapsedFrames = Mathf.Max(0f, localFrame - clip.StartFrame + (clip.IsUpdateMotionAtBlockStartFrame ? 1 : 0));
            if (clip.PauseStartFrame >= 0 && clip.PauseLength > 0 && elapsedFrames > clip.PauseStartFrame)
                elapsedFrames -= Mathf.Min(elapsedFrames - clip.PauseStartFrame, clip.PauseLength);
            return elapsedFrames / StoryTimelinePlayback.FramesPerSecond;
        }

        public static double ElapsedTime(StoryTimelineMotionClipDataBase clip, float localFrame,
            StoryTimelineMotionClipDataBase previous = null, double previousElapsedTime = 0)
        {
            float seconds = FixedTime(clip, localFrame);
            if (!previous || previous.MotionName != clip.MotionName || previous.StateType != clip.StateType || clip.StateType == 3)
                return seconds * clip.MotionSpeed;
            if (Mathf.Approximately(previous.MotionSpeed, clip.MotionSpeed))
                return previousElapsedTime + seconds * clip.MotionSpeed;
            float weight = clip.Curve.Evaluate(clip.BlendTime > 0f ? seconds / clip.BlendTime : 1f);
            return previousElapsedTime + (Mathf.Lerp(previous.MotionSpeed, clip.MotionSpeed, weight) + previous.MotionSpeed) *
                Mathf.Min(seconds, clip.BlendTime) * .5f + Mathf.Max(0f, seconds - clip.BlendTime) * clip.MotionSpeed;
        }

        public static double ClipTime(StoryTimelineMotionClipDataBase clip, float localFrame, float length, int? stateType = null) =>
            AnimationTime(ElapsedTime(clip, localFrame), length, stateType ?? clip.StateType);

        public static double AnimationTime(double seconds, float length, int stateType)
        {
            if (stateType == 1 && length > 0)
                return seconds % length;
            return System.Math.Min(seconds, length);
        }

        private DataRow Command(string name, bool additive)
        {
            string key = (additive ? "plus/" : "body/") + name;
            if (!commands.TryGetValue(key, out var row))
            {
                row = UmaDatabaseController.Instance.ReadStoryMotionCommand(name, additive);
                commands.Add(key, row);
            }
            return row;
        }

        private static string RequireIndexed(string path)
        {
            if (string.IsNullOrEmpty(path) || !UmaViewerMain.Instance.AbList.TryGetValue(path.ToLowerInvariant(), out var entry))
                throw new FileNotFoundException("The original Story motion is not indexed: " + path);
            return entry.Name;
        }
    }
}
