using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Gallop;
using UnityEngine;
using UnityEngine.UI;
using static Gallop.CutIn.Cutt.CutInTimelineWorkSheet;
using Object = UnityEngine.Object;

internal sealed class ValentineGift
{
    internal const string Ribbon = "uianimation/flash/campaign/valentine/pf_fl_cnp_valentine_ribbon00";
    internal const string Card = "uianimation/flashcombine/action/campaign/valentine/fa_cnp_valentine_messagecard00";
    internal const string Paper = "outgame/campaign/valentine/tex_bg_campaign_valentine_00";
    internal const string Effects = "snd_sfx_home_002_valentine";
    internal const string Jingle = "snd_bgm_GM252_jingle", Loop = "snd_bgm_GM252_loop";
    internal readonly int Owner, CardId, Item, Dress, Replacement, Cue, Background, Sub;
    internal readonly string CutPath, PropPath, Voice, Portrait, Chocolate, Present, Male, Female;
    internal string Scene => $"bg/bg_{Background:D4}_{Sub:D5}";
    internal string Environment => $"story/env/story/ast_prm_story{Background:D4}_{Sub:D5}";
    internal static IEnumerable<string> MusicPaths => StoryGallery.Bank("b", Loop);
    internal IEnumerable<string> Paths => new[] { CutPath, PropPath, Scene, Environment, Ribbon, Card, Paper, Portrait, Chocolate,
            StoryTimelineView.DialogueCursorPath(1) }
        .Concat(StoryGallery.Bank("v", Voice)).Concat(StoryGallery.Bank("b", Jingle)).Concat(MusicPaths).Concat(StoryGallery.Bank("s", Effects));

    internal ValentineGift(DataRow row)
    {
        int Id(string key) => Convert.ToInt32(row[key]);
        string Text(string key) => row[key].ToString().Replace("\\n", "\n");
        Owner = Id("chara_id");
        CardId = Id("card_id");
        Item = Id("item_id_1");
        Dress = Id("dress");
        Replacement = Id("replace_index");
        string cut = $"{Id("cut_id"):D3}_{Id("cut_sub_id"):D2}";
        CutPath = $"cutt/cutin/campaign/campaign_walking_{cut}/cap_walking_{cut}_{Id("motion_type"):D2}";
        int prop = Id("prop_id");
        string model = $"prop{prop / 100:D4}_{prop % 100:D2}";
        PropPath = $"3d/chara/prop/{model}/pfb_chr_{model}";
        Background = Id("bg_id");
        Sub = Id("bg_sub");
        Portrait = $"outgame/campaign/valentine/chara/petit_chr_{Owner}_{CardId}_0100";
        Chocolate = $"outgame/campaign/valentine/chocolate/chocolate_{Item}";
        Present = Text("present");
        Male = Text("male");
        Female = Text("female");
        Voice = Text("cue_sheet");
        Cue = Id("cue_id");
    }
}

internal sealed class StoryValentine : IDisposable
{
    // The campaign music starts during the ribbon and belongs to both parts.
    internal sealed class Music : IDisposable
    {
        private readonly GameObject root = new GameObject("Valentine music");
        private readonly GachaPreviewAudio audio;
        private bool loop;
        internal Music() => audio = new GachaPreviewAudio(root.transform);
        internal void PlayJingle() => audio.PlayCampaignMusic(ValentineGift.Jingle, false);
        internal void PlayLoop()
        {
            if (loop) return;
            audio.PlayCampaignMusic(ValentineGift.Loop, true);
            loop = true;
        }
        internal void Advance(float delta, bool paused)
        {
            audio.SetPaused(paused);
            if (!paused) audio.Tick(delta);
        }
        public void Dispose()
        {
            audio.Dispose();
            Object.Destroy(root);
        }
    }

    internal readonly Transform Root = new GameObject("Valentine gift").transform;
    internal bool Finished { get; private set; }
    internal bool Paused { get; private set; }
    internal const float FadeDuration = 15f / 30f;
    internal float ClosingAlpha { get; private set; }
    private readonly ValentineGift gift;
    private readonly StoryTimelineResources resources;
    private readonly Dictionary<CharacterMotion, CharacterMotion> motions = new();
    private readonly List<Material> backgrounds = new();
    private GachaCutInPlayer player;
    private Music music;
    private Camera flashCamera;
    private RenderTexture target, lastFrame;
    internal Color ProbeColor { get; private set; }
    private FlashPlayer ribbon, card;
    private FlashActionPlayer action;
    private GameObject paper;
    private float readTime, readDuration;
    private bool showingCard, ribbonStarted;
    private RawImage cursor;

    internal StoryValentine(ValentineGift gift, StoryTimelineResources resources)
    {
        this.gift = gift;
        this.resources = resources;
    }

    internal void Prepare(Camera template, RenderTexture texture, Transform viewport, string name)
    {
        target = texture;
        cursor = StoryGallery.Cursor(viewport, resources);
        var dress = UmaDatabaseController.Instance.ReadDressData(gift.Dress);
        var context = new StoryTimelineTypes.SerializableContext {
            CharaIdList = new List<int> { gift.Owner },
            OverrideDressIdList = new List<int> { gift.Dress },
            HeadIdList = new StoryTimelineTypes.HeadIdList { _headIdList = new List<int> { Convert.ToInt32(dress["head_sub_id"]) } }
        };
        var direction = resources.Load<StoryEnvParam>(gift.Environment).DirectionalLightParam;
        ProbeColor = direction.LightProbeColor;
        var sun = new GameObject("Valentine directional light").AddComponent<Light>();
        sun.transform.SetParent(Root, false);
        sun.type = LightType.Directional;
        sun.cullingMask = 0;
        sun.enabled = false;
        sun.transform.localRotation = Quaternion.Euler(direction.LightRotation);
        player = new GachaCutInPlayer(template, target, Array.Empty<int>(), 0);
        player.LoadStoryCut(gift.CutPath, context, null, null, null, null, sun, this);
        player.RenderFrame(target);

        flashCamera = StoryGallery.FlashCamera(Root, target);
        paper = Background(ValentineGift.Paper, flashCamera.transform, LayerMask.NameToLayer("UI"), 5f, (0, 0, 1, 1));
        paper.SetActive(false);
        ribbon = StoryGallery.LoadFlash(flashCamera, resources, ValentineGift.Ribbon, out _);
        card = StoryGallery.LoadFlash(flashCamera, resources, ValentineGift.Card, out action);
        BindCardText(name);
        if (!card.SetTexture("OBJ_mc_dum_chara00/MOT_mc_dum_chara00/PLN_dum_chara00", resources.Load<Texture2D>(gift.Portrait), 0, true, false, null) ||
            !card.SetTexture("OBJ_mc_dum_item00/MOT_mc_dum_item00/PLN_dum_item00", resources.Load<Texture2D>(gift.Chocolate), 0, true, false, null))
            throw new InvalidOperationException("Valentine message card bindings unavailable: " + gift.Item);
    }

    private void BindCardText(string name)
    {
        // The catalog survives language and trainer changes. Resolve both at playback.
        bool female = Config.Instance.TrainerGender == TrainerSex.Female;
        bool chinese = Config.Instance.Language == Language.Cn;
        var translated = chinese ? LocalizeTables.GetValentineText(gift.CardId, female) : default;
        string message = translated.Message ?? (female ? gift.Female : gift.Male);
        var item = (translated.Present ?? gift.Present).Split(new[] { '\n' }, 2);
        readDuration = Mathf.Max(3f, message.Length * .09f);

        var font = chinese ? Resources.Load<Font>("Fonts/NotoSansCJKsc-Bold") : null;
        void Bind(string field, string value)
        {
            var text = card.Root.FindObject(field)?.Text;
            if (text == null) throw new InvalidOperationException("Valentine text unavailable: " + field);
            var mesh = text.Main;
            var size = text.Parameter._size;
            var position = mesh.transform.localPosition;
            if (font)
            {
                // All four fields use top anchors. Keep the JP baseline and line pitch
                // when switching from the native display font to Noto Sans CJK.
                var original = mesh.font;
                text.SetFont(font);
                mesh.lineSpacing *= (float)original.lineHeight / original.fontSize * font.fontSize / font.lineHeight;
                position.y += mesh.fontSize * ((float)font.ascent / font.fontSize - (float)original.ascent / original.fontSize);
                position.y = Mathf.Min(position.y, size.y * .5f);
                mesh.transform.localPosition = position;
            }
            text.SetText(value);
            // Keep authored line breaks and shrink only the fields that exceed their box.
            float width = mesh.anchor == TextAnchor.UpperLeft ? -2f * position.x : size.x;
            float measured = mesh.GetComponent<MeshRenderer>().localBounds.size.x;
            if (measured > width) mesh.transform.localScale = Vector3.one * (width / measured);
        }

        Bind("TXT_txt_chara_name00", name);
        Bind("TXT_txt_message00", message);
        Bind("TXT_txt_item_name00", item[0]);
        Bind("TXT_txt_item_name01", item.ElementAtOrDefault(1) ?? "");
    }

    private GameObject Background(string path, Transform parent, int layer, float halfHeight, (float X, float Y, float Width, float Height) layout)
    {
        var texture = resources.Load<Texture2D>(path);
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.Destroy(quad.GetComponent<Collider>());
        quad.name = path;
        quad.transform.SetParent(parent, false);
        quad.layer = layer;
        float aspect = (float)texture.width / texture.height;
        float height = 2f * halfHeight * Mathf.Max(1f, 9f / 16f / aspect);
        float width = height * aspect * layout.Width;
        float margin = Mathf.Max(0f, (width - halfHeight * 9f / 8f) * .5f);
        float unit = height / (1920f * .002314f);
        quad.transform.localPosition = new Vector3(Mathf.Clamp(layout.X * unit, -margin, margin), layout.Y * unit, 20);
        quad.transform.localScale = new Vector3(width, height * layout.Height, 1f);
        var material = new Material(Shader.Find("Unlit/Texture")) { mainTexture = texture };
        backgrounds.Add(material);
        quad.GetComponent<MeshRenderer>().sharedMaterial = material;
        return quad;
    }

    internal void Bind(GachaCutInLoader.Cut cut, Transform parent, int layer, float halfHeight)
    {
        if (cut.FixedCast.Count != 1)
            throw new InvalidOperationException($"Valentine character unavailable: {gift.Owner}/{gift.Dress}");
        var layout = UmaDatabaseController.Instance.ReadStoryBackgroundOffset(gift.Background, gift.Sub, 0);
        Background(gift.Scene, parent, layer, halfHeight, layout);
        foreach (var source in cut.Sheet._characterList.SelectMany(track => GachaCutInLoader.Keys(track._characterMotionKeys)))
        {
            // Serialized replace indices are zero-based. Different tracks may have
            // different array lengths, including empty arrays for unchanged ears.
            var key = source.CopyForTraining();
            int index = gift.Replacement;
            if (index >= 0)
            {
                var body = source._bodyReplacableClips is { Length: > 0 } ? source._bodyReplacableClips : source._bodyReplaceClip1;
                if (body?.ElementAtOrDefault(index)) key._bodyClip = body[index];
                if (source._facialReplacableClips?.ElementAtOrDefault(index)) key._facialClip = source._facialReplacableClips[index];
                if (source._earReplacableClips?.ElementAtOrDefault(index)) key._earClip = source._earReplacableClips[index];
                if (source._positionReplacableClips?.ElementAtOrDefault(index)) key._positionClip = source._positionReplacableClips[index];
            }
            motions.Add(source, key);
        }
    }

    internal CharacterMotion Motion(CharacterMotion source) => motions[source];
    internal (GameObject, int) LoadProp(PropTrack track) => (resources.Load<GameObject>(gift.PropPath), -1);
    internal void PlayVoice(GachaPreviewAudio audio) => audio.PlayCampaignVoice(gift.Voice, gift.Cue);

    internal void SetVisible(bool visible)
    {
        Root.gameObject.SetActive(visible);
        player?.SetStoryPreparedActive(visible);
    }

    internal void Play(Music owner)
    {
        music = owner;
        music.PlayJingle();
    }

    private static void CopyFrame(RenderTexture source, RenderTexture destination)
    {
        var previous = RenderTexture.active;
        try { Graphics.Blit(source, destination); }
        finally { RenderTexture.active = previous; }
    }

    internal void Advance(float delta, bool auto, bool tap, bool pause)
    {
        if (Finished) return;
        if (pause)
        {
            Paused = !Paused;
            player.SetAudioPaused(Paused);
        }
        if (Paused) return;
        if (!player.Finished)
        {
            player.Tick(delta);
            if (!player.Finished)
            {
                player.RenderFrame(target);
                return;
            }
            tap = false;
        }
        else player.TickGiftAudio(delta);
        if (!ribbonStarted)
        {
            // CampaignValentineUtil waits for a tap after the voice has finished.
            cursor.enabled = !auto && !tap;
            if (cursor.enabled) return;
            ribbonStarted = true;
            // The ribbon is translucent. Composite each sample onto the held
            // CutIn frame, never onto the previous sample of the ribbon.
            lastFrame = RenderTexture.GetTemporary(target.width, target.height, 0, target.format);
            CopyFrame(target, lastFrame);
            music.PlayLoop();
            ribbon.SetVisible(true);
            ribbon.Root.RootMotion.Play("in");
            player.PlayGiftEffect("snd_sfx_UI_valentine_01");
        }
        if (!showingCard)
        {
            CopyFrame(lastFrame, target);
            ribbon.Root.Evaluate(delta);
            if (ribbon.Root.RootMotion.Clock.LabelName == "in_end")
            {
                RenderTexture.ReleaseTemporary(lastFrame);
                lastFrame = null;
                showingCard = true;
                ribbon.SetVisible(false);
                paper.SetActive(true);
                flashCamera.clearFlags = CameraClearFlags.SolidColor;
                card.SetVisible(true);
                action.Play("in");
                player.PlayGiftEffect("snd_sfx_UI_valentine_02");
            }
        }
        if (showingCard)
        {
            card.Root.Evaluate(delta);
            action.UpdateParticle();
            var clock = card.Root.RootMotion.Clock;
            string label = clock.LabelName;
            // OnA2UOut starts the fade while the authored out motion still runs.
            if (label == "out") ClosingAlpha = Mathf.Clamp01((clock.CurrentTime - clock.Begin) / FadeDuration);
            if (label == "in_end")
            {
                cursor.enabled = !auto && !tap;
                readTime += delta;
                if (tap || auto && readTime >= readDuration) action.Play("out");
            }
            Finished = label == "end";
        }
        flashCamera.Render();
    }

    public void Dispose()
    {
        if (lastFrame) RenderTexture.ReleaseTemporary(lastFrame);
        if (flashCamera) flashCamera.targetTexture = null;
        player?.Dispose();
        foreach (var material in backgrounds) Object.Destroy(material);
        Object.Destroy(Root.gameObject);
    }
}