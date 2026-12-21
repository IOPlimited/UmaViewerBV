using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineResources : IDisposable
    {
        private readonly List<UmaDatabaseEntry> loads = new List<UmaDatabaseEntry>();
        private readonly Dictionary<string, AssetBundle> bundles = new Dictionary<string, AssetBundle>();
        private readonly List<StoryTimelineTypes.ResourcePathItem> unresolved = new List<StoryTimelineTypes.ResourcePathItem>();
        private bool preparing;
        private bool disposed;
        private readonly IReadOnlyDictionary<string, int> retainedReferences;

        public StoryTimelineResources(IReadOnlyDictionary<string, int> retainedReferences = null)
        {
            this.retainedReferences = retainedReferences;
        }

        internal readonly Dictionary<string, AudioClip> WarmedVoices = new Dictionary<string, AudioClip>();
        internal StoryHomeHall Hall { get; set; }
        public StoryTimelineData Timeline { get; private set; }
        public StoryTimelineResourceList ResourceList { get; private set; }
        public bool IsPrepared { get; private set; }
        public IReadOnlyList<StoryTimelineTypes.ResourcePathItem> UnresolvedResources => unresolved.AsReadOnly();

        public IEnumerator Prepare(string timelinePath, string resourceListPath, bool downloadMissing,
            Action<int, int, string> progress = null, Func<bool> deferTimeline = null)
        {
            ThrowIfDisposed();
            if (preparing || IsPrepared)
                throw new InvalidOperationException("StoryTimeline resources are already being prepared or loaded.");
            preparing = true;
            try
            {
                var timelineEntry = RequireEntry(timelinePath);
                var listEntry = RequireEntry(resourceListPath);
                yield return PrepareEntries(new[] { timelineEntry, listEntry }, downloadMissing, progress);
                // If a download completed during playback, wait for the next opaque transition.
                while (deferTimeline?.Invoke() == true) yield return null;
                Timeline = UnityEngine.Object.Instantiate(Load<StoryTimelineData>(timelineEntry.Name));
                Timeline.name = Path.GetFileName(timelineEntry.Name);
                StoryTimelineTrackSettings.ApplyHeadTracks(Timeline);
                SelectRaceBackgrounds();
                ResourceList = Load<StoryTimelineResourceList>(listEntry.Name);
                var indexed = new Dictionary<string, UmaDatabaseEntry>();
                foreach (var resource in ResourceList.ResourcePathList ?? new List<StoryTimelineTypes.ResourcePathItem>())
                {
                    if (resource == null || string.IsNullOrEmpty(resource.Path))
                        continue;
                    if (UmaViewerMain.Instance.AbList.TryGetValue(Normalize(resource.Path), out var entry))
                        indexed[entry.Name] = entry;
                    else
                        unresolved.Add(resource);
                }
                AddSoundBanks(indexed, ResourceList.CueSheetVoiceNameList, "c");
                AddSoundBanks(indexed, ResourceList.CueSheetBgmNameList, "b");
                AddSoundBanks(indexed, ResourceList.CueSheetSeNameList, "s");
                yield return PrepareEntries(indexed.Values, downloadMissing, progress);
                IsPrepared = true;
            }
            finally
            {
                preparing = false;
                if (!IsPrepared)
                    Dispose();
            }
        }

        private readonly List<StoryTimelineBgClipData> raceBackgrounds = new();

        private void SelectRaceBackgrounds()
        {
            if (!int.TryParse(Timeline.StoryId, out int id)) return;
            (int Group, int Track, int Main, int Sub)[] rows = null;
            int raceTrack = -1;
            foreach (var block in Timeline.BlockList)
            {
                var track = block.BgTrack;
                if (track?.Enable != true || track.ClipList == null) continue;
                for (int i = 0; i < track.ClipList.Count; i++)
                {
                    if (!(track.ClipList[i] is StoryTimelineBgClipData key) || !key || !key.IsEnableClip ||
                        !key.IsRaceTrackOverride || key.BgInfoList == null || key.BgInfoList.Count == 0) continue;
                    rows ??= UmaDatabaseController.Instance.ReadStoryRaceBackgrounds(id);
                    var source = key.BgInfoList[0];
                    int group = Array.FindIndex(rows, r => r.Main == source.MainBgId && r.Sub == source.SubBgId);
                    if (group < 0) continue;
                    // Gallery draws a track once, then uses the matching angle from each background group.
                    var angles = Array.FindAll(rows, r => r.Group == rows[group].Group);
                    if (raceTrack < 0) raceTrack = angles[UnityEngine.Random.Range(0, angles.Length)].Track;
                    int selected = Array.FindIndex(angles, r => r.Track == raceTrack);
                    if (selected < 0 || angles[selected] == rows[group]) continue;
                    var local = UnityEngine.Object.Instantiate(key);
                    raceBackgrounds.Add(local);
                    local.BgInfoList[0].MainBgId = angles[selected].Main;
                    local.BgInfoList[0].SubBgId = angles[selected].Sub;
                    track.ClipList[i] = local;
                }
            }
        }

        // Timeline blocks are local to this instance, but their clip assets
        // are shared. Keep the selected voice and any length changes local.
        private readonly List<StoryTimelineTextClipData> homeVoices = new();

        internal IEnumerator PrepareHomeVoice(int actor, bool downloadMissing, Action<int, int, string> progress)
        {
            if (!ResourceList.IsUseHomeMyPageCharaPartVoice || actor <= 0) yield break;
            string sheet = $"05{actor:D4}001";
            if (homeVoices.Count > 0 && homeVoices[0].VoiceSheetId == sheet) yield break;
            string path = StoryTimelineAudio.VoiceSheetPath(sheet);
            var entries = new List<UmaDatabaseEntry> { RequireEntry(path + ".acb") };
            if (UmaViewerMain.Instance.AbList.TryGetValue(path + ".awb", out var awb)) entries.Add(awb);
            yield return PrepareEntries(entries, downloadMissing, progress);

            using var stream = File.OpenRead(entries[0].FilePath);
            foreach (var block in Timeline.BlockList)
            {
                if (block.TextTrack?.Enable != true || block.TextTrack.ClipList == null) continue;
                var clips = block.TextTrack.ClipList;
                for (int i = 0; i < clips.Count; i++)
                {
                    if (!(clips[i] is StoryTimelineTextClipData text) || !text || !text.IsEnableClip || !text.UsesHomeVoice) continue;
                    var local = UnityEngine.Object.Instantiate(text);
                    homeVoices.Add(local);
                    clips[i] = local;
                    local.VoiceSheetId = sheet;
                    local.AdjustVoiceLength(StoryEnvironmentCue.VoiceLengthMs(stream, local.CueId), Timeline.TypewriteCountPerSecond);
                    block.BlockLength = System.Math.Max(block.BlockLength, local.StartFrame + local.ClipLength + 1);
                }
            }
        }

        public IEnumerator PrepareAdditional(IEnumerable<string> paths, bool downloadMissing,
            Action<int, int, string> progress = null)
        {
            ThrowIfDisposed();
            if (!IsPrepared)
                throw new InvalidOperationException("Load the StoryTimeline resource list before preparing scene resources.");
            yield return PrepareEntries(paths.Select(RequireEntry).ToArray(), downloadMissing, progress);
        }

        // Warm serialized assets without constructing any model, camera or
        // scene owner. Keep these acquisitions until this segment is released.
        public IEnumerator WarmAssets(Action<int, int, string> progress = null, double sliceSeconds = .008)
        {
            ThrowIfDisposed();
            if (!IsPrepared) throw new InvalidOperationException("Prepare Story resources before warming assets.");
            var entries = (ResourceList.ResourcePathList ?? new List<StoryTimelineTypes.ResourcePathItem>())
                .Where(item => item != null && !string.IsNullOrEmpty(item.Path))
                .Select(item => UmaViewerMain.Instance.AbList.TryGetValue(Normalize(item.Path), out var entry) ? entry : null)
                .Where(entry => entry != null && entry.IsAssetBundle)
                .GroupBy(entry => entry.Name).Select(group => group.First()).ToArray();
            double slice = Time.realtimeSinceStartupAsDouble;
            for (int index = 0; index < entries.Length; index++)
            {
                var entry = entries[index];
                string key = Normalize(entry.Name);
                if (!bundles.TryGetValue(key, out var bundle))
                {
                    UmaAssetManager.LoadTracked(loads, () => bundle = UmaAssetManager.LoadAssetBundle(entry));
                    if (!bundle) throw new InvalidDataException("Story AssetBundle could not be warmed: " + entry.Name);
                    bundles.Add(key, bundle);
                    bundle.LoadAllAssets();
                }
                progress?.Invoke(index + 1, entries.Length, entry.Name);
                if (Time.realtimeSinceStartupAsDouble - slice >= sliceSeconds)
                {
                    yield return null;
                    slice = Time.realtimeSinceStartupAsDouble;
                }
            }
        }

        public T Load<T>(string path) where T : UnityEngine.Object
        {
            ThrowIfDisposed();
            var entry = RequireEntry(path);
            if (!entry.IsAssetBundle)
                throw new ArgumentException("The requested StoryTimeline resource is not an AssetBundle: " + path, nameof(path));
            string key = Normalize(entry.Name);
            if (!bundles.TryGetValue(key, out var bundle))
            {
                UmaAssetManager.LoadTracked(loads, () => bundle = UmaAssetManager.LoadAssetBundle(entry));
                if (!bundle)
                    throw new InvalidDataException("StoryTimeline AssetBundle could not be loaded: " + entry.Name);
                bundles.Add(key, bundle);
            }
            var asset = bundle.LoadAsset<T>(Path.GetFileName(entry.Name));
            if (!asset)
                throw new InvalidDataException("StoryTimeline asset was not found in its original bundle: " + entry.Name);
            return asset;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            if (Timeline)
                UnityEngine.Object.Destroy(Timeline);
            Timeline = null;
            ResourceList = null;
            IsPrepared = false;
            foreach (var clip in WarmedVoices.Values) UnityEngine.Object.Destroy(clip);
            WarmedVoices.Clear();
            foreach (var clip in homeVoices) UnityEngine.Object.Destroy(clip);
            homeVoices.Clear();
            foreach (var clip in raceBackgrounds) UnityEngine.Object.Destroy(clip);
            raceBackgrounds.Clear();
            miniAssets.Clear();
            WipeMinis.Clear();
            CranePrizes.Clear();
            foreach (var material in miniMaterials)
                if (material) UnityEngine.Object.Destroy(material);
            miniMaterials.Clear();
            bundles.Clear();
            unresolved.Clear();
            if (retainedReferences != null) UmaAssetManager.ReleaseTracked(loads, retainedReferences);
            else UmaAssetManager.ReleaseTracked(loads);
        }

        internal static IEnumerator PreparePaths(IEnumerable<string> paths, bool downloadMissing,
            Action<int, int, string> progress) => PrepareEntries(paths.Select(RequireEntry), downloadMissing, progress);

        internal static IEnumerator FetchOptional(IEnumerable<string> paths, Action<int, int, string> progress)
        {
            var index = UmaViewerMain.Instance.AbList;
            return PrepareEntries(paths.Distinct().Where(index.ContainsKey).Select(path => index[path]), true, progress, true);
        }

        private static IEnumerator PrepareEntries(IEnumerable<UmaDatabaseEntry> roots, bool downloadMissing,
            Action<int, int, string> progress, bool optional = false)
        {
            var entries = roots.SelectMany(entry => UmaAssetManager.SearchAB(UmaViewerMain.Instance, entry))
                .GroupBy(entry => entry.Name).Select(group => group.First()).ToList();
            if (downloadMissing)
                yield return UmaViewerDownload.DownloadAssets(entries, progress);
            if (optional) yield break;
            var missing = entries.Where(entry => !UmaViewerDownload.IsAssetCached(entry)).Select(entry => entry.Name).ToArray();
            if (missing.Length != 0)
                throw new FileNotFoundException("StoryTimeline dependencies are unavailable: " + string.Join(", ", missing));
        }

        private void AddSoundBanks(Dictionary<string, UmaDatabaseEntry> entries,
            IEnumerable<StoryTimelineTypes.ResourcePathItem> sheets, string folder)
        {
            foreach (var sheet in sheets ?? Enumerable.Empty<StoryTimelineTypes.ResourcePathItem>())
            {
                if (sheet == null || string.IsNullOrEmpty(sheet.Path))
                    continue;
                string path = "sound/" + folder + "/" + Normalize(sheet.Path);
                if (UmaViewerMain.Instance.AbList.TryGetValue(path + ".acb", out var acb))
                    entries[acb.Name] = acb;
                else
                    unresolved.Add(sheet);
                if (UmaViewerMain.Instance.AbList.TryGetValue(path + ".awb", out var awb))
                    entries[awb.Name] = awb;
            }
        }

        private static UmaDatabaseEntry RequireEntry(string path)
        {
            string key = Normalize(path);
            if (UmaViewerMain.Instance == null || UmaViewerMain.Instance.AbList == null ||
                !UmaViewerMain.Instance.AbList.TryGetValue(key, out var entry))
                throw new FileNotFoundException("StoryTimeline resource is not present in the game index: " + path);
            return entry;
        }

        private static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A game resource path is required.", nameof(path));
            return path.Replace('\\', '/').Trim().ToLowerInvariant();
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(StoryTimelineResources));
        }
    }
}
