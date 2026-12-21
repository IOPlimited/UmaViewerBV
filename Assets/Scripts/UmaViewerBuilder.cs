using CriWareFormats;
using Gallop;
using Gallop.Live;
using Gallop.Live.Cutt;
using NAudio.Wave;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using UmaMusumeAudio;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Random = UnityEngine.Random;

public partial class UmaViewerBuilder : MonoBehaviour
{
    public static UmaViewerBuilder Instance;
    static UmaViewerMain Main => UmaViewerMain.Instance;
    static UmaViewerUI UI => UmaViewerUI.Instance;
    static UISettingsModel ModelSettings => UmaViewerUI.Instance.ModelSettings;

    public List<Shader> ShaderList = new List<Shader>();
    public Material TransMaterialCharas;
    public UmaContainerCharacter CurrentUMAContainer;
    public UmaContainer CurrentOtherContainer;
    public UmaHeadData CurrentHead;
    public List<AudioSource> CurrentAudioSources = new List<AudioSource>();
    public List<UmaLyricsData> CurrentLyrics = new List<UmaLyricsData>();
    // Used for keeping track for exports
    public List<UmaDatabaseEntry> CurrentLiveSoundAWB = new List<UmaDatabaseEntry>();
    public int CurrentLiveSoundAWBIndex = -1;
    public AnimatorOverrideController OverrideController;
    public AnimatorOverrideController FaceOverrideController;
    public AnimatorOverrideController CameraOverrideController;
    public Animator AnimationCameraAnimator;
    public Camera AnimationCamera;
    public GameObject LiveControllerPrefab;
    // ---- Normal (non-mob, non-mini) costume visibility options ----
    public enum NormalCostumeHideMode
    {
        None = 0,
        // Hides the entire body renderer hierarchy (clothes are usually baked into the body prefab).
        HideAllBodyRenderers = 1,
        // Tries to hide only "clothes" renderers by matching renderer/material names (adjust keywords after checking logs).
        HideByNameOrMaterial = 2
    }

    [Header("Normal Costume Visibility")]
    public NormalCostumeHideMode NormalHideMode = NormalCostumeHideMode.None;
    [Tooltip("Prints body renderers/materials once after loading a normal model (useful to tune keywords).")]
    public bool DumpNormalRenderersOnce = false;
    // Keywords used by HideByNameOrMaterial (edit these based on Dump logs).
    public string[] NormalClothKeywords = new[]
    {
        "cloth",
        "clothes",
        "dress",
        "wear",
        "costume",
        "skirt",
        "uniform",
        "outer"
    };
    public string[] NormalBodyKeywords = new[]
    {
        "skin",
        "body",
        "bdy",
        "face",
        "head",
        "eye",
        "hair"
    };
    private void Awake()
    {
        Instance = this;
    }

    public IEnumerator LoadUma(CharaEntry chara, string costumeId, bool mini, string haedCostumeId = "")
    {
        int id = chara.Id;
        var umaContainer = new GameObject($"Chara_{id}_{costumeId}").AddComponent<UmaContainerCharacter>();
        CurrentUMAContainer = umaContainer;
        if (mini)
        {
            umaContainer.CharaData = UmaDatabaseController.ReadCharaData(chara);
            LoadMiniUma(umaContainer, new MiniAssets(chara, umaContainer.CharaData, costumeId, -1), true);
        }
        else if (chara.IsMob)
        {
            umaContainer.CharaData = UmaDatabaseController.ReadCharaData(chara);
            LoadMobUma(umaContainer, chara, costumeId, loadMotion: true);
        }
        else if (ModelSettings.IsHeadFix && CurrentHead != null && CurrentHead.chara.IsMob)
        {
            umaContainer.CharaData = UmaDatabaseController.ReadCharaData(CurrentHead.chara);
            LoadMobUma(umaContainer, CurrentHead.chara, costumeId, chara.Id, true);
        }
        else
        {
            umaContainer.CharaData = UmaDatabaseController.ReadCharaData(chara);
            LoadNormalUma(umaContainer, chara, costumeId, haedCostumeId);
            if (!ModelSettings.IsTPose &&
                Main.AbList.TryGetValue($"3d/motion/event/body/chara/chr{id}_00/anm_eve_chr{id}_00_idle01_loop", out var idle))
                yield return umaContainer.LoadPreviewIdle(idle);
        }
    }

    public void LoadLiveUma(List<LiveCharacterLoadData> characters, bool usePreviewHead = true)
    {
        // The append step adds backdancers after the authored cast. Some lives
        // (1083: 18 principals + 5 backdancers) have fewer physical stage slots
        // than that total. Loading a partial backdancer set fills the spare
        // slots with an arbitrary mob and originally aborted on a missing body;
        // the 18 authored characters were complete before the append.
        if (Gallop.Live.Director.instance != null)
        {
            int slots = Gallop.Live.Director.instance.charaObjs.Count;
            int backdancers = characters.Count(c => c.StartHidden);
            if (backdancers > 0 && characters.Count > slots)
            {
                characters.RemoveAll(c => c.StartHidden);
                Debug.LogWarning($"[LiveCast] skipped {backdancers} backdancers: cast {characters.Count + backdancers} exceeds {slots} stage slots");
            }
        }

        for (int i = 0; i < characters.Count; i++)
        {
            // Live data can author more cast/backdancer entries than the stage's
            // physical CharacterObject slots. The native loader owns only the
            // published slots; skip extras instead of indexing past charaObjs.
            if (Gallop.Live.Director.instance == null || i >= Gallop.Live.Director.instance.charaObjs.Count)
                continue;
            if (characters[i].CharaEntry.Name != "")
            {
                var entry = characters[i];
                var umaContainer = CreatePlaybackCharacter(entry.CharaEntry, entry.CostumeId, entry.HeadCostumeId,
                    Gallop.Live.Director.instance.charaObjs[i], CharacterBuild.Live(entry.MasterDressId),
                    entry.StartHidden && !entry.AuthoredExpansion, usePreviewHead);

                if (umaContainer.UmaAnimator != null)
                {
                    umaContainer.UmaAnimator.enabled = false;
                    umaContainer.isAnimatorControl = false;
                }

                // Loaded/merged model ownership, before timeline initialization.
                // Original LiveIK initializes the ordinary limb component disabled.
                umaContainer.InstallLiveModelIK();
                umaContainer.ApplyLivePlaybackOptions(Gallop.Live.Director.instance._liveTimelineControl.data.characterSettings, i);
                umaContainer.InstallLiveSweat(i);
                umaContainer.InstallLiveFlareCollisions();
                umaContainer.ConfigureLivePhysics();
                Gallop.Live.Director.instance.CharaContainerScript.Add(umaContainer);
                if (characters[i].StartHidden)
                    umaContainer.SetLiveVisible(false);
                var eyeReflection = umaContainer.gameObject.GetComponent<Gallop.Live.LiveEyeReflectionDriver>();
                if (eyeReflection == null)
                {
                    eyeReflection = umaContainer.gameObject.AddComponent<Gallop.Live.LiveEyeReflectionDriver>();
                }

                eyeReflection.EyeAnchor = umaContainer.HeadBone != null ? umaContainer.HeadBone.transform : umaContainer.transform;
            }
        }
    }

    internal UmaContainerCharacter CreatePlaybackCharacter(CharaEntry chara, string costumeId, string headCostumeId,
        Transform parent, CharacterBuild build, bool backdancer = false, bool usePreviewHead = true)
    {
        // Keep object names stable for hierarchy lookups and exports.
        string prefix = build.IsLive ? "Chara" : "Gacha";
        var actor = CreateCharacterRoot($"{prefix}_{chara.Id}_{costumeId}", build.IsLive ? null : parent, build);
        var previousHead = CurrentHead;
        try
        {
            actor.IsBackdancer = backdancer;
            actor.CharaData = UmaDatabaseController.ReadCharaData(chara);
            if (build.IsLive)
            {
                // Stage slots preserve world rotation and scale. Manually sampled
                // actors were parented in local space before reading their data.
                actor.transform.parent = parent;
                actor.transform.localPosition = Vector3.zero;
            }
            if (chara.IsMob)
                LoadMobUma(actor, chara, costumeId, usePreviewSettings: build.IsLive);
            else
                LoadNormalUma(actor, chara, costumeId, headCostumeId,
                    usePreviewSettings: build.IsLive, useHeadOverride: usePreviewHead);
            return actor;
        }
        catch
        {
            // Live owns the stage hierarchy even when a slot fails to load.
            if (!build.IsLive) Destroy(actor.gameObject);
            throw;
        }
        finally
        {
            if (!build.IsLive) CurrentHead = previousHead;
        }
    }

    private static UmaContainerCharacter CreateCharacterRoot(string name, Transform parent, CharacterBuild build)
    {
        var actor = new GameObject(name).AddComponent<UmaContainerCharacter>();
        if (parent != null) actor.transform.SetParent(parent, false);
        actor.ConfigurePlayback(build);
        return actor;
    }

    internal sealed class AudienceAssets
    {
        internal readonly string Body, Head, Hair;
        internal readonly List<string> Textures = new List<string>(), Physics = new List<string>();

        internal AudienceAssets(StoryTimelineTypes.StoryTimelineCharaTrackData track, string costume)
        {
            var main = UmaViewerMain.Instance;
            string shortId = costume.Substring(0, costume.LastIndexOf('_'));
            string body = $"3d/chara/body/bdy{shortId}/";
            const string head = "3d/chara/head/chr0900_00/";
            string faceId = $"face{track.FaceKindId:D3}", hairId = $"hair{track.HairKindId:D3}";
            foreach (var entry in main.AbChara)
            {
                if (entry.Name.StartsWith(body + "textures/tex_bdy" + costume + "_") &&
                    (entry.Name.Contains($"_{track.SkinType}_{track.BustType}_") || entry.Name.Contains($"_0_{track.BustType}_")) ||
                    entry.Name.StartsWith(head + "textures/") && (entry.Name.Contains($"_{hairId}_") ||
                    entry.Name.Contains($"_{faceId}_0_") || entry.Name.Contains($"_{faceId}_{track.SkinType}_")))
                    Textures.Add(entry.Name);
            }
            Body = $"{body}pfb_bdy{costume}_1_{track.BodySize}_{track.BustType}";
            Head = $"{head}pfb_chr0900_00_{faceId}";
            Hair = $"{head}pfb_chr0900_00_{hairId}";
            foreach (var path in new[] { $"{body}clothes/pfb_bdy{shortId}_cloth00",
                $"{body}clothes/pfb_bdy{shortId}_bust{track.BustType}_cloth00", $"{head}clothes/pfb_chr0900_00_{hairId}_cloth00" })
                if (main.AbList.ContainsKey(path)) Physics.Add(path);
        }

        internal IEnumerable<string> Paths => new[] { Body, Head, Hair }.Concat(Textures).Concat(Physics);
    }

    internal UmaContainerCharacter CreateStoryAudience(StoryTimelineTypes.StoryTimelineCharaTrackData track, string costume, Transform parent)
    {
        var model = CreateCharacterRoot($"Story audience {track.GroupIndex}", parent, CharacterBuild.Audience(track.DressId));
        try
        {
            model.CharaEntry = new CharaEntry {Id = track.CharaId};
            model.AudienceColors = track.ColorData;
            model.IsGeneric = true;
            model.VarCostumeIdLong = costume;
            model.VarCostumeIdShort = costume.Substring(0, costume.LastIndexOf('_'));
            model.VarBust = track.BustType.ToString();
            model.VarSkin = track.SkinType.ToString();
            model.VarSocks = "0";
            model.VarHeight = "1";
            var assets = new AudienceAssets(track, costume);
            foreach (var path in assets.Textures) model.LoadTextures(Main.AbList[path]);
            model.LoadBody(Main.AbList[assets.Body]);
            model.LoadHead(Main.AbList[assets.Head]);
            model.LoadHair(Main.AbList[assets.Hair]);
            model.MergeHairModel();
            model.LiveHeadCharacterId = track.CharaId;
            foreach (var path in assets.Physics) model.LoadPhysics(Main.AbList[path]);
            model.LoadPhysics();
            model.SetDynamicBoneEnable(ModelSettings.DynamicBoneEnable);
            model.LoadFaceMorph(track.CharaId, costume);
            model.HeadBone = model.Body.GetComponent<AssetHolder>().Get<GameObject>("head");
            model.EyeHeight = model.Head.GetComponent<AssetHolder>()._assetTableValue["head_center_offset_y"];
            model.MergeModel();
            model.Position = model.transform.Find("Position");
            model.SetHeight(track.IsUseHeightValue ? Mathf.RoundToInt(track.HeightValueMeter * 100f) : 0);
            model.Initialize(false);
            return model;
        }
        catch
        {
            Destroy(model.gameObject);
            throw;
        }
    }

    private void LoadNormalUma(UmaContainerCharacter umaContainer, CharaEntry chara, string costumeId, string haedCostumeId,
        bool usePreviewSettings = true, bool useHeadOverride = true)
    {
        int id = chara.Id;
        umaContainer.CharaEntry = chara;
        DataRow charaData = umaContainer.CharaData;
        bool genericCostume = umaContainer.IsGeneric = costumeId.Length >= 4;
        string skin, height, socks, bust, sex, shape, costumeIdShort = "";
        skin = charaData["skin"].ToString();
        height = charaData["height"].ToString();
        socks = charaData["socks"].ToString();
        bust = charaData["bust"].ToString();
        sex = charaData["sex"].ToString();
        shape = charaData["shape"].ToString();
        UmaDatabaseEntry asset = null;
        umaContainer.VarCostumeIdLong = costumeId;
        if (genericCostume)
        {
            costumeIdShort = costumeId.Remove(costumeId.LastIndexOf('_'));
            umaContainer.VarCostumeIdShort = costumeIdShort;
            umaContainer.VarBust = bust;
            umaContainer.VarSkin = skin;
            umaContainer.VarSocks = socks;
            umaContainer.VarHeight = height;
            // Pattern for generic body type is as follows:
            //
            // (costume id)_(body_type_sub)_(body_setting)_(height)_(shape)_(bust)
            //
            // body_type_sub is used for variants like the summer/winter uniform or the swimsuit/towel
            // body_setting is used for subvariants of each variant like the big belly version of the uniform, and the genders for the tracksuits
            //
            // Some models will naturally be missing due to how this system is designed.
            string body = UmaDatabaseController.BodyPath + $"bdy{costumeIdShort}/pfb_bdy{costumeId}_{height}_{shape}_{bust}";
            UmaViewerMain.Instance.AbList.TryGetValue(body, out asset);
        }
        else
            UmaViewerMain.Instance.AbList.TryGetValue(UmaDatabaseController.BodyPath + $"bdy{id}_{costumeId}/pfb_bdy{id}_{costumeId}", out asset);
        if (asset == null)
        {
            Debug.LogError("No body, can't load!");
            UmaViewerUI.Instance?.ShowMessage("No body, can't load!", UIMessageType.Error);
            return;
        }
        else if (genericCostume)
        {
            string texPattern1 = "", texPattern2 = "", texPattern3 = "", texPattern4 = "", texPattern5 = "";
            switch (costumeId.Split('_')[0])
            {
                case "0001":
                    texPattern1 = $"tex_bdy{costumeIdShort}_00_{skin}_{bust}_0{socks}";
                    texPattern2 = $"tex_bdy{costumeIdShort}_00_0_{bust}";
                    texPattern3 = $"tex_bdy{costumeIdShort}_zekken";
                    texPattern4 = $"tex_bdy{costumeIdShort}_00_waku";
                    texPattern5 = $"tex_bdy{costumeIdShort}_num";
                    break;
                case "0003":
                    texPattern1 = $"tex_bdy{costumeIdShort}_00_{skin}_{bust}";
                    texPattern2 = $"tex_bdy{costumeIdShort}_00_0_{bust}";
                    break;
                case "0006":
                case "0009":
                case "0015":
                    texPattern1 = $"tex_bdy{costumeId}_{skin}_{bust}_{umaContainer.DressColorId:D2}_";
                    texPattern2 = $"tex_bdy{costumeId}_0_{bust}_00_";
                    break;
                default:
                    texPattern1 = $"tex_bdy{costumeId}_{skin}_{bust}";
                    texPattern2 = $"tex_bdy{costumeId}_0_{bust}";
                    break;
            }

            Debug.Log(texPattern1 + " " + texPattern2);
            //Load Body Textures
            foreach (var asset1 in UmaViewerMain.Instance.AbChara.Where(a => a.Name.StartsWith(UmaDatabaseController.BodyPath) && (a.Name.Contains(texPattern1) || a.Name.Contains(texPattern2) || (string.IsNullOrEmpty(texPattern3) ? false : a.Name.Contains(texPattern3)) || (string.IsNullOrEmpty(texPattern4) ? false : a.Name.Contains(texPattern4)) || (string.IsNullOrEmpty(texPattern5) ? false : a.Name.Contains(texPattern5)))))
            {
                umaContainer.LoadTextures(asset1);
            }

            //Load Body
            umaContainer.LoadBody(asset);
            //Load Physics
            if (Main.AbList.TryGetValue(UmaDatabaseController.BodyPath + $"bdy{costumeIdShort}/clothes/pfb_bdy{costumeIdShort}_cloth00", out _))
            {
                var asset1 = Main.AbList[UmaDatabaseController.BodyPath + $"bdy{costumeIdShort}/clothes/pfb_bdy{costumeIdShort}_cloth00"];
                umaContainer.LoadPhysics(asset1);
                if (Main.AbList.TryGetValue(UmaDatabaseController.BodyPath + $"bdy{costumeIdShort}/clothes/pfb_bdy{costumeIdShort}_bust{bust}_cloth00", out asset1))
                    umaContainer.LoadPhysics(asset1);
            }
        }
        else
        {
            umaContainer.LoadBody(asset);
            // Preserve master5's verified thigh/hip skirt collision fallback for winner outfits.
            const string schoolUniformCollision = "3d/chara/body/bdy0002_00/clothes/pfb_bdy0002_00_cloth00";
            if (Main.AbList.TryGetValue(schoolUniformCollision, out UmaDatabaseEntry schoolCollisionAsset))
                umaContainer.LoadSchoolUniformSkirtCollision(schoolCollisionAsset);
            //Load Physics
            string cloth = UmaDatabaseController.BodyPath + $"bdy{id}_{costumeId}/clothes/pfb_bdy{id}_{costumeId}";
            if (Main.AbList.TryGetValue(cloth + "_cloth00", out var bodyCloth))
                umaContainer.LoadPhysics(bodyCloth);
            if (Main.AbList.TryGetValue(cloth + "_bust_cloth00", out var bustCloth))
                umaContainer.LoadPhysics(bustCloth);
        }

        // Record Head Data
        int head_id;
        string head_costumeId;
        int tailId = Convert.ToInt32(charaData["tail_model_id"]);
        if (usePreviewSettings && useHeadOverride && ModelSettings.IsHeadFix && CurrentHead != null)
        {
            head_id = CurrentHead.id;
            head_costumeId = CurrentHead.costumeId;
            tailId = CurrentHead.tailId;
        }
        else
        {
            head_id = id;
            head_costumeId = string.IsNullOrEmpty(haedCostumeId) ? costumeId : haedCostumeId;
            CurrentHead = new UmaHeadData
            {
                id = id,
                costumeId = head_costumeId,
                tailId = tailId,
                chara = chara
            };
        }

        string head = UmaDatabaseController.HeadPath + $"chr{head_id}_{head_costumeId}/pfb_chr{head_id}_{head_costumeId}";
        asset = null;
        Main.AbList.TryGetValue(head, out asset);
        bool isDefaultHead = false;
        //Some costumes don't have custom heads
        if (head_costumeId != "00" && asset == null)
        {
            asset = Main.AbList[UmaDatabaseController.HeadPath + $"chr{head_id}_00/pfb_chr{head_id}_00"];
            isDefaultHead = true;
        }

        if (asset != null)
        {
            //Load Hair Textures
            foreach (var asset1 in UmaViewerMain.Instance.AbChara.Where(a => a.Name.StartsWith($"{UmaDatabaseController.HeadPath}chr{head_id}_{head_costumeId}/textures")))
            {
                umaContainer.LoadTextures(asset1);
            }

            //Load Head
            umaContainer.LoadHead(asset);
            //Load Physics
            // Load head CySpring physics.
            //角色实际加载了哪个头，就必须加载同一个头目录下的 cloth。
            string actualHeadCostumeId = isDefaultHead ? "00" : head_costumeId;
            umaContainer.LiveHeadCharacterId = head_id;
            if (int.TryParse(actualHeadCostumeId, out int liveHeadSubId))
                umaContainer.LiveHeadModelSubId = liveHeadSubId;
            string headClothPrefix = UmaDatabaseController.HeadPath + $"chr{head_id}_{actualHeadCostumeId}/clothes/pfb_chr{head_id}_{actualHeadCostumeId}_cloth";
            string headClothPath = headClothPrefix + (umaContainer.IsManuallyDriven ? "01" : "00");
            if (umaContainer.IsManuallyDriven && !Main.AbList.ContainsKey(headClothPath))
                headClothPath = headClothPrefix + "00";
            if (Main.AbList.TryGetValue(headClothPath, out UmaDatabaseEntry headClothAsset))
            {
                Debug.Log($"[UmaViewerBuilder] Load head physics: {headClothPath}");
                umaContainer.LoadPhysics(headClothAsset);
            }
            else
            {
                string message = $"[UmaViewerBuilder] Head CySpring physics not found: {headClothPath}";
                Debug.LogError(message);
                // CySpring 缺失会继续加载角色，但必须通过用户界面的错误级别提示用户。
                UmaViewerUI.Instance?.ShowMessage($"Head CySpring physics not found:\n{headClothPath}", UIMessageType.Error);
            }
        }

        //修改(载入专用尾巴相关)
        if (tailId > 0)
        {
            string costumePrefixForTail = $"{id}_{costumeId}";
            string exclusiveTailName = $"tail{costumePrefixForTail}";
            string exclusiveTailPath = $"3d/chara/tail/{exclusiveTailName}/";
            string exclusiveTailPfb = $"{exclusiveTailPath}pfb_{exclusiveTailName}";
            if (Main.AbList.TryGetValue(exclusiveTailPfb, out asset))
            {
                umaContainer.LoadExclusiveTail(asset);
                string clothPath = $"{exclusiveTailPath}clothes/pfb_{exclusiveTailName}_cloth00";
                if (Main.AbList.TryGetValue(clothPath, out var clothAsset))
                {
                    umaContainer.LoadPhysics(clothAsset);
                }
            }
            else
            {
                string tailName = $"tail{tailId.ToString().PadLeft(4, '0')}_00";
                string tailPath = $"3d/chara/tail/{tailName}/";
                string tailPfb = $"{tailPath}pfb_{tailName}";
                asset = null;
                if (Main.AbList.TryGetValue(tailPfb, out asset) && asset != null)
                {
                    foreach (var asset2 in UmaViewerMain.Instance.AbChara.Where(a => a.Name.StartsWith($"{tailPath}textures/tex_{tailName}_{head_id}") || a.Name.StartsWith($"{tailPath}textures/tex_{tailName}_0000")))
                    {
                        umaContainer.LoadTextures(asset2);
                    }

                    umaContainer.LoadTail(asset);
                    string clothPath = $"{tailPath}clothes/pfb_{tailName}_cloth00";
                    if (Main.AbList.TryGetValue(clothPath, out var clothAsset))
                    {
                        umaContainer.LoadPhysics(clothAsset);
                    }
                }
                else
                {
                    Debug.Log("no tail");
                }
            }
        }

        umaContainer.LoadPhysics();
        umaContainer.SetDynamicBoneEnable(ModelSettings.DynamicBoneEnable);
        umaContainer.LoadFaceMorph(id, costumeId);
        umaContainer.TearControllers.ForEach(a => a.SetDir(a.CurrentDir));
        umaContainer.HeadBone = (GameObject)umaContainer.Body.GetComponent<AssetHolder>()._assetTable["head"];
        umaContainer.EyeHeight = umaContainer.Head.GetComponent<AssetHolder>()._assetTableValue["head_center_offset_y"];
        umaContainer.MergeModel();
        if (usePreviewSettings)
            ApplyNormalCostumeVisibilityOptions(umaContainer);
        umaContainer.SetHeight(-1);
        umaContainer.Initialize(usePreviewSettings && !ModelSettings.IsTPose);
        umaContainer.Position = umaContainer.transform.Find("Position");
        if (!usePreviewSettings)
            return;
        umaContainer.SetupBoneHandles();

        //修改(载入通用服装ColorSet相关)
        UI.ClearColorSetButtons();
        UI.LoadColorSetButtons();
    }

    private void LoadMobUma(UmaContainerCharacter umaContainer, CharaEntry chara, string costumeId, int bodyid = -1,
        bool loadMotion = false, bool usePreviewSettings = true, bool useHeadOverride = true)
    {
        int id = chara.Id;
        umaContainer.CharaEntry = chara;
        umaContainer.IsMob = chara.IsMob;
        umaContainer.MobDressColor = UmaDatabaseController.ReadMobDressColor(umaContainer.CharaData["dress_color_id"].ToString());
        umaContainer.MobHeadColor = UmaDatabaseController.ReadMobHairColor(umaContainer.CharaData["chara_hair_color"].ToString());
        DataRow charaData = umaContainer.CharaData;
        bool genericCostume = umaContainer.IsGeneric = costumeId.Length >= 4;
        string skin, height, socks, bust, sex, shape, costumeIdShort = "";
        string faceid, hairid, personality;
        faceid = charaData["chara_face_model"].ToString();
        hairid = charaData["chara_hair_model"].ToString();
        personality = charaData["default_personality"].ToString();
        skin = charaData["chara_skin_color"].ToString();
        height = "1";
        socks = charaData["socks"].ToString();
        bust = charaData["chara_bust_size"].ToString();
        sex = charaData["sex"].ToString();
        shape = "0";
        UmaDatabaseEntry asset = null;
        if (genericCostume)
        {
            costumeIdShort = costumeId.Remove(costumeId.LastIndexOf('_'));
            umaContainer.VarCostumeIdShort = costumeIdShort;
            umaContainer.VarCostumeIdLong = costumeId;
            umaContainer.VarBust = bust;
            umaContainer.VarSkin = skin;
            umaContainer.VarSocks = socks;
            umaContainer.VarHeight = height;
            // Pattern for generic body type is as follows:
            //
            // (costume id)_(body_type_sub)_(body_setting)_(height)_(shape)_(bust)
            //
            // body_type_sub is used for variants like the summer/winter uniform or the swimsuit/towel
            // body_setting is used for subvariants of each variant like the big belly version of the uniform, and the genders for the tracksuits
            //
            // Some models will naturally be missing due to how this system is designed.
            string body = "";
            body = UmaDatabaseController.BodyPath + $"bdy{costumeIdShort}/pfb_bdy{costumeId}_{height}_{shape}_{bust}";
            Debug.Log("Looking for " + body);
            Main.AbList.TryGetValue(body, out asset);
        }
        else
            Main.AbList.TryGetValue($"{UmaDatabaseController.BodyPath}bdy{bodyid}_{costumeId}/pfb_bdy{bodyid}_{costumeId}", out asset);
        if (asset == null)
        {
            Debug.LogError("No body, can't load!");
            UmaViewerUI.Instance?.ShowMessage("No body, can't load!", UIMessageType.Error);
            return;
        }
        else if (genericCostume)
        {
            string texPattern1 = "", texPattern2 = "", texPattern3 = "", texPattern4 = "", texPattern5 = "";
            switch (costumeId.Split('_')[0])
            {
                case "0001":
                    texPattern1 = $"tex_bdy{costumeIdShort}_00_{skin}_{bust}_0{socks}";
                    texPattern2 = $"tex_bdy{costumeIdShort}_00_0_{bust}";
                    texPattern3 = $"tex_bdy{costumeIdShort}_zekken";
                    texPattern4 = $"tex_bdy{costumeIdShort}_00_waku";
                    texPattern5 = $"tex_bdy{costumeIdShort}_num";
                    break;
                case "0003":
                    texPattern1 = $"tex_bdy{costumeIdShort}_00_{skin}_{bust}";
                    texPattern2 = $"tex_bdy{costumeIdShort}_00_0_{bust}";
                    break;
                case "0006":
                case "0009":
                case "0015":
                    texPattern1 = $"tex_bdy{costumeId}_{skin}_{bust}_{umaContainer.DressColorId:D2}_";
                    texPattern2 = $"tex_bdy{costumeId}_0_{bust}_00_";
                    break;
                default:
                    texPattern1 = $"tex_bdy{costumeId}_{skin}_{bust}";
                    texPattern2 = $"tex_bdy{costumeId}_0_{bust}";
                    break;
            }

            Debug.Log(texPattern1 + " " + texPattern2);
            //Load Body Textures
            foreach (var asset1 in UmaViewerMain.Instance.AbChara.Where(a => a.Name.StartsWith(UmaDatabaseController.BodyPath) && (a.Name.Contains(texPattern1) || a.Name.Contains(texPattern2) || (string.IsNullOrEmpty(texPattern3) ? false : a.Name.Contains(texPattern3)) || (string.IsNullOrEmpty(texPattern4) ? false : a.Name.Contains(texPattern4)) || (string.IsNullOrEmpty(texPattern5) ? false : a.Name.Contains(texPattern5)))))
            {
                umaContainer.LoadTextures(asset1);
            }

            //Load Body
            umaContainer.LoadBody(asset);
            //Load Physics
            if (Main.AbList.TryGetValue(UmaDatabaseController.BodyPath + $"bdy{costumeIdShort}/clothes/pfb_bdy{costumeIdShort}_cloth00", out _))
            {
                var asset1 = Main.AbList[UmaDatabaseController.BodyPath + $"bdy{costumeIdShort}/clothes/pfb_bdy{costumeIdShort}_cloth00"];
                umaContainer.LoadPhysics(asset1);
                asset1 = Main.AbList[UmaDatabaseController.BodyPath + $"bdy{costumeIdShort}/clothes/pfb_bdy{costumeIdShort}_bust{bust}_cloth00"];
                umaContainer.LoadPhysics(asset1);
            }
        }
        else
        {
            umaContainer.LoadBody(asset);
            //Load Physics
            var asset1 = Main.AbList[UmaDatabaseController.BodyPath + $"bdy{bodyid}_{costumeId}/clothes/pfb_bdy{bodyid}_{costumeId}_cloth00"];
            umaContainer.LoadPhysics(asset1);
            asset1 = Main.AbList[UmaDatabaseController.BodyPath + $"bdy{bodyid}_{costumeId}/clothes/pfb_bdy{bodyid}_{costumeId}_bust_cloth00"];
            umaContainer.LoadPhysics(asset1);
        }

        // Record Head Data
        int head_id = 1;
        string head_costumeId = "00";
        int tailId = 1;
        CurrentHead = new UmaHeadData
        {
            id = id,
            costumeId = costumeId,
            tailId = tailId,
            chara = chara
        };
        var head_s = head_id.ToString().PadLeft(4, '0');
        string head = UmaDatabaseController.HeadPath + $"chr{head_s}_{head_costumeId}/pfb_chr{head_s}_{head_costumeId}_face{faceid.PadLeft(3, '0')}";
        string hair = UmaDatabaseController.HeadPath + $"chr{head_s}_{head_costumeId}/pfb_chr{head_s}_{head_costumeId}_hair{hairid.PadLeft(3, '0')}";
        Main.AbList.TryGetValue(head, out asset);
        Main.AbList.TryGetValue(hair, out UmaDatabaseEntry hairasset);
        if (asset != null && hairasset != null)
        {
            //Load Face And Hair Textures
            foreach (var asset1 in UmaViewerMain.Instance.AbChara.Where(a => a.Name.StartsWith($"{UmaDatabaseController.HeadPath}chr{head_s}_{head_costumeId}/textures")))
            {
                if (asset1.Name.Contains($"tex_chr{head_s}_{head_costumeId}_face{faceid.PadLeft(3, '0')}_0") || asset1.Name.Contains($"tex_chr{head_s}_{head_costumeId}_face{faceid.PadLeft(3, '0')}_{skin}"))
                {
                    umaContainer.LoadTextures(asset1);
                }

                if (asset1.Name.Contains($"tex_chr{head_s}_{head_costumeId}_hair{hairid.PadLeft(3, '0')}"))
                {
                    umaContainer.LoadTextures(asset1);
                }
            }

            //Load face
            umaContainer.LoadHead(asset);
            umaContainer.LiveHeadCharacterId = head_id;
            umaContainer.LiveHeadModelSubId = 0;
            //Load hair
            umaContainer.LoadHair(hairasset);
            umaContainer.MergeHairModel();
            //Load Physics
            // Load mob hair CySpring physics.
            string paddedHairId = hairid.PadLeft(3, '0');
            string hairClothPath = $"{UmaDatabaseController.HeadPath}" + $"chr{head_s}_{head_costumeId}/clothes/" + $"pfb_chr{head_s}_{head_costumeId}_hair{paddedHairId}_cloth00";
            if (Main.AbList.TryGetValue(hairClothPath, out UmaDatabaseEntry hairClothAsset))
            {
                Debug.Log($"[UmaViewerBuilder] Load mob hair physics: {hairClothPath}");
                umaContainer.LoadPhysics(hairClothAsset);
            }
            else
            {
                // 部分资源可能使用普通 cloth00，而不是 hairXXX_cloth00。
                string fallbackHeadClothPath = $"{UmaDatabaseController.HeadPath}" + $"chr{head_s}_{head_costumeId}/clothes/" + $"pfb_chr{head_s}_{head_costumeId}_cloth00";
                if (Main.AbList.TryGetValue(fallbackHeadClothPath, out UmaDatabaseEntry fallbackHeadClothAsset))
                {
                    // 缺失专用 CySpring 时先报错，仍使用普通头部物理维持可预览状态。
                    string message = $"[UmaViewerBuilder] Mob hair CySpring is missing. " + $"Fallback to head physics: {fallbackHeadClothPath}\n" + $"missing={hairClothPath}";
                    Debug.LogError(message);
                    UmaViewerUI.Instance?.ShowMessage($"Mob hair CySpring physics not found. Using fallback physics.\n" + $"missing={hairClothPath}\nfallback={fallbackHeadClothPath}", UIMessageType.Error);
                    umaContainer.LoadPhysics(fallbackHeadClothAsset);
                }
                else
                {
                    string message = "[UmaViewerBuilder] Mob head CySpring physics not found.\n" + $"hair={hairClothPath}\n" + $"fallback={fallbackHeadClothPath}";
                    Debug.LogError(message);
                    UmaViewerUI.Instance?.ShowMessage("Mob head CySpring physics not found.\n" + $"hair={hairClothPath}\nfallback={fallbackHeadClothPath}", UIMessageType.Error);
                }
            }
        }

        if (tailId > 0)
        {
            string tailName = $"tail{tailId.ToString().PadLeft(4, '0')}_00";
            string tailPath = $"3d/chara/tail/{tailName}/";
            string tailPfb = tailPath + $"pfb_{tailName}";
            asset = UmaViewerMain.Instance.AbChara.FirstOrDefault(a => a.Name == tailPfb);
            if (asset != null)
            {
                foreach (var asset1 in UmaViewerMain.Instance.AbChara.Where(a => a.Name.StartsWith($"{tailPath}textures/tex_{tailName}_{head_s}") || a.Name.StartsWith($"{tailPath}textures/tex_{tailName}_0000")))
                {
                    umaContainer.LoadTextures(asset1);
                }

                umaContainer.LoadTail(asset);
                //Load Physics
                if (Main.AbList.TryGetValue($"{tailPath}clothes/pfb_{tailName}_cloth00", out UmaDatabaseEntry asset2))
                {
                    umaContainer.LoadPhysics(asset2);
                }
            }
            else
            {
                Debug.Log("no tail");
            }
        }

        umaContainer.LoadPhysics(); //Need to load physics before loading FacialMorph
        umaContainer.SetDynamicBoneEnable(ModelSettings.DynamicBoneEnable);
        //Load FacialMorph
        umaContainer.LoadFaceMorph(id, costumeId);
        umaContainer.TearControllers.ForEach(a => a.SetDir(a.CurrentDir));
        umaContainer.HeadBone = (GameObject)umaContainer.Body.GetComponent<AssetHolder>()._assetTable["head"];
        umaContainer.EyeHeight = umaContainer.Head.GetComponent<AssetHolder>()._assetTableValue["head_center_offset_y"];
        umaContainer.MergeModel();
        umaContainer.SetHeight(-1);
        umaContainer.Initialize(usePreviewSettings && !ModelSettings.IsTPose);
        umaContainer.Position = umaContainer.transform.Find("Position");
        if (!usePreviewSettings)
            return;
        umaContainer.SetupBoneHandles();
        if (!ModelSettings.IsTPose && loadMotion)
        {
            if (Main.AbList.TryGetValue($"3d/motion/event/body/type00/anm_eve_type00_homestand{personality.PadLeft(2, '0')}_loop", out UmaDatabaseEntry entry))
            {
                umaContainer.LoadAnimation(entry);
            }
        }

        //修改(载入通用服装ColorSet相关)
        UI.ClearColorSetButtons();
    }

    // Story prepares the same assets that Live and the model viewer assemble.
    internal sealed class MiniAssets
    {
        internal readonly CharaEntry Character;
        internal readonly DataRow Data;
        internal readonly string Costume;
        internal readonly UmaDatabaseEntry Body, Hair, Face, Tail, Cloth;
        internal readonly List<UmaDatabaseEntry> BodyTextures = new(), HairTextures = new(), FaceTextures = new(), TailTextures = new();

        internal MiniAssets(CharaEntry character, DataRow data, string costume, int headSubId)
        {
            Character = character;
            Data = data;
            Costume = costume;
            int id = character.Id;
            string skin = data["skin"].ToString();
            const string root = "3d/chara/mini/";
            var index = Main.AbList;
            if (costume.Length >= 4)
            {
                string body = costume.Substring(0, costume.LastIndexOf('_'));
                int bust = LiveMiniBuildPaths.GetMiniBustType(Convert.ToInt32(data["bust"]));
                index.TryGetValue($"{root}body/mbdy{body}/pfb_mbdy{costume}_{bust}", out Body);
                string texture = body.StartsWith("0003_") ? body + "_00" : costume;
                string pattern = $"tex_mbdy{texture}_{skin}_0";
                BodyTextures.AddRange(Main.AbChara.Where(a => a.Name.StartsWith(root + "body/") && a.Name.Contains(pattern)));
            }
            else index.TryGetValue($"{root}body/mbdy{id}_{costume}/pfb_mbdy{id}_{costume}", out Body);

            string head = headSubId >= 0 ? headSubId.ToString("D2") : costume;
            if (!index.TryGetValue($"{root}head/mchr{id}_{head}/pfb_mchr{id}_{head}_hair", out Hair) && costume != "00")
            {
                head = "00";
                index.TryGetValue($"{root}head/mchr{id}_{head}/pfb_mchr{id}_{head}_hair", out Hair);
            }
            index.TryGetValue(LiveMiniBuildPaths.Face.ToLowerInvariant(), out Face);
            string hairPrefix = $"{root}head/mchr{id}_{head}/textures";
            string facePrefix = $"{root}head/mchr0001_00/textures/tex_mchr0001_00_face0_{skin}";
            if (Hair != null) HairTextures.AddRange(Main.AbChara.Where(a => a.Name.StartsWith(hairPrefix)));
            if (Face != null) FaceTextures.AddRange(Main.AbChara.Where(a => a.Name.StartsWith(facePrefix)));
            int tailId = Convert.ToInt32(data["tail_model_id"]);
            if (tailId <= 0) return;
            string tail = $"mtail{tailId:D4}_00";
            string path = $"{root}tail/{tail}/";
            if (!index.TryGetValue($"{path}pfb_{tail}", out Tail)) return;
            string tailPrefix = $"{path}textures/tex_{tail}_{id:D4}";
            TailTextures.AddRange(Main.AbChara.Where(a => a.Name.StartsWith(tailPrefix)));
            Cloth = index[$"{path}clothes/pfb_{tail}_cloth00"];
        }

        internal IEnumerable<string> Paths => BodyTextures.Concat(HairTextures).Concat(FaceTextures).Concat(TailTextures)
            .Concat(new[] { Body, Hair, Face, Tail, Cloth })
            .Where(entry => entry != null).Select(entry => entry.Name);
    }

    internal MiniAssets ResolveMiniAssets(int charaId, int dressId, int? headSubId)
    {
        var chara = Main.Characters.Single(c => c.Id == charaId);
        var dress = UmaDatabaseController.Instance.ReadDressData(dressId);
        var data = UmaDatabaseController.ReadCharaData(chara);
        int D(string name) => Convert.ToInt32(dress[name]);
        // CharacterBuildPathInfo.GetMiniBodyModelPath uses UseGender > 0, including dress 6.
        string costume = LiveMiniBuildPaths.ViewerCostumeId(Convert.ToInt32(data["sex"]), D("body_type"), D("body_type_sub"), D("use_gender") > 0, D("body_shape"));
        return new MiniAssets(chara, data, costume, headSubId ?? D("head_sub_id"));
    }

    public UmaContainerCharacter LoadLiveMiniUma(LiveMiniSelection.MiniCharacterInfo info, Transform parent, int? headSubId = null) =>
        LoadMiniModel(ResolveMiniAssets(info.CharaId, info.DressId, headSubId), info.DressId, parent);

    internal UmaContainerCharacter LoadMiniModel(MiniAssets assets, int dressId, Transform parent)
    {
        if (assets.Body == null)
            throw new InvalidOperationException("Missing selected Mini body: " + assets.Character.Id + " / " + dressId);
        var mini = CreateCharacterRoot($"Mini_{assets.Character.Id}_{dressId}", parent, CharacterBuild.Live(dressId));
        mini.CharaData = assets.Data;
        LoadMiniUma(mini, assets, false);
        return mini;
    }

    private void LoadMiniUma(UmaContainerCharacter umaContainer, MiniAssets assets, bool viewer)
    {
        umaContainer.CharaEntry = assets.Character;
        umaContainer.IsMini = true;
        umaContainer.VarCostumeIdLong = assets.Costume;
        umaContainer.IsGeneric = assets.Costume.Length >= 4;
        if (assets.Body == null)
        {
            Debug.LogError("No body, can't load!");
            UmaViewerUI.Instance?.ShowMessage("No body, can't load!", UIMessageType.Error);
            return;
        }
        foreach (var texture in assets.BodyTextures) umaContainer.LoadTextures(texture);
        umaContainer.LoadBody(assets.Body);
        foreach (var texture in assets.HairTextures) umaContainer.LoadTextures(texture);
        if (assets.Hair != null) umaContainer.LoadHead(assets.Hair);
        foreach (var texture in assets.FaceTextures) umaContainer.LoadTextures(texture);
        if (assets.Face != null) umaContainer.LoadHead(assets.Face);
        if (assets.Tail != null)
        {
            foreach (var texture in assets.TailTextures) umaContainer.LoadTextures(texture);
            umaContainer.LoadTail(assets.Tail);
            umaContainer.LoadPhysics(assets.Cloth);
        }
        umaContainer.MergeModel();
        umaContainer.Position = umaContainer.transform.Find("Position");
        // Record the assembled Mini rest pose before its idle animation starts.
        // Export can restore it without changing the preview's animation state.
        umaContainer.CaptureInitialBodyPose();
        if (!viewer)
            return;
        var matList = new List<MeshRenderer>(umaContainer.GetComponentsInChildren<MeshRenderer>());
        var eyemat = matList.FirstOrDefault(a => a.gameObject.name.Equals("M_Eye"));
        var mouthmat = matList.FirstOrDefault(a => a.gameObject.name.Equals("M_Mouth"));
        var eyebrowLmat = matList.FirstOrDefault(a => a.gameObject.name.Equals("M_Mayu_L"));
        var eyebrowRmat = matList.FirstOrDefault(a => a.gameObject.name.Equals("M_Mayu_R"));
        UI.LoadFacialPanelsMini(eyemat.material, eyebrowLmat.material, eyebrowRmat.material, mouthmat.material);
        umaContainer.Position = umaContainer.transform.Find("Position");
        umaContainer.SetupBoneHandles();
        int id = assets.Character.Id;
        if (Main.AbList.TryGetValue($"3d/motion/mini/event/body/chara/chr{id}_00/anm_min_eve_chr{id}_00_idle01_loop", out var asset))
        {
            umaContainer.LoadAnimation(asset);
        }

        //修改(载入通用服装ColorSet相关)
        UI.ClearColorSetButtons();
    }

    public void LoadProp(UmaDatabaseEntry entry)
    {
        UnloadProp();
        UmaAssetManager.UnloadAllBundle();
        var prop = new GameObject(Path.GetFileName(entry.Name)).AddComponent<UmaContainerProp>();
        if (!prop.LoadProp(entry))
        {
            Destroy(prop.gameObject);
            return;
        }

        CurrentOtherContainer = prop;
    }

    public void LoadLive(LiveEntry live, List<LiveCharacterSelect> characters, bool fillBaseSlots = true, int storySetId = 0, int songPartVariationId = 0, bool useRecommendedCloth = false)
    {
        if (!LiveAutoSelection.FillMissing(Main, live, characters, UI.CostumeIconDefault))
        {
            UI.ShowMessage("Cannot fill the live selection: no available character-owned winning costume matches an empty slot.", UIMessageType.Error);
            return;
        }

        // Resolve base slots, story mobs, recommended identities and CSV
        // expansions once, before unloading the UI or registering downloads.
        var liveCharacters = LiveFormationLoader.PrepareCharacters(live,
            LiveCharacterLoadData.CaptureAll(characters), fillBaseSlots,
            storySetId, useRecommendedCloth, UI.CaptureFixedLiveOverrides(live));
        LoadPreparedLive(live, liveCharacters, songPartVariationId);
    }

    public void LoadStoryLive(int setId, Action releaseStory)
    {
        var (live, characters) = ReadStoryLiveFormation(setId);
        UI.PoseManager.SetPoseMode(false);
        UI.LiveTime = true;
        UI.ModelSettings.SetEyeTrackingEnable(false);
        LoadPreparedLive(live, characters, 0, releaseStory, usePreviewHead: false);
    }

    private void LoadPreparedLive(LiveEntry live, List<LiveCharacterLoadData> liveCharacters,
        int songPartVariationId, Action releaseStory = null, bool usePreviewHead = true)
    {
        LiveFormationLoader.ApplyAuthoredHeads(live, liveCharacters);
        bool requireStage = UI.isRequireStage;
        int liveMode = UI.LiveMode;
        bool recordVmd = UI.isRecordVMD;
        bool liveReady = false;
        GameObject settingsCanvas = UI.LiveSelectPannel.transform.root.gameObject;
        List<UmaDatabaseEntry> preloadEntries =
            LiveResourceRegister.RegisterDownload(live, liveCharacters, requireStage, usePreviewHead);

        UmaSceneController.LoadScene(
            "LiveScene",
            delegate { releaseStory?.Invoke(); TransferLiveSupportObjects(settingsCanvas); },
            delegate
            {
                // Old stage/model OnDestroy must finish before new resources,
                // cameras, physics or timeline consumers are initialized.
                ResetForLiveEntry();
                UmaAssetManager.UnloadAllBundle();
                UmaAssetManager.PreLoadAndRun(preloadEntries, delegate
                {
                    var prepared = CreateLiveContent(live, liveCharacters, songPartVariationId, recordVmd, requireStage, usePreviewHead);
                    var director = prepared.Director;
                    var effectEntries = prepared.Effects;
                    UmaAssetManager.PreLoadAndRun(effectEntries, delegate
                    {
                        StartCoroutine(FinishLiveSetupAfterFlareCollisions(director,liveCharacters,liveMode,effectEntries,()=>liveReady=true));
                    });
                });
            }, () => liveReady);
    }


    private void TransferLiveSupportObjects(GameObject settingsCanvas)
    {
        var target = SceneManager.GetSceneByName("LiveScene");
        var liveDirectional = GameObject.Find("Directional Light");
        if (liveDirectional != null && liveDirectional.TryGetComponent<Light>(out var liveDirectionalLight))
        {
            // Game Live directional manager lights are serialized with
            // m_Shadows.m_Type = 0 (None). The preview light contributes
            // lighting only, never a second (main) shadow.
            liveDirectionalLight.shadows = LightShadows.None;
        }

        foreach (var obj in new[]
        {
            gameObject,
            liveDirectional,
            GameObject.Find("GlobalShaderController"),
            GameObject.Find("AudioManager")
        }

        )
            if (obj != null)
                SceneManager.MoveGameObjectToScene(obj, target);
        // Keep selection/settings owners for character construction, without
        // retaining any preview models, cameras, stage or visible preview UI.
        if (settingsCanvas != null && settingsCanvas != gameObject)
        {
            settingsCanvas.name = "ViewerSettings";
            settingsCanvas.SetActive(false);
            SceneManager.MoveGameObjectToScene(settingsCanvas, target);
        }
    }

    internal void ResetForLiveEntry()
    {
        PoseManager.SetPoseModeStatic(false);
        CurrentUMAContainer = null;
        CurrentOtherContainer = null;
        CurrentHead = null;
        CurrentAudioSources.Clear();
        CurrentLyrics.Clear();
        CurrentLiveSoundAWB.Clear();
        CurrentLiveSoundAWBIndex = -1;
        AnimationCamera = null;
        AnimationCameraAnimator = null;
        if (UI != null)
            UI.currentFaceDrivenKeyTarget = null;
        Gallop.RenderPipeline.PostImageEffectFeature.ResetRuntimeParameter();
        GraphicSettings.SetEffectTimeScale(1f);
        var globals = FindObjectOfType<UmaViewerGlobalShader>();
        if (globals != null)
            globals.ApplyDefaultsForLive();
    }

    private IEnumerator FinishLiveSetupAfterFlareCollisions(Director director, List<LiveCharacterLoadData> characters, int mode, List<UmaDatabaseEntry> effectEntries, Action onReady, bool startPlayback = true)
    {
        try
        {
            if (director == null)
                yield break;
            // MergeModel destroys duplicate source bones at the end of the
            // frame. Bind original flare colliders to the surviving hierarchy
            // before timeline setup/play can submit its first model frame.
            yield return LiveCharacterFlareCollisionRuntime.WaitForReady(director.CharaContainerScript);
            if (director == null)
                yield break;
            // Cyalume setup binds textures/UVs across multiple frames. Complete
            // it under the loading owner before a Story queue hides this root,
            // which would otherwise stop its automatic Start coroutine.
            var cyalume = director.GetComponentInParent<CyalumeAutoBinder>();
            if (cyalume != null)
                yield return cyalume.Prepare();
            director.InitializeUI();
            yield return director.PreparePrePlayImages(characters, mode);
            yield return director.InitializeMiniCharacters(characters);
            director.InitializeTimeline(characters, mode);
            director.InitializeMusic(director.live.MusicId, characters);
            if (startPlayback)
            {
                director.Play();
                LiveVideoExporter.AttachPending(director);
            }
            onReady();
        }
        finally
        {
            // Effect.Load holds its own references; retain these roots through
            // the deferred installation and release this preload only once.
            foreach (var entry in effectEntries)
                UmaAssetManager.UnloadAssetBundle(entry, false);
        }
    }

    //Use decrypt function
    public void LoadLiveSound(int songid, UmaDatabaseEntry SongAwb, bool needLyrics = true)
    {
        CurrentLiveSoundAWBIndex = -1; // mix awb together
        ClearLiveSounds();
        //load character voice
        if (SongAwb != null)
        {
            PlaySound(SongAwb);
            AddLiveSound(SongAwb);
        }

        //load BG
        string nameVar = $"snd_bgm_live_{songid}_oke";
        UmaDatabaseEntry BGawb = Main.AbSounds.FirstOrDefault(a => a.Name.Contains(nameVar) && a.Name.EndsWith("awb"));
        if (BGawb != null)
        {
            var BGclip = LoadAudio(BGawb);
            if (BGclip.Count > 0)
            {
                AddAudioSource(BGclip[0]);
                AddLiveSound(BGawb);
            }
        }

        if (needLyrics)
        {
            LoadLiveLyrics(songid);
        }
    }

    public void loadLivePreviewSound(int songid)
    {
        string nameVar = $"snd_bgm_live_{songid}_preview_02";
        UmaDatabaseEntry previewAwb = Main.AbSounds.FirstOrDefault(a => a.Name.Contains(nameVar) && a.Name.EndsWith("awb"));
        if (previewAwb != null)
        {
            PlaySound(previewAwb, volume: 0.4f, loop: true);
        }
    }

    public void PlaySound(UmaDatabaseEntry SongAwb, int subindex = -1, float volume = 1, bool loop = false)
    {
        CurrentLyrics.Clear();
        if (CurrentAudioSources.Count > 0)
        {
            var tmp = CurrentAudioSources[0];
            CurrentAudioSources.Clear();
            Destroy(tmp.gameObject);
            UI.AudioSettings.ResetPlayer();
        }

        if (subindex == -1)
        {
            foreach (AudioClip clip in LoadAudio(SongAwb))
            {
                AddAudioSource(clip, volume, loop);
            }
        }
        else
        {
            AddAudioSource(LoadAudio(SongAwb)[subindex], volume, loop);
        }
    }

    public void SetLastAudio(UmaDatabaseEntry AudioAwb, int index)
    {
        ClearLiveSounds();
        AddLiveSound(AudioAwb);
        CurrentLiveSoundAWBIndex = index;
    }

    private void AddAudioSource(AudioClip clip, float volume = 1, bool loop = false)
    {
        AudioSource source;
        if (CurrentAudioSources.Count > 0)
        {
            source = CurrentAudioSources[0].gameObject.AddComponent<AudioSource>();
        }
        else
        {
            source = new GameObject("SoundController").AddComponent<AudioSource>();
        }

        CurrentAudioSources.Add(source);
        source.clip = clip;
        source.volume = volume;
        source.loop = loop;
        source.Play();
    }

    public List<UmaWaveStream> LoadAudioStreams(UmaDatabaseEntry awb)
    {
        var streams = new List<UmaWaveStream>();
        string awbPath = awb.FilePath;
        if (!File.Exists(awbPath))
            return streams;
        AwbReader awbReader = OpenAudioBank(awb);
        foreach (Wave wave in awbReader.Waves)
        {
            var stream = new UmaWaveStream(awbReader, wave.WaveId);
            streams.Add(stream);
        }

        return streams;
    }

    public static List<AudioClip> LoadAudio(UmaDatabaseEntry awb, Action<IDisposable> ownBank = null)
    {
        List<AudioClip> clips = new List<AudioClip>();
        string awbPath = awb.FilePath;
        if (!File.Exists(awbPath))
            return clips;
        AwbReader awbReader = OpenAudioBank(awb);
        ownBank?.Invoke(awbReader);
        foreach (Wave wave in awbReader.Waves)
        {
            var stream = new UmaWaveStream(awbReader, wave.WaveId);
            var sampleProvider = stream.ToSampleProvider();
            int channels = stream.WaveFormat.Channels;
            int bytesPerSample = stream.WaveFormat.BitsPerSample / 8;
            int sampleRate = stream.WaveFormat.SampleRate;
            AudioClip clip = AudioClip.Create(Path.GetFileNameWithoutExtension(awb.Name) + "_" + wave.WaveId.ToString(), (int)(stream.Length / channels / bytesPerSample), channels, sampleRate, true, data => sampleProvider.Read(data, 0, data.Length), position => stream.Position = position * channels * bytesPerSample);
            clips.Add(clip);
        }

        return clips;
    }

    static AwbReader OpenAudioBank(UmaDatabaseEntry entry)
    {
        var stream = File.OpenRead(entry.FilePath);
        if (!entry.Name.EndsWith(".acb", StringComparison.OrdinalIgnoreCase))
            return new AwbReader(stream);
        var acb = new AcbReader(stream);
        string name = acb.GetStreamingAwbName();
        if (string.IsNullOrEmpty(name))
            return acb.GetAwb();
        // Embedded streaming ACB data is only a prefetch prefix. Follow the
        // authored StreamAwbHash name to the complete bank (e.g.3193 ->1193).
        acb.Dispose();
        var external = UmaViewerMain.Instance.AbSounds.SingleOrDefault(x => x.Name.EndsWith("/" + name + ".awb", StringComparison.Ordinal));
        if (external == null)
            throw new InvalidDataException("ACB streaming bank absent from index: " + name);
        return new AwbReader(File.OpenRead(external.FilePath));
    }

    /// <summary>
    /// 读取打包在 Resources 里的歌词译文（键是毫秒时间戳，值形如“日文原文 + 换行 + 中文译文”）。
    /// 只有中文界面才用，返回 null 表示这歌没有译文。
    /// </summary>
    private static void LoadLyricTranslations(int songid,
        out Dictionary<int, string> byMs, out Dictionary<string, string> byText)
    {
        byMs = null;
        byText = null;

        TextAsset asset = Resources.Load<TextAsset>($"Localize/lyrics/m{songid}_lyrics");

        if (asset == null)
            return;

        try
        {
            var raw = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, string>>(asset.text);

            if (raw == null || raw.Count == 0)
                return;

            byMs = new Dictionary<int, string>(raw.Count);
            byText = new Dictionary<string, string>(raw.Count);

            foreach (var pair in raw)
            {
                if (string.IsNullOrEmpty(pair.Value))
                    continue;

                // 值形如「日文原文」+ 换行 +「中文译文」
                int split = pair.Value.LastIndexOf((char)10);

                if (split < 0)
                    continue;

                string ja = pair.Value.Substring(0, split).Trim();
                string zh = pair.Value.Substring(split + 1).Trim();

                if (zh.Length == 0)
                    continue;

                if (int.TryParse(pair.Key, out int ms))
                    byMs[ms] = zh;

                // 时间对不上时按原文兜底（两边同源，文本通常一致）
                if (ja.Length > 0)
                    byText[ja] = zh;
            }

            if (byMs.Count == 0)
                byMs = null;
            if (byText.Count == 0)
                byText = null;
        }
        catch (Exception error)
        {
            Debug.LogWarning($"[Lyrics] {songid} 译文解析失败: {error.Message}");
        }
    }

    public List<UmaLyricsData> LoadLiveLyrics(int songid)
    {
        if (CurrentLyrics.Count > 0)
            CurrentLyrics.Clear();

        bool useChinese = Config.Instance != null && Config.Instance.Language == Language.Cn;
        Dictionary<int, string> zhByMs = null;
        Dictionary<string, string> zhByText = null;

        if (useChinese)
            LoadLyricTranslations(songid, out zhByMs, out zhByText);

        int translated = 0;
        string lyricsVar = $"live/musicscores/m{songid}/m{songid}_lyrics";
        UmaDatabaseEntry lyricsAsset = Main.AbList[lyricsVar];
        AssetBundle bundle = UmaAssetManager.LoadAssetBundle(lyricsAsset);
        TextAsset asset = bundle.LoadAsset<TextAsset>(Path.GetFileNameWithoutExtension(lyricsVar));
        string[] lines = asset.text.Split("\n"[0]);
        for (int i = 1; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            if (line.Length == 0)
                continue;
            string[] words = line.Split(',');
            if (words.Length < 2)
                continue;
            if (!float.TryParse(words[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float timeMs))
                continue;
            string lineText = words[1];

            // 先按毫秒时间戳匹配，对不上再按日文原文匹配
            string zh = null;

            if (zhByMs != null)
                zhByMs.TryGetValue(Mathf.RoundToInt(timeMs), out zh);

            if (zh == null && zhByText != null)
                zhByText.TryGetValue(words[1].Trim(), out zh);

            if (zh != null)
            {
                lineText = zh;
                translated++;
            }

            var lyricsData = new UmaLyricsData
            {
                time = timeMs / 1000f,
                text = lineText
            };
            // Original LyricsController.LyricsCSVColumn: 2=type, 3=value.
            if (words.Length > 2 && int.TryParse(words[2], out int settingType))
                lyricsData.additionalSettingType = settingType;
            if (words.Length > 3 && int.TryParse(words[3], out int settingValue))
                lyricsData.additionalSettingValue = settingValue;
            CurrentLyrics.Add(lyricsData);
        }

        if (useChinese)
            Debug.Log($"[Lyrics] 歌曲 {songid}: {CurrentLyrics.Count} 行，其中 {translated} 行用了中文译文");

        return CurrentLyrics;
    }

    public GameObject LoadAssetPath(string path, Transform SetParent)
    {
        var go = Instantiate(UmaViewerMain.Instance.AbList[path].Get<GameObject>(), SetParent);
        // 统计 missing script 数量并输出一次性汇总警告（避免刷屏）
        int missingCount = Gallop.Live.StageController.CountMissingScripts(go);
        if (missingCount > 0)
        {
            Debug.LogWarning($"[LoadAssetPath] '{path}' 实例化后有 {missingCount} 个 missing script 组件（来自原始游戏的不可用脚本）");
        }

        return go;
    }

    public void SetPreviewCamera(AnimationClip clip)
    {
        if (clip)
        {
            if (!AnimationCameraAnimator.runtimeAnimatorController)
            {
                AnimationCameraAnimator.runtimeAnimatorController = Instantiate(CameraOverrideController);
            }

            (AnimationCameraAnimator.runtimeAnimatorController as AnimatorOverrideController)["clip_1"] = clip;
            AnimationCamera.enabled = true;
            AnimationCameraAnimator.Play("motion_1", 0, 0);
            CurrentUMAContainer?.SetHeight(0);
        }
        else
        {
            AnimationCamera.enabled = false;
            CurrentUMAContainer?.SetHeight(-1);
        }
    }

    public Sprite LoadCharaIcon(string id)
    {
        string value = $"chara/chr{id}/chr_icon_{id}";
        if (UmaViewerMain.Instance.AbList.TryGetValue(value, out UmaDatabaseEntry entry))
        {
            AssetBundle assetBundle = UmaAssetManager.LoadAssetBundle(entry, true);
            if (assetBundle.Contains($"chr_icon_{id}"))
            {
                Texture2D texture = (Texture2D)assetBundle.LoadAsset($"chr_icon_{id}");
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.zero);
                UmaAssetManager.UnloadAssetBundle(entry, false);
                return sprite;
            }
        }

        return null;
    }

    public Sprite LoadMobCharaIcon(string id)
    {
        string value = $"mob/mob_chr_icon_{id}_000001_01";
        if (UmaViewerMain.Instance.AbList.TryGetValue(value, out UmaDatabaseEntry entry))
        {
            string path = entry.FilePath;
            AssetBundle assetBundle = UmaAssetManager.LoadAssetBundle(entry, true);
            if (assetBundle.Contains($"mob_chr_icon_{id}_000001_01"))
            {
                Texture2D texture = (Texture2D)assetBundle.LoadAsset($"mob_chr_icon_{id}_000001_01");
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.zero);
                UmaAssetManager.UnloadAssetBundle(entry, false);
                return sprite;
            }
        }

        return null;
    }

    public Sprite LoadSprite(UmaDatabaseEntry item)
    {
        AssetBundle assetBundle = UmaAssetManager.LoadAssetBundle(item, true);
        Texture2D texture = (Texture2D)assetBundle.LoadAsset(assetBundle.GetAllAssetNames()[0]);
        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.zero);
        UmaAssetManager.UnloadAssetBundle(item, false);
        return sprite;
    }

    public Sprite LoadLiveIcon(int musicid)
    {
        string value = $"live/jacket/jacket_icon_l_{musicid}";
        if (UmaViewerMain.Instance.AbList.TryGetValue(value, out UmaDatabaseEntry entry))
        {
            AssetBundle assetBundle = UmaAssetManager.LoadAssetBundle(entry, true);
            if (assetBundle.Contains($"jacket_icon_l_{musicid}"))
            {
                Texture2D texture = (Texture2D)assetBundle.LoadAsset($"jacket_icon_l_{musicid}");
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.zero);
                UmaAssetManager.UnloadAssetBundle(entry, false);
                return sprite;
            }
        }

        return null;
    }

    public void UnloadProp()
    {
        if (CurrentOtherContainer != null)
        {
            Destroy(CurrentOtherContainer.gameObject);
        }
    }

    public void UnloadUma()
    {
        PoseManager.SetPoseModeStatic(false);
        if (CurrentUMAContainer != null)
        {
            CurrentUMAContainer.StopPreviewIdle();
            //It seems that OnDestroy will executed after new model loaded, which cause new FacialPanels empty...
            UI.currentFaceDrivenKeyTarget = null;
            UI.LoadEmotionPanels(null);
            UI.LoadFacialPanels(null);
            if (UI.ModelSettings.MaterialsList)
                foreach (Transform t in UI.ModelSettings.MaterialsList.content)
                {
                    Destroy(t.gameObject);
                }

            if (CurrentUMAContainer.transform.parent && CurrentUMAContainer.transform.parent.name.Contains("Root"))
            {
                Destroy(CurrentUMAContainer.transform.parent.gameObject);
            }
            else
            {
                Destroy(CurrentUMAContainer.gameObject);
            }
        }
    }

    public void ClearMorphs()
    {
        var umaContainer = CurrentUMAContainer;
        if (umaContainer != null && umaContainer.FaceDrivenKeyTarget != null)
        {
            foreach (var container in UI.EmotionList.GetComponentsInChildren<UmaUIContainer>())
            {
                if (container.Slider != null)
                    container.Slider.value = 0;
            }

            foreach (var container in UI.FacialList.GetComponentsInChildren<UmaUIContainer>())
            {
                if (container.Slider != null)
                    container.Slider.SetValueWithoutNotify(0);
            }

            if (umaContainer.FaceDrivenKeyTarget)
            {
                umaContainer.FaceDrivenKeyTarget.ClearAllWeights();
                umaContainer.FaceDrivenKeyTarget.ChangeMorph();
            }
        }
    }

    public void UnloadAllBundle() => UmaAssetManager.UnloadAllBundle(true);
    private void FixedUpdate()
    {
        if (AnimationCamera && AnimationCamera.enabled == true)
        {
            var fov = AnimationCamera.gameObject.transform.parent.transform.localScale.x;
            AnimationCamera.fieldOfView = fov;
        }
    }

    private void AddLiveSound(UmaDatabaseEntry entry)
    {
        UmaAssetManager.LoadAssetBundle(entry, false, false);
        CurrentLiveSoundAWB.Add(entry);
    }

    internal void ClearLiveSounds()
    {
        foreach (var liveSound in CurrentLiveSoundAWB)
        {
            UmaAssetManager.UnloadAssetBundle(liveSound, true);
        }

        CurrentLiveSoundAWB.Clear();
    }

    private bool _dumpedNormalRenderers = false;
    private void ApplyNormalCostumeVisibilityOptions(UmaContainerCharacter uma)
    {
        if (uma == null)
            return;
        if (DumpNormalRenderersOnce && !_dumpedNormalRenderers)
        {
            DumpBodyRenderersAndMaterials(uma);
            _dumpedNormalRenderers = true;
        }

        switch (NormalHideMode)
        {
            case NormalCostumeHideMode.HideAllBodyRenderers:
                HideAllBodyRenderers(uma);
                break;
            case NormalCostumeHideMode.HideByNameOrMaterial:
                HideCostumeRenderersByNameOrMaterial(uma);
                break;
            default:
                break;
        }
    }

    private void HideAllBodyRenderers(UmaContainerCharacter uma)
    {
        // Clothes are typically baked into the body prefab, so hiding Body renderers hides "costume" too.
        var body = uma.Body;
        if (!body)
            return;
        foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            r.enabled = false;
    }

    private void HideCostumeRenderersByNameOrMaterial(UmaContainerCharacter uma)
    {
        // Conservative: hide only renderers that look like clothes, and avoid anything that looks like skin/body/face/hair.
        // Tune NormalClothKeywords / NormalBodyKeywords after checking Dump logs.
        var root = uma.gameObject;
        if (!root)
            return;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (r == null)
                continue;
            bool looksCloth = MatchesAny(r.name, NormalClothKeywords) || MaterialsMatchAny(r.sharedMaterials, NormalClothKeywords);
            if (!looksCloth)
                continue;
            bool looksBody = MatchesAny(r.name, NormalBodyKeywords) || MaterialsMatchAny(r.sharedMaterials, NormalBodyKeywords);
            if (looksBody)
                continue;
            r.enabled = false;
        }
    }

    private void DumpBodyRenderersAndMaterials(UmaContainerCharacter uma)
    {
        if (uma == null)
            return;
        var body = uma.Body;
        if (!body)
        {
            Debug.LogWarning("[UmaViewerBuilder] DumpNormalRenderersOnce: Body is null.");
            return;
        }

        var sb = new StringBuilder();
        var renderers = body.GetComponentsInChildren<Renderer>(true);
        sb.AppendLine($"[UmaViewerBuilder] Body renderer dump: {renderers.Length} renderers under {body.name}");
        foreach (var r in renderers)
        {
            sb.Append($"- {r.GetType().Name}: {r.name}  mats=[");
            var mats = r.sharedMaterials;
            if (mats != null)
            {
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    sb.Append(m ? m.name : "null");
                    if (i < mats.Length - 1)
                        sb.Append(", ");
                }
            }

            sb.AppendLine("]");
        }

        Debug.Log(sb.ToString());
    }

    private static bool MatchesAny(string value, string[] keywords)
    {
        if (string.IsNullOrEmpty(value) || keywords == null)
            return false;
        var v = value.ToLowerInvariant();
        for (int i = 0; i < keywords.Length; i++)
        {
            var k = keywords[i];
            if (string.IsNullOrEmpty(k))
                continue;
            if (v.Contains(k.ToLowerInvariant()))
                return true;
        }

        return false;
    }

    private static bool MaterialsMatchAny(Material[] materials, string[] keywords)
    {
        if (materials == null || keywords == null)
            return false;
        for (int i = 0; i < materials.Length; i++)
        {
            var m = materials[i];
            if (!m)
                continue;
            if (MatchesAny(m.name, keywords))
                return true;
        }

        return false;
    }
}
