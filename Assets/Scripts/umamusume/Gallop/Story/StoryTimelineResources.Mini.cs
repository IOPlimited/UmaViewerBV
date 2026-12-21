using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Gallop.Live;
using Prize = Gallop.StoryTimelineTypes.CraneGamePrizeSettingData;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineResources
    {
        private readonly Dictionary<(int Chara, int Dress, int Head), UmaViewerBuilder.MiniAssets> miniAssets = new();

        internal const string RunMotion = "3d/motion/mini/event/body/type00/anm_min_eve_type00_run00_loop";
        // JP mini_motion_set 146 maps SingleGetItem to single01, prop 100400 and attach node 2.
        internal const string ItemMotion = "3d/motion/mini/event/body/type00/anm_min_eve_type00_single01";
        internal const string ItemFace = "3d/motion/mini/event/facial/type00/anm_min_eve_type00_single01_face_driven";
        internal const string ItemEar = "3d/motion/mini/event/facial/type00/anm_min_eve_type00_single01_ear_driven";
        internal const string ItemProp = "3d/chara/prop/prop1004_00/pfb_chr_prop1004_00";
        internal const string FaceLocator = "3d/animator/pfb_mini_facial_locator";
        internal const string EarLocator = "3d/animator/drivenkeylocator";
        internal const string WipeEmotion = "uianimation/flash/singlemode/pf_fl_singlemode_wipe_emotion00";
        private static readonly string[] itemPaths = { ItemMotion, ItemFace, ItemEar, ItemProp, FaceLocator, EarLocator, WipeEmotion };
        internal readonly Dictionary<StoryTimelineWipeClipData, (int Chara, int Dress, int Head, bool Run)> WipeMinis = new();

        private readonly List<Material> miniMaterials = new();
        internal readonly Dictionary<StoryTimelineCharaPropClipData, List<Prize>> CranePrizes = new();

        internal static string CraneMotion(int count) => count == 6
            ? "3d/motion/event/prop/type00/anm_eve_type00_doll01_loop_prop"
            : count == 3 ? "3d/motion/event/prop/type00/anm_eve_type00_doll04_loop_prop" : null;

        internal static string CatchMotion(Prize prize) =>
            "3d/motion/mini/minigame/mng_0001/body/type00/anm_min_mng_0001_type00_" + prize.Motion.ToLowerInvariant();

        private List<Prize> GalleryPrizes(int trainee)
        {
            if (trainee <= 0 || !int.TryParse(Timeline.StoryId, out int id)) return null;
            int episode = id % 1000;
            int count = episode switch { 727 => 6, 728 => 1, 729 => 0, 730 => 3, 731 => 1, _ => -1 };
            if (count < 0) return null;
            var prizes = new List<Prize>(count);
            if (count == 0) return prizes;
            var db = UmaDatabaseController.Instance;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var characters = db.CharaData.Where(row => Convert.ToInt32(row["chara_category"]) == 0 &&
                Convert.ToInt64(row["start_date"]) <= now).Select(row => Convert.ToInt32(row["id"])).ToArray();
            var faces = db.ReadCranePrizeFaces();
            if (characters.Length == 0 || faces.Length == 0) return prizes;
            for (int i = 0; i < count; i++)
            {
                bool big = i == 0 && (episode == 730 || episode == 731);
                prizes.Add(new Prize
                {
                    CharaId = characters[UnityEngine.Random.Range(0, characters.Length)], DressId = 2,
                    Face = faces[UnityEngine.Random.Range(0, faces.Length)],
                    Motion = big ? "Catch12" : "Catch01", Scale = big ? .225f : .15f
                });
            }
            return prizes;
        }

        internal IEnumerator PrepareMinis(int trainee, int traineeModel, bool downloadMissing, Action<int, int, string> progress)
        {
            var paths = new HashSet<string>();
            var motions = new HashSet<string>();
            List<Prize> gallery = null;
            void Add(int chara, int dress, int head)
            {
                var key = (chara, dress, head);
                if (miniAssets.ContainsKey(key)) return;
                var assets = UmaViewerBuilder.Instance.ResolveMiniAssets(chara, dress, head);
                if (assets.Body == null || assets.Face == null || assets.Hair == null)
                {
                    Debug.LogWarning($"Story Mini model unavailable: {chara}/{dress}/{head}");
                    return;
                }
                miniAssets.Add(key, assets);
                paths.UnionWith(assets.Paths);
            }
            foreach (var block in Timeline.BlockList)
            {
                if (block.WipeTrack?.Enable == true && block.WipeTrack.ClipList != null)
                    foreach (var clip in block.WipeTrack.ClipList.OfType<StoryTimelineWipeClipData>())
                    {
                        if (!clip || !clip.IsEnableClip || !clip.UseSpine) continue;
                        bool run = clip.MiniModelMotionName == "Run00";
                        if (!run && clip.MiniModelMotionName != "SingleGetItem") continue;
                        // Only the character changes. The clip asset can be shared by other sessions.
                        bool replace = clip.IsTrainingOverride && trainee > 0;
                        int id = replace ? trainee : clip.SpineCharaId;
                        Add(id, clip.DressId, clip.HeadId);
                        if (replace && traineeModel > 0 && traineeModel != trainee)
                            Add(traineeModel, clip.DressId, clip.HeadId);
                        WipeMinis[clip] = (id, clip.DressId, clip.HeadId, run);
                        if (run) paths.Add(RunMotion);
                        else paths.UnionWith(itemPaths);
                    }
                foreach (var track in block.RuntimeCharacterTracks)
                    foreach (var key in StoryTimelineActor.PropKeys(track))
                    {
                        var clip = key.Clip;
                        if (!clip.Show) continue;
                        if (clip.Type == 4 && clip.DollCharaId > 0 && clip.DollDressId > 0)
                            Add(clip.DollCharaId, clip.DollDressId, 0);
                        if (clip.Type != 2) continue;
                        // The gallery supplies one result for all keys. Other stories author their own set.
                        gallery ??= GalleryPrizes(trainee);
                        var prizes = gallery ?? (clip.CraneGamePrizeCount > 0 ? clip.CraneGamePrizeInfoList : null);
                        if (prizes == null || prizes.Count == 0) continue;
                        CranePrizes[clip] = prizes;
                        if (CraneMotion(prizes.Count) is string motion) motions.Add(motion);
                        foreach (var prize in prizes)
                        {
                            Add(prize.CharaId, prize.DressId, 0);
                            motions.Add(CatchMotion(prize));
                        }
                    }
            }
            if (motions.Count > 0) yield return PreparePaths(motions, downloadMissing, progress);
            if (paths.Count == 0) yield break;
            if (downloadMissing) yield return FetchOptional(paths, progress);
            var main = UmaViewerMain.Instance;
            bool Cached(string path) => main.AbList.TryGetValue(path, out var asset) &&
                UmaAssetManager.SearchAB(main, asset).All(UmaViewerDownload.IsAssetCached);
            bool runReady = !paths.Contains(RunMotion) || Cached(RunMotion);
            bool itemReady = !paths.Contains(ItemMotion) || itemPaths.All(Cached);
            if (!runReady || !itemReady)
            {
                foreach (var pair in WipeMinis.ToArray())
                    if (pair.Value.Run ? !runReady : !itemReady) WipeMinis.Remove(pair.Key);
                Debug.LogWarning("Story Mini wipe assets missing: " + string.Join(", ", paths.Where(path => !Cached(path))));
            }
            foreach (var item in miniAssets.ToArray())
                if (item.Value.Paths.SelectMany(path => UmaAssetManager.SearchAB(UmaViewerMain.Instance,
                    UmaViewerMain.Instance.AbList[path])).Any(entry => !UmaViewerDownload.IsAssetCached(entry)))
                {
                    Debug.LogWarning($"Story Mini assets missing: {item.Key}");
                    miniAssets.Remove(item.Key);
                }
            // Some selectable models have no Mini hair or are not cached. Keep the trainee in that case.
            if (trainee > 0 && traineeModel > 0 && traineeModel != trainee)
                foreach (var clip in WipeMinis.Keys.ToArray())
                    if (clip.IsTrainingOverride && miniAssets.ContainsKey((traineeModel, clip.DressId, clip.HeadId)))
                        WipeMinis[clip] = (traineeModel, clip.DressId, clip.HeadId, WipeMinis[clip].Run);
        }

        internal UmaContainerCharacter CreateMini(Transform parent, int chara, int dress, int head, int layer, bool animated = false, int prizeOrder = 0)
        {
            if (!miniAssets.TryGetValue((chara, dress, head), out var assets)) return null;
            UmaContainerCharacter model = null;
            UmaAssetManager.LoadTracked(loads, () => model = UmaViewerBuilder.Instance.LoadMiniModel(assets, dress, parent));
            foreach (var node in model.GetComponentsInChildren<Transform>(true))
                node.gameObject.layer = layer;
            foreach (var mesh in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                mesh.forceMatrixRecalculationPerRender = true;
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            var materials = renderers.Select(r => r.materials).ToArray();
            foreach (var group in materials) miniMaterials.AddRange(group);
            if (prizeOrder > 0)
            {
                var parts = new LiveMiniPartsRuntime();
                parts.Initialize(renderers, materials);
                var cheek = renderers.FirstOrDefault(r => r.name == "M_Cheek");
                parts.UpdateRenderQueue(prizeOrder, false, false, queue =>
                {
                    if (cheek && cheek.sharedMaterial) cheek.sharedMaterial.renderQueue = queue;
                });
            }
            model.LiveHeadModelSubId = head;
            if (animated) UmaAssetManager.LoadTracked(loads, model.InitializeLiveMiniPhysics);
            else
            {
                var color = new LiveMiniColorRuntime(renderers);
                color.SetOutlineWidthForPower(0f);
                color.UpdateMaterialPropertyBlock();
            }
            return model;
        }
    }
}
