using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gallop;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

internal abstract class StoryCutIn : IDisposable
{
    protected readonly StoryTimelineResources assets;
    protected GachaCutInPlayer cut;
    protected RenderTexture output;
    internal Transform Root { get; private set; }
    internal bool Finished { get; private protected set; }
    internal virtual float Duration => cut.StoryEndTime;
    internal virtual float Position => cut.StoryTime;

    private bool cutPaused;
    protected StoryCutIn(StoryTimelineResources assets) => this.assets = assets;

    internal void CreateRoot() => Root = new GameObject(GetType().Name).transform;
    internal abstract IEnumerator Warm(bool download, Action<int, int, string> progress);
    internal abstract IEnumerator Prepare(Camera template, RenderTexture texture, UmaViewerBuilder builder, Action<int, int, string> progress);
    internal virtual Camera CurrentShot => cut.CaptureCamera;

    internal virtual void SetFreeCamera(Transform view, float fieldOfView, RenderTexture target)
    {
        output = target;
        cut.ObservationView = view;
        cut.ObservationFieldOfView = fieldOfView;
        if (Root.gameObject.activeInHierarchy) cut.RenderFrame(output);
    }

    internal virtual void Advance(float delta, bool skip, bool hold, float seek = -1)
    {
        if (Finished) return;
        if (skip) { Finished = true; cut.SetAudioPaused(true); return; }
        if (cutPaused != hold) cut.PauseCommercial(cutPaused = hold);
        if (seek >= 0)
        {
            cut.SeekStoryCut(Mathf.Clamp01(seek) * Duration);
            cut.PauseCommercial(cutPaused);
        }
        else if (!cutPaused) cut.Tick(delta);
        else if (!cut.ObservationView) return;
        Finished = cut.Finished;
        if (!Finished) cut.RenderFrame(output);
    }
    internal virtual void Fade(float delta) { }
    internal void Play() => Advance(0, false, false);

    internal virtual void SetVisible(bool visible)
    {
        if (Root) Root.gameObject.SetActive(visible);
        cut?.SetStoryPreparedActive(visible);
    }

    public virtual void Dispose()
    {
        cut?.Dispose();
        if (Root) Object.Destroy(Root.gameObject);
    }
}

internal abstract class StoryRaceCutIn : StoryCutIn
{
    internal static IEnumerable<string> ReplayPaths(UmaViewerMain main) =>
        main.AbList.Keys.Where(k => k.StartsWith("race/capturerace/racereplay/ast_capturerace_replay_010", StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal);

    protected readonly LiveCharacterLoadData trainee, model;
    protected readonly string name, replay;
    protected StoryRaceCutIn(StoryTimelineResources assets, LiveCharacterLoadData trainee, LiveCharacterLoadData model, string replay) : base(assets)
    {
        this.trainee = trainee;
        this.model = model;
        name = trainee.CharaEntry.Name;
        this.replay = replay;
    }

    protected void LoadCut(Camera template, RenderTexture texture, string path)
    {
        output = texture;
        var context = new StoryTimelineTypes.SerializableContext {
            CharaNum = 1, CharaIdList = new List<int> { trainee.CharaEntry.Id },
            OverrideDressIdList = new List<int> { model.MasterDressId > 0 ? model.MasterDressId : model.CharaEntry.Id * 100 + 1 },
            HeadIdList = new StoryTimelineTypes.HeadIdList { _headIdList = new List<int> { int.Parse(model.HeadCostumeId) } }
        };
        cut = new GachaCutInPlayer(template, texture, Array.Empty<int>(), 0);
        cut.LoadStoryCut(path, context, null, null, null, null, null, model: model);
        cut.SetStoryPreparedActive(false);
    }
}

internal sealed class StoryCommercial : StoryRaceCutIn
{
    internal const string Settings = "race/commercial/commercialcutinsettingparam";
    internal const string Dither = "3d/chara/common/textures/tex_chr_dither00";
    private const string Flash = "uianimation/flashcombine/action/cutin/commercial/pfb_fla_commercial_00000001/fa_pfb_fla_commercial_00000001";
    private const string Voice = "snd_voi_leg_cm";
    private static readonly string[] Effects = { "classic", "tiara", "dirt", "mile", "senior" };
    private readonly StoryRaceResources race;
    private readonly int route, detail;
    private readonly string[] textures;
    private readonly AudioClip[] clips = new AudioClip[6];
    private readonly GachaPreviewAudio.Channel[] channels = new GachaPreviewAudio.Channel[3];
    private (int Frame, string Command)[] commands;
    private int cursor;
    private FlashPlayer flash;
    private FlashActionPlayer action;
    private Camera overlay;
    private StoryRaceView scene;
    private bool racing, paused;

    internal static string CutPath(int route) => $"cutt/cutin/set/set_008_03_legend_cm01/set_008_03_legend_cm01_{route:D2}";

    internal StoryCommercial(StoryTimelineResources assets, IReadOnlyDictionary<string, int> retained,
        LiveCharacterLoadData trainee, LiveCharacterLoadData model, int route, int voice, string replay)
        : base(assets, trainee, model, replay)
    {
        this.route = route;
        this.detail = voice;
        race = new StoryRaceResources(retained);
        textures = new[] { "00_00", $"01_{route:D2}", $"02_{detail:D2}", "03_00" }
            .Select(id => "single/scenariolegend/utx_txt_legend_commercial" + id).ToArray();
    }

    internal override IEnumerator Warm(bool download, Action<int, int, string> progress)
    {
        var paths = new[] { Settings, Dither, Flash, CutPath(route), replay }.Concat(textures)
            .Concat(StoryGallery.Bank("b", "snd_bgm_gm408")).Concat(StoryGallery.Bank("s", "snd_sfx_training_010"))
            .Concat(StoryGallery.Bank("v", Voice));
        yield return StoryTimelineResources.PreparePaths(paths, download, progress);
        // Decode before starting the CutIn. Loading a bank at a VoicePlay
        // boundary otherwise stalls the picture while music continues.
        var cues = new[] { $"snd_bgm_GM408{(char)('A' + route - 1)}_sys", "snd_sfx_tra_addon10_CM_" + Effects[route - 1],
            $"{Voice}_01_{route:D2}", $"{Voice}_02_{detail - 1:D2}", Voice + "_03_0000", $"{Voice}_03_{trainee.CharaEntry.Id:D4}" };
        for (int i = 0; i < clips.Length; i++)
        {
            string bank = i == 0 ? "b/snd_bgm_gm408" : i == 1 ? "s/snd_sfx_training_010" : "v/" + Voice;
            clips[i] = GachaPreviewAudio.Decode("sound/" + bank, cues[i]);
            if (!clips[i] || clips[i].samples == 0) throw new InvalidDataException("Missing CM audio: " + cues[i]);
            yield return null;
        }
    }

    internal override IEnumerator Prepare(Camera template, RenderTexture texture, UmaViewerBuilder builder, Action<int, int, string> progress)
    {
        for (int i = 0; i < channels.Length; ++i)
        {
            var source = new GameObject(new[] { "CM BGM", "CM SE", "CM voice" }[i]).AddComponent<AudioSource>();
            source.transform.SetParent(Root, false);
            source.playOnAwake = false;
            channels[i] = new GachaPreviewAudio.Channel(source);
        }
        LoadCut(template, texture, CutPath(route));
        commands = cut.StoryCommands().ToArray();
        overlay = StoryGallery.FlashCamera(Root, texture);
        flash = StoryGallery.LoadFlash(overlay, assets, Flash, out action);
        foreach (var a in action.Actions) a.IsEnable = a.InstantiatePrefabPath.Contains($"commercial_{route:D2}_");
        action.SetKeepInstanceAll(true);
        flash.SetVisible(true);
        flash.Root.Evaluate(1f / 30f);
        flash.Root.Evaluate(1f / 30f);
        yield return null;
        for (int i = 0; i < textures.Length; ++i)
            if (!flash.SetTexture($"MOT_dum_square_text{i:D2}/PLN_object0", assets.Load<Texture2D>(textures[i]), 0, true, false, null))
                throw new InvalidDataException("CM text plane unavailable: " + i);
        for (int i = 0; i < 2; ++i)
            if (!flash.SetText(name, $"TXT_txt_legend_commercial_name{i:D2}", true, null))
                throw new InvalidDataException("CM name unavailable: " + i);
        overlay.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
        overlay.targetTexture = null;
        overlay.aspect = cut.CaptureCamera.aspect;
        overlay.enabled = true;
        var timeline = new CommercialRace(assets, commands, cut.StoryEndTime);
        yield return race.WarmCommercial(timeline, assets.Load<RaceSerializedParam>(replay), trainee, model,
            Config.Instance.CanDownloadMissingResources, progress);
        scene = new StoryRaceView(race, builder, false);
        scene.BindCommercial(output, cut.StoryPostEffects);
        yield return scene.Prepare();
    }

    internal override void SetVisible(bool visible)
    {
        base.SetVisible(visible);
        scene?.SetVisible(visible && racing);
    }

    private void Dispatch(string command, bool seeking)
    {
        if (command == "CutInPlay" || command.StartsWith("RacePlay", StringComparison.Ordinal))
        {
            racing = command != "CutInPlay";
            if (!seeking) scene.ShowCommercial(racing);
        }
        else if (command == "SePlay")
        {
            channels[0].Play(clips[0], true, 1);
            channels[1].Play(clips[1], false, 1);
        }
        else if (command.StartsWith("VoicePlay", StringComparison.Ordinal))
            channels[2].Play(clips[2 + int.Parse(command.Substring(9))], false, 1);
        else if (command.StartsWith("Text", StringComparison.Ordinal))
        {
            int id = command[command.Length - 1] - '0';
            string label = command.StartsWith("TextIn", StringComparison.Ordinal) ? "in" : "out";
            if (id == 4)
            {
                flash.Root.FindMotion("MOT_mc_cm_name_text").Play(label);
                flash.Root.FindMotion(name.Length >= 7 ? "MOT_mc_cm_name_text_base01" : "MOT_mc_cm_name_text_base00").Play(label);
            }
            else flash.Root.FindMotion($"MOT_mc_cm_text{id:D2}").Play(label);
        }
        else throw new InvalidDataException("Unknown CM command: " + command);
    }

    private void ResetCommands()
    {
        cursor = 0;
        if (racing) scene.ShowCommercial(false);
        racing = false;
        foreach (var channel in channels)
        {
            channel.SetPaused(true);
            channel.Stop();
        }
        foreach (var a in action.Actions)
        {
            if (a.ParticleArray == null) continue;
            foreach (var system in a.ParticleArray)
                if (system) system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            a.ParticleArray = null;
        }
        flash.Root.Clock.CurrentTime = 0f;
        flash.Reset();
        flash.Root.Evaluate(1f / 30f);
        flash.Root.Evaluate(1f / 30f);
    }

    internal override void Advance(float delta, bool skip, bool hold, float seek = -1f)
    {
        if (Finished) return;
        if (skip) { Finish(); return; }
        bool seeking = seek >= 0f;
        if (paused != hold)
        {
            paused = hold;
            foreach (var channel in channels) channel.SetPaused(paused);
            cut.PauseCommercial(paused);
            if (racing) scene.PauseCommercial(paused);
        }
        if (paused && !seeking)
        {
            // A drag into a race shot needs one LateUpdate and camera render
            // before the resulting frame can be held in the output texture.
            if (racing) scene.PauseCommercial(true);
            return;
        }
        if (seeking) ResetCommands();
        float previous = seeking ? 0f : Position;
        float now = seeking ? Mathf.Clamp01(seek) * Duration : Mathf.Min(previous + delta, Duration);
        // The same command can occur repeatedly. Dispatch every crossed
        // boundary once, advancing Flash and audio only up to that boundary.
        void Step(float end)
        {
            float dt = Mathf.Max(0, end - previous);
            if (dt > 0)
            {
                flash.Root.Evaluate(dt);
                foreach (var channel in channels) channel.Tick(dt);
            }
            // TextOut stops on its last Flash frame. Its one-shot effects
            // keep aging on CM time, including while the race camera is active.
            // Simulate each system once, even at a zero-length command boundary
            // so Unity cannot also advance a newly played burst automatically.
            foreach (var a in action.Actions)
                if (a.ParticleArray != null)
                    foreach (var system in a.ParticleArray)
                        if (system && !system.isStopped)
                            system.Simulate(dt, false, false, false);
            previous = end;
        }
        while (cursor < commands.Length && commands[cursor].Frame <= now * 30f + .0001f)
        {
            var item = commands[cursor++];
            Step(item.Frame / 30f);
            Dispatch(item.Command, seeking);
            if (item.Command.StartsWith("Text", StringComparison.Ordinal)) flash.Root.Evaluate(0f);
        }
        Step(now);
        // Tick renders the final frame before releasing the CutIn. Flash must
        // already be at that frame even when this tick crossed TextOut.
        if (seeking)
        {
            flash.Root.Evaluate(0f);
            cut.SeekCommercial(now);
            cut.PauseCommercial(paused);
            foreach (var channel in channels) channel.SetPaused(paused);
            if (racing) scene.ShowCommercial(true);
        }
        else cut.Tick(delta);
        if (cut.Finished) { Finish(); return; }
        foreach (var channel in channels) channel.Synchronize();
        if (racing) scene.SampleCommercial(Mathf.Max(now * 30f, commands[cursor - 1].Frame));
        else
        {
            var stack = cut.CaptureCamera.GetUniversalAdditionalCameraData().cameraStack;
            if (!stack.Contains(overlay)) stack.Add(overlay);
            cut.RenderFrame(output);
        }
    }

    private void Finish()
    {
        Finished = true;
        if (racing) scene.ShowCommercial(false);
        channels[2].Stop();
        channels[1].Stop();
        channels[0].Fade(0, 500, true);
    }

    internal override void Fade(float delta) => channels[0].Tick(delta);

    public override void Dispose()
    {
        foreach (var channel in channels)
            if (channel?.Source) channel.Stop();
        scene?.Dispose();
        race.Dispose();
        base.Dispose();
        foreach (var clip in clips) if (clip) Object.Destroy(clip);
    }
}
