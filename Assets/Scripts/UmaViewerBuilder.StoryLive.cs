using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Gallop;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class UmaViewerBuilder
{
    internal CharaEntry ResolveStoryLiveCharacter(int charaId, bool mob)
    {
        var pool = mob ? Main.MobCharacters : Main.Characters;
        var character = pool.SingleOrDefault(entry => entry.Id == charaId);
        if (character != null) return character;
        // The theater picker excludes mob_data.use_live=0. Story formations
        // explicitly reference those models, so resolve against master data
        // without adding them to the ordinary selectable character list.
        var database = UmaDatabaseController.Instance;
        var rows = mob ? database.MobCharaData : database.CharaData;
        var data = rows.SingleOrDefault(row => Convert.ToInt32(row[mob ? "mob_id" : "id"]) == charaId);
        if (data == null)
            throw new InvalidOperationException("Story character is unavailable: " + charaId + " (mob=" + mob + ")");
        return new CharaEntry { Id = charaId, IsMob = mob, Name = data["charaname"].ToString() };
    }

    private (LiveEntry Live, List<LiveCharacterLoadData> Characters) ReadStoryLiveFormation(int setId)
    {
        var database = UmaDatabaseController.Instance;
        var rows = database.ReadStoryLiveSet(setId);
        if (rows.Count == 0)
            throw new InvalidOperationException("Story Live formation is unavailable: " + setId);
        int musicId = Convert.ToInt32(rows[0]["music_id"]);
        var live = Main.Lives.Single(entry => entry.MusicId == musicId);
        var characters = new List<LiveCharacterLoadData>();
        var positions = rows.Select(row => Convert.ToInt32(row["position_id"])).ToArray();
        if (positions.Any(position => position < 1 || position > LiveFormationLoader.CharacterCapacity) ||
            positions.Distinct().Count() != positions.Length)
            throw new InvalidOperationException("Invalid Story Live formation positions: " + setId);
        // Native GetModelDataArray consumes the position-sorted result by row
        // ordinal. position_id is an ordering key, not a contiguous slot count.
        foreach (var row in rows)
        {
            if (Convert.ToInt32(row["music_id"]) != musicId)
                throw new InvalidOperationException("Invalid Story Live formation music: " + setId);
            int charaId = Convert.ToInt32(row["chara_id"]);
            bool mob = Convert.ToInt32(row["chara_type"]) == 2;
            var character = ResolveStoryLiveCharacter(charaId, mob);
            int dressId = Convert.ToInt32(row["dress_id"]);
            var dress = database.ReadDressData(dressId);
            if (dress == null)
                throw new InvalidOperationException("Story Live dress is unavailable: " + dressId);
            characters.Add(new LiveCharacterLoadData {
                CharaEntry = character, MasterDressId = dressId,
                CostumeId = LiveFormationLoader.CostumeForDress(dress, character, database),
                HeadCostumeId = Convert.ToInt32(dress["head_sub_id"]).ToString("D2")
            });
        }
        LiveFormationLoader.AppendAuthoredCharacters(live, characters, LiveFormationLoader.CharacterCapacity);
        return (live, characters);
    }

    private (LiveEntry Live, List<LiveCharacterLoadData> Characters) ReadRecommendedLiveFormation(int musicId)
    {
        var live = Main.Lives.Single(entry => entry.MusicId == musicId);
        var rows = LiveFormationLoader.ReadRecommendedRows(musicId, out _);
        var characters = new List<LiveCharacterLoadData>();
        foreach (var row in rows.OrderBy(row => Convert.ToInt32(row["position_id"])))
        {
            int charaId = Convert.ToInt32(row["chara_id"]);
            bool mob = row.Table.Columns.Contains("chara_type") && Convert.ToInt32(row["chara_type"]) == 2;
            var character = ResolveStoryLiveCharacter(charaId, mob);
            int dressId = Convert.ToInt32(row["dress_id"]);
            var dress = UmaDatabaseController.Instance.ReadDressData(dressId);
            characters.Add(new LiveCharacterLoadData { CharaEntry = character, MasterDressId = dressId,
                CostumeId = LiveFormationLoader.CostumeForDress(dress, character, UmaDatabaseController.Instance),
                HeadCostumeId = Convert.ToInt32(dress["head_sub_id"]).ToString("D2") });
        }
        if (characters.Count == 0)
            throw new InvalidOperationException("No authored formation is available for Story Live: " + musicId);
        return (live, characters);
    }

    private (Director Director, List<UmaDatabaseEntry> Effects) CreateLiveContent(LiveEntry live, List<LiveCharacterLoadData> liveCharacters,
        int songPartVariationId, bool recordVmd, bool requireStage, bool usePreviewHead, int sheetVariationId = 0)
    {
        GameObject mainLive = Instantiate(LiveControllerPrefab);
        Director controller = mainLive.GetComponentInChildren<Director>();
        controller.live = live;
        // Original LiveLoadSettings.SongPartVariationId (+5c) is a
        // caller input copied into Live3DSettings (+f4), default0.
        // It is independent of CSV and worksheet variation IDs.
        controller.SongPartVariationId = songPartVariationId;
        controller.StorySheetVariationId = sheetVariationId;
        controller.IsRecordVMD = recordVmd;
        controller.RequireStage = requireStage;

        var binder = mainLive.GetComponent<CyalumeAutoBinder>() ??
                     mainLive.AddComponent<CyalumeAutoBinder>();
        binder.InitializeOnStart = false;

        if (mainLive.GetComponent<Gallop.Live.StageBlinkLightDriver>() == null)
            mainLive.AddComponent<Gallop.Live.StageBlinkLightDriver>();
        // The host driver is a parent/sibling of Director, while
        // stage drivers are instantiated later under Director.
        // Both consume the same native-owned table; never create
        // a second table or reseed for the host root.
        foreach (var blink in mainLive.GetComponentsInChildren<Gallop.Live.StageBlinkLightDriver>(true))
            blink.RandomRatios = controller.BlinkRandomRatios;

        if (mainLive.GetComponent<Gallop.Live.StageUVScrollLightDriver>() == null)
            mainLive.AddComponent<Gallop.Live.StageUVScrollLightDriver>();

        if (mainLive.GetComponent<Gallop.Live.MonitorUvMovieProvider>() == null)
            mainLive.AddComponent<Gallop.Live.MonitorUvMovieProvider>();

        if (mainLive.GetComponent<Gallop.Live.StageMonitorDriver>() == null)
            mainLive.AddComponent<Gallop.Live.StageMonitorDriver>();

        binder.musicId = live.MusicId;

        controller.Initialize();
        Debug.Log($"[LiveCast] base slots {LiveFormationLoader.BaseCharacterCount(live)}; " +
            $"expansions {liveCharacters.Count(c => c.AuthoredExpansion)}; total {liveCharacters.Count}");

        LoadLiveUma(liveCharacters, usePreviewHead);

        var lyrics = LoadLiveLyrics(live.MusicId);
        if (lyrics != null)
            LiveViewerUI.Instance.CurrentLyrics = lyrics;
        var director = controller;
        var liveAssetPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach(var path in Live2dBackGroundController.ResourcePaths(director._liveTimelineControl))
            liveAssetPaths.Add(path);
        LivePropsController.CollectResourcePaths(
            director._liveTimelineControl.data.propsSettings,
            director.CharaContainerScript, liveAssetPaths);
        LiveEffectController.CollectResourcePaths(
            director._liveTimelineControl.GetWorkSheetBySheetIndex(LiveTimelineDefine.SheetIndex.MainLive),
            TimelinePlayerMode.Default, variation => variation == director._liveTimelineControl.SheetVariationId, liveAssetPaths);
        LiveContactEffectController.CollectResourcePaths(
            director._liveTimelineControl.GetWorkSheetBySheetIndex(LiveTimelineDefine.SheetIndex.MainLive),
            TimelinePlayerMode.Default, liveAssetPaths);
        foreach (var path in LiveLightShaftsResources.GetTexturePaths(
            director._liveTimelineControl.data.indirectLightShaftsSettings))
            if (!string.IsNullOrEmpty(path)) liveAssetPaths.Add(path);
        if (director.RequireStage)
        {
            liveAssetPaths.Add(FootLightRuntime.DefaultSpotlightPath);
            liveAssetPaths.Add(FootLightRuntime.DefaultShadowPath);
        }
        if (director.RequireStage && director._liveTimelineControl.data.worksheetList.Any(
            sheet => sheet?.spotlight3dList != null && sheet.spotlight3dList.Count != 0))
            liveAssetPaths.Add(Director.Spotlight3dControllerPath);
        foreach (var sheet in director._liveTimelineControl.data.worksheetList)
        {
            // Flash keys can own a separate SE bank (Champions uses
            // one continuous opening cue). Download it before frame 0,
            // through the same resource preload as the other Live audio.
            if(sheet?.flashPlayerKeys?.thisList!=null)
                foreach(var key in sheet.flashPlayerKeys.thisList)
                    if(!string.IsNullOrEmpty(key.CueSheetName))
                    {
                        liveAssetPaths.Add("sound/s/"+key.CueSheetName+".acb");
                        liveAssetPaths.Add("sound/s/"+key.CueSheetName+".awb");
                    }
            if (sheet?.lightProjectionList == null) continue;
            foreach (var group in sheet.lightProjectionList)
            {
                if (group?.keys?.thisList == null) continue;
                foreach (var key in group.keys.thisList)
                {
                    if (key.TextureId >= 0 && !key.UseMonitorMovie())
                        liveAssetPaths.Add(group.ContentType == 1
                            ? Director.GetMirrorBallProjectionTexturePath(key.TextureId)
                            : Director.GetLightProjectionTexturePath(key.TextureId));
                    if (key.AnimationParam != null && key.AnimationParam.TextureId >= 0)
                        liveAssetPaths.Add(Director.GetLightProjectionTexturePath(key.AnimationParam.TextureId));
                }
            }
        }
        var effectEntries = new List<UmaDatabaseEntry>();
        foreach (var path in liveAssetPaths)
        {
            var entry = LiveEffectController.FindResourceEntry(path) ??
                Main.AbSounds.FirstOrDefault(x=>string.Equals(x.Name,path,StringComparison.OrdinalIgnoreCase));
            if (entry != null && !effectEntries.Contains(entry)) effectEntries.Add(entry);
        }
        director.PrepareMusic(live.MusicId, liveCharacters);
        effectEntries.AddRange(director.AudioPlan.Entries.Where(x => !effectEntries.Contains(x)));
        return (director, effectEntries);
    }

    // The entry loading screen prepares a complete, paused Live scene. Version2
    // remains its owner, so no global unload can invalidate the two Story parts.
    internal sealed class PreparedStoryLive : IDisposable
    {
        private readonly UmaViewerBuilder builder;
        private readonly List<UmaDatabaseEntry> loads = new List<UmaDatabaseEntry>();
        private readonly Dictionary<GameObject, bool> roots = new Dictionary<GameObject, bool>();
        private Scene scene;
        private AsyncOperation sceneLoad;
        private UnityEngine.Events.UnityAction<Scene, LoadSceneMode> sceneLoaded;
        private Dictionary<string, int> retained;
        private readonly IReadOnlyDictionary<string, int> previewReferences;
        private LiveEntry preparedEntry;
        private List<LiveCharacterLoadData> preparedCharacters;
        private int preparedVariation, sheetVariationId;
        private bool preparedStage;
        private bool disposed;
        private bool trackingRuntimeLoads;
        public Director Director { get; private set; }
        internal long ActionStartMarker { get; private set; }
        internal Action Released;

        internal PreparedStoryLive(UmaViewerBuilder owner, IReadOnlyDictionary<string, int> previewReferences)
        { builder = owner; this.previewReferences = previewReferences; }

        internal IEnumerator WarmDynamicResources(int musicId, IList<LiveCharacterLoadData> selection,
            Action<int, int, string> progress)
        {
            List<UmaDatabaseEntry> entries = null;
            UmaAssetManager.LoadTracked(loads, () => {
                var live = Main.Lives.Single(entry => entry.MusicId == musicId);
                preparedEntry = live;
                preparedCharacters = LiveFormationLoader.PrepareCharacters(live, selection, storySetId: 0);
                preparedVariation = 1;
                preparedStage = UI.isRequireStage;
                LiveFormationLoader.ApplyAuthoredHeads(preparedEntry, preparedCharacters);
                entries = LiveResourceRegister.RegisterDownload(preparedEntry, preparedCharacters, preparedStage, false).ToList();
                // The audio plan resolves actual singers and substitutes missing
                // voices before PrepareFormation preloads the selected stems.
                if (preparedCharacters.Any(c => c.VocalCharacterId > 0))
                {
                    string prefix = $"sound/l/{musicId}/snd_bgm_live_{musicId}_chara_";
                    entries.RemoveAll(e => e.Name.StartsWith(prefix, StringComparison.Ordinal));
                }
            });
            yield return Preload(entries, progress);
        }

        internal IEnumerator WarmResources(int identity, bool dynamic, Action<int, int, string> progress, int sheetVariation = 0)
        {
            // MainStoryUtil.GoToLive passes the custom loading effect as a worksheet selector.
            sheetVariationId = sheetVariation;
            List<UmaDatabaseEntry> entries = null;
            UmaAssetManager.LoadTracked(loads, () => {
                var formation = dynamic ? builder.ReadRecommendedLiveFormation(identity) : builder.ReadStoryLiveFormation(identity);
                preparedEntry = formation.Live;
                preparedCharacters = dynamic ? LiveFormationLoader.PrepareCharacters(formation.Live, formation.Characters) : formation.Characters;
                preparedVariation = dynamic ? 1 : 0;
                preparedStage = UI.isRequireStage;
                LiveFormationLoader.ApplyAuthoredHeads(preparedEntry, preparedCharacters);
                entries = LiveResourceRegister.RegisterDownload(preparedEntry, preparedCharacters, preparedStage, false).ToList();
            });
            yield return Preload(entries, progress);
        }

        internal IEnumerator PrepareScene(Action<int, int, string> progress, bool useActionCue = false)
        {
            // Background warmup overlaps the previous playback's references.
            // Take the floor after that owner has been released and exclude our
            // own warmup acquisitions, so each finished segment returns to zero.
            retained = UmaAssetManager.CaptureReferenceCounts();
            foreach (var group in loads.GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase))
                if (retained.TryGetValue(group.Key, out int count)) retained[group.Key] = System.Math.Max(0, count - group.Count());
            // Legacy Live teardown can release shared dependencies itself.
            // Never infer a floor below the preserved viewer's references.
            foreach (var pair in previewReferences)
                retained[pair.Key] = System.Math.Max(pair.Value, retained.TryGetValue(pair.Key, out int count) ? count : 0);
            UmaAssetManager.UntrackedAcquisition += TrackRuntimeLoad;
            trackingRuntimeLoads = true;
            yield return PrepareFormation(preparedEntry, preparedCharacters, preparedVariation, progress, useActionCue);
        }

        private void TrackRuntimeLoad(UmaDatabaseEntry entry) => loads.Add(entry);

        private IEnumerator PrepareFormation(LiveEntry live, List<LiveCharacterLoadData> characters,
            int variation, Action<int, int, string> progress, bool useActionCue)
        {
            LiveFormationLoader.ApplyAuthoredHeads(live, characters);
            bool requireStage = preparedStage;
            // Scene names are shared by every queued Live. Keep the actual loaded
            // scene handle, including when preparation is cancelled during loading.
            sceneLoaded = (loaded, mode) => {
                if (loaded.name != "LiveScene" || mode != LoadSceneMode.Additive) return;
                scene = loaded;
                // Version2 retains its listener and input. Disable the additive
                // scene's owners before their first Update.
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var listener in root.GetComponentsInChildren<AudioListener>(true))
                        listener.enabled = false;
                    foreach (var events in root.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true))
                        events.gameObject.SetActive(false);
                }
                SceneManager.sceneLoaded -= sceneLoaded;
                sceneLoaded = null;
            };
            SceneManager.sceneLoaded += sceneLoaded;
            // UI Toolkit registers the additive EventSystem in OnEnable, before
            // sceneLoaded can disable it. Hand input back as soon as that load ends.
            var input = UnityEngine.EventSystems.EventSystem.current;
            try
            {
                if (input) input.enabled = false;
                sceneLoad = SceneManager.LoadSceneAsync("LiveScene", LoadSceneMode.Additive);
                while (!sceneLoad.isDone) yield return null;
            }
            finally
            {
                if (input) input.enabled = true;
            }
            if (!scene.IsValid()) throw new InvalidOperationException("Live scene did not finish loading.");
            var previousScene = SceneManager.GetActiveScene();
            var previousHead = builder.CurrentHead;
            try
            {
                SceneManager.SetActiveScene(scene);
                Director controller = null;
                List<UmaDatabaseEntry> effects = null;
                UmaAssetManager.LoadTracked(loads, () => {
                    var content = builder.CreateLiveContent(live, characters, variation, false, requireStage, false, sheetVariationId);
                    controller = content.Director;
                    effects = content.Effects;
                });
                Director = controller;
                UmaDatabaseEntry marker = null;
                if (useActionCue)
                {
                    string song = controller.AudioPlan.Accompaniment.Name.Split('/')[2];
                    marker = Main.AbList["3d/envparam/story/ast_mainstory_load_action_cue_" + song];
                    effects.Add(marker);
                }
                yield return Preload(effects, progress);
                if (marker != null)
                    UmaAssetManager.LoadTracked(loads, () => {
                        var bundle = UmaAssetManager.LoadAssetBundle(marker);
                        var parameter = bundle.LoadAsset<MainStoryCustomLoadActionCueParameter>(System.IO.Path.GetFileName(marker.Name));
                        if (!parameter) throw new System.IO.InvalidDataException("Missing Story Live action marker: " + marker.Name);
                        ActionStartMarker = parameter.StartMarker;
                    });
                // Capture synchronous loads in each setup step, without leaving
                // a process-global tracker installed while other frames run.
                yield return RunTracked(builder.FinishLiveSetupAfterFlareCollisions(controller,
                    characters, UI.LiveMode, new List<UmaDatabaseEntry>(), () => { }, false));
                foreach (var bank in LiveSongAudioControl.Banks(controller))
                    foreach (var source in bank.sourceList)
                        if (source) source.transform.SetParent(controller.transform, true);
                foreach (var root in scene.GetRootGameObjects()) roots[root] = root.activeSelf;
                SetVisible(false);
            }
            finally
            {
                SceneManager.SetActiveScene(previousScene);
                builder.CurrentHead = previousHead;
            }
        }

        private IEnumerator RunTracked(IEnumerator work)
        {
            using (work as IDisposable)
                while (true)
                {
                    bool moved = false;
                    UmaAssetManager.LoadTracked(loads, () => moved = work.MoveNext());
                    if (!moved) yield break;
                    if (work.Current is IEnumerator nested) yield return RunTracked(nested);
                    else yield return work.Current;
                }
        }

        private IEnumerator Preload(IEnumerable<UmaDatabaseEntry> entries, Action<int, int, string> progress)
        {
            var unique = entries.GroupBy(entry => entry.Name).Select(group => group.First()).ToArray();
            var dependencies = unique.SelectMany(entry => UmaAssetManager.SearchAB(Main, entry))
                .GroupBy(entry => entry.Name).Select(group => group.First()).ToArray();
            if (Config.Instance.DownloadMissingResources || Config.Instance.WorkMode == WorkMode.Standalone)
                yield return UmaViewerDownload.DownloadAssets(dependencies.ToList(), progress);
            double slice = Time.realtimeSinceStartupAsDouble;
            for (int index = 0; index < unique.Length; index++)
            {
                var entry = unique[index];
                if (UmaAssetManager.SearchAB(Main, entry).Any(item => !UmaViewerDownload.IsAssetCached(item)))
                {
                    // ApplySound can play the AWB without its optional gain table.
                    // TryPlayVoice also supports a missing spoken cue sheet.
                    if (preparedCharacters.Any(c => c.VocalCharacterId > 0) && entry.Name.StartsWith("sound/l/", StringComparison.Ordinal) &&
                        (entry.Name.Contains("_vo_") || entry.Name.Contains("_oke_") && entry.Name.EndsWith(".acb") &&
                            Director?.AudioPlan?.Accompaniment?.Name.EndsWith(".awb") == true))
                    {
                        Debug.LogWarning("Optional scenario Live audio unavailable: " + entry.Name);
                        continue;
                    }
                    throw new System.IO.FileNotFoundException("Story Live resource unavailable: " + entry.Name);
                }
                UmaAssetManager.LoadTracked(loads, () => UmaAssetManager.LoadAssetBundle(entry));
                progress?.Invoke(index + 1, unique.Length, entry.Name);
                if (Time.realtimeSinceStartupAsDouble - slice >= .008)
                {
                    yield return null;
                    slice = Time.realtimeSinceStartupAsDouble;
                }
            }
        }

        internal void SetVisible(bool visible)
        {
            foreach (var pair in roots) if (pair.Key) pair.Key.SetActive(visible && pair.Value);
            if (!visible && Director)
                foreach (var source in Director.GetComponentsInChildren<AudioSource>(true)) source.Stop();
        }

        private bool activated;

        internal void Activate()
        {
            if (disposed || !Director) throw new InvalidOperationException("Story Live is not prepared.");
            if (activated) return;
            UI.PoseManager.SetPoseMode(false);
            UI.LiveTime = true;
            UI.ModelSettings.SetEyeTrackingEnable(false);
            Gallop.RenderPipeline.PostImageEffectFeature.ResetRuntimeParameter();
            var globals = FindObjectOfType<UmaViewerGlobalShader>();
            if (globals) globals.ApplyDefaultsForLive();
            // Preloading another additive Live changes the legacy singleton.
            // Rebind before activating roots: OnEnable consumers need this owner.
            Director.BindPlaybackOwner();
            SetVisible(true);
            activated = true;
        }

        internal void Play(Action completed, float startTime = 0f)
        {
            Activate();
            Director.SequenceCompleted = completed;
            Director.PlayFrom(startTime);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            SetVisible(false);
            if (scene.IsValid() && scene.isLoaded)
                foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
            if (Director) Director.SequenceCompleted = null;
            if (UmaSceneController.instance) UmaSceneController.instance.StartCoroutine(Release());
            else
            {
                if (sceneLoaded != null) SceneManager.sceneLoaded -= sceneLoaded;
                ReleaseReferences();
            }
        }

        private IEnumerator Release()
        {
            if (sceneLoad != null) while (!sceneLoad.isDone) yield return null;
            if (sceneLoaded != null) { SceneManager.sceneLoaded -= sceneLoaded; sceneLoaded = null; }
            if (scene.IsValid() && scene.isLoaded)
            {
                foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
                var unload = SceneManager.UnloadSceneAsync(scene);
                if (unload != null) while (!unload.isDone) yield return null;
            }
            ReleaseReferences();
        }

        private void ReleaseReferences()
        {
            if (trackingRuntimeLoads)
            {
                UmaAssetManager.UntrackedAcquisition -= TrackRuntimeLoad;
                trackingRuntimeLoads = false;
            }
            if (retained != null) UmaAssetManager.ReleaseTracked(loads, retained);
            else UmaAssetManager.ReleaseTracked(loads, previewReferences);
            Director = null;
            roots.Clear();
            Released?.Invoke();
            Released = null;
        }
    }
}
