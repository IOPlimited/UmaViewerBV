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
        internal readonly PropGroup[] Props;
        private readonly (int Character, int Type, int Model)[] cast;

        internal readonly GameObject[] Attachments;

        internal StoryTrainingMotions(StoryTimelineTypes.SerializableContext context, CutInTimelineWorkSheet sheet,
            bool preview = false, IReadOnlyDictionary<int, LiveCharacterLoadData> models = null, TrainingBranch set = null,
            CutInTimelineData.CharaTypeIdentifier identifier = null, RaceSwapMotionData swaps = null,
            SingleModeScenarioRamenSettingParam ramen = null)
        {
            this.preview = preview;
            var database = UmaDatabaseController.Instance;
            IsSet = set != null;
            IsPhotoPage = set?.Kind == TrainingBranch.PhotoBookPage;
            SetSound = set?.Kind == TrainingBranch.Fan ? null : set?.Sound;
            cast = new (int, int, int)[sheet._characterList.Length];
            if (IsSet)
            {
                // Set timelines keep their embedded camera. The advertisement helper
                // supplies the personality key for its three untagged worksheets.
                int scene = set.Kind == TrainingBranch.Advertisement ? 9 : identifier?._targetScene ?? 0;
                int cut = set.Kind == TrainingBranch.Advertisement ? 8 : identifier?._targetCut ?? 0;
                // Reserved and fixed timeline slots do not consume a partner.
                Attachments = new GameObject[sheet._characterList.Length];
                SetMembers = Enumerable.Repeat(-1, Attachments.Length).ToArray();
                int partner = 0;
                for (int slot = 0; slot < Attachments.Length; slot++)
                {
                    var track = sheet._characterList[slot];
                    var keys = track._characterKeys;
                    if (!HasActor(track)) continue;
                    if (keys._characterType is 3 or 5)
                    {
                        cast[slot] = (keys._selectCharaId, 0, keys._selectCharaId);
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
                    LiveCharacterLoadData actor = null;
                    models?.TryGetValue(member, out actor);
                    cast[slot] = (character, type, actor?.CharaEntry.Id ?? character);
                    int dressId = actor?.MasterDressId ?? context.OverrideDressIdList[member];
                    foreach (var source in Keys(track._characterMotionKeys))
                    {
                        if (source._isUseTypeMotion || source.HasCharaSwap)
                            RequestSetMotion(slot, source, scene, cut);
                        if (!source._isUseRunMode) continue;
                        var entry = actor?.CharaEntry ?? UmaViewerMain.Instance.Characters.First(c => c.Id == character);
                        RequestRun(slot, source, track, database.ReadLiveRunMotionIdentity(entry), dressId, swaps);
                    }
                    RequestAttachment(slot, cast[slot].Model, dressId);
                }
                Props = sheet.CharaPropList?.Select(group => ResolveProp(group, scene, ramen)).ToArray();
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
                LiveCharacterLoadData model = null;
                if (!fixedActor) models?.TryGetValue(member, out model);
                cast[slot] = (character, 0, model?.CharaEntry.Id ?? character);
                if (preview && keys._characterType != 5 && HasActor(sheet._characterList[slot]))
                    RequestAttachment(slot, cast[slot].Model, model?.MasterDressId ?? dress);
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
                int variation = database.ReadTrainingVariation(cast[slot].Character, context.CommandId, member);
                cast[slot].Type = variation;
                foreach (var source in Keys(track._characterMotionKeys))
                {
                    var motion = source.CopyForTraining();
                    Actors[(slot, motion._frame)] = motion;
                    int index = replacements[slot];
                    int TypeFor(int part) => source._isUseTypeMotion && (source._typeMotionFlags & (1 << part)) != 0 ? variation : 0;
                    Request("body", "", TypeFor(0), source._bodyMotionType,
                        SelectClip(source._bodyClips?.FirstOrDefault() ?? source._bodyClip, source._bodyReplaceClip1, index),
                        (resources, path) => motion._bodyClip = resources.Load<AnimationClip>(path));
                    if (source._isUseHeightDiffMotion && source._bodyClips is { Length: > 1 })
                        Request("body", "", TypeFor(0), source._bodyMotionType, source._bodyClips[1],
                            (resources, path) => motion.HeightClip = resources.Load<AnimationClip>(path));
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
            if (sheet.CharaPropList?.Any(g => g._keys.IsSwapBySkinType) == true)
                Props = sheet.CharaPropList.Select(group => ResolveProp(group, 0, null)).ToArray();
        }

        internal EffectKey[] EffectKeys(EffectTrack track)
        {
            var keys = Keys(track);
            EffectKey[] resolved = null;
            for (int i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                int slot = key._overrideCharaTimelineIndex;
                if (!key._isEnableOverrideByCharaTimeline || (uint)slot >= cast.Length) continue;
                var (_, type, character) = cast[slot];
                var rule = key._overrideDataList?.FirstOrDefault(r => r?._condition switch
                {
                    TimelineKeyEffectOverrideCondition_UniqueChara c => c._charaId == character,
                    TimelineKeyEffectOverrideCondition_CharaType c => c._charaType == type,
                    _ => false
                });
                if (rule?._propertyDataList?.FirstOrDefault() is not TimelineKeyEffectOverridePropertyDataVisible
                    { _isOverride: true } visibility) continue;
                resolved ??= (EffectKey[])keys.Clone();
                var copy = resolved[i] = key.CopyForTraining();
                copy._play = visibility._isVisible;
                copy._hide = !visibility._isVisible;
            }
            return resolved ?? keys;
        }

        private static UnityEngine.Object SelectClip(UnityEngine.Object source, UnityEngine.Object[] clips, int index)
        {
            if (!source || clips == null || index < 0 || index >= clips.Length) return source;
            var clip = clips[index];
            return clip && clip.name != "dummy" ? clip : source;
        }

        private PropGroup ResolveProp(PropGroup group, int scene, SingleModeScenarioRamenSettingParam ramen)
        {
            var keys = Keys(group._keys);
            bool recipe = ramen && group._keys.IsOverrideModelPrefab;
            if (!recipe && !group._keys.IsSwapBySkinType && !keys.Any(k => k._isEnableOverrideByCharaTimeline)) return group;
            // Worksheets are cached across replays with different casts.
            var track = group._keys.CopyForTraining();
            if (track._charaPropPrefab && (recipe || track.IsSwapBySkinType))
            {
                string original = track._charaPropPrefab.name.ToLowerInvariant();
                string name = recipe ? ramen.ReplaceProp(original) : original;
                int slot = track.AttachCharacterIndex;
                if (track.IsSwapBySkinType && (uint)slot < cast.Length)
                {
                    int character = cast[slot].Model;
                    var row = UmaDatabaseController.Instance.CharaData.Find(c => Convert.ToInt32(c["id"]) == character);
                    if (row != null)
                        name = System.Text.RegularExpressions.Regex.Replace(name, @"_[0-9]{2}$", $"_{Convert.ToInt32(row["skin"]):D2}");
                }
                if (name != original && name.StartsWith("pfb_chr_prop", StringComparison.Ordinal))
                    RequestVariant($"3d/chara/prop/{name.Substring("pfb_chr_".Length)}/{name}",
                        (resources, path) => track._charaPropPrefab = resources.Load<GameObject>(path));
            }
            track.thisList = keys.Select(Resolve).ToArray();
            return new PropGroup { _name = group._name, SearchId = group.SearchId, _keys = track };

            PropKey Resolve(PropKey source)
            {
                int slot = source._overrideCharaTimelineIndex;
                bool swapClip = recipe && track.IsOverrideAnimationClipWithPropId && source._clip;
                bool byActor = source._isEnableOverrideByCharaTimeline && (uint)slot < cast.Length &&
                    source._overrideDataList is { Length: > 0 };
                if (!byActor && !swapClip) return source;
                var (_, type, character) = byActor ? cast[slot] : default;
                var key = source.CopyForTraining();
                var rules = byActor ? source._overrideDataList : Array.Empty<TimelineKeyCharaPropOverrideData>();
                var rule = rules.FirstOrDefault(r => r?._condition switch
                {
                    TimelineKeyCharaPropOverrideCondition_UniqueChara c => c._charaId == character,
                    TimelineKeyCharaPropOverrideCondition_CharaType c => c._charaType == type,
                    _ => false
                });
                if (byActor && key.IsAttach) key.AttachIndex = rule?._charaTimelineIndex ?? slot;
                if (byActor && rule == null)
                {
                    // The viewer also permits partners outside the authored cast. A prop
                    // with explicit per-character visibility must not leak to those slots.
                    if (rules.All(r => r?._condition is TimelineKeyCharaPropOverrideCondition_UniqueChara &&
                        r._propertyDataList?.Any(p => p is TimelineKeyCharaPropOverridePropertyDataVisible { _isOverride: true }) == true))
                        key.IsVisible = false;
                }
                string actor = null;
                foreach (var property in rule?._propertyDataList ?? Array.Empty<object>())
                {
                    if (property is TimelineKeyCharaPropOverridePropertyDataVisible { _isOverride: true } visibility)
                        key.IsVisible = visibility._isVisible;
                    else if (property is TimelineKeyCharaPropOverridePropertyDataCharaAttach { _isOverride: true } attach)
                        key.AttachLocator = attach._attachLocatorName;
                    else if (property is TimelineKeyCharaPropOverridePropertyDataPropMotion { _isOverride: true })
                        actor = rule._condition is TimelineKeyCharaPropOverrideCondition_UniqueChara ? $"chr{character:D4}_00" : $"type{type:D2}";
                }
                if (swapClip || actor != null)
                    RequestSetVariant(scene, "prop", key._clip, actor,
                        (resources, path) => key._clip = resources.Load<AnimationClip>(path), swapClip ? ramen : null);
                return key;
            }
        }

        internal string SetCue(SoundKey key)
        {
            string cue = key._seData._id;
            var link = key._seCharaLinkSettings;
            var settings = key._seCharaTypeData;
            if (link?._enable != true || settings == null) return cue;
            var (character, type, _) = cast[link._charaTimelineIndex];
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

        private static string SetFolder(int scene) => scene switch
        {
            9 => "008_legend", 10 => "011_pioneer", 11 => "012_onsen", 1013 => "013_bc", 1014 => "014_ramen",
            _ => null
        };

        private void RequestSetVariant(int scene, string part, UnityEngine.Object clip, string actor,
            Action<StoryTimelineResources, string> bind, SingleModeScenarioRamenSettingParam ramen = null)
        {
            if (!clip || SetFolder(scene) is not string folder) return;
            string name = clip.name.ToLowerInvariant();
            var match = System.Text.RegularExpressions.Regex.Match(name, "^anm_set_(chr[0-9]+_[0-9]+|type[0-9]+)_");
            if (!match.Success) return;
            actor ??= match.Groups[1].Value;
            string motion = name.Replace(match.Value, $"anm_set_{actor}_");
            if (ramen) motion = ramen.ReplaceProp(motion);
            if (motion == name) return;
            string variant = actor.StartsWith("chr", StringComparison.Ordinal) ? "chara/" + actor : actor;
            RequestVariant($"3d/motion/set/{folder}/{part}/{variant}/{motion}", bind);
        }

        private void RequestVariant(string path, Action<StoryTimelineResources, string> bind)
        {
            if (!UmaViewerMain.Instance.AbList.ContainsKey(path)) return;
            if (!requests.TryGetValue(path, out var uses)) requests[path] = uses = new List<Action<StoryTimelineResources, string>>();
            uses.Add(bind);
        }

        private void RequestSetMotion(int slot, CharacterMotion source, int scene, int cut)
        {
            var (character, type, modelId) = cast[slot];
            var motion = source.CopyForTraining();
            Actors[(slot, motion._frame)] = motion;
            void Part(int flag, bool byCharacter, string part, UnityEngine.Object clip, Action<StoryTimelineResources, string> bind)
            {
                if (!clip) return;
                // Partner clips can request a model-specific motion independently of the type flags.
                if (byCharacter)
                {
                    RequestSetVariant(scene, part, clip, $"chr{modelId:D4}_00", bind);
                    return;
                }
                if (!source._isUseTypeMotion || (source._typeMotionFlags & flag) == 0) return;
                string folder = SetFolder(scene) ?? throw new InvalidOperationException($"Unknown set motion scene {scene}");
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
            Part(1, source._isUseSwapBodyMotionByCharaId, "body", source._bodyClips?.FirstOrDefault() ?? source._bodyClip,
                (resources, path) => motion._bodyClip = resources.Load<AnimationClip>(path));
            Part(2, source._isUseSwapFaceMotionByCharaId, "facial", source._facialClip,
                (resources, path) => motion._facialClip = resources.Load<DrivenKeyAnimation>(path));
            Part(4, source._isUseSwapPositionMotionByCharaId, "position", source._positionClip,
                (resources, path) => motion._positionClip = resources.Load<AnimationClip>(path));
            Part(16, source._isUseSwapEarMotionByCharaId, "facial", source._earClip,
                (resources, path) => motion._earClip = resources.Load<DrivenKeyAnimation>(path));
        }

        // JP GetCharacterAttachModelFilePath uses the actual model and generic
        // costume type/subtype.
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
