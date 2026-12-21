using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineSession : IDisposable
    {
        private readonly StoryTimelineResources resources;
        private readonly StoryTimelineMotionResolver motions = new StoryTimelineMotionResolver();
        private readonly StoryTranslationCatalog translations = Config.Instance.Language == Language.Cn ? new StoryTranslationCatalog() : null;
        private readonly List<StoryTimelineActor> actors = new List<StoryTimelineActor>();
        private readonly List<UmaDatabaseEntry> modelLoads = new List<UmaDatabaseEntry>();
        internal string ChoiceItemFormat { get; private set; }
        private readonly Dictionary<StoryTimelineTrainingCuttClipData, (TrainingEnvParam Parameter, string Background)> trainingStages =
            new Dictionary<StoryTimelineTrainingCuttClipData, (TrainingEnvParam, string)>();
        private readonly Dictionary<StoryTimelineTrainingCuttClipData, StoryTrainingMotions> trainingMotions =
            new Dictionary<StoryTimelineTrainingCuttClipData, StoryTrainingMotions>();
        private readonly Dictionary<string, List<LipSyncDataFile>> lipFiles = new Dictionary<string, List<LipSyncDataFile>>();
        private readonly GameObject root;
        private bool prepared;
        private int lastMotionFrame;
        private bool disposed;

        public StoryTimelinePlayback Playback { get; private set; }
        public StoryTimelineTranslation Translation { get; private set; }
        public StoryTimelineData Timeline => resources.Timeline;
        public StoryTimelineAudio Audio { get; }
        internal StoryTimelineTrainingCuttClipData TrainingCut { get; private set; }
        internal int TrainingStart { get; private set; }
        internal double TrainingElapsed { get; private set; }
        internal double TrainingSyncTime { get; private set; }
        private StoryTimelineTypes.StoryTimelineBlockData trainingBlock;
        private int trainingBlockStart;
        private bool syncOnPrologueAdvance;
        public int ExternalIntValue { get; }
        public StoryTimelineScene Scene { get; private set; }
        public StoryTimelineResources Resources => resources;
        public IReadOnlyList<StoryTimelineActor> Actors => actors.AsReadOnly();
        public Transform Root => root ? root.transform : null;
        public event Action<StoryTimelineTextClipData> TextStarted;
        internal event Action PresentationUpdated;
        internal bool MotionSeEnabled { get; set; } = true;

        public StoryTimelineSession(Transform parent = null, int externalIntValue = 0, StoryTimelineResources preparedResources = null)
        {
            resources = preparedResources ?? new StoryTimelineResources();
            ExternalIntValue = externalIntValue;
            root = new GameObject("StoryTimeline");
            root.transform.SetParent(parent, false);
            Audio = new StoryTimelineAudio(root.transform);
        }

        private static void ApplyCast(StoryTimelineData timeline, int trainee, int support, int homeActor,
            int? galleryCard, UmaDatabaseController database,
            IReadOnlyDictionary<int, (int Character, int Dress)> castOverrides)
        {
            // Change only the marked track on this session's instantiated timeline.
            // A fixed actor may share the placeholder ID in another group.
            foreach (var track in timeline.BlockList.SelectMany(block => block.RuntimeCharacterTracks))
            {
                if (!track.Enable || track.CharaId <= 0) continue;
                int id = track.IsTrainingOverride ? trainee : track.IsSupportCharaOverride ? support :
                    track.IsHomeMyPageCharaOverride ? homeActor : 0;
                if (id is < 1000 or > 9999) continue;
                if (id != track.CharaId) track.MobId = 0;
                track.CharaId = id;
                if (castOverrides?.ContainsKey(track.GroupIndex) != true)
                    (track.DressId, track.HeadId) = database.StoryCastDress(id, track.DressId, track.HeadId);
            }
            if (galleryCard.HasValue)
                ApplyGalleryDress(timeline, trainee, galleryCard.Value, database, castOverrides);
            if (castOverrides != null)
                foreach (var track in timeline.BlockList.SelectMany(block => block.RuntimeCharacterTracks))
                    if (track.Enable && track.CharaId > 0 && castOverrides.TryGetValue(track.GroupIndex, out var actor))
                    {
                        if (actor.Character != track.CharaId)
                        {
                            track.MobId = 0;
                            track.HeadId = 0;
                        }
                        track.CharaId = actor.Character;
                        track.DressId = actor.Dress;
                    }
        }

        // JP gallery uses the first block's actor tracks. A category 40 scenario
        // with a single fixed outfit target can supply its own character.
        private static void ApplyGalleryDress(StoryTimelineData timeline, int trainee, int card,
            UmaDatabaseController database, IReadOnlyDictionary<int, (int Character, int Dress)> castOverrides)
        {
            var heads = timeline.BlockList[0].RuntimeCharacterTracks;
            int target = trainee;
            if (int.TryParse(timeline.StoryId, out int storyId) && storyId / 10000000 == 40)
            {
                var marked = heads.Where(t => t.Enable && t.CharaId > 0 && t.IsTrainingDressOverride).Take(2).ToArray();
                if (marked.Length == 1 && !marked[0].IsTrainingOverride)
                    target = marked[0].CharaId;
            }

            if (target <= 0) return;
            var selected = database.StoryGalleryDress(trainee, card);
            var training = target == trainee ? selected : database.StoryGalleryDress(target, 0);
            foreach (var head in heads)
            {
                if (!head.Enable || castOverrides?.ContainsKey(head.GroupIndex) == true) continue;
                if (head.CharaId == target && head.IsTrainingDressOverride && training.Id > 0)
                {
                    head.DressId = training.Id;
                    head.HeadId = training.Head;
                }
                // JP applies the selected trainee's swimsuit after training overrides.
                if (head.CharaId == trainee && head.IsSwimsuitOverride && head.DressId == 4 && selected.Swimsuit)
                {
                    head.DressId = selected.Id;
                    head.HeadId = selected.Head;
                }
            }
        }

        public IEnumerator Prepare(string timelinePath, string resourceListPath, bool downloadMissing,
            Action<int, int, string> progress = null, IReadOnlyDictionary<int, (int Character, int Dress)> castOverrides = null,
            bool includeEventTitle = false, int trainee = 0, int support = 0, int homeActor = 0, int homeCameraPosition = 0,
            int homeTheme = 0, int homeResource = 0, int? galleryCard = null, LiveCharacterLoadData traineeModel = null,
            bool supportCard = false)
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(StoryTimelineSession));
            if (prepared)
                throw new InvalidOperationException("This StoryTimeline session is already prepared.");
            try
            {
                if (!resources.IsPrepared)
                    yield return resources.Prepare(timelinePath, resourceListPath, downloadMissing, progress);
                else if (resources.Timeline.name != System.IO.Path.GetFileName(timelinePath))
                    throw new InvalidOperationException("Preloaded resources belong to a different StoryTimeline.");
                if (resources.ResourceList.IsUseHomeMyPageCharaPartVoice)
                    yield return resources.PrepareHomeVoice(homeActor, downloadMissing, progress);
                ApplyCast(Timeline, trainee, support, homeActor, galleryCard, UmaDatabaseController.Instance, castOverrides);
                const string windPath = "3d/animator/ast_event_wind_power_rate";
                yield return resources.PrepareAdditional(new[] { windPath }, downloadMissing, progress);
                motions.InitializeWind(resources.Load<EventMotionWindPowerRate>(windPath));
                const string swapPath = "3d/animator/ast_event_swap_motion";
                if (UmaViewerMain.Instance.AbList.ContainsKey(swapPath))
                {
                    yield return resources.PrepareAdditional(new[] { swapPath }, downloadMissing, progress);
                    motions.Initialize(resources.Load<EventSwapMotionData>(swapPath));
                }
                var cast = Timeline.BlockList.SelectMany(block => block.RuntimeCharacterTracks)
                    .Where(track => track.Enable && track.CharaId > 0).GroupBy(track => track.GroupIndex)
                    .Select(group => group.First()).ToArray();
                var extraPaths = new HashSet<string> { "3d/animator/upperbodyanimationmask", "3d/animator/lowerbodyanimationmask", "3d/animator/drivenkeylocator",
                    "atlas/story/story", "atlas/common/common" };
                if (includeEventTitle) extraPaths.Add(StoryTimelineView.EventTitlePath);
                bool useHomeHall = IsHomeTalk
                    && !Timeline.BlockList.Any(block => block.BgTrack?.ClipList?.Any(clip => clip && clip.IsEnableClip) == true);
                var homeLayout = IsHomeTalk && homeCameraPosition > 0 && !Timeline.UseMayaCamera &&
                    !Timeline.BlockList.Any(block => block.CameraTrack?.ClipList?.Any(clip => clip && clip.IsEnableClip) == true)
                    ? JObject.Parse(UnityEngine.Resources.Load<TextAsset>("Story/home-layouts").text)[homeCameraPosition.ToString()]
                    : null;
                bool use3DHomeHall = false;
                if (useHomeHall)
                {
                    if (homeLayout != null)
                    {
                        resources.Hall = new StoryHomeHall();
                        yield return resources.Hall.Prepare(resources, homeCameraPosition, homeTheme, homeResource, downloadMissing, progress);
                        use3DHomeHall = resources.Hall.Environment;
                    }
                    if (!use3DHomeHall) extraPaths.Add(StoryTimelineScene.HomeHallPath);
                }
                bool loadFovSettings = Timeline.SceneType == 0 &&
                    UmaViewerMain.Instance.AbList.TryGetValue(StoryFovAdjustTarget.ResourcePath, out var fovEntry) &&
                    UmaViewerDownload.IsAssetCached(fovEntry);
                if (loadFovSettings) extraPaths.Add(StoryFovAdjustTarget.ResourcePath);
                var trainingClips = Timeline.BlockList.Select(block => block.TrainingCuttTrack)
                    .Where(track => track?.Enable == true && track.ClipList != null)
                    .SelectMany(track => track.ClipList.OfType<StoryTimelineTrainingCuttClipData>())
                    .Where(clip => clip && clip.IsEnableClip).Distinct().ToArray();
                var trainingEnvironments = trainingClips.GroupBy(TrainingEnvParam.PathFor).Where(group => group.Key != null).ToArray();
                var cuts = trainingClips.GroupBy(clip => clip.OrdinaryCutPath())
                    .Where(group => group.Key != null && UmaViewerMain.Instance.AbList.ContainsKey(group.Key)).ToArray();
                if (cuts.Length > 0)
                {
                    yield return resources.PrepareAdditional(cuts.Select(group => group.Key), downloadMissing, progress);
                    foreach (var group in cuts)
                    {
                        var data = resources.Load<GameObject>(group.Key).GetComponentInChildren<CutIn.Cutt.CutInTimelineController>(true)._data;
                        foreach (var clip in group)
                        {
                            var sheet = data._worksheetList.FirstOrDefault(item => item && item._enableAtRuntime && item._cuttIndex == clip.CutInContextList[0].CuttIndex);
                            if (!sheet) continue;
                            var bindings = new StoryTrainingMotions(clip.CutInContextList[0], sheet);
                            trainingMotions[clip] = bindings;
                            extraPaths.UnionWith(bindings.Paths);
                        }
                    }
                }
                if (trainingEnvironments.Length > 0)
                {
                    yield return resources.PrepareAdditional(trainingEnvironments.Select(group => group.Key), downloadMissing, progress);
                    foreach (var group in trainingEnvironments)
                    {
                        var parameter = resources.Load<TrainingEnvParam>(group.Key);
                        string path = parameter.MainPrefabPath();
                        if (path != null && UmaViewerMain.Instance.AbList.ContainsKey(path)) extraPaths.Add(path);
                        else path = null;
                        foreach (var clip in group) trainingStages[clip] = (parameter, path);
                    }
                }
                extraPaths.UnionWith(StoryTimelineScene.ResourcePaths(Timeline));
                extraPaths.UnionWith(Audio.ObjectSoundPaths(Timeline));
                Audio.InitializeBusParam(Timeline, out var music);
                // A training BGM request can have an empty or unrelated bank in the resource list.
                foreach (var cue in music)
                {
                    string path = "sound/b/" + cue.CueSheetName.ToLowerInvariant();
                    extraPaths.Add(path + ".acb");
                    if (UmaViewerMain.Instance.AbList.ContainsKey(path + ".awb")) extraPaths.Add(path + ".awb");
                }
                extraPaths.UnionWith(StoryTimelineActor.PropResourcePaths(Timeline));
                extraPaths.UnionWith(StoryTimelineActor.RandomMotionPaths());
                extraPaths.UnionWith(StoryTimelineView.WipeResourcePaths(Timeline));
                extraPaths.UnionWith(StoryTimelineView.UIAnimationPaths(Timeline));
                var choices = Timeline.BlockList.SelectMany(StoryTimelinePlayback.Texts)
                    .Where(text => text.ChoiceDataList?.Count > 0).SelectMany(text => text.ChoiceDataList).ToArray();
                if (choices.Length > 0)
                {
                    extraPaths.Add(StoryTimelineView.ChoiceFlashPath);
                    if (choices.Any(choice => choice.PropItemId > 0) && int.TryParse(Timeline.StoryId, out int storyId) && storyId > 0)
                        ChoiceItemFormat = UmaDatabaseController.Instance.StoryChoiceItemFormat(storyId);
                    foreach (var choice in choices)
                    {
                        var icons = StoryTimelineView.ChoiceIcons(choice, ChoiceItemFormat);
                        if (icons.Main != null) extraPaths.Add(icons.Main);
                        if (icons.Second != null) extraPaths.Add(icons.Second);
                    }
                    foreach (string sheet in new[] { "snd_sfx_story_000" })
                        foreach (string extension in new[] { ".acb", ".awb" })
                        {
                            string path = "sound/s/" + sheet + extension;
                            if (UmaViewerMain.Instance.AbList.ContainsKey(path)) extraPaths.Add(path);
                        }
                }
                var commentPath = StoryTimelineView.StreamingCommentPath(Timeline);
                if (commentPath != null) extraPaths.Add(commentPath);
                extraPaths.UnionWith(StoryTimelineAudio.EnvironmentPaths(Timeline));
                var ankleGroups = new HashSet<int>();
                var wristGroups = new HashSet<int>();
                var wetGroups = new HashSet<int>();
                var dirtGroups = new HashSet<int>();
                var eyeGroups = new Dictionary<int, HashSet<int>>();
                var heads = new Dictionary<int, HashSet<int>>();
                foreach (var block in Timeline.BlockList)
                    foreach (var track in block.RuntimeCharacterTracks.Where(track => track.Enable))
                    {
                        var member = track.CharaId > 0 ? track : cast.FirstOrDefault(value => value.GroupIndex == track.GroupIndex);
                        // Unassigned tracks may still contain editor motion keys (020003131).
                        if (member == null) continue;
                        ExpandSystemVoice(block, track, member.CharaId, member.DressId);
                        if (track.ClipList != null)
                            foreach (var key in track.ClipList.OfType<StoryTimelineCharaClipData>())
                            {
                                if (!key || !key.IsEnableClip) continue;
                                if (key.IsOverrideHeadId && key.HeadId != member.HeadId && member.CharaId >= 1000)
                                {
                                    if (!heads.TryGetValue(track.GroupIndex, out var ids))
                                        heads.Add(track.GroupIndex, ids = new HashSet<int>());
                                    ids.Add(key.HeadId);
                                }
                                if (key.IsWet) wetGroups.Add(track.GroupIndex);
                                if (key.IsDirt) dirtGroups.Add(track.GroupIndex);
                            }
                        if (track.StoryTimelineCharaFaceEyeTrackData?.ClipList?.OfType<StoryTimelineCharaFaceEyeClipData>()
                            .Any(key => key && key.IsEnableClip && !key.IsPupli) == true && !eyeGroups.ContainsKey(track.GroupIndex))
                            eyeGroups.Add(track.GroupIndex, new HashSet<int>());
                        foreach (var effect in StoryTimelineActor.FaceEffects(track))
                        {
                            if (effect.Action <= 0 || (effect.EffectType != 2 && effect.EffectType != 3)) continue;
                            if (!eyeGroups.TryGetValue(track.GroupIndex, out var clips))
                                eyeGroups.Add(track.GroupIndex, clips = new HashSet<int>());
                            clips.Add(effect.EffectType == 2 ? 1 : 0);
                        }
                        foreach (var motion in MotionClips(track))
                        {
                            if (StoryTimelineActor.HasAnkleIK(motion.Clip))
                                ankleGroups.Add(track.GroupIndex);
                            if (motion.Layer == 3 || motion.Layer == 0 && motion.Clip.Category != 3 ||
                                StoryTimelineActor.HasWristIK(motion.Clip))
                                wristGroups.Add(track.GroupIndex);
                            string path = motions.Resolve(member.CharaId, 0, motion.Clip, motion.Layer, member.DressId);
                            if (path != null)
                                extraPaths.Add(path);
                            string pose = motions.ResolvePose(member.CharaId, 0, motion.Clip, motion.Layer, member.DressId);
                            if (pose != null)
                                extraPaths.Add(pose);
                            string mixed = motions.ResolveMix(member.CharaId, 0, motion.Clip, motion.Layer, member.DressId);
                            if (mixed != null)
                                extraPaths.Add(mixed);
                        }
                    }
                foreach (var block in Timeline.BlockList)
                    foreach (var track in block.RuntimeCharacterTracks.Where(track => track.Enable))
                    {
                        var turns = track.StoryTimelineCharaTurnTrackData;
                        if (turns?.Enable == true && turns.ClipList != null)
                            foreach (var turn in turns.ClipList.OfType<StoryTimelineCharaTurnClipData>())
                                if (turn && turn.IsEnableClip)
                                {
                                    string name = StoryTimelineMotionResolver.TurnMotionName(turn);
                                    if (!string.IsNullOrEmpty(name))
                                        extraPaths.Add(motions.ResolveTurn(name));
                                }
                        foreach (var ear in track.StoryTimelineCharaFaceEarTrackData?.ClipList?.OfType<StoryTimelineCharaFaceEarClipData>() ?? Enumerable.Empty<StoryTimelineCharaFaceEarClipData>())
                            if (ear && ear.IsEnableClip && ear.FaceInfoList1.Count > 0)
                            {
                                string path = StoryTimelineEarMotion.Path(ear.FaceInfoList1[0].Name);
                                if (path != null)
                                    extraPaths.Add(path);
                            }
                    }
                if (wristGroups.Count > 0) extraPaths.Add(StoryTimelineActor.FKGroupPath);
                var motionSePaths = extraPaths.Select(StoryMotionSe.PathForMotion).Where(path => path != null).ToArray();
                if (motionSePaths.Length > 0)
                {
                    extraPaths.UnionWith(motionSePaths);
                    if (UmaViewerMain.Instance.AbList.ContainsKey(StoryMotionSe.CommonDressPath))
                        extraPaths.Add(StoryMotionSe.CommonDressPath);
                    foreach (string sheet in cast.Select(member => StoryMotionSe.CharacterSheet(member.CharaId)).Append(StoryMotionSe.CommonSheet))
                    {
                        string path = "sound/s/" + sheet;
                        if (UmaViewerMain.Instance.AbList.ContainsKey(path + ".acb")) extraPaths.Add(path + ".acb");
                        if (UmaViewerMain.Instance.AbList.ContainsKey(path + ".awb")) extraPaths.Add(path + ".awb");
                    }
                }
                foreach (var clip in Timeline.BlockList.Where(block => block.TrainingCuttTrack?.Enable == true)
                    .SelectMany(block => block.TrainingCuttTrack.ClipList.OfType<StoryTimelineTrainingCuttClipData>()))
                {
                    var context = clip.CutInContextList?.FirstOrDefault();
                    if (context == null || clip.OrdinaryCutPath() == null) continue;
                    extraPaths.UnionWith(StoryTrainingMotions.SoundPaths(context));
                }
                yield return resources.PrepareAdditional(extraPaths, downloadMissing, progress);
                if (downloadMissing)
                {
                    var additives = StoryTimelineScene.AdditivePaths(resources).Distinct().ToArray();
                    if (additives.Length != 0) yield return StoryTimelineResources.FetchOptional(additives, progress);
                }
                yield return resources.PrepareMinis(trainee, traineeModel?.CharaEntry.Id ?? 0, downloadMissing, progress);
                BindSystemVoiceLengths();
                Translation = translations?.Load(timelinePath, Timeline) ?? StoryTimelineTranslation.Untranslated(Timeline);
                if (galleryCard.HasValue) Translation.BindEventItems(Timeline, UmaDatabaseController.Instance);
                Audio.PrepareObjectSounds();
                if (choices.Length > 0) Audio.PrepareChoiceSounds();
                foreach (var bindings in trainingMotions.Values) bindings.Load(resources);
                if (extraPaths.Contains(StoryMotionSe.CommonDressPath))
                    Audio.InitializeMotionSe(resources.Load<MotionSeCommonDressId>(StoryMotionSe.CommonDressPath));
                yield return Audio.PrepareTimelineSounds(Timeline, progress);
                var floors = Timeline.BlockList.SelectMany(block => block.BgTrack?.ClipList?.OfType<StoryTimelineBgClipData>() ?? Enumerable.Empty<StoryTimelineBgClipData>())
                    .Where(clip => clip && clip.IsEnableClip).Select(clip => clip.FloorMaterialId).Append(0).Distinct().ToArray();
                // Cached/missing cue lookups must not each cost a rendered frame.
                double motionAudioSlice = Time.realtimeSinceStartupAsDouble;
                var motionAudioKeys = new HashSet<(int, int, int, int, string, bool)>();
                foreach (string path in motionSePaths.Distinct())
                    foreach (var key in resources.Load<SoundEffectTimeline>(path).KeyframeArray ?? Array.Empty<SoundEffectTimeline.Keyframe>())
                        foreach (var member in cast.GroupBy(member => (member.CharaId, member.DressId)).Select(group => group.First()))
                            foreach (int floor in floors)
                            {
                                if (!motionAudioKeys.Add((member.CharaId, member.DressId, floor,
                                    key.Type, key.DefaultCueName, key.UseCueNameAsSheetName))) continue;
                                Audio.PrepareMotionSound(member.CharaId, member.DressId, floor, key);
                                if (Time.realtimeSinceStartupAsDouble - motionAudioSlice >= .004)
                                {
                                    progress?.Invoke(0, 1, "Motion audio");
                                    yield return null;
                                    motionAudioSlice = Time.realtimeSinceStartupAsDouble;
                                }
                            }
                if (resources.Hall?.Music is {} homeMusic)
                {
                    if (music.Length == 0) music = new[] { homeMusic };
                    else resources.Hall.Music = null;
                }
                for (int index = 0; index < music.Length; index++)
                {
                    var cue = music[index];
                    progress?.Invoke(index, music.Length, cue.CueSheetName + "/" + cue.CueName);
                    Audio.PrepareBgm(cue.CueSheetName, cue.CueName);
                    yield return null;
                }
                var environmentSheets = new Queue<string>(StoryTimelineAudio.EnvironmentCues(Timeline).Select(cue => cue.Sheet).Distinct());
                var loadedEnvironmentSheets = new HashSet<string>(environmentSheets);
                while (environmentSheets.Count > 0)
                    foreach (string sheet in StoryEnvironmentCue.Dependencies(environmentSheets.Dequeue()))
                        if (loadedEnvironmentSheets.Add(sheet))
                        {
                            string path = "sound/s/" + sheet.ToLowerInvariant();
                            var paths = new List<string> { path + ".acb" };
                            if (UmaViewerMain.Instance.AbList.ContainsKey(path + ".awb")) paths.Add(path + ".awb");
                            yield return resources.PrepareAdditional(paths, downloadMissing, progress);
                            environmentSheets.Enqueue(sheet);
                        }
                foreach (var cue in StoryTimelineAudio.EnvironmentCues(Timeline))
                {
                    Audio.PrepareEnvironment(cue.Sheet, cue.Cue);
                    yield return null;
                }
                var voices = StoryTimelineAudio.VoiceCues(Timeline).ToArray();
                double voiceSlice = Time.realtimeSinceStartupAsDouble;
                for (int index = 0; index < voices.Length; index++)
                {
                    var text = voices[index];
                    progress?.Invoke(index, voices.Length, text.VoiceSheetId + "/" + text.CueId);
                    Audio.ResolveVoice(text.VoiceSheetId, text.CueId, resources,
                        text.VoiceSelection(StoryTimelinePlayback.TrainerDifference), text.Pan3dAngle);
                    if (Time.realtimeSinceStartupAsDouble - voiceSlice >= .008)
                    {
                        yield return null;
                        voiceSlice = Time.realtimeSinceStartupAsDouble;
                    }
                }
                Scene = new StoryTimelineScene(resources, root.transform, useHomeHall,
                    loadFovSettings ? resources.Load<StoryFovAdjustTarget>(StoryFovAdjustTarget.ResourcePath) : null, Audio, homeLayout, use3DHomeHall);
                var main = UmaViewerMain.Instance;
                var database = UmaDatabaseController.Instance;
                foreach (var member in cast)
                {
                    // Keep the script cast intact for dialogue, voice and motion lookup.
                    bool replace = traineeModel != null && member.CharaId == trainee &&
                        (supportCard ? member.IsTrainingOverride :
                            member.IsTrainingDressOverride || member.IsTrainingOverride &&
                            (traineeModel.CharaEntry.Id != trainee || member.DressId == trainee * 100 + 1));
                    var character = replace ? traineeModel.CharaEntry : member.CharaId == 1 && member.MobId > 0
                        ? UmaViewerBuilder.Instance.ResolveStoryLiveCharacter(member.MobId, true)
                        : main.Characters.FirstOrDefault(value => value.Id == member.CharaId);
                    bool audience = member.CharaId == 900;
                    if (character == null && !audience)
                        throw new InvalidOperationException("Story character is not available: " + member.CharaId);
                    // Keep authored uniforms on the trainee. For a selected outfit use the complete
                    // Gacha Set costume/head pair, including the NPC 00 body and its Story master row.
                    int modelDress = !replace ? member.DressId : traineeModel.MasterDressId > 0
                        ? traineeModel.MasterDressId : character.Id * 100 + 1;
                    var dress = database.ReadDressData(modelDress);
                    if (dress == null)
                        throw new InvalidOperationException("Story dress is not available: " + modelDress);
                    string costume = replace ? traineeModel.CostumeId : LiveFormationLoader.CostumeForDress(dress, character, database);
                    StoryTimelineActor actor = null;
                    bool ankle = ankleGroups.Contains(member.GroupIndex);
                    bool wrist = wristGroups.Contains(member.GroupIndex);
                    yield return PrepareModel(member.HeadId);
                    if (heads.TryGetValue(member.GroupIndex, out var alternatives))
                        foreach (var headId in alternatives)
                            yield return PrepareModel(headId);
                    Scene.RegisterActor(actor);

                    IEnumerator PrepareModel(int headId)
                    {
                        string head = replace && headId == member.HeadId ? traineeModel.HeadCostumeId : headId.ToString("D2");
                        if (replace && !main.AbList.ContainsKey(UmaDatabaseController.HeadPath +
                            $"chr{character.Id}_{head}/pfb_chr{character.Id}_{head}")) head = traineeModel.HeadCostumeId;
                        UmaContainerCharacter model = null;
                        UmaAssetManager.LoadTracked(modelLoads, () => model = audience
                            ? UmaViewerBuilder.Instance.CreateStoryAudience(member, costume, root.transform)
                            : UmaViewerBuilder.Instance.CreatePlaybackCharacter(character, costume, head,
                                root.transform, CharacterBuild.Story(modelDress, replace ? 0 : member.CharaDressColorSetId,
                                    replace ? 0 : member.DressColorId)));
                        if (!model.Body || !model.UmaAnimator || !model.FaceDrivenKeyTarget)
                        {
                            UnityEngine.Object.Destroy(model.gameObject);
                            throw new InvalidOperationException("Story model could not be constructed: " + member.CharaId + "/" + costume);
                        }
                        model.LiveMasterDressId = modelDress;
                        yield return resources.PrepareAdditional(StoryTimelineActor.ModelControlResourcePaths(model), downloadMissing, progress);
                        model.EnableEyeTracking = false;
                        model.isAnimatorControl = true;
                        if (model.UmaFaceAnimator)
                        {
                            model.UmaFaceAnimator.runtimeAnimatorController = null;
                            model.UmaFaceAnimator.enabled = false;
                        }
                        if (actor == null)
                        {
                            actor = new StoryTimelineActor(model, member.GroupIndex, resources, motions, Scene, ankle, wrist,
                                replace ? member : null) { HeadSubId = headId };
                            actors.Add(actor);
                            actor.PrepareCostume(member);
                        }
                        else actor.AddHead(headId, model, ankle, wrist);
                        if (eyeGroups.TryGetValue(member.GroupIndex, out var eyeClips))
                        {
                            var holder = model.Head.GetComponent<AssetHolder>();
                            var omit = holder?.Get<CharaHeadModelOmitSetting>("omit_setting");
                            if (!omit || !omit.IsEyeHighlightAnimation)
                            {
                                model.LiveEyeHighlight ??= Live.LiveEyeHighlightController.Create(model);
                                if (model.LiveEyeHighlight != null)
                                {
                                    var paths = eyeClips.Where(id => !holder?.Get<AnimationClip>("anm_eye" + id.ToString("D2")))
                                        .Select(id => Live.LiveEyeHighlightController.ClipPath(model, id));
                                    yield return resources.PrepareAdditional(paths, downloadMissing, progress);
                                    foreach (int id in eyeClips) model.LiveEyeHighlight.PrepareClip(id);
                                }
                            }
                        }
                        if (dirtGroups.Contains(member.GroupIndex))
                            yield return model.PrepareStoryDirt(downloadMissing, resources);
                        if (wetGroups.Contains(member.GroupIndex))
                            yield return actor.PrepareWetTextures(downloadMissing, headId);
                        yield return null;
                    }
                }
                Playback = new StoryTimelinePlayback(Timeline, Translation)
                {
                    GalleryContinuous = true
                };
                Playback.TextDifferenceFlag |= 32 | 64 | 4096 | 8192;
                Scene.PreparePostEffects(Playback);
                Playback.BlockEntered += EnterBlock;
                Playback.TimeAdvanced += AdvanceTime;
                Playback.TextBlockAdvanced += SyncTrainingTime;
                Playback.Seeked += () => { foreach (var actor in actors) actor.RequestSpringCare(); };
                Playback.Sample += Sample;
                Playback.TextStarted += StartText;
                Playback.Finished += Audio.StopVoice;
                Playback.Finished += Audio.StopMotionSounds;
                Playback.Finished += Audio.StopTimedWipe;
                Playback.Finished += FinishTraining;
                prepared = true;
            }
            finally
            {
                if (!prepared)
                    Dispose();
            }
        }

        public void Advance(double deltaTime)
        {
            if (!prepared || disposed)
                throw new InvalidOperationException("Prepare the StoryTimeline session before advancing it.");
            if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            Audio.SetPaused(Playback.Paused);
            Playback.Advance(deltaTime);
            if (disposed) return;
            bool presenting = !Playback.Paused && Playback.State != StoryPlaybackState.Stopped && Playback.State != StoryPlaybackState.Finished;
            if (presenting)
            {
                double step = deltaTime;
                foreach (var actor in actors)
                    actor.Present(Playback.BlockFrame, Playback.PresentationFrame, Playback.PresentationOffset, (float)step,
                        Playback.State == StoryPlaybackState.WaitingForChoice || Playback.State == StoryPlaybackState.WaitingForInput,
                        (float)(Playback.WaitingCurrentTime * StoryTimelinePlayback.FramesPerSecond));
                Scene.AdvanceBackground();
                Scene.Sample(Playback.BlockFrame, Playback.PresentationFrame,
                    (float)(Playback.WaitingCurrentTime * StoryTimelinePlayback.FramesPerSecond), (float)step,
                    Playback.HighSpeedType == StoryHighSpeedType.HighSpeedX4);
                foreach (var actor in actors)
                    actor.PresentGaze(Playback.BlockFrame, (float)step);
                Scene.AdvanceObjects((float)step);
                Scene.AdvanceSingleImageParticles((float)step);
            }
            if (Playback.State == StoryPlaybackState.Stopped)
            {
                EndTraining(false);
                Audio.StopMotionSounds();
                Audio.StopTimedWipe();
            }
            PresentationUpdated?.Invoke();
            // Use this frame's fade and Flash state, including the first uncovered frame.
            if (presenting)
                foreach (var actor in actors)
                    actor.PresentMotionSe(Audio, Playback.BlockFrame, Playback.PresentationOffset, MotionSeEnabled);
            Audio.Synchronize();
        }

        private void EnterBlock(StoryTimelineTypes.StoryTimelineBlockData block)
        {
            int start = Playback.FrameCount - Playback.BlockFrame;
            if (trainingBlock != null && block.BlockIndex == trainingBlock.BlockIndex + 1)
            {
                var previous = trainingBlock.TrainingCuttTrack;
                var tail = previous?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineTrainingCuttClipData>(
                    previous.ClipList, start - trainingBlockStart - 1) : null;
                if (tail && trainingBlockStart + tail.StartFrame + tail.ClipLength > start)
                    StartTraining(tail, trainingBlockStart + tail.StartFrame);
            }
            else if (TrainingCut)
            {
                EndTraining(block.BlockIndex != 0);
            }
            if (trainingBlock == null && resources.Hall?.Music is {} music)
                Audio.PlayBgm(music.CueSheetName, music.CueName);
            trainingBlock = block;
            trainingBlockStart = start;
            lastMotionFrame = 0;
            Audio.EnterBlock(block, start);
            Scene.EnterBlock(block, Playback.FrameCount - Playback.BlockFrame);
            foreach (var actor in actors)
                actor.EnterBlock(block.RuntimeCharacterTracks.FirstOrDefault(track => track.GroupIndex == actor.GroupIndex), block.BlockIndex, Playback);
        }

        private void AdvanceTime(double deltaTime)
        {
            if (TrainingCut) TrainingElapsed += deltaTime;
            Scene.AdvanceLoopBackground((float)deltaTime, Playback.PresentationFrame);
            Audio.Advance(deltaTime);
            Playback.VoicePlaying = Audio.VoicePlaying;
            Scene.StillVoicePlaying = Audio.VoicePlaying;
            Scene.StillVoiceTime = Audio.VoiceTime;
            FinishTrainingIfDue();
        }

        internal (GameObject Background, TrainingEnvParam Environment) TrainingStage(StoryTimelineTrainingCuttClipData clip) =>
            trainingStages.TryGetValue(clip, out var stage)
                ? (stage.Background != null ? resources.Load<GameObject>(stage.Background) : null, stage.Parameter)
                : default;

        internal StoryTrainingMotions TrainingMotions(StoryTimelineTrainingCuttClipData clip) =>
            trainingMotions.TryGetValue(clip, out var bindings) ? bindings : null;

        internal void SyncPrologueTap(bool advancing)
        {
            syncOnPrologueAdvance = advancing;
            CatchUpTraining();
        }

        private void SyncTrainingTime()
        {
            bool prologueTap = syncOnPrologueAdvance;
            syncOnPrologueAdvance = false;
            if (!TrainingCut || !prologueTap && (TrainingCut.PlayCuttType != 0 || !TrainingCut.IsSyncTimeOnNextBlock)) return;
            CatchUpTraining();
        }

        private void CatchUpTraining()
        {
            var target = Playback.CurrentTime - (TrainingStart + TrainingCut.DelayFrame) * StoryTimelinePlayback.FrameDuration;
            if (target <= TrainingElapsed) return;
            TrainingElapsed = TrainingSyncTime = target;
        }

        private void Sample(float deltaTime)
        {
            FinishTrainingIfDue();
            var track = Playback.Block.TrainingCuttTrack;
            var cut = track?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineTrainingCuttClipData>(
                track.ClipList, Playback.BlockFrame) : null;
            int start = cut ? trainingBlockStart + cut.StartFrame : 0;
            if (cut && Playback.FrameCount >= start + cut.ClipLength) cut = null;
            if (cut && Playback.Block.BlockIndex == 1 && cut.StartFrame == 0)
                StartTraining(cut, start);
            Audio.SampleSounds(Playback.BlockFrame, Playback.AutoPlay, Playback.IsHighSpeedMode);
            if (cut) StartTraining(cut, start);
            int motionFrame = Playback.BlockFrame + Playback.WaitingFrameCount;
            foreach (var actor in actors)
                actor.Sample(Playback.BlockFrame, Playback.WaitingFrameCount, motionFrame - lastMotionFrame);
            lastMotionFrame = motionFrame;
            Scene.Sample(Playback.BlockFrame, Playback.BlockFrame, Playback.WaitingFrameCount,
                highSpeed: Playback.HighSpeedType == StoryHighSpeedType.HighSpeedX4);
            foreach (var actor in actors)
                actor.UpdateLighting(Playback.BlockFrame);
            if (deltaTime == 0f)
            {
                foreach (var actor in actors)
                    actor.Present(Playback.BlockFrame, Playback.PresentationFrame, 0f, 0f, false);
                foreach (var actor in actors)
                    actor.PresentGaze(Playback.BlockFrame, 0f);
            }
            Scene.Camera.enabled = true;
        }

        private void StartTraining(StoryTimelineTrainingCuttClipData cut, int start)
        {
            if (TrainingCut == cut && TrainingStart == start) return;
            FinishTraining();
            TrainingCut = cut;
            TrainingStart = start;
            TrainingElapsed = Playback.CurrentTime - (start + cut.DelayFrame) * StoryTimelinePlayback.FrameDuration;
            TrainingSyncTime = 0;
            Scene.IgnoreAdjustFov = cut.IsIgnoreAdjustFov;
            if (cut.PlayCuttType == 0 || cut.PlayCuttType == 1)
                Audio.BeginTrainingEnvironment();
        }

        private void FinishTraining() => EndTraining(true);

        private void FinishTrainingIfDue()
        {
            const float secondsPerFrame = 0.0333333f;
            if (TrainingCut && (float)Playback.CurrentTime - TrainingStart * secondsPerFrame >= TrainingCut.ClipLength * secondsPerFrame)
                FinishTraining();
        }

        private void EndTraining(bool playReservedEnvironment)
        {
            syncOnPrologueAdvance = false;
            if (!TrainingCut) return;
            TrainingCut = null;
            Scene.IgnoreAdjustFov = false;
            Audio.EndTrainingEnvironment(playReservedEnvironment);
        }

        // TalkGallery addresses the primary and secondary speakers by track, including track zero.
        internal bool IsHomeTalk => Timeline.name.StartsWith("hometimeline_", StringComparison.OrdinalIgnoreCase);

        private void StartText(StoryTimelineTextClipData text)
        {
            if (Playback.IsHighSpeedMode) Audio.StopVoice();
            else Audio.PlayVoice(text, Playback.TextDifferenceFlag);
            var positions = (text.TalkerPosition ?? "").Split(',');
            var subIds = (text.SubCharaId ?? "").Split(',');
            var subSheets = (text.VoiceSubSheetId ?? "").Split(',');
            var recipients = new Dictionary<StoryTimelineActor, LipSyncDataFile>();
            var stillRecipients = new Dictionary<int, LipSyncDataFile>();
            foreach (var actor in actors) actor.ClearPuppetVoices();
            if (Audio.VoicePlaying)
            {
                BindLipSync(text.CharaId, positions[0].Trim(), text.VoiceSheetId, (text.FeaturesFlag & (1 << 15)) != 0);
                for (int index = 0; index < subIds.Length; index++)
                {
                    bool prop = subIds[index].Contains("prop");
                    if (int.TryParse(subIds[index].Replace("prop", ""), out int id))
                        BindLipSync(id, index + 1 < positions.Length ? positions[index + 1].Trim() : "",
                            index < subSheets.Length && !string.IsNullOrWhiteSpace(subSheets[index])
                                ? subSheets[index].Trim() : text.VoiceSheetId, prop);
                }
            }
            foreach (var actor in actors)
                actor.StartLipSync(recipients.TryGetValue(actor, out var file) ? file : null, text);
            Scene.StillVoicePlaying = Audio.VoicePlaying;
            Scene.StillVoiceTime = Audio.VoiceTime;
            Scene.StartStillLipSync(text, stillRecipients);
            Playback.VoicePlaying = Audio.VoicePlaying;
            if (!text.VoiceOnly) TextStarted?.Invoke(text);

            void BindLipSync(int id, string position, string sheet, bool prop)
            {
                if (prop)
                {
                    var voice = ResolveLipSync(text, sheet);
                    if (voice != null)
                        foreach (var actor in actors)
                            if (position.Length == 0 || actor.IsAtStation(position, Playback.BlockFrame))
                                actor.BindPuppetVoice(id, voice, text);
                    return;
                }
                if (IsHomeTalk)
                {
                    var speaker = actors.FirstOrDefault(actor => actor.GroupIndex == id);
                    if (speaker != null)
                        recipients[speaker] = ResolveLipSync(text, sheet);
                    return;
                }
                if (id <= 0 || id > 90000) return;
                var lipFile = ResolveLipSync(text, sheet);
                if (lipFile != null)
                    stillRecipients[id] = lipFile;
                foreach (var actor in actors)
                    if (actor.CharacterId == id &&
                        (position.Length == 0 || actor.IsAtStation(position, Playback.BlockFrame)))
                    {
                        if (lipFile != null)
                            recipients[actor] = lipFile;
                    }
            }
        }

        private LipSyncDataFile ResolveLipSync(StoryTimelineTextClipData text, string sheet)
        {
            if (text.CueId < 0 || string.IsNullOrEmpty(sheet))
                return null;
            if (!lipFiles.TryGetValue(sheet, out var files))
            {
                string suffix = "/" + (sheet.Contains("_") ? "home_" : "story_") + sheet;
                var entry = resources.ResourceList.ResourcePathList.FirstOrDefault(item => item.Path.StartsWith("lipsync/", StringComparison.OrdinalIgnoreCase) &&
                    item.Path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
                // A group line may name optional secondary sheets omitted
                // from the shipped pack. Native looks them up independently.
                if (entry == null || !UmaViewerMain.Instance.AbList.ContainsKey(entry.Path.ToLowerInvariant()))
                    return null;
                files = new List<LipSyncDataFile>();
                LipSyncDataFile.SetLipSyncPackFile(resources.Load<TextAsset>(entry.Path), files);
                lipFiles.Add(sheet, files);
            }
            int gender = (text.DifferenceFlag & 2) != 0 ? 1 : (text.DifferenceFlag & 4) != 0 ? 2 : 0;
            int variation = text.VoiceSelector == "Second_Voice" ? 1 : 0;
            var candidates = files.Where(file => file.dataId == text.CueId).ToArray();
            return candidates.FirstOrDefault(file => file.gender == gender && file.variation == variation) ??
                (candidates.Length == 1 ? candidates[0] : candidates.FirstOrDefault(file => file.gender == 0 && file.variation == 0));
        }

        private static IEnumerable<(StoryTimelineMotionClipDataBase Clip, int Layer)> MotionClips(StoryTimelineTypes.StoryTimelineCharaTrackData track)
        {
            foreach (var (layer, clips) in StoryTimelineActor.MotionTracks(track))
                if (clips != null)
                    foreach (var clip in clips.OfType<StoryTimelineMotionClipDataBase>())
                        if (clip && clip.IsEnableClip)
                            yield return (clip, layer);
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            Playback?.Stop();
            foreach (var actor in actors)
                actor.Dispose();
            actors.Clear();
            foreach (var clip in voiceClips) UnityEngine.Object.Destroy(clip);
            voiceClips.Clear();
            Audio.Dispose();
            Scene?.Dispose();
            UmaAssetManager.ReleaseTracked(modelLoads);
            resources.Dispose();
            translations?.Dispose();
            UnityEngine.Object.Destroy(root);
        }
    }
}
