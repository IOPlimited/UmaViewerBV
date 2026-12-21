using System;
using System.Linq;
using System.Collections.Generic;
using Gallop.CutIn.Cutt;
using Gallop.Live.Cutt;
using UnityEngine;
using static Gallop.CutIn.Cutt.CutInTimelineWorkSheet;
using static GachaCutInLoader;

namespace Gallop
{
    internal sealed class StoryTrainingMotions
    {
        internal readonly Dictionary<int, AnimationClip> Cameras = new Dictionary<int, AnimationClip>();
        internal readonly Dictionary<(int slot, int frame), CharacterMotion> Actors = new Dictionary<(int, int), CharacterMotion>();
        private readonly Dictionary<string, List<Action<StoryTimelineResources, string>>> requests =
            new Dictionary<string, List<Action<StoryTimelineResources, string>>>();
        internal IEnumerable<string> Paths => requests.Keys;
        private readonly HashSet<EffectTrack> hiddenEffects = new HashSet<EffectTrack>();
        internal bool HideEffect(EffectTrack track) => hiddenEffects.Contains(track);
        internal int? Selector { get; }

        // TimelineCharacter creates the model before reading visibility.
        // An enabled, motion-only track keeps ModelController's initial visibility.
        internal static bool MotionOnly(CharacterTrack track) =>
            track._characterKeys is { _groupId: 0 } keys && (keys._attribute & 9) == 0 &&
            Keys(keys).Length == 0 && Keys(track._characterMotionKeys).Length != 0;

        internal static bool HasActor(CharacterTrack track) =>
            Keys(track._characterKeys).Any(k => k._visible) || MotionOnly(track);

        internal static int Member(StoryTimelineTypes.SerializableContext context, CharacterKeys keys)
        {
            // A User track past the end of the roster spawns another copy of the trainee.
            // Its animation and transform still belong to the original worksheet slot.
            return keys._characterType == 0 && keys._charaIndex >= context.CharaNum ? 0 : keys._charaIndex;
        }

        internal static IEnumerable<string> SoundPaths(StoryTimelineTypes.SerializableContext context)
        {
            var sound = UmaDatabaseController.Instance.ReadTrainingSound(context);
            if (!sound.HasValue || string.IsNullOrEmpty(sound.Value.Cue)) yield break;
            foreach (string suffix in new[] { ".acb", ".awb" })
            {
                string path = "sound/s/" + sound.Value.Sheet.ToLowerInvariant() + suffix;
                if (UmaViewerMain.Instance.AbList.ContainsKey(path)) yield return path;
            }
        }

        private readonly bool preview;
        internal readonly bool IsSet, IsPhotoPage;
        internal readonly (string Sheet, string Cue)? SetSound;
        internal readonly int[] SetMembers;
        private readonly (int Character, int Type)[] setCast;

        internal readonly GameObject[] Attachments;

        internal StoryTrainingMotions(StoryTimelineTypes.SerializableContext context, CutInTimelineWorkSheet sheet,
            bool preview = false, IReadOnlyDictionary<int, LiveCharacterLoadData> models = null, TrainingBranch set = null,
            CutInTimelineData.CharaTypeIdentifier identifier = null, RaceSwapMotionData swaps = null)
        {
            this.preview = preview;
            var database = UmaDatabaseController.Instance;
            IsSet = set != null;
            IsPhotoPage = set?.Kind == TrainingBranch.PhotoBookPage;
            SetSound = set?.Kind == TrainingBranch.Fan ? null : set?.Sound;
            if (IsSet)
            {
                // Set timelines keep their embedded camera. The advertisement helper
                // supplies the personality key for its three untagged worksheets.
                int scene = set.Kind == TrainingBranch.Advertisement ? 9 : identifier?._targetScene ?? 0;
                int cut = set.Kind == TrainingBranch.Advertisement ? 8 : identifier?._targetCut ?? 0;
                // Reserved and fixed timeline slots do not consume a partner.
                Attachments = new GameObject[sheet._characterList.Length];
                SetMembers = Enumerable.Repeat(-1, Attachments.Length).ToArray();
                setCast = new (int, int)[Attachments.Length];
                int partner = 0;
                for (int slot = 0; slot < Attachments.Length; slot++)
                {
                    var track = sheet._characterList[slot];
                    var keys = track._characterKeys;
                    if (!HasActor(track)) continue;
                    if (keys._characterType is 3 or 5)
                    {
                        setCast[slot] = (keys._selectCharaId, 0);
                        if (keys._characterType == 3) RequestAttachment(slot, keys._selectCharaId, keys._selectClothId);
                        continue;
                    }
                    int member = keys._characterType == 1 ? ++partner : Member(context, keys);
                    if ((uint)member >= context.CharaIdList.Count)
                        throw new InvalidOperationException($"Missing cast for {set.Path} slot {slot}");
                    SetMembers[slot] = member;
                    int character = context.CharaIdList[member];
                    int type = scene == 0 ? 0 : database.ReadSetVariation(scene, cut, character,
                        scene == 1014 && cut is 7 or 8 ? member : 0);
                    setCast[slot] = (character, type);
                    LiveCharacterLoadData actor = null;
                    models?.TryGetValue(member, out actor);
                    int dressId = actor?.MasterDressId ?? context.OverrideDressIdList[member];
                    foreach (var source in Keys(track._characterMotionKeys))
                    {
                        if (source._isUseTypeMotion) RequestSetMotion(slot, source, scene, cut);
                        if (!source._isUseRunMode) continue;
                        var entry = actor?.CharaEntry ?? UmaViewerMain.Instance.Characters.First(c => c.Id == character);
                        RequestRun(slot, source, track, database.ReadLiveRunMotionIdentity(entry), dressId, swaps);
                    }
                    RequestAttachment(slot, actor?.CharaEntry.Id ?? character, dressId);
                }
                return;
            }
            var rules = database.TrainingCharacterRules(context);
            // Only the failure sequences in these banks have selector tracks.
            if (context.ResultType == 1 && rules.Any(r => r.Selector > 0)) Selector = 0;
            int[] replacements = Enumerable.Repeat(-1, sheet._characterList.Length).ToArray();
            var propTargets = new bool[sheet._characterList.Length];
            if (preview) Attachments = new GameObject[sheet._characterList.Length];
            for (int slot = 0; slot < sheet._characterList.Length; ++slot)
            {
                var keys = sheet._characterList[slot]._characterKeys;
                int member = Member(context, keys);
                bool fixedActor = keys._characterType is 3 or 5;
                int character = fixedActor ? keys._selectCharaId : context.CharaIdList.ElementAtOrDefault(member);
                int dress = fixedActor ? keys._selectClothId : context.OverrideDressIdList?.ElementAtOrDefault(member) ?? 0;
                if (preview && HasActor(sheet._characterList[slot]))
                {
                    if (models != null && models.TryGetValue(member, out var model) && model != null)
                        RequestAttachment(slot, model.CharaEntry.Id, model.MasterDressId);
                    else if (keys._characterType != 5)
                        RequestAttachment(slot, character, dress);
                }
                // OnTimelineCheckCharacterID tests only prop_target and original character.
                // GetWithContext additionally requires the timeline and optional dress.
                propTargets[slot] = rules.Any(r => r.Prop && r.Character == character);
                foreach (var rule in rules)
                {
                    if (rule.Character != character || rule.Timeline != slot || rule.Dress > 0 && rule.Dress != dress) continue;
                    replacements[slot] = rule.Index;
                    if (Selector.HasValue && rule.Selector > 0) Selector = rule.Selector;
                    break;
                }
            }
            foreach (var group in sheet._effectList ?? Array.Empty<EffectGroup>())
            {
                var key = group._keys;
                if (key == null) continue;
                var env = key._timeData;
                int target = key._targetCharacterId;
                if ((env._season & (1 << context.Season)) == 0 || (env._time & (1 << context.Time)) == 0 ||
                    (env._weather & (1 << context.Weather)) == 0 ||
                    key._isCheckCharacterId && (uint)target < propTargets.Length && propTargets[target] == (key._playConditionType == 1))
                    hiddenEffects.Add(key);
            }
            var cameraVariations = context.CharaIdList.Select(id => database.ReadTrainingVariation(id, context.CommandId, 0)).ToArray();
            foreach (var motion in Keys(sheet._cameraMotionKeys))
            {
                if (!motion._enable || !motion._clip) continue;
                var target = Keys(sheet._cameraTargetCharaKeys).LastOrDefault(key => key._frame <= motion._frame);
                int slot = target?._useTargetCharacter == true ? target._targetCharacterId : sheet._cameraTargetCharaKeys?._targetCharacterId ?? -1;
                int variation = motion._isUseTypeMotion && slot >= 0 && slot < cameraVariations.Length ? cameraVariations[slot] : 0;
                Request("camera", "_cam", variation, motion._motionType,
                    SelectClip(motion._clip, motion._replacableClips, replacements.Length > 0 ? replacements[0] : -1),
                    (sources, path) => Cameras[motion._frame] = sources.Load<AnimationClip>(path));
            }
            for (int slot = 0; slot < sheet._characterList.Length; slot++)
            {
                var track = sheet._characterList[slot];
                if (preview ? !HasActor(track) : !Keys(track._characterKeys).Any(key => key._visible)) continue;
                int member = Member(context, track._characterKeys);
                int id = track._characterKeys._characterType == 3 || track._characterKeys._characterType == 5
                    ? track._characterKeys._selectCharaId : context.CharaIdList.ElementAtOrDefault(member);
                int variation = database.ReadTrainingVariation(id, context.CommandId, member);
                foreach (var source in Keys(track._characterMotionKeys))
                {
                    var motion = source.CopyForTraining();
                    Actors[(slot, motion._frame)] = motion;
                    int index = replacements[slot];
                    int TypeFor(int part) => source._isUseTypeMotion && (source._typeMotionFlags & (1 << part)) != 0 ? variation : 0;
                    Request("body", "", TypeFor(0), source._bodyMotionType,
                        SelectClip(source._bodyClips?.FirstOrDefault() ?? source._bodyClip, source._bodyReplaceClip1, index),
                        (resources, path) => motion._bodyClip = resources.Load<AnimationClip>(path));
                    Request("facial", "_face_driven", TypeFor(1), source._facialMotionType,
                        SelectClip(source._facialClip, source._facialReplacableClips, index),
                        (resources, path) => motion._facialClip = resources.Load<DrivenKeyAnimation>(path));
                    Request("position", "_pos", TypeFor(2), source._positionMotionType,
                        SelectClip(source._positionClip, source._positionReplacableClips, index),
                        (resources, path) => motion._positionClip = resources.Load<AnimationClip>(path));
                    Request("facial", "_ear_driven", TypeFor(4), source._earMotionType,
                        SelectClip(source._earClip, source._earReplacableClips, index),
                        (resources, path) => motion._earClip = resources.Load<DrivenKeyAnimation>(path));
                }
            }
        }

        private static UnityEngine.Object SelectClip(UnityEngine.Object source, UnityEngine.Object[] clips, int index)
        {
            if (!source || clips == null || index < 0 || index >= clips.Length) return source;
            var clip = clips[index];
            return clip && clip.name != "dummy" ? clip : source;
        }

        // JP GetCharacterAttachModelFilePath uses the actual model and generic
        // costume type/subtype. Animation selection still uses the original cast.
        internal string SetCue(SoundKey key)
        {
            string cue = key._seData._id;
            var link = key._seCharaLinkSettings;
            var settings = key._seCharaTypeData;
            if (link?._enable != true || settings == null) return cue;
            var (character, type) = setCast[link._charaTimelineIndex];
            if (settings._enabledSpecificChara && settings._specificCharaIdList?.Contains(character) == true)
                return $"{cue}_{character:D4}";
            if (settings._enabledCharaType) return $"{cue}_{type:D2}";
            return settings._enabledSpecificChara ? null : cue;
        }

        private void RequestRun(int slot, CharacterMotion source, CharacterTrack track,
            LiveRunMotionIdentity identity, int dress, RaceSwapMotionData swaps)
        {
            // The set sheets select a single run clip at a blend endpoint.
            var blend = Keys(track.CharacterMotionBlendKeyArray?.FirstOrDefault())
                .LastOrDefault(k => k._frame <= source._frame);
            LiveRunMotionRuntime.GetBlendMotionIndex(blend?._runBlendRate ?? 0f, out int first, out int second, out float weight);
            string path = LiveRunMotionResources.GetPaths(identity.Personality, identity.RunningType, dress, swaps)
                [weight == 1f ? second : first].ToLowerInvariant();
            var key = (slot, source._frame);
            if (!Actors.TryGetValue(key, out var motion)) Actors[key] = motion = source.CopyForTraining();
            motion.RunTimeScale = identity.RunningType == 3 ? .8f : 1f;
            if (!requests.TryGetValue(path, out var uses)) requests[path] = uses = new List<Action<StoryTimelineResources, string>>();
            uses.Add((resources, name) => motion._bodyClip = resources.Load<AnimationClip>(name));
        }

        private void RequestSetMotion(int slot, CharacterMotion source, int scene, int cut)
        {
            var (character, type) = setCast[slot];
            string folder = scene switch
            {
                9 => "008_legend", 10 => "011_pioneer", 11 => "012_onsen", 1013 => "013_bc", 1014 => "014_ramen",
                _ => throw new InvalidOperationException($"Unknown set motion scene {scene}")
            };
            var motion = source.CopyForTraining();
            Actors[(slot, motion._frame)] = motion;
            void Part(int flag, string part, UnityEngine.Object clip, Action<StoryTimelineResources, string> bind)
            {
                if (!clip || (source._typeMotionFlags & flag) == 0) return;
                string name = clip.name.ToLowerInvariant();
                string root = $"3d/motion/set/{folder}/{part}/";
                string token = name.Substring("anm_set_".Length, "type00".Length);
                string variant = $"type{type:D2}";
                string path = root + variant + "/" + name.Replace(token, variant);
                if (scene == 1013)
                {
                    string actor = $"chr{character:D4}_00";
                    string specific = root + $"chara/{actor}/" + name.Replace(token, actor);
                    if (UmaViewerMain.Instance.AbList.ContainsKey(specific)) path = specific;
                    // Team union 03 has one position track. Review type 05
                    // diverges only at c05, with no separate position clip.
                    else if (cut == 6 && part == "position" ||
                        cut == 3 && type == 5 && (part == "position" || !name.Contains("_c05"))) return;
                }
                if (path.EndsWith("/" + name, StringComparison.Ordinal)) return;
                if (!requests.TryGetValue(path, out var uses)) requests[path] = uses = new List<Action<StoryTimelineResources, string>>();
                uses.Add(bind);
            }
            Part(1, "body", source._bodyClips?.FirstOrDefault() ?? source._bodyClip,
                (resources, path) => motion._bodyClip = resources.Load<AnimationClip>(path));
            Part(2, "facial", source._facialClip, (resources, path) => motion._facialClip = resources.Load<DrivenKeyAnimation>(path));
            Part(4, "position", source._positionClip, (resources, path) => motion._positionClip = resources.Load<AnimationClip>(path));
            Part(16, "facial", source._earClip, (resources, path) => motion._earClip = resources.Load<DrivenKeyAnimation>(path));
        }

        private void RequestAttachment(int slot, int character, int dress)
        {
            if (dress == 0) return;
            var db = UmaDatabaseController.Instance;
            var row = db.CharaData.Find(c => Convert.ToInt32(c["id"]) == character);
            if (row == null) return;
            int id = Convert.ToInt32(row["attachment_model_id"]);
            if (id < 0) return;
            var outfit = db.ReadDressData(dress) ??
                throw new InvalidOperationException($"Training dress unavailable: {dress} slot {slot}");
            int body = Convert.ToInt32(outfit["body_type"]);
            if (body >= 100) return;
            int sub = Convert.ToInt32(outfit["body_type_sub"]);
            string prefix = $"attach{character:D4}_{id:D2}";
            string path = $"3d/chara/attach/{prefix}/pfb_{prefix}_{body:D4}_{sub:D2}";
            if (!requests.TryGetValue(path, out var uses)) requests[path] = uses = new List<Action<StoryTimelineResources, string>>();
            uses.Add((resources, key) => Attachments[slot] = resources.Load<GameObject>(key));
        }

        private void Request(string part, string ending, int variation, int motionType, UnityEngine.Object source,
            Action<StoryTimelineResources, string> bind)
        {
            if (!source) return;
            string suffix = motionType switch { 1 => "_cmn01", 3 => "_suc01", 4 => "_bad01", 5 => "_suc02", _ => "" };
            string PathFor(int type) => $"3d/motion/training/tra/{part}/type{type:D2}/{source.name.Replace("_type00", $"_type{type:D2}")}{suffix}{ending}".ToLowerInvariant();
            string path = PathFor(variation);
            var index = UmaViewerMain.Instance.AbList;
            // GetTrainingMotionPath chooses the shared type00 only when the indexed
            // personality-specific asset does not exist. Never switch on cache state.
            if (!index.ContainsKey(path) && index.ContainsKey(PathFor(0))) path = PathFor(0);
            if (!preview && !index.ContainsKey(path)) return;
            if (!requests.TryGetValue(path, out var uses)) requests[path] = uses = new List<Action<StoryTimelineResources, string>>();
            uses.Add(bind);
        }

        internal void Load(StoryTimelineResources resources)
        {
            foreach (var pair in requests)
                foreach (var bind in pair.Value) bind(resources, pair.Key);
            requests.Clear();
        }
    }
}
