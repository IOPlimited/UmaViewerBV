using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Gallop;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

internal sealed class TalentBloom
{
    internal const string Opening = "cutt/cutin/outgame/outgame_limitbreak001/outgame_limitbreak001";
    internal const string Comment = "uianimation/flash/chara/prefab/pf_fl_chara_rarity_upgrade_comment00";
    internal const string Stars = "uianimation/flashcombine/action/chara/fa_chara_rarity_upgrade_stars00";
    internal const string Impact = "uianimation/flashcombine/timeline/chara/tat_chara_rarity_upgrade_comment00";
    internal const string Flash = "uianimation/flashcombine/timeline/chara/tat_chara_rarity_upgrade_flash00";
    internal const string Complete = "uianimation/flashcombine/timeline/chara/tat_chara_eff_rarity_upgrade_stars_complete00";
    internal const string Additive = "assets/_gallop/resources/ui/materials/uiadditive";
    internal const string Effects = "snd_sfx_home_000";
    internal const string Music = "snd_bgm_GM030";
    internal readonly int Card, Owner, Before, After, VoiceId, Cue;
    internal readonly string Voice, Japanese;
    internal string Skill => $"cutt/cutin/skill/crd{Card:D6}_001/crd{Card:D6}_001";
    internal string Message
    {
        get
        {
            string path = $"uianimation/flash/chara/comment/chara_rarity_upgrade_comment_{Card:D6}";
            return path + (Config.Instance.TrainerGender == TrainerSex.Female &&
                UmaViewerMain.Instance.AbList.ContainsKey(path + "1") ? "1" : "0");
        }
    }
    internal IEnumerable<string> Paths => new[] { Opening, Skill, Comment, Message, Impact, Flash, Stars, Complete, Additive,
            "uianimation/uieffect/chara/pfb_uieff_rarity_upgrade_stars00", StoryTimelineView.DialogueCursorPath(1) }
        .Concat(StoryGallery.Bank("b", Music)).Concat(StoryGallery.Bank("v", Voice)).Concat(StoryGallery.Bank("s", Effects))
        .Concat(StoryGallery.Bank("s", $"snd_sfx_cti_crd{Card:D6}_001_lng"));

    internal TalentBloom(DataRow row)
    {
        int Id(string column) => Convert.ToInt32(row[column]);
        Card = Id("id");
        Owner = Id("chara_id");
        Before = Id("before_dress");
        After = Id("after_dress");
        VoiceId = Id("voice_id");
        Cue = Id("cue_id");
        Voice = row["cue_sheet"].ToString();
        Japanese = row["text"].ToString();
    }
}

internal sealed class StoryTalentBloom : IDisposable
{
    private enum Phase { Opening, Comment, Flash, Skill, Stars }
    internal readonly Transform Root = new GameObject("Talent bloom").transform;
    internal bool Finished { get; private set; }
    private readonly TalentBloom card;
    private readonly StoryTimelineResources resources;
    private GachaCutInPlayer opening, skill;
    private GachaCutInPlayer CurrentCut => phase < Phase.Skill ? opening : skill;
    private GachaPreviewAudio audio;
    private Camera camera;
    private RenderTexture target;
    private RawImage cursor;
    private Text caption;
    private FlashPlayer comment, stars;
    private Texture2D localizedComment;
    private FlashActionPlayer action;
    private Effect impact, flash, complete;
    private Phase phase;
    private float commentTime, flashTime, skillTime, starsTime, skillWait;
    private GachaPreviewAudio.PlaybackState startAudio;
    internal float Position { get; private set; }
    internal float Duration { get; private set; }
    private bool paused, starsComplete;

    internal StoryTalentBloom(TalentBloom card, StoryTimelineResources resources)
    {
        this.card = card;
        this.resources = resources;
    }

    internal void Prepare(Camera template, RenderTexture texture, Transform viewport)
    {
        target = texture;
        cursor = StoryGallery.Cursor(viewport, resources);
        audio = new GachaPreviewAudio(Root);
        camera = StoryGallery.FlashCamera(Root, target);
        var context = new StoryTimelineTypes.SerializableContext {
            CharaNum = 2, CharaIdList = new List<int> { card.Owner, card.Owner },
            OverrideDressIdList = new List<int> { card.Before, card.After }
        };
        opening = new GachaCutInPlayer(template, target, Array.Empty<int>(), 0);
        opening.LoadStoryCut(TalentBloom.Opening, context, null, null, null, null, null);
        opening.PrepareEffectSeeking();
        commentTime = opening.StoryCommandTime("Comment");
        opening.SetStoryPreparedActive(false);
        skill = new GachaCutInPlayer(template, target, Array.Empty<int>(), 0);
        skill.LoadStoryCut(card.Skill, context, null, null, null, null, null);
        skill.PrepareEffectSeeking();
        flashTime = commentTime + audio.CampaignVoiceDuration(card.Voice, card.Cue);
        skillTime = flashTime + 25f / 30f;
        skillWait = skill.StoryWaitTime;
        starsTime = skillTime + skillWait;
        skill.SetStoryPreparedActive(false);
        if (opening.CaptureLoader.Cuts[0].FixedCast.Count != 2 || skill.CaptureLoader.Cuts[0].FixedCast.Count != 1)
            throw new InvalidOperationException("Talent bloom actor unavailable: " + card.Card);

        comment = StoryGallery.LoadFlash(camera, resources, TalentBloom.Comment, out _);
        string messagePath = card.Message;
        if (Config.Instance.Language == Language.Cn)
            localizedComment = HachimiGachaResources.LoadBloomComment(messagePath);
        var message = localizedComment ? localizedComment : resources.Load<Texture2D>(messagePath);
        foreach (var node in comment.Root.Objects)
            if (node.Transform.name == "PLN_dum_comment00") node.Plane.SetTexture(message);
        stars = StoryGallery.LoadFlash(camera, resources, TalentBloom.Stars, out action);
        var rootLabels = stars.Root.RootMotion.Parameter._labelParamList;
        var starMotion = stars.Root.FindMotion("MOT_star_all");
        var reveal = starMotion.Parameter._labelParamList.First(label => label._name == "star_3")._timeRange;
        float lead = rootLabels.First(label => label._name == "star_in")._timeRange.x -
                     rootLabels.First(label => label._name == "in")._timeRange.x;
        Duration = starsTime + lead + (reveal.y - reveal.x) + .5f;
        stars.Root.RootMotion.AddAction("se02", 0, () => Sound("UI_snkk_05"));
        stars.Root.RootMotion.AddAction("star_in", 0, () => action.Play("star_3", 0, "MOT_star_all"));
        starMotion.AddAction("star_3", 2, () => starsComplete = true);
        complete = new Effect(camera, resources.Load<GameObject>(TalentBloom.Complete));
        // ImageCommon reconnects this material on Awake when the white plate is activated.
        complete.Canvas.GetComponentInChildren<ImageCommon>(true).material = resources.Load<Material>(TalentBloom.Additive);
        impact = new Effect(camera, resources.Load<GameObject>(TalentBloom.Impact));
        flash = new Effect(camera, resources.Load<GameObject>(TalentBloom.Flash));
        if (localizedComment || Config.Instance.Language != Language.Cn) return;
        var translation = HachimiGachaResources.Caption(card.Owner, card.VoiceId);
        if (!string.IsNullOrWhiteSpace(translation) && translation.Trim() != card.Japanese.Trim())
        {
            caption = LiveRenderUI.Text(translation, impact.Canvas.transform, new Vector2(0, -700), new Vector2(990, 330), 56);
            caption.font = HachimiGachaResources.Font;
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 32;
            caption.resizeTextMaxSize = 56;
            var outline = caption.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(3, -3);
        }
    }

    internal void SetVisible(bool visible)
    {
        if (Root) Root.gameObject.SetActive(visible);
        opening?.SetStoryPreparedActive(visible && phase < Phase.Skill);
        skill?.SetStoryPreparedActive(visible && phase >= Phase.Skill);
    }

    internal void SetSubtitles(bool visible)
    {
        foreach (var node in comment.Root.Objects)
            if (node.Transform.name == "PLN_dum_comment00") node.Plane.Renderer.forceRenderingOff = !visible;
        if (caption) caption.enabled = visible;
        RenderFrame();
    }

    internal void SetFreeCamera(FreeCam observer, RenderTexture texture)
    {
        // The two cuts alternate active roots. Keep the observer on the bloom root across seeks.
        opening.ObservationView = skill.ObservationView = observer ? observer.transform : null;
        camera.targetTexture = target = texture;
        RenderFrame();
    }

    internal void ResetFreeCamera(FreeCam observer)
    {
        var shot = CurrentCut.CaptureCamera;
        observer.ResetTo(shot);
        opening.ObservationFieldOfView = skill.ObservationFieldOfView = shot.fieldOfView;
    }

    private void Sound(string cue)
    {
        // The three chimes in UI_snkk_05 are delayed notes on top of the initial sweep.
        if (cue.StartsWith("UI_", StringComparison.Ordinal))
            audio.PlayParallelEffect(TalentBloom.Effects, "snd_sfx_" + cue);
        else
            audio.PlayTrainingSound(TalentBloom.Effects, "snd_sfx_" + cue);
    }

    internal void Play()
    {
        opening.RenderFrame(target);
        audio.PlayCampaignMusic(TalentBloom.Music + "_sys", true, TalentBloom.Music);
        Sound("snkk_transision_01");
        Sound("UI_snkk_01");
        startAudio = audio.CapturePlayback();
    }

    private void ResetPlayback(float targetTime)
    {
        audio.SetPaused(true);
        audio.RestorePlayback(startAudio);
        // Reset the skill gate before hiding the model. Inactive Animators cannot be sampled.
        if (phase >= Phase.Skill && targetTime < skillTime) skill.SeekBloom(0f, false);
        comment.SetVisible(false);
        stars.SetVisible(false);
        comment.Root.Clock.CurrentTime = stars.Root.Clock.CurrentTime = 0f;
        comment.Reset();
        action.Reset();
        impact.Canvas.gameObject.SetActive(false);
        flash.Canvas.gameObject.SetActive(false);
        complete.Canvas.gameObject.SetActive(false);
        starsComplete = false;
        phase = Phase.Opening;
        Position = 0f;
    }

    internal void Advance(float delta, bool auto, bool tap, bool hold, float seek = -1f)
    {
        if (Finished) return;
        bool seeking = seek >= 0f;
        if (paused != hold)
        {
            paused = hold;
            audio.SetPaused(hold);
            CurrentCut.PauseCommercial(hold || phase == Phase.Stars);
        }
        if (hold && !seeking)
        {
            if (CurrentCut.ObservationView) RenderFrame();
            return;
        }

        float now = Position + delta;
        if (seeking)
        {
            now = Mathf.Clamp01(seek) * Duration;
            ResetPlayback(now);
        }
        else if (tap && !CurrentCut.ObservationView)
        {
            if (phase == Phase.Opening) now = commentTime;
            else if (phase == Phase.Comment) now = flashTime;
            else if (phase == Phase.Skill)
            {
                skill.Tap();
                now = skill.WaitingForTap ? starsTime : skillTime + skill.StoryTime;
            }
            else if (phase == Phase.Stars)
            {
                Finish();
                return;
            }
        }

        // In manual mode the music and the star loop continue at the hold.
        AdvanceTimeline(now);
        if (tap && !seeking) audio.Synchronize();
        cursor.enabled = phase == Phase.Stars && !auto && starsComplete;
        Position = Mathf.Min(now, Duration);
        RenderCut(seeking);
        if (auto && !seeking && Position >= Duration) Finish();
    }

    private void Finish()
    {
        // The story fade uses the held image. Never release the skill's tap gate into its tail.
        cursor.enabled = false;
        Sound("snkk_transision_03");
        Finished = true;
    }

    private void AdvanceTimeline(float now)
    {
        float previous = Position;
        void StepAudio(float end)
        {
            audio.Tick(end - previous);
            previous = end;
        }
        if (phase == Phase.Opening && now >= commentTime)
        {
            StepAudio(commentTime);
            phase = Phase.Comment;
            comment.SetVisible(true);
            comment.Root.RootMotion.Play("in");
            impact.Play();
            Sound("UI_snkk_02");
            audio.PlayCampaignVoice(card.Voice, card.Cue);
        }
        if (phase == Phase.Comment && now >= flashTime)
        {
            StepAudio(flashTime);
            audio.StopVoice();
            phase = Phase.Flash;
            flash.Play();
            Sound("UI_snkk_03");
        }
        if (phase >= Phase.Flash) flash.Advance(now - Mathf.Max(Position, flashTime));
        if (phase >= Phase.Comment && now < skillTime)
        {
            float dt = now - Mathf.Max(commentTime, Position);
            float frame = comment.Root.Clock.SourceFrameTime;
            for (float left = dt; left > 0f; left -= frame)
                comment.Root.Evaluate(Mathf.Min(left, frame));
            impact.Advance(dt);
        }
        if (phase == Phase.Flash && now >= skillTime)
        {
            StepAudio(skillTime);
            comment.SetVisible(false);
            impact.Canvas.gameObject.SetActive(false);
            opening.SetStoryPreparedActive(false);
            skill.SetStoryPreparedActive(true);
            audio.PlayCardEffect(card.Card);
            phase = Phase.Skill;
        }
        if (phase == Phase.Skill && now >= starsTime)
        {
            StepAudio(starsTime);
            phase = Phase.Stars;
            stars.SetVisible(true);
            action.Play("in");
            complete.Play();
        }
        if (phase == Phase.Stars)
        {
            // A2U dispatches one label per update. Preserve the se02 and star_in
            // callbacks even when dragging over the entire reveal in one frame.
            float dt = now - previous;
            float frame = stars.Root.Clock.SourceFrameTime;
            for (float left = dt; left > 0f; left -= frame)
            {
                float step = Mathf.Min(frame, left);
                audio.Tick(step);
                stars.Root.Evaluate(step);
            }
            action.UpdateParticle();
            complete.Advance(dt);
            return;
        }
        StepAudio(now);
    }

    private void RenderCut(bool seeking)
    {
        var cut = CurrentCut;
        float time = phase < Phase.Skill ? Mathf.Min(Position, commentTime) :
            phase == Phase.Skill ? Position - skillTime : skillWait;
        if (seeking)
        {
            if (cut == opening) SetVisible(true);
            cut.SeekBloom(time, phase == Phase.Stars);
            cut.PauseCommercial(paused || phase == Phase.Stars);
            audio.SetPaused(paused);
        }
        else if (time > cut.StoryTime) cut.Tick(time - cut.StoryTime);
        RenderFrame();
    }

    private void RenderFrame()
    {
        CurrentCut.RenderFrame(target);
        camera.Render();
    }

    public void Dispose()
    {
        if (camera) camera.targetTexture = null;
        opening?.Dispose();
        skill?.Dispose();
        audio?.Dispose();
        Object.Destroy(localizedComment);
        Object.Destroy(Root.gameObject);
    }

    private sealed class Effect
    {
        internal readonly Canvas Canvas;
        private readonly TweenAnimationTimelineComponent[] timelines;
        private readonly ParticleSystem[] particles;

        internal Effect(Camera camera, GameObject prefab)
        {
            Canvas = GachaPreviewFlash.CreateEffectCanvas(camera, prefab, prefab.name);
            timelines = Canvas.GetComponentsInChildren<TweenAnimationTimelineComponent>(true);
            particles = Canvas.GetComponentsInChildren<ParticleSystem>(true);
            GachaPreviewFlash.PrepareCharacterParticles(particles);
            Canvas.gameObject.SetActive(false);
        }

        internal void Play()
        {
            Canvas.gameObject.SetActive(true);
            foreach (var timeline in timelines) timeline.Play();
            foreach (var particle in particles) particle.Simulate(0, false, true, false);
        }

        internal void Advance(float delta)
        {
            foreach (var timeline in timelines) timeline.AdvanceSubscriber(delta);
            foreach (var particle in particles) particle.Simulate(delta, false, false, false);
        }
    }
}
