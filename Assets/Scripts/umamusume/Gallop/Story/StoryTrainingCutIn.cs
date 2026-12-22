using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Gallop;
using ReportLayout = Gallop.SingleModeScenarioPionnerCheckPointReportLayoutParam;
using Gallop.CutIn.Cutt;
using UnityEngine;
using UnityEngine.UI;
using BookLayout = Gallop.SingleModeScenarioLegendReputationPhotoTextParam;
using RectInfo = Gallop.SingleModeScenarioLegendReputationPosterTextParam.RectTransformInfo;
using UnityEngine.Rendering.Universal;

internal sealed class StoryTrainingCutIn : StoryCutIn
{
    private readonly TrainingBranch branch;
    private const string Island = "single/scenariopioneer/";
    private const string Layout = Island + "checkpoint/ast_singlemode_scenario_pioneer_checkpoint_report_layout";
    private const string Cover = Island + "checkpoint/utx_txt_report_cover_00";
    private string Page(int index) => $"{Island}checkpoint/utx_img_report_check{branch.Sub:D2}_{index:D2}";
    private string IslandView(int step) => $"{Island}utx_bg_island_{Mathf.Clamp(step, 0, 3):D2}";
    private Texture[] propTextures;
    private StoryTrainingCutIn[] photos;
    private const string Legend = "single/scenariolegend/";
    private const string PhotoLayout = Legend + "ast_single_mode_scenario_legend_reputation_photo_param";
    private const string PhotoFrame = Legend + "utx_frm_legend_photobook_00";
    private const string PhotoEmblem = Legend + "utx_txt_legend_photobook_emblem_00";
    private string bookBand;
    private readonly int ramenChoice;
    private readonly Font bookFont;
    private Dictionary<string, string> ramenTextures;
    private readonly StoryTimelineTypes.SerializableContext context;
    private readonly string environmentPath;
    private readonly IReadOnlyDictionary<int, LiveCharacterLoadData> models;
    private TrainingEnvParam environment;
    private StoryTrainingMotions motions;
    private StoryTrainingFlash flash;
    private string background, sky, music, footSmoke, weatherPath;
    private bool downloadTextures;
    private readonly int traineeCard;
    internal float GroupEnd { get; private set; }
    internal GachaPreviewAudio GroupAmbience { get; set; }
    internal (string Sheet, string Cue)? GroupSound => branch.Kind == TrainingBranch.Fan ? branch.Sound : null;

    internal StoryTrainingCutIn(StoryTimelineResources assets, TrainingBranch branch, int scene, int trainee,
        int[] companions, IReadOnlyDictionary<int, LiveCharacterLoadData> models, int card = 0, int ramenChoice = 0, Font bookFont = null) : base(assets)
    {
        this.branch = branch;
        this.ramenChoice = ramenChoice;
        this.bookFont = bookFont;
        traineeCard = card;
        this.models = models;
        if (!branch.IsSet) environmentPath = TrainingEnvParam.Prefix(branch.Cut, branch.Sub) + scene;
        context = new StoryTimelineTypes.SerializableContext {
            CommandId = branch.Cut, SubId = branch.Sub, CuttIndex = branch.Index, ResultType = branch.Result,
            Season = scene / 100, Weather = scene / 10 % 10, Time = scene % 10,
            TrainingLevel = branch.Level, CharaNum = branch.Members,
            CharaIdList = new List<int> { trainee }, OverrideDressIdList = new List<int>(),
            HeadIdList = new StoryTimelineTypes.HeadIdList { _headIdList = new List<int>() }
        };
        for (int i = 1; i < branch.Members; ++i)
            context.CharaIdList.Add(companions.ElementAtOrDefault(i - 1));
        for (int i = 0; i < context.CharaIdList.Count; ++i)
        {
            if (branch.IsSet)
            {
                int dress = branch.Dress, head = 0;
                if (dress == 0)
                    (dress, head, _) = UmaDatabaseController.Instance.StoryGalleryDress(context.CharaIdList[i], i == 0 ? card : 0);
                if (branch.Kind == TrainingBranch.Team && branch.Command == 1 && branch.Sub == 3 && i == 0)
                    dress = 3;
                context.OverrideDressIdList.Add(dress);
                context.HeadIdList._headIdList.Add(head);
                continue;
            }
            var outfit = UmaDatabaseController.Instance.TrainingOutfit(branch, context.Season,
                context.CharaIdList[i], i == 0 ? card : 0);
            context.OverrideDressIdList.Add(outfit.Dress);
            context.HeadIdList._headIdList.Add(outfit.Head);
        }
    }

    internal override IEnumerator Warm(bool download, Action<int, int, string> progress)
    {
        if (!branch.SupportsScene(context.Season * 100 + context.Weather * 10 + context.Time))
            throw new InvalidOperationException("Missing training stage textures: " + environmentPath);
        downloadTextures = download;
        var initial = new List<string> { branch.Path };
        if (!branch.IsSet) initial.Add(environmentPath);
        if (branch.Kind == TrainingBranch.Checkpoint)
            initial.AddRange(new[] { Layout, Cover, Page(0), Page(1), IslandView(branch.Sub - 2), IslandView(branch.Sub - 1) });
        if (branch.Kind == TrainingBranch.PhotoBook)
        {
            photos = PhotoPages(context.CharaIdList[0]);
            initial.AddRange(new[] { bookBand, PhotoLayout, PhotoFrame, PhotoEmblem });
            foreach (var photo in photos) yield return photo.Warm(download, progress);
        }
        var fixedSe = branch.IsSet ? branch.Sound : UmaDatabaseController.Instance.ReadTrainingSound(context);
        string bank = null;
        if (fixedSe.HasValue && !string.IsNullOrEmpty(fixedSe.Value.Cue))
        {
            bank = "sound/s/" + fixedSe.Value.Sheet.ToLowerInvariant();
            initial.Add(bank + ".acb");
        }
        yield return StoryTimelineResources.PreparePaths(initial, download, progress);
        if (!branch.IsSet)
        {
            environment = assets.Load<TrainingEnvParam>(environmentPath);
            background = environment.MainPrefabPath() ?? throw new InvalidOperationException("Missing training stage: " + environmentPath);
            sky = environment.SkyPrefabPath();
        }
        var data = assets.Load<GameObject>(branch.Path).GetComponentInChildren<CutInTimelineController>(true)._data;
        GroupEnd = data.TrainingGroupEndTime;
        var sheet = data._worksheetList.FirstOrDefault(s => s && s._enableAtRuntime && s._cuttIndex == branch.Index);
        if (!sheet) throw new InvalidOperationException($"Missing training worksheet: {branch.Path} #{branch.Index}");
        RaceSwapMotionData swaps = null;
        if (branch.IsSet && sheet._characterList.Any(track =>
            GachaCutInLoader.Keys(track._characterMotionKeys).Any(key => key._isUseRunMode)))
        {
            const string swapPath = "race/racemain/ast_race_swap_motion";
            yield return StoryTimelineResources.PreparePaths(new[] { swapPath }, download, progress);
            swaps = assets.Load<RaceSwapMotionData>(swapPath);
        }
        SingleModeScenarioRamenSettingParam setting = null;
        if (branch.Kind == TrainingBranch.RamenFestival && branch.Command <= 3)
        {
            string path = SingleModeScenarioRamenSettingParam.Path(branch.Command, ramenChoice);
            yield return StoryTimelineResources.PreparePaths(new[] { path }, download, progress);
            setting = assets.Load<SingleModeScenarioRamenSettingParam>(path);
            var targets = sheet._bgList.SelectMany(group => GachaCutInLoader.Keys(group._keys))
                .Where(key => key.IsLoadExternalTexture).Select(key => key.ExternalTextureMateralName).Distinct().ToArray();
            ramenTextures = targets.ToDictionary(name => name, setting.TexturePath);
        }
        motions = new StoryTrainingMotions(context, sheet, preview: true, models: models,
            set: branch.IsSet ? branch : null, identifier: data.SetCuttSettings?._cutInCharaTypeIdentifier, swaps: swaps, ramen: setting);
        var paths = new HashSet<string>(motions.Paths);
        if (ramenTextures != null) paths.UnionWith(ramenTextures.Values);
        paths.UnionWith(GachaCutInLoader.AudiencePaths(sheet, context.Season));
        if (background != null) paths.Add(background);
        footSmoke = branch.IsSet ? null : TrainingFootSmoke.PathFor(data._footSmokeType, context.Weather);
        if (footSmoke != null) paths.Add(footSmoke);
        flash = StoryTrainingFlash.Read(sheet, context, branch.Kind == TrainingBranch.FestaReport);
        if (flash != null) paths.Add(flash.Path);
        if (sky != null) paths.Add(sky);
        if (environment?.MiddlePrefabPath() is string middle) paths.Add(middle);
        weatherPath = environment?.RichWeatherPath(context.Weather);
        if (weatherPath != null)
        {
            paths.Add(weatherPath);
            paths.Add(CourseWeatherData.Path);
        }
        if (environment?.swapTextures != null)
            foreach (var swap in environment.swapTextures)
                if (!string.IsNullOrEmpty(swap.textureName)) paths.Add(environment.TexturePath(swap));
        // A single training sheet can mix embedded and streamed cues.
        // Selector tracks use the external bank in DecodeParallelEffect.
        if (bank != null && (motions.Selector.HasValue || GachaPreviewAudio.TrainingCueStreams(bank, fixedSe.Value.Cue)))
            paths.Add(bank + ".awb");
        void AddStreamedBank(string folder, string name)
        {
            string path = $"sound/{folder}/{name.ToLowerInvariant()}";
            paths.Add(path + ".acb");
            paths.Add(path + ".awb");
        }
        if (branch.Kind == TrainingBranch.Song)
        {
            music = $"snd_bgm_CS{branch.Command:D4}";
            AddStreamedBank("b", music);
        }
        var ambience = new HashSet<string>();
        foreach (var key in GachaCutInLoader.SoundKeys(sheet))
        {
            if (key._seData?._enable == true && key._seData._play && !string.IsNullOrEmpty(key._seData._id))
                paths.UnionWith(StoryGallery.Bank("s", "snd_sfx_" + key._seData._sheetName));
            if (key._envData?._enable == true && key._envData._play && !string.IsNullOrEmpty(key._envData._id))
            {
                ambience.Add(key._envData._sheetName);
                paths.UnionWith(StoryGallery.Bank("s", key._envData._sheetName));
            }
        }
        yield return StoryTimelineResources.PreparePaths(paths, download, progress);
        foreach (string linked in ambience.SelectMany(StoryEnvironmentCue.Dependencies).Distinct())
            yield return StoryTimelineResources.PreparePaths(StoryGallery.Bank("s", linked), download, progress);
    }

    internal override IEnumerator Prepare(Camera template, RenderTexture texture, UmaViewerBuilder builder, Action<int, int, string> progress)
    {
        output = texture;
        motions.Load(assets);
        var stage = branch.IsSet ? null : assets.Load<GameObject>(background);
        Light sun = null;
        if (environment?.DirectionalLightParam != null)
        {
            sun = new GameObject("Training light", typeof(Light)).GetComponent<Light>();
            sun.transform.SetParent(Root, false);
            sun.type = LightType.Directional;
            sun.transform.localRotation = Quaternion.Euler(environment.DirectionalLightParam.LightRotation);
            sun.enabled = false;
        }
        cut = new GachaCutInPlayer(template, texture, Array.Empty<int>(), 0);
        cut.SetAudioPaused(true);
        cut.TrainingPreview = context;
        cut.TrainingAssets = assets;
        cut.TrainingBackgroundTextures = ramenTextures;
        if (footSmoke != null) cut.TrainingFootPrefab = assets.Load<GameObject>(footSmoke);
        if (GroupAmbience != null)
        {
            context.GroupId = branch.Group;
            cut.TrainingAmbience = GroupAmbience;
        }
        cut.LoadStoryCut(branch.Path, context, branch.Index, stage, motions, environment, sun, trainingModels: models,
            sky: sky == null ? null : assets.Load<GameObject>(sky));
        if (branch.Kind == TrainingBranch.Checkpoint) PrepareReport();
        if (photos != null)
        {
            cut.SetStoryPreparedActive(false);
            yield return CapturePhotos(template);
        }
        if (weatherPath != null)
            cut.SetupTrainingWeather(assets.Load<GameObject>(weatherPath), assets.Load<CourseWeatherData>(CourseWeatherData.Path));
        if (music != null) cut.PlayTrainingMusic(music);
        cut.PrepareEffectSeeking();
        if (flash != null)
        {
            flash.Prepare(Root, cut.CaptureCamera, assets);
            cut.TrainingFlash = flash;
        }
        var loaded = cut.CaptureLoader.Cuts[0];
        for (int i = 0; i < loaded.Sheet._characterList.Length; i++)
        {
            if (!StoryTrainingMotions.HasActor(loaded.Sheet._characterList[i])) continue;
            if (!loaded.FixedCast.TryGetValue(i, out var actor))
                throw new InvalidOperationException($"Training cast unavailable: {branch.Path} slot {i}");
            // Preview LookAt can overwrite a sampled pose before the first FixedUpdate.
            if (actor.TryGetComponent<RootMotion.FinalIK.BipedIK>(out var ik)) ik.enabled = false;
            // JP CreateCharacterContext uses the environment, including indoor pools.
            // Resolve textures against the final costume, including model replacements.
            bool wet = environment?.WetParam?.IsWet == true;
            bool dirt = environment?.GlobalDirtParam?.IsDirt == true;
            // A default model (dress 0) has no DressData. JP skips both loaders.
            if ((!wet && !dirt) || actor.LiveMasterDressId == 0) continue;
            var dress = UmaDatabaseController.Instance.ReadDressData(actor.LiveMasterDressId)
                ?? throw new InvalidOperationException($"Training dress unavailable: {actor.LiveMasterDressId} slot {i}");
            if (wet && Convert.ToInt32(dress["is_wet"]) != 0)
            {
                var materials = actor.Renderers.Where(r => r)
                    .SelectMany(r => Gallop.RenderPipeline.RenderUtils.GetMaterialArray(r)).Where(m => m).Distinct();
                yield return UmaContainerCharacter.LoadWetTextures(materials, downloadTextures,
                    entry => assets.Load<Texture2D>(entry.Name), (mat, property, texture, _) => mat.SetTexture(property, texture), actor);
            }
            if (dirt && Convert.ToInt32(dress["is_dirt"]) != 0)
                yield return actor.PrepareStoryDirt(downloadTextures, assets, training: true);
        }
        cut.SetStoryPreparedActive(false);
    }

    private StoryTrainingCutIn[] PhotoPages(int character)
    {
        var db = UmaDatabaseController.Instance;
        var actor = UmaViewerMain.Instance.Characters.First(c => c.Id == character);
        var race = db.ReadLiveRunMotionIdentity(actor);
        int band = db.ReadSetVariation(9, 7, character, 6);
        bookBand = $"single/scenariolegend/utx_txt_legend_photobook_obi_{band - 1:D2}";
        int[] dress = { 900000 + character, 0, 3, 101, 6, 2, 6 };
        return dress.Select((costume, page) =>
        {
            // Page 1 uses race personality and stride. Other pages use consecutive photo types.
            string variant = page == 1 ? $"{race.Personality:D2}_{race.RunningType:D2}" :
                db.ReadSetVariation(9, 7, character, page == 0 ? 0 : page - 1).ToString("D2");
            var shot = new TrainingBranch {
                Kind = TrainingBranch.PhotoBookPage, Members = 1, Dress = costume,
                Path = $"cutt/cutin/set/set_008_01_03_legend_reputa_photo_page{page:D2}/type{variant}"
            };
            return new StoryTrainingCutIn(assets, shot, 0, character, Array.Empty<int>(), models, traineeCard);
        }).ToArray();
    }

    private IEnumerator CapturePhotos(Camera template)
    {
        propTextures = new Texture[photos.Length + 1];
        var target = RenderTexture.GetTemporary(595, 842, 24);
        try
        {
            for (int i = 0; i < photos.Length; ++i)
            {
                using var photo = photos[i];
                photo.CreateRoot();
                yield return photo.Prepare(template, target, UmaViewerBuilder.Instance, null);
                photo.SetVisible(true);
                photo.Play();
                photo.cut.PreparePhotoBackground();
                yield return null;
                photo.Advance(0, false, true, .2f);
                // Freeze each shot before releasing its camera and reusing the target.
                var page = new Texture2D(target.width, target.height, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
                propTextures[i] = page;
                var previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = target;
                    page.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    page.Apply(false, true);
                }
                finally { RenderTexture.active = previous; }
                photo.SetVisible(false);
                if (i == 0)
                {
                    PrintBook(page);
                    cut.SetBookTextures(propTextures[0], propTextures[7]);
                }
                else cut.SetExternalPropTexture(i, page);
            }
        }
        finally { RenderTexture.ReleaseTemporary(target); }
    }

    private void PrintBook(Texture photo)
    {
        var layout = assets.Load<BookLayout>(PhotoLayout);
        var actor = UmaViewerMain.Instance.Characters.First(c => c.Id == context.CharaIdList[0]);
        var row = UmaDatabaseController.ReadCharaData(actor);
        ColorUtility.TryParseHtmlString("#" + row["ui_color_main"], out var color);
        const string title = "フォトブック"; // Localize.SingleModeScenarioLegend510001
        var camera = new GameObject("Photo book layout").AddComponent<Camera>();
        camera.enabled = false;
        camera.transform.SetParent(Root, false);
        camera.transform.position = new Vector3(0, -10000, 0);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.white;
        camera.orthographic = true;
        camera.cullingMask = 1 << 5;
        camera.farClipPlane = 10;
        Canvas Surface(int slot, int height)
        {
            var rt = new RenderTexture(661, height, 24) { wrapMode = TextureWrapMode.Clamp };
            propTextures[slot] = rt;
            camera.targetTexture = rt;
            var canvas = new GameObject("Print", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.gameObject.layer = 5;
            canvas.transform.SetParent(camera.transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            return canvas;
        }
        T Add<T>(Transform parent, string name, Vector2 size, Vector2 pos, RectInfo info = null) where T : Graphic
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)) { layer = 5 };
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent, false);
            if (info != null)
            {
                rect.anchorMin = info.AnchorMin;
                rect.anchorMax = info.AnchorMax;
                rect.localScale = info.Scale;
            }
            rect.sizeDelta = info?.SizeDelta ?? size;
            rect.anchoredPosition = info?.AnchorPos ?? pos;
            return node.AddComponent<T>();
        }
        int Size(int code) => code switch
        {
            56 => 100, 31 => 72, 58 => 64,
            _ => throw new InvalidOperationException("Unknown book TextFormat size: " + code)
        };
        Text Label(Transform parent, string value, int size, Vector2 pos, Color ink)
        {
            var label = Add<Text>(parent, value, new Vector2(size, size), pos);
            label.font = bookFont;
            label.fontSize = size;
            label.color = ink;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.text = value;
            return label;
        }
        void Column(Transform parent, string value, RectInfo info, int size, Vector2 offset)
        {
            Vector2 top = new Vector2(297.5f, 421) + info.AnchorPos;
            for (int i = 0; i < value.Length; ++i)
            {
                Vector2 pos = top - new Vector2(size * .5f, size * (i + .5f));
                char ch = value[i];
                if ("ァィゥェォッャュョ".Contains(ch)) pos += new Vector2(.12f, .12f) * size;
                var glyph = Label(parent, ch.ToString(), size, pos, Color.white);
                if (ch == 'ー') glyph.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
                var shadow = glyph.gameObject.AddComponent<Shadow>();
                shadow.effectDistance = glyph.rectTransform.InverseTransformDirection(offset);
            }
        }
        try
        {
            var cover = Surface(0, 842);
            var front = Add<RawImage>(cover.transform, "Cover", new Vector2(595, 842), new Vector2(-33, 0));
            front.texture = photo;
            Add<RawImage>(front.transform, "Frame", default, default, layout.BgRectInfo).texture = assets.Load<Texture2D>(PhotoFrame);
            Column(front.transform, actor.Name, layout.NameRectInfo,
                Size(actor.Name.Length <= layout.NameTextLengthThreshold ? layout.NameTextSizeShort : layout.NameTextSizeLong),
                layout.TextShadowOffset);
            Column(front.transform, title, layout.TitleRectInfo, Size(layout.TitleTextCommonInfo.TextSize), layout.TitleShadowOffset);
            var spine = Label(cover.transform, actor.Name + "  " + title, 32, new Vector2(297.5f, 0), Color.black);
            spine.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
            Canvas.ForceUpdateCanvases();
            camera.Render();
            cover.gameObject.SetActive(false);
            var band = Surface(7, 142);
            camera.backgroundColor = color;
            Add<RawImage>(band.transform, "Caption", default, default, layout.ObiTextRectInfo).texture = assets.Load<Texture2D>(bookBand);
            Add<RawImage>(band.transform, "Emblem", default, default, layout.ObiIconRectInfo).texture = assets.Load<Texture2D>(PhotoEmblem);
            Canvas.ForceUpdateCanvases();
            camera.Render();
        }
        finally
        {
            camera.targetTexture = null;
            UnityEngine.Object.Destroy(camera.gameObject);
            UnityEngine.Object.Destroy(photo);
        }
    }

    // The checkpoint normally receives two snapshots from the active save.
    // In preview, show the island artwork in the progress photo slots.
    private void PrepareReport()
    {
        var layout = assets.Load<ReportLayout>(Layout);
        var page = layout._reportLayoutInfo;
        var title = layout._reportTitleLayoutInfo;
        propTextures = new Texture[2];
        var before = assets.Load<Texture2D>(IslandView(branch.Sub - 2));
        var after = assets.Load<Texture2D>(IslandView(branch.Sub - 1));
        void Draw(ReportLayout.RectTransformInfo rect, Texture image, bool photo = false)
        {
            Vector2 size = Vector2.Scale(rect.SizeDelta, rect.Scale);
            var area = new Rect((Vector2)rect.AnchorPos - size * .5f, size);
            float width = photo ? size.x / size.y * image.height / image.width : 1;
            // DrawTexture uses top-down UVs, while the layout positions are Y-up.
            Graphics.DrawTexture(area, image, new Rect((1 - width) / 2, 1, width, -1), 0, 0, 0, 0);
        }
        for (int i = 0; i < propTextures.Length; i++)
        {
            var size = i == 0 ? page.PropTextureResolution : title.PropTextureResolution;
            var target = new RenderTexture(size.x, size.y, 0) { wrapMode = TextureWrapMode.Clamp };
            propTextures[i] = target;
            var previous = RenderTexture.active;
            GL.PushMatrix();
            try
            {
                RenderTexture.active = target;
                GL.Clear(false, true, Color.white);
                GL.LoadPixelMatrix(-104, 104, -148, 148);
                if (i == 0)
                {
                    Draw(page.TrainingPhotoRectInfo1, before, true);
                    Draw(page.TrainingPhotoRectInfo2, after, true);
                    Draw(page.ReportMainContentUIInfo1, assets.Load<Texture2D>(Page(0)));
                    Draw(page.ReportMainContentUIInfo2, assets.Load<Texture2D>(Page(1)));
                }
                else
                {
                    Draw(title.ReportTitleContentUIInfo, assets.Load<Texture2D>(Cover));
                    Draw(title.TrainingPhotoRectInfo1, after, true);
                }
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = previous;
            }
            cut.SetExternalPropTexture(i, target);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        if (propTextures != null)
            foreach (var texture in propTextures)
                if (texture) UnityEngine.Object.Destroy(texture);
    }
}

// SingleModeTrainingCutGroupController prepares all helpers and switches them
// without reopening the story surface. Keep the old ones available for seeking.
internal sealed class StoryTrainingGroup : StoryCutIn
{
    private readonly StoryTrainingCutIn[] parts;
    private readonly float[] starts;
    private readonly List<(float Start, string Key)> sounds = new();
    private GachaPreviewAudio ambience;
    private int current;
    private double position;

    internal StoryTrainingGroup(StoryTimelineResources assets, StoryTrainingCutIn[] parts) : base(assets)
    {
        this.parts = parts;
        starts = new float[parts.Length + 1];
    }

    internal override float Duration => starts[^1];
    internal override float Position => (float)position;

    internal override IEnumerator Warm(bool download, Action<int, int, string> progress)
    {
        for (int i = 0; i < parts.Length; i++)
        {
            yield return parts[i].Warm(download, progress);
            starts[i + 1] = starts[i] + parts[i].GroupEnd;
        }
    }

    internal override IEnumerator Prepare(Camera template, RenderTexture texture, UmaViewerBuilder builder, Action<int, int, string> progress)
    {
        ambience = new GachaPreviewAudio(Root);
        ambience.SetPaused(true);
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            // Fan meeting cues span shots. Keep them alive when the shot root is hidden.
            if (part.GroupSound is { } sound)
            {
                string key = sound.Sheet + "/" + sound.Cue;
                ambience.PlayTrainingSound(sound.Sheet, sound.Cue, required: true);
                ambience.SeekEffect(key, -starts[i], training: true);
                sounds.Add((starts[i], key));
            }
            part.GroupAmbience = ambience;
            part.CreateRoot();
            part.Root.SetParent(Root, false);
            yield return part.Prepare(template, texture, builder, progress);
            part.SetVisible(false);
        }
    }

    internal override void SetVisible(bool visible)
    {
        base.SetVisible(visible);
        parts[current].SetVisible(visible);
        ambience?.SetPaused(!visible);
    }

    internal override Camera CurrentShot => parts[current].CurrentShot;

    internal override void SetFreeCamera(Transform view, float fieldOfView, RenderTexture target)
    {
        // Keep one observer on the group root when a seek switches the active cut.
        foreach (var part in parts) part.SetFreeCamera(view, fieldOfView, target);
    }

    internal override void Advance(float delta, bool skip, bool hold, float seek = -1)
    {
        if (Finished) return;
        float step = hold ? 0f : delta;
        double next = seek >= 0 ? Mathf.Clamp01(seek) * Duration : position + step;
        if (skip || !hold && seek < 0 && next + .000001 >= Duration)
        {
            position = Duration;
            Finished = true;
            parts[current].Advance(0, true, false);
            ambience.SetPaused(true);
            return;
        }

        int index = 0;
        while (index + 1 < parts.Length && next + .000001f >= starts[index + 1]) index++;
        bool changed = index != current;
        if (changed)
        {
            parts[current].SetVisible(false);
            current = index;
            parts[current].SetVisible(true);
        }
        ambience.SetPaused(hold);
        if (seek >= 0) ambience.SeekTrainingKeys((float)next, 30);
        else if (!hold) ambience.Tick(step);
        foreach (var sound in sounds)
            if (seek >= 0 || position < sound.Start && next >= sound.Start)
                ambience.SeekEffect(sound.Key, (float)next - sound.Start, training: true);
        position = next;
        var part = parts[current];
        float local = Mathf.Max(0, Position - starts[current]);
        // Drive the helper from the group clock. A second accumulating float
        // clock can finish a cut before the group reaches its next boundary.
        float elapsed = Mathf.Max(0, local - part.Position);
        part.Advance(elapsed, false, hold, seek >= 0 || changed ? local / part.Duration : -1);
    }

    public override void Dispose()
    {
        foreach (var part in parts) part.Dispose();
        ambience?.Dispose();
        base.Dispose();
    }
}

// SingleModeTrainingCutInHelper.OnSimpleCommand -> SingleModeTrainingCutFlashPlayer.Play.
// The four Arc sheets have one trigger and a frame-zero stop. Sample at render
// time so seeks and Tick's final render use the same clock as the actors.
internal sealed class StoryTrainingFlash
{
    [Serializable]
    private sealed class Command
    {
        public string StringParam;
        public bool IsTriggerParam, UseOffset;
        public Vector3 PositionOffset, RotationOffset, ScaleOffset;
    }

    private readonly StoryTimelineTypes.SerializableContext context;
    private readonly Command trigger;
    private readonly int start;
    internal readonly string Path;
    private FlashPlayer player;
    private FlashActionPlayer action;
    private readonly List<(int Frame, string Label)> titles;
    private int nextTitle;
    private int sampled = -1;

    private StoryTrainingFlash(StoryTimelineTypes.SerializableContext context, Command trigger, int start, int index)
    {
        this.context = context;
        this.trigger = trigger;
        this.start = start;
        Path = UmaDatabaseController.Instance.TrainingFlashPath(context.CommandId, index);
    }

    // PartsSingleModeScenarioFestaCheckPointTransition.OnCallSimpleCommand forwards
    // the exact label to the action player. The captions are artwork in the Flash.
    private StoryTrainingFlash(List<(int Frame, string Label)> titles)
    {
        this.titles = titles;
        Path = "uianimation/flashcombine/action/singlemode/festa/fa_singlemode_festa_checkpoint_titleshift00";
    }

    internal static StoryTrainingFlash Read(CutInTimelineWorkSheet sheet, StoryTimelineTypes.SerializableContext context, bool festa)
    {
        const string prefix = "tra_flash_";
        var titles = festa ? new List<(int, string)>() : null;
        foreach (var key in GachaCutInLoader.Keys(sheet._eventKeys))
        foreach (var entry in key.eventList ?? Array.Empty<CutInTimelineWorkSheet.Event>())
        {
            if (entry.eventId != 99) continue;
            var cmd = JsonUtility.FromJson<Command>(entry.serializedParamter);
            if (festa) titles.Add((key._frame, cmd.StringParam));
            else if (cmd.IsTriggerParam && cmd.StringParam?.StartsWith(prefix, StringComparison.Ordinal) == true)
                return new StoryTrainingFlash(context, cmd, key._frame, int.Parse(cmd.StringParam.Substring(prefix.Length)));
        }
        if (!festa) return null;
        if (titles.Count == 0) throw new InvalidOperationException("Missing Festa title commands");
        return new StoryTrainingFlash(titles);
    }

    internal void Prepare(Transform root, Camera camera, StoryTimelineResources assets)
    {
        var overlay = StoryGallery.FlashCamera(root, null);
        overlay.aspect = camera.aspect;
        player = StoryGallery.LoadFlash(overlay, assets, Path, out action);
        var node = player.Root.transform;
        // The outer Festa UI host is absent from the preview. Anchor the
        // title strip below the faces and retain the Flash's horizontal motion.
        if (titles != null) action.transform.localPosition += Vector3.down * (.6f * overlay.orthographicSize);
        if (trigger?.UseOffset == true)
        {
            node.localPosition += Vector3.Scale(node.localScale, trigger.PositionOffset);
            node.localRotation = Quaternion.Euler(trigger.RotationOffset);
            node.localScale = Vector3.Scale(node.localScale, trigger.ScaleOffset);
        }
        foreach (var renderer in node.GetComponentsInChildren<Renderer>(true))
        {
            renderer.sortingLayerName = "UI";
            renderer.sortingOrder += titles == null ? -10 : 25;
        }
        overlay.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
        overlay.enabled = true;
        camera.GetUniversalAdditionalCameraData().cameraStack.Add(overlay);
    }

    private string ArcLabel()
    {
        if (context.ResultType == 1) return "in_failed01";
        if (context.CharaIdList[0] == 1001 && context.CharaIdList.ElementAtOrDefault(1) == 1014)
            return "in_success03";
        if (context.Mode == 1) UnityEngine.Random.InitState(context.RandomSeed);
        return UnityEngine.Random.value < .8f ? "in_success01" : "in_success02";
    }

    internal void Sample(float time)
    {
        int frame = Mathf.FloorToInt(time * 30f + .0001f) - start;
        if (frame == sampled) return;
        if (titles != null)
        {
            if (sampled < 0 || frame < sampled)
            {
                player.Root.Clock.CurrentTime = 0;
                // Reset schedules destruction, but a seek renders again in this frame.
                foreach (var item in action.Actions)
                    if (item.InstantiatePrefabInstance) item.InstantiatePrefabInstance.SetActive(false);
                action.Reset();
                action.Play("in00");
                sampled = -1;
                nextTitle = 0;
            }
            player.SetVisible(frame >= titles[0].Frame);
            while (sampled < frame)
            {
                ++sampled;
                if (sampled > 0) player.Root.Evaluate(1f / 30f);
                while (nextTitle < titles.Count && titles[nextTitle].Frame == sampled)
                {
                    action.Play(titles[nextTitle++].Label);
                    player.Root.Evaluate(0);
                }
            }
            action.UpdateParticle();
            return;
        }
        if (frame < 0)
        {
            if (sampled >= 0) player.SetVisible(false);
            sampled = -1;
            return;
        }
        if (sampled < 0 || frame < sampled)
        {
            string label = ArcLabel();
            player.SetVisible(true);
            player.Root.Clock.CurrentTime = 0;
            player.Reset();
            if (!player.Root.RootMotion.Play(label))
                throw new InvalidOperationException($"Missing training Flash label: {Path} {label}");
            player.Root.Evaluate(0);
            sampled = 0;
        }
        while (sampled < frame)
        {
            player.Root.Evaluate(1f / 30f);
            ++sampled;
        }
    }
}
