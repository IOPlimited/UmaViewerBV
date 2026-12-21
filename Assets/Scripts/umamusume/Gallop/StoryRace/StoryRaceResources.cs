using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace Gallop
{
    public sealed class StoryRaceResources : IDisposable
    {
        private readonly IReadOnlyDictionary<string, int> retainedReferences;
        private readonly List<UmaDatabaseEntry> loads = new List<UmaDatabaseEntry>();
        private bool preparing, prepared, downloadMissingTextures;
        internal CommercialRace Commercial { get; private set; }
        public EpisodeCourseEventTable Performance { get; private set; }
        public RaceSerializedParam Replay { get; private set; }
        internal bool IsWetWeather => Replay.weather is 3 or 4;
        internal GameObject MultiCameraPrefab { get; private set; }
        private const string MultiCameraPath = "race/storyrace/pfb_storyrace_multicamera";
        public StoryRaceTextAsset Text { get; private set; }
        private readonly Dictionary<int, string> displayLines = new();
        internal string DisplayLine(int wordNo) => displayLines.TryGetValue(wordNo, out var value) ? value : string.Empty;
        public StoryRaceReplayData ReplayData { get; private set; }
        public StoryRaceRoster Roster { get; private set; }
        public StoryRaceCourseInfo CourseInfo { get; private set; }
        internal int StorySection { get; private set; }
        public StoryRaceCourse Course { get; private set; }
        public StoryRacePlayback Playback { get; private set; }
        public IReadOnlyList<UmaDatabaseEntry> EnvironmentEntries => environmentEntries;
        public IReadOnlyList<UmaDatabaseEntry> MotionEntries => motionEntries;
        internal readonly Dictionary<int, AnimationClip[]> RunClips = new();
        internal AnimationClip FarRunClip { get; private set; }
        internal readonly Dictionary<int, AnimationClip> StartClips = new();
        internal readonly Dictionary<int, AnimationClip> OverrunClips = new();
        internal readonly Dictionary<int, AnimationClip> FinishStarts = new();
        internal readonly Dictionary<int, AnimationClip> FinishLoops = new();
        internal readonly Dictionary<string, UmaDatabaseEntry> SurfaceTextures = new Dictionary<string, UmaDatabaseEntry>();
        internal JToken EnvironmentProfile { get; private set; }
        internal CourseEnvParam CourseEnvironment { get; private set; }
        internal Texture AudienceTexture { get; private set; }
        internal readonly Dictionary<int, Texture2D> StillTextures = new();
        private readonly Dictionary<Texture2D, Texture2D> gradingTextures = new();

        // Forced anisotropic filtering samples across slices of the packed color LUT.
        // Keep the original bundle texture untouched and share one copy across cameras.
        internal Texture2D GradingTexture(Texture2D source)
        {
            if (!source || source.anisoLevel == 0 || QualitySettings.anisotropicFiltering != AnisotropicFiltering.ForceEnable ||
                (SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.Basic) == 0) return source;
            if (gradingTextures.TryGetValue(source, out var copy)) return copy;
            copy = new Texture2D(source.width, source.height, source.graphicsFormat,
                UnityEngine.Experimental.Rendering.TextureCreationFlags.None)
            {
                name = "Story race grading " + source.name,
                filterMode = source.filterMode,
                wrapMode = source.wrapMode,
                anisoLevel = 0
            };
            gradingTextures.Add(source, copy);
            Graphics.CopyTexture(source, 0, 0, copy, 0, 0);
            return copy;
        }
        internal string AudiencePath { get; private set; }
        internal GameObject GateBase { get; private set; }
        internal GameObject ResultBoardPrefab { get; private set; }
        internal Texture ResultCourseIcon { get; private set; }
        internal Sprite[] ResultSprites { get; private set; }
        internal readonly Dictionary<int, AnimationClip> AudienceMotions = new();
        internal GameObject ShadowPrefab { get; private set; }
        internal GameObject FootSmokePrefab { get; private set; }
        internal readonly Dictionary<string, GameObject> GoalPrefabs = new();
        internal GameObject FlagPrefab { get; private set; }
        internal GameObject WeatherPrefab { get; private set; }
        internal readonly List<GameObject> CourseEffects = new();
        internal Material CircleShadow { get; private set; }
        internal Material RunShadow { get; private set; }
        internal GameObject GatePanel { get; private set; }
        internal GameObject GateLamp { get; private set; }
        internal int GateHorseCount => Replay.race_horse_num > 0 ? Replay.race_horse_num : ReplayData.HorseCount;
        internal LightProbeData CourseProbes { get; private set; }
        internal CoursePostFilmSetGroup.PostFilmParamSet PostFilmSet { get; private set; }
        internal int EnvironmentSeason { get; private set; }
        internal bool HasFluctuationNoise { get; private set; }
        internal const string PostFilmPath = "race/postfilmset/ast_postfilmset";
        internal GameObject SkyPrefab { get; private set; }
        internal string VoiceSheet { get; private set; }
        private readonly List<UmaDatabaseEntry> environmentEntries = new List<UmaDatabaseEntry>();
        private readonly List<UmaDatabaseEntry> motionEntries = new List<UmaDatabaseEntry>();
        public bool Finished => Playback != null && Playback.State == StoryRacePlayback.PlaybackState.Finished;
        private bool disposed;

        public bool Prepared => prepared;

        public StoryRaceResources(IReadOnlyDictionary<string, int> retainedReferences)
        { this.retainedReferences = retainedReferences; }

        private void PrepareDisplayLines(int raceId)
        {
            string[] translated = null;
            if (Config.Instance.Language == Language.Cn)
            {
                using var catalog = new StoryTranslationCatalog();
                translated = catalog.LoadRace(raceId);
            }
            // Arrays follow serialized order. Choice -1 in 020005132 is between words 20 and 21.
            var lines = Text.textData ?? Array.Empty<StoryRaceTypes.Key>();
            displayLines.Clear();
            for (int index = 0; index < lines.Length; ++index)
            {
                var line = lines[index];
                if (line == null || displayLines.ContainsKey(line.key)) continue;
                string value = translated != null && index < translated.Length ? translated[index] : null;
                if (string.IsNullOrWhiteSpace(value)) value = line.text;
                displayLines.Add(line.key, (value ?? string.Empty).Replace("\\n", "\n"));
            }
        }

        internal void LoadTracked(Action action) => UmaAssetManager.LoadTracked(loads, action);

        public IEnumerator Warm(string performancePath, int storyRaceId, bool downloadMissing,
            Action<int, int, string> progress = null)
        {
            ThrowIfDisposed();
            if (preparing || prepared) throw new InvalidOperationException("StoryRace resources are already being prepared.");
            preparing = true;
            downloadMissingTextures = downloadMissing;
            try
            {
                var roots = new List<UmaDatabaseEntry>();
                AddEntry(performancePath, roots);
                AddEntry($"race/storyrace/racereplay/ast_storyrace_replay_{storyRaceId:D9}", roots);
                AddEntry($"race/storyrace/text/storyrace_{storyRaceId:D9}", roots);
                if (roots.Count != 3)
                    throw new FileNotFoundException("StoryRace performance, replay or text resource is unavailable.");
                VoiceSheet = $"snd_voi_storyrace_{storyRaceId:D9}";
                var audio = new List<UmaDatabaseEntry>();
                AddEntry($"sound/s/{VoiceSheet}.acb", audio);
                AddEntry($"sound/s/{VoiceSheet}.awb", audio);
                var entries = roots.SelectMany(entry => UmaAssetManager.SearchAB(UmaViewerMain.Instance, entry))
                    .Where(entry => entry != null).GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First()).ToArray();
                if (downloadMissing)
                    yield return UmaViewerDownload.DownloadAssets(entries.Concat(audio).ToList(), progress);
                ThrowIfDisposed();
                if (!UmaViewerMain.Instance.AbList.ContainsKey($"sound/s/{VoiceSheet}.acb"))
                    throw new FileNotFoundException("StoryRace CueSheet is not indexed: " + VoiceSheet);
                var missing = entries.Concat(audio).Where(entry => !UmaViewerDownload.IsAssetCached(entry)).Select(entry => entry.Name).ToArray();
                if (missing.Length != 0)
                    throw new FileNotFoundException("StoryRace dependencies are unavailable: " + string.Join(", ", missing));
                for (int index = 0; index < entries.Length; index++)
                {
                    ThrowIfDisposed();
                    var entry = entries[index];
                    UmaAssetManager.LoadTracked(loads, () => UmaAssetManager.LoadAssetBundle(entry));
                    progress?.Invoke(index + 1, entries.Length, entry.Name);
                    if ((index & 7) == 7) yield return null;
                }
                Performance = Load<EpisodeCourseEventTable>(performancePath);
                // Load the replay/text assets as part of the same owner even before
                // their consumers are attached. This mirrors RaceLoaderStory's path
                // registration and prevents a later lazy load after the fade.
                Replay = Load<RaceSerializedParam>($"race/storyrace/racereplay/ast_storyrace_replay_{storyRaceId:D9}");
                Text = Load<StoryRaceTextAsset>($"race/storyrace/text/storyrace_{storyRaceId:D9}");
                PrepareDisplayLines(storyRaceId);
                yield return WarmChoiceUI(downloadMissing, progress);
                if (Performance.StillParam != null)
                {
                    foreach (int id in Performance.StillParam.Select(k => k.Id).Distinct())
                    {
                        string path = $"race/storyrace/still/{storyRaceId:D9}/storyrace_still_{storyRaceId:D9}_{id:D2}";
                        if (!UmaViewerMain.Instance.AbList.TryGetValue(path, out var still)) continue;
                        yield return WarmEnvironmentAssets(new[] { still }, downloadMissing, progress,
                            () => StillTextures[id] = Load<Texture2D>(path));
                    }
                }
                yield return PrepareFluctuationNoise(downloadMissing, progress);
                ReplayData = StoryRaceReplayData.Decode(Replay.race_scenario);
                Roster = new StoryRaceRoster(Replay, ReplayData, Performance);
                StorySection = UmaDatabaseController.Instance.ReadStoryRaceSection(storyRaceId);
                CourseInfo = UmaDatabaseController.Instance.ReadStoryRaceCourseInfo(Replay.race_instance_id);
                yield return WarmRace(downloadMissing, progress);
                if (Performance.eventParam?.Any(k => k.eventType == 0 || k.eventType == 2) == true)
                    yield return WarmFootSmoke(downloadMissing, progress);
                if (Performance.AudienceParamArray?.Length > 0)
                    yield return WarmAudienceMotions(downloadMissing, progress);
                if (Performance.ResultBoardParamArray?.Any(k => k.IsVisibleBoard) == true)
                    yield return WarmResultBoard(downloadMissing, progress);
                if (CourseEnvironment && Performance.GateParamArray?.Any(k => k.IsVisibleStartGate) == true)
                    yield return WarmGate(downloadMissing, progress);
                if (Replay.race_horse_data == null || Replay.race_horse_data.Length == 0)
                    throw new InvalidDataException("StoryRace replay roster is empty.");
                Playback = new StoryRacePlayback(Performance);
                prepared = true;
            }
            finally
            {
                preparing = false;
                if (!prepared) Dispose();
            }
        }

        internal IEnumerator WarmCommercial(CommercialRace commercial, RaceSerializedParam source,
            LiveCharacterLoadData trainee, LiveCharacterLoadData model, bool downloadMissing, Action<int, int, string> progress)
        {
            ThrowIfDisposed();
            if (preparing || prepared) throw new InvalidOperationException("Race is already prepared.");
            preparing = true;
            downloadMissingTextures = downloadMissing;
            try
            {
                Commercial = commercial;
                // The bundle may be shared with the next viewing. Only the local cast is editable.
                Replay = UnityEngine.Object.Instantiate(source);
                ReplayData = StoryRaceReplayData.Decode(Replay.race_scenario);
                CourseInfo = UmaDatabaseController.Instance.ReadStoryRaceCourseInfo(Replay.race_instance_id);
                Performance = ScriptableObject.CreateInstance<EpisodeCourseEventTable>();
                yield return commercial.Bind(this, trainee, model, downloadMissing, progress);
                Roster = new StoryRaceRoster(Replay, ReplayData, Performance);
                yield return WarmRace(downloadMissing, progress);
                commercial.BindLighting(Performance, PostFilmSet);
                if (RunClips.Count != Roster.HorseCount || !commercial.IsPoster && StartClips.Count != Roster.HorseCount)
                    throw new InvalidDataException("CM runner motions are incomplete for " + source.name);
                if (!commercial.IsPoster)
                {
                    if (CourseEnvironment) yield return WarmGate(downloadMissing, progress);
                    if (!GateBase || !GatePanel) throw new InvalidDataException("Missing CM starting gate or sign: " + source.name);
                }
                Playback = new StoryRacePlayback(Performance);
                prepared = true;
            }
            finally
            {
                preparing = false;
                if (!prepared) Dispose();
            }
        }

        private IEnumerator WarmRace(bool downloadMissing, Action<int, int, string> progress)
        {
            // BuildParam.fromReplay first derives season from the race
            // date; type-3 replay only overrides it for nonzero values < 6.
            EnvironmentSeason = Replay.season != 0 && Replay.season < 6 ? Replay.season : CourseInfo.Season;
            yield return WarmCourse(CourseInfo, downloadMissing, progress);
            yield return WarmEnvironment(Replay, downloadMissing, progress);
            if (CourseEnvironment)
                yield return WarmCourseEffects(downloadMissing, progress);
            yield return WarmRunMotions(downloadMissing, progress);
            yield return WarmShadows(downloadMissing, progress);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            prepared = false;
            Playback?.Dispose();
            MultiCameraPrefab = null;
            if (Commercial != null)
            {
                UnityEngine.Object.Destroy(Performance);
                UnityEngine.Object.Destroy(Replay);
                Commercial = null;
            }
            Performance = null;
            Replay = null;
            Text = null;
            displayLines.Clear();
            ReplayData = null;
            Roster = null;
            CourseInfo = null;
            Course = null;
            Playback = null;
            environmentEntries.Clear();
            motionEntries.Clear();
            RunClips.Clear();
            FarRunClip = null;
            StartClips.Clear();
            OverrunClips.Clear();
            FinishStarts.Clear();
            FinishLoops.Clear();
            SurfaceTextures.Clear();
            StillTextures.Clear();
            foreach (var texture in gradingTextures.Values) UnityEngine.Object.Destroy(texture);
            gradingTextures.Clear();
            CourseEnvironment = null;
            AudienceTexture = null;
            AudiencePath = null;
            GateBase = GatePanel = GateLamp = null;
            ResultBoardPrefab = null;
            ResultCourseIcon = null;
            ResultSprites = null;
            AudienceMotions.Clear();
            ShadowPrefab = null;
            FootSmokePrefab = null;
            GoalPrefabs.Clear();
            FlagPrefab = null;
            WeatherPrefab = null;
            CourseEffects.Clear();
            CircleShadow = RunShadow = null;
            CourseProbes = null;
            SkyPrefab = null;
            PostFilmSet = null;
            HasFluctuationNoise = false;
            if (retainedReferences != null) UmaAssetManager.ReleaseTracked(loads, retainedReferences);
            else UmaAssetManager.ReleaseTracked(loads);
            loads.Clear();
        }

        internal T Load<T>(string path) where T : UnityEngine.Object
        {
            ThrowIfDisposed();
            if (!UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry))
                throw new FileNotFoundException("StoryRace resource is not in the resource index: " + path);
            var bundle = UmaAssetManager.Get(entry);
            if (!bundle) throw new InvalidDataException("StoryRace bundle was not warmed: " + path);
            var asset = bundle.LoadAllAssets<T>().FirstOrDefault();
            if (!asset) throw new InvalidDataException("StoryRace asset is missing from: " + path);
            return asset;
        }

        private IEnumerator PrepareFluctuationNoise(bool downloadMissing, Action<int, int, string> progress)
        {
            if (Performance.CharacterAuraParamArray?.Any(g => g?.AuraParamArray?.Any(k => k.IsEnable) == true) != true &&
                Performance.FlucturationParamArray?.Any(k => k.IsEnable && k.IsOverrideCommonParam) != true &&
                Performance.CameraFlucturationParamArray?.Any(k => k.IsEnable && k.IsOverrideCommonParam) != true &&
                Performance.FadeCameraFlucturationParamArray?.Any(k => k.IsEnable && k.IsOverrideCommonParam) != true &&
                Performance.MultiCameraFlucturationParamArray?.Any(g => g?.CourseFlucturationParamArray?.Any(
                    k => k.IsEnable && k.IsOverrideCommonParam) == true) != true)
                yield break;
            // FluctuationPass and AuraPass own the bundle references. Only prepare the file here.
            const string path = "imageeffect/fluctuation/noise";
            if (UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry))
            {
                if (downloadMissing)
                    yield return UmaViewerDownload.DownloadAssets(new List<UmaDatabaseEntry> { entry }, progress);
                ThrowIfDisposed();
                HasFluctuationNoise = UmaViewerDownload.IsAssetCached(entry);
            }
            if (!HasFluctuationNoise)
                Debug.LogWarning("StoryRace noise-dependent effects disabled because the texture is unavailable: " + path);
        }

        private IEnumerator WarmChoiceUI(bool downloadMissing, Action<int, int, string> progress)
        {
            if (!(Performance.choiceParam?.Any(k => k?.WordArray?.Length > 0) ?? false)) yield break;
            var paths = new[] { StoryChoiceButton.FlashPath, "atlas/story/story", "atlas/common/common",
                "sound/s/snd_sfx_story_000.acb", "sound/s/snd_sfx_story_000.awb" };
            var roots = paths.Select(path => UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry) ? entry :
                throw new FileNotFoundException("StoryRace native choice resource is not indexed: " + path)).ToArray();
            var entries = roots.SelectMany(entry => UmaAssetManager.SearchAB(UmaViewerMain.Instance, entry))
                .GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToArray();
            if (downloadMissing) yield return UmaViewerDownload.DownloadAssets(entries.ToList(), progress);
            foreach (var entry in entries)
            {
                ThrowIfDisposed();
                if (!UmaViewerDownload.IsAssetCached(entry))
                    throw new FileNotFoundException("StoryRace native choice resource is unavailable: " + entry.Name);
                if (entry.IsAssetBundle) UmaAssetManager.LoadTracked(loads, () => UmaAssetManager.LoadAssetBundle(entry));
            }
        }

        private static void AddEntry(string path, ICollection<UmaDatabaseEntry> entries)
        {
            if (!string.IsNullOrEmpty(path) && UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry)) entries.Add(entry);
        }

        private IEnumerator WarmCourse(StoryRaceCourseInfo info, bool downloadMissing, Action<int, int, string> progress)
        {
            int type = Commercial == null ? 1 : 0;
            string lane = info.Lane(type), overRun = info.OverRun(type);
            var roots = new List<UmaDatabaseEntry>();
            AddEntry(lane, roots);
            AddEntry(overRun, roots);
            if (roots.Count != 2) throw new FileNotFoundException("StoryRace authored course lane is unavailable: " + lane);
            var entries = roots.SelectMany(entry => UmaAssetManager.SearchAB(UmaViewerMain.Instance, entry))
                .GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToArray();
            if (downloadMissing) yield return UmaViewerDownload.DownloadAssets(entries.ToList(), progress);
            foreach (var entry in entries)
            {
                ThrowIfDisposed();
                if (!UmaViewerDownload.IsAssetCached(entry))
                    throw new FileNotFoundException("StoryRace course dependency is unavailable: " + entry.Name);
                UmaAssetManager.LoadTracked(loads, () => UmaAssetManager.LoadAssetBundle(entry));
            }
            var main = Load<CourseLaneAnim>(lane);
            var over = Load<CourseLaneAnim>(overRun);
            if (main.Distance != info.Distance)
                throw new InvalidDataException("StoryRace authored lane distance differs from the race course: " + lane);
            Course = new StoryRaceCourse(info.TrackId, info.Distance, info.Ground, info.Around, main, over, info.RunUp);
        }

        private IEnumerator WarmEnvironment(RaceSerializedParam replay, bool downloadMissing, Action<int, int, string> progress)
        {
            // RaceLoaderCourseUtil varies scenery only. The authored lanes still
            // belong to the original race_course_set.
            if (replay.race_track_variation_id > 0)
            {
                int scenery = CourseInfo.TrackId + 1000 * replay.race_track_variation_id;
                yield return WarmTrack(scenery, replay, downloadMissing, progress);
                if (environmentEntries.Count != 0) yield break;
                Debug.LogWarning($"StoryRace missing course variant {scenery}, using {CourseInfo.TrackId}");
                SurfaceTextures.Clear();
                CourseEnvironment = null;
                EnvironmentProfile = null;
                SkyPrefab = null;
            }
            yield return WarmTrack(CourseInfo.TrackId, replay, downloadMissing, progress);
        }

        private IEnumerator WarmTrack(int trackId, RaceSerializedParam replay, bool downloadMissing, Action<int, int, string> progress)
        {
            bool optional = trackId != CourseInfo.TrackId;
            string track = trackId.ToString("D5");
            string courseEnvironmentPath = null;
            string skyPath = null;
            string prefix = $"3d/env/race/race{track}/race{track}_";
            string basePath = $"{prefix}0000/pfb_env_race{track}_0000_002";
            var index = UmaViewerMain.Instance.AbList;
            if (!index.TryGetValue(basePath, out var baseCourse))
            {
                if (optional) yield break;
                throw new FileNotFoundException("StoryRace base course prefab is unavailable: " + basePath);
            }
            environmentEntries.Add(baseCourse);
            var profiles = Resources.Load<TextAsset>("RaceEnvironment");
            if (profiles)
            {
                var data = JObject.Parse(profiles.text);
                var variants = data.Properties().Where(p => p.Name.StartsWith($"ast_race{track}_", StringComparison.Ordinal)
                    && (int?)p.Value["sky"] > 0).ToArray();
                int climateId = EnvironmentSeason * 100 + replay.weather * 10 + CourseInfo.Time;
                var variant = variants.FirstOrDefault(p => p.Name.EndsWith($"_{climateId:D3}", StringComparison.Ordinal))
                    ?? variants.FirstOrDefault(p => (int)p.Value["sky"] / 10 == climateId / 10)
                    ?? variants.FirstOrDefault();
                EnvironmentProfile = variant?.Value;
                if (EnvironmentProfile != null)
                {
                    courseEnvironmentPath = $"race/env/race{track}/{variant.Name}";
                    string skyTrack = ((int)EnvironmentProfile["skyTrack"]).ToString("D5");
                    skyPath = $"3d/env/race/race{skyTrack}/race{skyTrack}_9000/pfb_env_race{skyTrack}_9000_{(int)EnvironmentProfile["sky"]:D3}";
                }
            }

            // CourseBg.InitSkydome chooses the performance's own prefab first.
            // Older episodes may request a legacy dome absent from the local cache.
            var setting = Performance.runtimeSetting;
            SkyPrefab = setting?.UniqueSkydomePrefab;
            if (!SkyPrefab && skyPath != null && setting?.IsUseLegacySkydome == true &&
                index.TryGetValue(skyPath + "_legacy", out var legacy))
            {
                yield return WarmEnvironmentAssets(new[] { legacy }, downloadMissing, progress,
                    () => SkyPrefab = Load<GameObject>(legacy.Name));
            }

            if (courseEnvironmentPath != null)
                yield return WarmProbeAsset<CourseEnvParam>(courseEnvironmentPath, downloadMissing, progress,
                    environment => CourseEnvironment = environment);

            // RaceLoaderCourseTree uses the environment's tree ID, which can
            // differ from both the sky and the full weather/time variant.
            int climate = Mathf.Clamp(EnvironmentSeason, 0, 9) * 100 + Mathf.Clamp(replay.weather, 0, 9) * 10 + CourseInfo.Time;
            var partName = new System.Text.RegularExpressions.Regex(
                $"^{prefix}(?<group>[06])000/pfb_env_race{track}_\\k<group>(?<part>[0-9]{{3}})_(?<climate>[0-9]{{3}})$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            var parts = index.Where(pair => pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(pair => (Match: partName.Match(pair.Key), Entry: pair.Value))
                .Where(part => part.Match.Success)
                .Select(part => (Id: part.Match.Groups["group"].Value + part.Match.Groups["part"].Value,
                    Climate: int.Parse(part.Match.Groups["climate"].Value), part.Entry))
                .Where(part => part.Id != "0000")
                .GroupBy(part => part.Id, StringComparer.Ordinal)
                .OrderBy(part => part.Key, StringComparer.Ordinal);
            foreach (var part in parts)
            {
                // 0001 contains the separate grass meshes. The ordinary turf is in 0000.
                if (part.Key == "0001")
                {
                    if (Performance.UseGrassFur && Performance.GrassParamArray?.Length > 0)
                    {
                        var grass = part.FirstOrDefault(v => v.Climate == CourseInfo.Time).Entry;
                        if (grass != null) environmentEntries.Add(grass);
                    }
                    continue;
                }
                var selected = part.OrderBy(variant => variant.Climate == climate ? 0 : variant.Climate == 0 ? 1 : 2)
                    .ThenBy(variant => variant.Climate).First().Entry;
                if (part.Key == "6000" && CourseEnvironment)
                {
                    var tree = part.FirstOrDefault(v => v.Climate == CourseEnvironment.treeResourceId).Entry;
                    if (tree != null && tree != selected)
                    {
                        var dependencies = UmaAssetManager.SearchAB(UmaViewerMain.Instance, tree);
                        if (downloadMissing) yield return UmaViewerDownload.DownloadAssets(dependencies, progress);
                        ThrowIfDisposed();
                        if (dependencies.All(UmaViewerDownload.IsAssetCached)) selected = tree;
                        else Debug.LogWarning("StoryRace missing tree variant " + tree.Name + ", using " + selected.Name);
                    }
                }
                environmentEntries.Add(selected);
            }
            foreach (string path in new[] {
                "3d/motion/racemain/body/type01/anm_rac_type01_run02_base",
                "3d/motion/racemain/body/type99/anm_rac_type12_run05_base",
                "3d/motion/racemain/body/type99/anm_rac_type12_run03_base" })
                if (UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry)) AddUnique(motionEntries, entry);

            string texturePrefix = $"{prefix}0000/textures/tex_env_race{track}_0000_";
            foreach (string surface in new[] { "base00", "turf00", "turf00_sub", "dirt00", "dirt00_sub" })
                foreach (int variant in new[] { climate, EnvironmentSeason * 100 + 10 + CourseInfo.Time, 112 })
                    if (index.TryGetValue($"{texturePrefix}{variant:D3}_{surface}", out var entry))
                    {
                        SurfaceTextures.Add(surface, entry);
                        break;
                    }

            if (!index.TryGetValue(PostFilmPath, out var postFilmEntry))
                throw new FileNotFoundException("StoryRace PostFilmSet is not indexed: " + PostFilmPath);
            var roots = environmentEntries.Concat(motionEntries).Concat(SurfaceTextures.Values).Append(postFilmEntry);
            UmaDatabaseEntry defaultSky = null;
            if (!SkyPrefab && skyPath != null && index.TryGetValue(skyPath, out defaultSky))
                roots = roots.Append(defaultSky);
            bool ready = !optional;
            yield return WarmEnvironmentAssets(roots, downloadMissing, progress, optional ? () => ready = true : null);
            if (!ready)
            {
                environmentEntries.Clear();
                yield break;
            }
            if (defaultSky != null) SkyPrefab = Load<GameObject>(defaultSky.Name);
            yield return WarmGoals(track, climate, downloadMissing, progress);
            // RaceLoaderCourseFlag.Load selects the shared type 0 flag for all venues.
            const string flagPath = "3d/env/race/race00000/race00000_8000/pfb_env_race00000_8000_000";
            if (index.TryGetValue(flagPath, out var flag))
                yield return WarmEnvironmentAssets(new[] { flag }, downloadMissing, progress,
                    () => FlagPrefab = Load<GameObject>(flagPath));
            if (CourseEnvironment)
            {
                int audience = CourseInfo.AudienceType;
                if (CourseEnvironment.IsUseCar)
                {
                    // GetCourseCarPath uses the restricted-entry variant for audiences 70 and 80.
                    int group = audience is 70 or 80 ? 90 : audience;
                    string path = $"{prefix}10000/pfb_env_race{track}_10{group:D3}_{CourseEnvironment.CarPrefabId:D3}";
                    if (index.TryGetValue(path, out var cars))
                        yield return WarmEnvironmentAssets(new[] { cars }, downloadMissing, progress,
                            () => environmentEntries.Add(cars));
                }
                int textureGroup = audience is 70 or 80 ? 10 : 0;
                string prefab = $"{prefix}7000/pfb_env_race{track}_7{audience:D3}_{CourseEnvironment.audiencePrefabId:D3}";
                string texture = $"{prefix}7000/textures/tex_env_race{track}_7{textureGroup:D3}_{CourseEnvironment.audienceTextureId:D3}_alpha00";
                if (index.TryGetValue(prefab, out var stands) && index.TryGetValue(texture, out var atlas))
                    yield return WarmEnvironmentAssets(new[] { stands, atlas }, downloadMissing, progress, () =>
                    {
                        AudienceTexture = Load<Texture>(texture);
                        AudiencePath = prefab;
                        environmentEntries.Add(stands);
                    });
            }
            if (Performance.cameraSwitchParam?.Any(k => k.enableMultiCamera?.Any(enabled => enabled) == true) == true &&
                index.TryGetValue(MultiCameraPath, out var multi))
                yield return WarmEnvironmentAssets(new[] { multi }, downloadMissing, progress,
                    () => MultiCameraPrefab = Load<GameObject>(MultiCameraPath));
            if (courseEnvironmentPath != null)
            {
                int id = CourseEnvironment ? CourseEnvironment.lightProbeId : 0;
                if (id > 0)
                {
                    string path = $"race/probe/race{track}/lpb_race{track}_{id:D3}";
                    yield return WarmProbeAsset<LightProbeData>(path, downloadMissing, progress,
                        data => CourseProbes = data);
                }
            }
            // Time comes from race_instance, not a fixed daytime constant.
            // Serialized StoryRace has no sub-weather override.
            PostFilmSet = Load<CoursePostFilmSetGroup>(PostFilmPath).Select(
                replay.race_instance_id, EnvironmentSeason, CourseInfo.Time, replay.weather);
        }

        private IEnumerator WarmGoals(string track, int climate, bool downloadMissing, Action<int, int, string> progress)
        {
            var index = UmaViewerMain.Instance.AbList;
            string PathFor(int category, int number, int variant) =>
                $"3d/env/race/race{track}/race{track}_{category}000/pfb_env_race{track}_{category}{number:D3}_{variant:D3}";

            // RaceLoaderCourseGoalGate.GetGoalGateType and GetCourseGoalFlowerPath.
            // Both tracks have their own holders, including the unused surface.
            for (int ground = 1; ground <= 2; ++ground)
            {
                string suffix = ground == 1 ? "turf" : "dirt";
                bool racing = ground == CourseInfo.Ground;
                int gate = racing ? CourseInfo.GoalGate : 0;
                yield return Warm("pos_goal_" + suffix, PathFor(ground + 1, gate, 0));

                int flower = racing || CourseInfo.AudienceType == 4 ? CourseInfo.GoalFlower : 0;
                int category = ground + 3;
                string path = PathFor(category, flower, 0);
                if (flower == 0)
                {
                    int season = EnvironmentSeason * 100;
                    foreach (int variant in new[] { climate, climate - CourseInfo.Time, season + CourseInfo.Time, season })
                    {
                        path = PathFor(category, 0, variant);
                        if (index.ContainsKey(path)) break;
                    }
                }
                yield return Warm("pos_goal_flower_" + suffix, path);
            }

            IEnumerator Warm(string holder, string path)
            {
                if (index.TryGetValue(path, out var entry))
                    yield return WarmEnvironmentAssets(new[] { entry }, downloadMissing, progress,
                        () => GoalPrefabs.Add(holder, Load<GameObject>(path)));
            }
        }

        private IEnumerator WarmCourseEffects(bool downloadMissing, Action<int, int, string> progress)
        {
            // Update the world-space slot only when enabled. The race-only slot
            // is independent of the episode's IsEnabledCourseEffect flag.
            var world = Performance.runtimeSetting?.IsEnabledCourseEffect == false
                ? null : CourseEnvironment.courseAttachEffectName;
            // RaceQualitySettings.get_IsUseRichWeather excludes StoryRace.
            yield return Warm(CourseEnvironment.courseEffectName, prefab => WeatherPrefab = prefab);
            yield return Warm(world, CourseEffects.Add);
            yield return Warm(CourseEnvironment.CourseAttachEffectNameOnlyRace, CourseEffects.Add);

            IEnumerator Warm(string name, Action<GameObject> bind)
            {
                if (string.IsNullOrEmpty(name)) yield break;
                string path = "3d/effect/env/pfb_eff_env_" + name.ToLowerInvariant();
                if (UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry))
                    yield return WarmEnvironmentAssets(new[] { entry }, downloadMissing, progress,
                        () => bind(Load<GameObject>(path)));
            }
        }

        internal IEnumerator ApplyWetTextures(IEnumerable<Material> materials)
        {
            return UmaContainerCharacter.LoadWetTextures(materials, downloadMissingTextures, entry =>
            {
                LoadTracked(() => UmaAssetManager.LoadAssetBundle(entry));
                return Load<Texture2D>(entry.Name);
            }, (material, property, wet, _) => material.SetTexture(property, wet));
        }

        private IEnumerator WarmFootSmoke(bool downloadMissing, Action<int, int, string> progress)
        {
            var index = UmaViewerMain.Instance.AbList;
            string path = Performance.runtimeSetting?.ReplacedFootEffectPath?.ToLowerInvariant();
            if (string.IsNullOrEmpty(path))
            {
                // ResourcePath.ConvertTimeAndWeatherForFootEffect and GetFootEffectName.
                int time = CourseInfo.Time switch { 1 or 2 => 1, 3 => 2, 4 => 3, _ => 0 };
                int weather = IsWetWeather ? 2 : Replay.weather switch { 1 => 1, 2 => 3, _ => 0 };
                string ground = CourseInfo.Ground == 1 ? "turf" : "dirt";
                string PathFor(int track) => $"3d/effect/race/game/pfb_eff_{track:D5}_{ground}_{time:D2}_{weather:D2}";
                path = PathFor(CourseInfo.TrackId);
                if (!index.ContainsKey(path)) path = PathFor(0);
            }
            if (!index.TryGetValue(path, out var entry)) yield break;
            yield return WarmEnvironmentAssets(new[] { entry }, downloadMissing, progress,
                () => FootSmokePrefab = Load<GameObject>(path));
        }

        private IEnumerator WarmShadows(bool downloadMissing, Action<int, int, string> progress)
        {
            const string prefab = "3d/effect/chara/pfb_eff_chr_shadow_01";
            const string circle = "3d/effect/chara/mtl_eff_chr_shadow_circle";
            const string run = "3d/effect/chara/mtl_eff_chr_shadow_detail";
            var index = UmaViewerMain.Instance.AbList;
            if (!index.TryGetValue(prefab, out var p) || !index.TryGetValue(circle, out var c) ||
                !index.TryGetValue(run, out var r)) yield break;
            yield return WarmEnvironmentAssets(new[] { p, c, r }, downloadMissing, progress, () =>
            {
                ShadowPrefab = Load<GameObject>(prefab);
                CircleShadow = Load<Material>(circle);
                RunShadow = Load<Material>(run);
            });
        }

        private IEnumerator WarmRunMotions(bool downloadMissing, Action<int, int, string> progress)
        {
            const string swapPath = "race/racemain/ast_race_swap_motion";
            const string farPath = "3d/motion/racemain/body/type00/anm_rac_type00_run_far_plus";
            var index = UmaViewerMain.Instance.AbList;
            if (index.TryGetValue(farPath, out var far))
                yield return WarmEnvironmentAssets(new[] { far }, downloadMissing, progress,
                    () => FarRunClip = Load<AnimationClip>(farPath));
            RaceSwapMotionData swaps = null;
            if (index.TryGetValue(swapPath, out var swap))
                yield return WarmEnvironmentAssets(new[] { swap }, downloadMissing, progress,
                    () => swaps = Load<RaceSwapMotionData>(swapPath));

            var groups = new Dictionary<string, AnimationClip[]>();
            var singles = new Dictionary<string, AnimationClip>();
            foreach (var member in Roster.Slots)
            {
                if (member == null || member.SkipModel || member.IsOther) continue;
                var horse = member.Horse;
                var id = UmaDatabaseController.Instance.ReadLiveRunMotionIdentity(new CharaEntry
                {
                    IsMob = horse.MobId > 0,
                    Id = horse.MobId > 0 ? horse.MobId : horse.CharaId
                });
                var paths = Live.Cutt.LiveRunMotionResources.GetPaths(id.Personality, id.RunningType,
                    horse.race_dress_id, swaps).Select(path => path.ToLowerInvariant()).ToArray();
                // All three paths have the same type and style. A partial set
                // must not mix a runner's stride with a different fallback set.
                if (!groups.TryGetValue(paths[0], out var clips))
                {
                    if (paths.All(index.ContainsKey))
                    {
                        var entries = paths.Select(path => index[path]).Where(entry => !motionEntries.Contains(entry));
                        yield return WarmEnvironmentAssets(entries, downloadMissing, progress,
                            () => clips = paths.Select(Load<AnimationClip>).ToArray());
                    }
                    groups.Add(paths[0], clips);
                }
                if (clips != null) RunClips.Add(member.Slot, clips);

                var motions = Performance.CharacterMotionGroupArray;
                if (member.Slot >= (motions?.Length ?? 0)) continue;
                var keys = motions[member.Slot]?.MotionParamArray;
                if (keys == null) continue;
                if (keys.Any(StoryRaceMotionSample.IsStart))
                {
                    // RaceModelController.Init picks a leading foot once per runner.
                    string foot = UnityEngine.Random.Range(0, 10) < 5 ? "l" : "r";
                    yield return WarmSingle($"start_go_{foot}", 2, id.Personality, StartClips);
                }
                if (keys.Any(StoryRaceMotionSample.IsOverrun))
                {
                    string turn = CourseInfo.Turn is 1 or 3 ? "r" : "l";
                    int personality = horse.MobId > 0 ? id.Personality :
                        UmaDatabaseController.Instance.ReadRaceMotionPersonality(horse.CharaId, 4);
                    yield return WarmSingle($"overrun01_loop_{turn}", 0, personality, OverrunClips);
                    // Only OverRun01 can enter OverRunFinishStart. Non-player
                    // story runners use pattern 02 regardless of finish order.
                    if (!horse.is_user && keys.Where((key, i) => i > 0 &&
                        StoryRaceMotionSample.IsOverrun(keys[i - 1])).Any(key => StoryRaceMotionSample.RunState(key) == 11))
                    {
                        yield return WarmSingle($"overrun02_start_{turn}", 0, personality, FinishStarts);
                        yield return WarmSingle($"overrun02_loop_{turn}", 0, personality, FinishLoops);
                    }
                }

                IEnumerator WarmSingle(string suffix, int category, int personality, Dictionary<int, AnimationClip> target)
                {
                    var replacement = swaps ? swaps.SwapDataArray.FirstOrDefault(row =>
                        row.DressId == horse.race_dress_id && (row.Category & (1 << category)) != 0) : null;
                    int folder = replacement != null ? 99 : personality;
                    int type = replacement?.Type ?? personality;
                    string path = $"3d/motion/racemain/body/type{folder:D2}/anm_rac_type{type:D2}_{suffix}";
                    if (!singles.TryGetValue(path, out var single))
                    {
                        if (index.TryGetValue(path, out var entry))
                            yield return WarmEnvironmentAssets(new[] { entry }, downloadMissing, progress,
                                () => single = Load<AnimationClip>(path));
                        singles.Add(path, single);
                    }
                    if (single) target.Add(member.Slot, single);
                }
            }
        }

        private IEnumerator WarmAudienceMotions(bool downloadMissing, Action<int, int, string> progress)
        {
            var types = Performance.AudienceParamArray
                .SelectMany(k => k.AudienceOffsetArray ?? Array.Empty<StoryRaceTypes.AudienceOffset>())
                .Where(o => o.Visible).Select(o => o.AnimationType).Distinct();
            foreach (int type in types)
            {
                string path = StoryRaceAudience.MotionPath(type);
                if (path == null || !UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry)) continue;
                yield return WarmEnvironmentAssets(new[] { entry }, downloadMissing, progress,
                    () => AudienceMotions[type] = Load<AnimationClip>(path));
            }
        }

        private IEnumerator WarmResultBoard(bool downloadMissing, Action<int, int, string> progress)
        {
            const string prefab = "3d/env/race/raceresultboard/raceresultboard";
            string icon = $"race/courseicon/course_result_icon_{CourseInfo.TrackId:D5}";
            var index = UmaViewerMain.Instance.AbList;
            if (!index.TryGetValue(prefab, out var board) || !index.TryGetValue(icon, out var course) ||
                !index.TryGetValue("atlas/race/race_tex", out var atlas)) yield break;
            yield return WarmEnvironmentAssets(new[] { board, course, atlas }, downloadMissing, progress, () =>
            {
                ResultBoardPrefab = Load<GameObject>(prefab);
                ResultCourseIcon = Load<Texture>(icon);
                ResultSprites = UmaAssetManager.Get(atlas).LoadAllAssets<Sprite>();
            });
        }

        private IEnumerator WarmGate(bool downloadMissing, Action<int, int, string> progress)
        {
            // RaceInfo.CheckUseHalfGate uses the replay override before the simulated count.
            int half = CourseInfo.EnableHalfGate && GateHorseCount <= 9 ? 10 : 0;
            string gate = CourseInfo.StartGate.ToString("D5");
            int side = half + (CourseInfo.Turn == 1 ? 1 : 0);
            string track = CourseEnvironment.courseStartGateReourceId.ToString("D5");
            int panel = CourseInfo.StartGatePanel;
            int type = panel / 100 * 100 + half + panel % 10;
            string frame = $"3d/env/race/race{gate}/race{gate}_gate000/pfb_env_race{gate}_gate{side:D3}_000";
            string sign = $"3d/env/race/race{track}/race{track}_1000/pfb_env_race{track}_1{type:D3}_000";
            string lamp = $"3d/effect/env/pfb_eff_env_gate_lamp_{CourseInfo.GateLampType:D2}";
            var index = UmaViewerMain.Instance.AbList;
            if (!index.TryGetValue(frame, out var entry)) yield break;
            yield return WarmEnvironmentAssets(new[] { entry }, downloadMissing, progress,
                () => GateBase = Load<GameObject>(frame));
            if (!GateBase) yield break;
            if (index.TryGetValue(sign, out var plate))
                yield return WarmEnvironmentAssets(new[] { plate }, downloadMissing, progress,
                    () => GatePanel = Load<GameObject>(sign));
            if (Performance.GateParamArray.Any(k => k.IsVisibleLamp) && index.TryGetValue(lamp, out var effect))
                yield return WarmEnvironmentAssets(new[] { effect }, downloadMissing, progress,
                    () => GateLamp = Load<GameObject>(lamp));
        }

        private IEnumerator WarmProbeAsset<T>(string path, bool downloadMissing, Action<int, int, string> progress,
            Action<T> bind) where T : UnityEngine.Object
        {
            if (!UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry))
            {
                Debug.LogWarning("StoryRace optional probe asset is not indexed: " + path);
                yield break;
            }
            yield return WarmEnvironmentAssets(new[] { entry }, downloadMissing, progress, () => bind(Load<T>(path)));
        }

        private IEnumerator WarmEnvironmentAssets(IEnumerable<UmaDatabaseEntry> roots,
            bool downloadMissing, Action<int, int, string> progress, Action onOptionalReady = null)
        {
            var all = roots.SelectMany(entry => UmaAssetManager.SearchAB(UmaViewerMain.Instance, entry))
                .Where(entry => entry != null).GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()).ToArray();
            if (downloadMissing) yield return UmaViewerDownload.DownloadAssets(all.ToList(), progress);
            foreach (var entry in all)
            {
                ThrowIfDisposed();
                if (!UmaViewerDownload.IsAssetCached(entry))
                {
                    if (onOptionalReady != null)
                    {
                        Debug.LogWarning("StoryRace optional environment dependency is unavailable: " + entry.Name);
                        yield break;
                    }
                    throw new FileNotFoundException("StoryRace environment dependency is unavailable: " + entry.Name);
                }
                UmaAssetManager.LoadTracked(loads, () => UmaAssetManager.LoadAssetBundle(entry));
            }
            onOptionalReady?.Invoke();
        }

        private static void AddUnique(List<UmaDatabaseEntry> list, UmaDatabaseEntry entry)
        {
            if (entry != null && !list.Any(value => string.Equals(value.Name, entry.Name, StringComparison.OrdinalIgnoreCase)))
                list.Add(entry);
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(StoryRaceResources));
        }
    }
}
