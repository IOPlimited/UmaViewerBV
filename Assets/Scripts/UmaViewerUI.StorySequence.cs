using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Gallop;
using UnityEngine;
using UnityEngine.UI;

public partial class UmaViewerUI
{
    private readonly List<UmaDatabaseController.StoryMenuEntry> storySequenceEntries = new List<UmaDatabaseController.StoryMenuEntry>();
    private readonly Stack<IEnumerator> storyNextWork = new Stack<IEnumerator>();
    private PreparedStoryPart storyActivePart, storyNextPart;
    private StoryRaceAudio storyKeptSound;
    private StoryValentine.Music valentineMusic;
    private int storyPlaylistIndex;
    private bool storySequenceReleasing, storyNextReady;
    private Exception storyNextError;
    private int storySequenceChangeFrame = -1;
    private float storyListenerVolume;
    private Dictionary<string, int> storyRetainedReferences;
    private readonly Dictionary<Renderer, bool> storyPreviewRenderers = new Dictionary<Renderer, bool>();
    private Canvas storyTransitionCanvas;
    private Image storyTransitionImage;

    private sealed class PreparedStoryPart : IDisposable
    {
        internal StoryTimelineResources Resources;
        internal StoryTimelineSession Session;
        internal StoryTimelineView View;
        internal UmaViewerBuilder.PreparedStoryLive Live;
        internal StoryMoviePlayback Movie;
        internal StoryValentine Gift;
        internal StoryTalentBloom Bloom;
        internal StoryCutIn CutIn;
        internal StoryRaceResources Race;
        internal StoryRaceView RaceView;
        internal Canvas PresentationCanvas;
        internal Camera MarginCamera;
        internal RenderTexture Texture, FreeTexture;
        internal Material Presentation;
        internal RawImage Viewport;
        internal string Key;
        internal UmaDatabaseController.StoryMenuEntry Entry;
        internal bool Started, Completed, Released;
        private bool disposed;

        internal bool Finished => Completed || CutIn?.Finished == true || Bloom?.Finished == true || Gift?.Finished == true || Session?.Playback?.State == StoryPlaybackState.Finished || Movie?.Finished == true || RaceView?.Finished == true;

        internal void SetVisible(bool visible)
        {
            if (Session != null && Session.Root) Session.Root.gameObject.SetActive(visible);
            Gift?.SetVisible(visible);
            Bloom?.SetVisible(visible);
            CutIn?.SetVisible(visible);
            Live?.SetVisible(visible);
            Movie?.SetVisible(visible);
            RaceView?.SetVisible(visible);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            SetVisible(false);
            Gift?.Dispose();
            Bloom?.Dispose();
            CutIn?.Dispose();
            View?.Dispose();
            RaceView?.Dispose();
            if (PresentationCanvas) Destroy(PresentationCanvas.gameObject);
            if (Presentation) Destroy(Presentation);
            if (Texture)
            {
                var camera = Session?.Scene?.Camera;
                if (camera && camera.targetTexture == Texture) camera.targetTexture = null;
                if (Viewport) Viewport.texture = null;
                Texture.Release();
                Destroy(Texture);
            }
            if (FreeTexture)
            {
                FreeTexture.Release();
                Destroy(FreeTexture);
            }
            Session?.Dispose();
            Movie?.Dispose();
            Race?.Dispose();
            if (Session == null) Resources?.Dispose();
            if (Live != null)
            {
                Live.Released = () => Released = true;
                Live.Dispose();
            }
            else Released = true;
        }
    }

    private static bool StepStoryWork(Stack<IEnumerator> work)
    {
        while (work.Count > 0)
        {
            var step = work.Peek();
            if (!step.MoveNext()) { (work.Pop() as IDisposable)?.Dispose(); continue; }
            if (step.Current is IEnumerator nested) { work.Push(nested); continue; }
            if (step.Current is AsyncOperation asyncOperation && !asyncOperation.isDone)
                work.Push(WaitStoryOperation(asyncOperation));
            return false;
        }
        return true;
    }

    private static IEnumerator WaitStoryOperation(AsyncOperation operation)
    { while (!operation.isDone) yield return null; }

    private List<LiveCharacterLoadData> ScenarioLiveCast(UmaDatabaseController.StoryMenuEntry entry)
    {
        var db = UmaDatabaseController.Instance;
        var live = Main.Lives.Single(x => x.MusicId == entry.ResourceMusicId);
        var wardrobe = ScenarioWardrobe();
        int trainee = ScenarioEntry ? storyTrainee : storyEntryOwner;
        var replacement = ScenarioEntry && scenarioCast.Overdrive.isOn ? storyModelOverride : null;
        int model = replacement?.CharaEntry.Id ?? trainee;
        var slots = LiveFormationLoader.SelectableCharacterSlots(live);
        var cast = new List<LiveCharacterLoadData>(slots.Length);
        var used = new HashSet<int> { trainee };
        void Add(int id, int dressId = 0, int singer = 0)
        {
            if (cast.Count >= slots.Length || !storyCharacters.TryGetValue(id, out var character)) return;
            var outfit = wardrobe.Outfits(id).FirstOrDefault();
            if (dressId == 0 && live.DefaultDress is 25 or 55 or 63 && id < 2000)
                dressId = live.DefaultDress;
            if (dressId == 0 && outfit == null) return;
            var dress = dressId == 0 ? null : db.ReadDressData(dressId);
            string costume = dress == null ? null : LiveFormationLoader.CostumeForDress(dress, character, db);
            if (costume != null && !LiveAutoSelection.HasBody(Main, character, costume)) dress = null;
            if (dress == null && outfit == null) return;
            cast.Add(new LiveCharacterLoadData {
                CharaEntry = character, VocalCharacterId = singer,
                CostumeId = dress != null ? costume : outfit.CostumeId,
                HeadCostumeId = dress != null ? Convert.ToInt32(dress["head_sub_id"]).ToString("D2") : outfit.HeadCostumeId,
                MasterDressId = dress != null ? dressId : outfit.MasterDressId > 0 ? outfit.MasterDressId : id * 100 + 1
            });
            used.Add(id);
        }
        if (replacement == null) Add(model, singer: trainee);
        else
        {
            // The wardrobe is shared with Gacha Set. Keep the singer on this Live's copy only.
            cast.Add(new LiveCharacterLoadData {
                CharaEntry = replacement.CharaEntry, VocalCharacterId = trainee,
                MasterDressId = replacement.MasterDressId > 0 ? replacement.MasterDressId : model * 100 + 1,
                CostumeId = replacement.CostumeId, HeadCostumeId = replacement.HeadCostumeId
            });
            used.Add(model);
        }
        if (cast.Count == 0) throw new InvalidOperationException("Missing scenario Live model: " + model);
        // UAF and Mecha supply a partner outside the theater recommendation.
        if (live.MusicId == 1088)
        {
            Add(2007, 200701);
            // ReOrderSingleModeSportUAFLiveMemberList places the winner first.
            if (entry.ScenarioLiveAfter.StoryId == 400007023 && cast.Count == 2)
                cast.Reverse();
        }
        if (live.MusicId == 1094) Add(2008, 200803);
        // No saved race standings or support deck. Keep recommended performers
        // and use scenario links and eligible singers for any vacant positions.
        foreach (var row in LiveFormationLoader.ReadRecommendedRows(live.MusicId, out _))
        {
            int id = Convert.ToInt32(row["chara_id"]);
            if (!used.Contains(id)) Add(id, Convert.ToInt32(row["dress_id"]));
        }
        if (cast.Count < slots.Length)
            foreach (int id in db.ScenarioLiveMembers(entry.ScenarioId)
                .Concat(db.ReadSongEligibleCharacters(live.MusicId)).Concat(storyTrainees.Keys.OrderBy(id => id)))
            {
                if (cast.Count == slots.Length) break;
                if (!used.Contains(id) && storyTrainees.ContainsKey(id)) Add(id);
            }
        return cast;
    }

    private IEnumerator WarmStoryPart(PreparedStoryPart part)
    {
        if (part.Entry.Training != null || part.Entry.Commercial)
        {
            part.Resources = new StoryTimelineResources(storyRetainedReferences);
            part.CutIn = part.Entry.Training != null ? CreateTrainingCut(part.Resources) : CreateCommercial(part.Resources);
            yield return part.CutIn.Warm(Config.Instance.CanDownloadMissingResources, StorySequenceProgress);
            yield break;
        }
        if (part.Entry.Gift != null || part.Entry.Bloom != null)
        {
            part.Resources = new StoryTimelineResources(storyRetainedReferences);
            yield return StoryTimelineResources.PreparePaths(part.Entry.Gift?.Paths ?? part.Entry.Bloom.Paths, Config.Instance.CanDownloadMissingResources, StorySequenceProgress);
            yield break;
        }
        switch (part.Entry.StoryType)
        {
            case 1:
                part.Resources = new StoryTimelineResources(storyRetainedReferences);
                yield return part.Resources.Prepare(FindStoryResource(part.Key), FindStoryResource(part.Key + "_resources"),
                    Config.Instance.CanDownloadMissingResources, StorySequenceProgress, () => storyActivePart?.Started == true);
                if (part.Entry.Category == "Valentine’s Day")
                {
                    yield return part.Resources.PrepareAdditional(ValentineGift.MusicPaths, Config.Instance.CanDownloadMissingResources);
                    // The campaign owns this loop across the message card and the dialogue.
                    foreach (var block in part.Resources.Timeline.BlockList)
                        block.BgmTrack?.ClipList?.RemoveAll(key => key is StoryTimelineBgmClipDataBase bgm && bgm.IsPlaySingleModeBgm);
                }
                if (part.Resources.ResourceList.IsUseHomeMyPageCharaPartVoice)
                    yield return part.Resources.PrepareHomeVoice(StoryActor(part.Entry), Config.Instance.CanDownloadMissingResources, StorySequenceProgress);
                yield return part.Resources.WarmAssets(StorySequenceProgress, part == storyNextPart ? .002 : .008);
                if (part == storyNextPart)
                    yield return StoryTimelineAudio.WarmVoices(part.Resources, () => storyReady);
                break;
            case 2:
            case 6:
                part.Live = new UmaViewerBuilder.PreparedStoryLive(Builder, storyRetainedReferences);
                if (part.Entry.ScenarioLiveAfter != null)
                    yield return part.Live.WarmDynamicResources(part.Entry.ResourceMusicId, ScenarioLiveCast(part.Entry), StorySequenceProgress);
                else if (part.Entry.StoryType == 6 && storyLiveSelections.TryGetValue(part.Entry.ResourceMusicId, out var selected))
                    yield return part.Live.WarmDynamicResources(part.Entry.ResourceMusicId, selected, StorySequenceProgress);
                else
                    yield return part.Live.WarmResources(part.Entry.ResourceId, part.Entry.StoryType == 6, StorySequenceProgress, part.Entry.CustomLoadEffect);
                break;
            case 5:
                if (!Main.AbList.TryGetValue(part.Entry.ResourcePath, out var movie))
                    throw new System.IO.FileNotFoundException("Movie is not in the resource index: " + part.Entry.ResourcePath);
                part.Movie = new StoryMoviePlayback();
                yield return part.Movie.Warm(movie, StorySequenceProgress);
                break;
            case 3:
                part.Race = new StoryRaceResources(storyRetainedReferences);
                yield return part.Race.Warm(part.Entry.ResourcePath, part.Entry.ResourceId,
                    Config.Instance.CanDownloadMissingResources, StorySequenceProgress);
                break;
            default: throw new NotSupportedException("Story playback host is unavailable: " + part.Entry.StoryType);
        }
    }

    private IEnumerator InitializeStoryPart(PreparedStoryPart part)
    {
        bool standaloneCut = part.Entry.Gift != null || part.Entry.Bloom != null || part.CutIn != null;
        var timeline = part.Resources?.Timeline;
        bool landscape = !standaloneCut && timeline &&
            (storyOrientation == 2 || storyOrientation == 0 && StoryOriginalLandscape(part.Entry, timeline));
#if UNITY_ANDROID && !UNITY_EDITOR
        // WarmStoryPart can run while the previous scene is still visible.
        // Rotate only at the handoff, before sizing cameras and render targets.
        if (standaloneCut || timeline && StoryTimelineView.TrainingCuts(timeline).Any())
            yield return RotateForCutIn(landscape);
        else
            RestoreCutInOrientation();
#endif
        if (standaloneCut)
        {
            try
            {
                if (part.CutIn != null)
                {
                    part.CutIn.CreateRoot();
                    CreateStorySurface(false, part.CutIn.Root);
                    yield return part.CutIn.Prepare(storyMarginCamera, storyTexture, Builder, StorySequenceProgress);
                }
                else if (part.Entry.Bloom != null)
                {
                    part.Bloom = new StoryTalentBloom(part.Entry.Bloom, part.Resources);
                    CreateStorySurface(false, part.Bloom.Root);
                    part.Bloom.Prepare(storyMarginCamera, storyTexture, storyViewport.transform);
                }
                else
                {
                    part.Gift = new StoryValentine(part.Entry.Gift, part.Resources);
                    CreateStorySurface(false, part.Gift.Root);
                    part.Gift.Prepare(storyMarginCamera, storyTexture, storyViewport.transform, StoryCharacterName(part.Entry.CharacterId));
                }
            }
            finally
            {
                part.PresentationCanvas = storyPresentationCanvas;
                part.MarginCamera = storyMarginCamera; part.Texture = storyTexture;
                part.Presentation = storyPresentation; part.Viewport = storyViewport;
            }
        }
        else if (part.Live != null) yield return part.Live.PrepareScene(StorySequenceProgress, part.Entry.UseActionCue);
        else if (part.Movie != null) yield return part.Movie.Prepare();
        else if (part.Race != null)
        {
            part.RaceView = new StoryRaceView(part.Race, Builder, storyOrientation != 1, part.Entry.KeepSound);
            yield return part.RaceView.Prepare();
        }
        else
        {
            storySession = part.Session = new StoryTimelineSession(preparedResources: part.Resources);
            storyPlaybackKey = part.Key;
            try { yield return PrepareStoryPart(part.Entry, landscape); }
            finally
            {
                part.View = storyView; part.PresentationCanvas = storyPresentationCanvas;
                part.MarginCamera = storyMarginCamera; part.Texture = storyTexture;
                part.Presentation = storyPresentation; part.Viewport = storyViewport;
            }
        }
        part.SetVisible(false);
    }

    private void PlayStoryPart(PreparedStoryPart part, float liveStartTime = 0f)
    {
        storyActivePart = part;
        part.Started = true;
        storySession = part.Session; storyView = part.View;
        storyPresentationCanvas = part.PresentationCanvas; storyMarginCamera = part.MarginCamera;
        storyTexture = part.Texture; storyPresentation = part.Presentation;
        storyViewport = part.Viewport; storyPlaybackKey = part.Key;
        Gallop.RenderPipeline.PostImageEffectFeature.ResetRuntimeParameter();
        if (part.Entry.Category == "Valentine’s Day")
        {
            valentineMusic ??= new StoryValentine.Music();
            if (part.Gift == null) valentineMusic.PlayLoop();
        }
        if (part.Gift != null) { LiveTime = false; part.SetVisible(true); part.Gift.Play(valentineMusic); }
        else if (part.CutIn != null) { LiveTime = false; part.SetVisible(true); part.CutIn.Play(); }
        else if (part.Bloom != null) { LiveTime = false; part.SetVisible(true); part.Bloom.Play(); }
        else if (part.Live != null) part.Live.Play(() => part.Completed = true, liveStartTime);
        else if (part.Movie != null) { LiveTime = false; part.Movie.Play(); }
        else if (part.RaceView != null) { LiveTime = false; part.RaceView.Play(); }
        else { LiveTime = false; part.SetVisible(true); part.Session.Playback.Play(); }
        if (part.RaceView != null || part.Movie != null || part.CutIn != null || part.Bloom != null) CreateStoryControls(part);
        storySequenceChangeFrame = Time.frameCount;
    }

    private void BeginStoryNextPreload()
    {
        storyNextReady = false;
        storyNextError = null;
        if (storyPlaylistIndex + 1 >= storySequenceEntries.Count) return;
        var entry = storySequenceEntries[storyPlaylistIndex + 1];
        storyNextPart = new PreparedStoryPart { Entry = entry,
            Key = RouteKey(entry) };
        storyNextWork.Push(WarmStoryPart(storyNextPart));
        // Deserialize and clone the next timeline while the loading screen is still opaque.
        // A cache miss may yield here. Never wait for another episode's download to start this one.
        AdvanceStoryNextPreload();
    }

    private void AdvanceStoryNextPreload()
    {
        if (storyNextPart == null || storyNextReady || storyNextError != null) return;
        // The next timeline's first warm-up can stall Unity's scheduled audio start.
        // Keep the race-to-song overlap free of that load until the CRI handoff.
        if (storyKeptSound != null && storyActivePart?.Live != null) return;
        try { storyNextReady = StepStoryWork(storyNextWork); }
        catch (Exception error)
        {
            storyNextError = error;
            while (storyNextWork.Count > 0) (storyNextWork.Pop() as IDisposable)?.Dispose();
            Debug.LogException(error);
        }
    }

    private void AdvanceActiveStory(float delta)
    {
        if (storyControls != null && storyReady) UpdateStoryControls();
        var gift = storyActivePart?.Gift;
        var bloom = storyActivePart?.Bloom;
        var cutIn = storyActivePart?.CutIn;
        if (cutIn != null || gift != null || bloom != null)
        {
            bool input = storyReady && storySequenceChangeFrame != Time.frameCount;
            bool tap = Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return) ||
                Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began;
            bool pause = input && Input.GetKeyDown(KeyCode.Space);
            if (cutIn != null || bloom != null)
            {
                bool skip = input && tap && storySettings?.ContainsPointer != true && !storyControls.Control.IsDragging && storySeek < 0f &&
                    !RectTransformUtility.RectangleContainsScreenPoint(storyControls.Bar, Input.mousePosition);
                cutIn?.Advance(delta, skip, storyControls.Held, storySeek);
                bloom?.Advance(delta, storyAutoToggle.isOn, skip, storyControls.Held, storySeek);
                storySeek = -1f;
            }
            gift?.Advance(delta, storyAutoToggle.isOn, input && tap, pause);
            if (gift?.ClosingAlpha > 0 && storyNextPart != null)
            {
                EnsureStoryTransition();
                storyTransitionCanvas.gameObject.SetActive(true);
                storyTransitionImage.color = new Color(0, 0, 0, gift.ClosingAlpha);
            }
        }
        valentineMusic?.Advance(delta, gift?.Paused ?? storySession?.Playback.Paused ?? false);
        storyActivePart?.Movie?.Advance();
        storyActivePart?.RaceView?.Advance(delta);
        if (storySession == null) return; // Live owns its clock and input.
        storyView.Advance(delta);
        storySession.Advance(delta);
    }

    private IEnumerator AdvanceStoryPlaylist()
    {
        CloseStoryControls();
        if (storyNextPart?.Entry.UseActionCue == true)
            storyKeptSound = storyActivePart.RaceView?.TakeKeptSound();
        EnsureStoryTransition();
        storyTransitionCanvas.gameObject.SetActive(true);
        int effect = storyNextPart?.Entry.CustomLoadEffect ?? 0;
        bool butterfly = effect == 1 || effect == 2;
        var closing = storyNextPart != null ? storyView?.ClosingFade : null;
        bool whiteOut = butterfly || effect == 3;
        Color cover = whiteOut ? Color.white : closing ?? Color.black;
        cover.a = 1f;
        // Continue an authored fade without fading a white ending back to black.
        // Keep the normal exit to the menu and the short Live/Race audio fade.
        float duration = storyActivePart.Live != null || storyActivePart.RaceView != null ? .2f : 1f;
        bool giftHandoff = storyActivePart.Gift != null && storyNextPart != null;
        if (giftHandoff) duration = 0f; // Card out already covered the frame.
        if (closing.HasValue && (!whiteOut || closing.Value.grayscale > .9f)) duration = 0f;
        for (float time = 0; time < duration; time += Time.unscaledDeltaTime)
        {
            storyActivePart.CutIn?.Fade(Time.unscaledDeltaTime);
            float alpha = time / duration;
            storyTransitionImage.color = new Color(cover.r, cover.g, cover.b, alpha);
            if (!giftHandoff && storyActivePart.CutIn == null && storyKeptSound == null)
                AudioListener.volume = storyListenerVolume * (1 - alpha);
            AdvanceStoryNextPreload();
            yield return null;
        }
        // Present one opaque frame before tearing down cameras or building the next scene.
        storyTransitionImage.color = cover;
        if (!giftHandoff && storyKeptSound == null) AudioListener.volume = 0f;
        yield return null;
        storyActivePart.Dispose();
        while (!storyActivePart.Released) { AdvanceStoryNextPreload(); yield return null; }
        // Deferred destruction must finish before any new model owner is built.
        yield return null;
        storyActivePart = null;
        storySession = null; storyView = null;
        storyPresentationCanvas = null; storyMarginCamera = null;
        storyTexture = null; storyPresentation = null; storyViewport = null;
        AudioListener.volume = storyListenerVolume;
        if (storyNextPart == null) yield break;
        while (!storyNextReady && storyNextError == null) { AdvanceStoryNextPreload(); yield return null; }
        if (storyNextError != null) throw new InvalidOperationException("Could not preload " + StoryTitle(storyNextPart.Entry), storyNextError);
        yield return InitializeStoryPart(storyNextPart);
        var next = storyNextPart;
        storyNextPart = null;
        storyActivePart = next;
        ++storyPlaylistIndex;
        BeginStoryNextPreload();
        // Consume the preload frame under cover, before starting the new clock.
        yield return null;
        using var custom = butterfly ? new StoryCustomLoad() : null;
        if (custom != null)
        {
            yield return custom.Prepare(storyTransitionCanvas.transform, next.Entry, StorySequenceProgress,
                next.Session?.Scene.Landscape ?? storyOrientation != 1);
            yield return custom.PlayIn();
            if (next.Entry.WaitForTap) yield return custom.WaitForTap();
        }
        float liveStart = 0f;
        if (storyKeptSound != null)
        {
            // Activate under the loading overlay before sampling the ActionCue clock.
            // Enabling the stage can block the main thread for several mixer blocks.
            next.Live.Activate();
            yield return null;
            if (storyKeptSound.StartLiveAction(next.Live.Director.AudioPlan.Accompaniment))
            {
                // GetActionTargetCue starts the ending clip on a new playing ID,
                // even when its beat-aligned clock is still at zero (0x50f68e3).
                double deadline = Time.unscaledTimeAsDouble + next.Entry.CustomLoadWaitMs * .001;
                while (storyKeptSound.LiveActionTime < 0 && Time.unscaledTimeAsDouble <= deadline)
                {
                    yield return null;
                    custom?.Advance(Time.unscaledDeltaTime);
                }
                if (custom != null) yield return custom.PlayOut();
                // Unity stems would run ahead if scheduled while CRI is still waiting for the beat.
                while (storyKeptSound.LiveActionTime == 0 && Time.unscaledTimeAsDouble <= deadline)
                    yield return null;
                long position = storyKeptSound.LiveActionTime;
                if (position > 0)
                {
                    // JP UpdateSong adds the marker to the target's own clock.
                    liveStart = (next.Live.ActionStartMarker + position) * .001f +
                        (float)Gallop.Live.LiveSongAudioControl.ScheduledLeadSeconds;
                    foreach (var source in next.Live.Director.liveMusic.sourceList) source.mute = true;
                }
                else
                {
                    Debug.LogWarning("Story Live ActionCue target did not start in time: " + next.Key);
                    ReleaseStoryKeptSound();
                }
            }
            else
            {
                Debug.LogWarning("Story Live ActionCue 缺少兼容 CRI 运行库，未实现，已跳过。");
                ReleaseStoryKeptSound();
                if (custom != null) yield return custom.PlayOut();
            }
        }
        else if (custom != null) yield return custom.PlayOut();
        if (next.Entry.WaitForTap) cover = Color.black;
        storyTransitionImage.color = cover;
        custom?.Hide();
        PlayStoryPart(next, liveStart);
        // Sample frame zero under cover. Do not charge the scene creation stall
        // to the incoming timeline or start warming a third scene during reveal.
        yield return null;
        if (next.Movie != null)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            while (!next.Movie.HasFrame && !next.Movie.Finished)
            {
                next.Movie.Advance();
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                    throw new TimeoutException("Story movie first frame timed out: " + next.Key);
                yield return null;
            }
        }
        float fadeInDuration = giftHandoff ? StoryValentine.FadeDuration : butterfly ? .3f : .6f;
        float elapsed = 0f;
        while (elapsed < fadeInDuration)
        {
            float delta = Time.unscaledDeltaTime;
            // A slow first GPU submission must not consume the entire fade.
            elapsed += Mathf.Min(delta, 1f / 20f);
            cover.a = 1f - Mathf.Clamp01(elapsed / fadeInDuration);
            storyTransitionImage.color = cover;
            AdvanceActiveStory(delta);
            yield return null;
        }
        storyTransitionCanvas.gameObject.SetActive(false);
        storyReady = true;
    }

    private void AdvanceStoryKeptSound()
    {
        if (storyKeptSound == null) return;
        if (storyActivePart?.Live != null && storyActivePart.Finished)
        {
            ReleaseStoryKeptSound();
            return;
        }
        var director = storyActivePart?.Live?.Director;
        // During preparation the retained player owns both the old loop and
        // the new accompaniment. Hand back to decoded stems once the loop ends.
        if (director && director.SequenceCompleted != null &&
            (storyKeptSound.OriginalCueEnded || director.IsPlaybackPaused ||
             director.sliderControl.is_Touched || director.sliderControl.is_Outed))
        {
            foreach (var source in director.liveMusic.sourceList) source.mute = false;
            ReleaseStoryKeptSound();
            return;
        }
        storyKeptSound.AdvanceKeptSound(Time.unscaledDeltaTime);
    }

    private void ReleaseStoryKeptSound()
    {
        storyKeptSound?.Dispose();
        storyKeptSound = null;
    }

    private void EnsureStoryTransition()
    {
        if (storyTransitionCanvas) return;
        var root = new GameObject("Story sequence fade", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        storyTransitionCanvas = root.GetComponent<Canvas>();
        storyTransitionCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        storyTransitionCanvas.sortingOrder = 2000; // Above screen effects and native choices.
        var image = new GameObject("Fade", typeof(RectTransform), typeof(Image));
        image.transform.SetParent(root.transform, false);
        storyTransitionImage = image.GetComponent<Image>();
        var rect = storyTransitionImage.rectTransform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        storyTransitionImage.color = Color.clear;
        root.SetActive(false);
    }

    private void StorySequenceProgress(int done, int total, string path)
    { storyLoadDone = done; storyLoadTotal = System.Math.Max(1, total); }

    private IEnumerator ReleaseStorySequence(PreparedStoryPart active, PreparedStoryPart next)
    {
        foreach (var part in new[] { next, active })
        {
            if (part == null) continue;
            part.Dispose();
            while (!part.Released) yield return null;
        }
        yield return null;
        AudioListener.volume = storyListenerVolume;
        storySequenceReleasing = false;
        RestoreStoryPreview();
    }

    private void CaptureStoryPreview()
    {
        var loading = UmaSceneController.instance;
        foreach (var model in new UmaContainer[] { Builder.CurrentUMAContainer, Builder.CurrentOtherContainer })
            if (model)
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                    if (!storyPreviewRenderers.ContainsKey(renderer))
                    {
                        storyPreviewRenderers[renderer] = renderer.enabled;
                        renderer.enabled = false;
                    }
        foreach (var canvas in canvasScaler.transform.root.GetComponentsInChildren<Canvas>(true))
        { if (canvas == loading.LoadingProgressPanel.GetComponentInParent<Canvas>()) continue;
          storyCanvases[canvas] = canvas.enabled; canvas.enabled = false; }
        foreach (var orbit in FindObjectsOfType<CameraOrbit>())
        { storyOrbitStates[orbit] = orbit.enabled; orbit.enabled = false; }
        foreach (var camera in Camera.allCameras)
        { storyCameras[camera] = camera.enabled; camera.enabled = false; }
        foreach (var source in FindObjectsOfType<AudioSource>())
            if (source.isPlaying) { storyPausedAudio.Add(source); source.Pause(); }
    }

    private IEnumerator PrepareStoryPart(UmaDatabaseController.StoryMenuEntry entry, bool landscape)
    {
        var support = StorySupport(entry);
        int actor = StoryActor(entry);
        bool home = StoryInput(entry, "home", out _);
        int trainee = entry.GalleryFlag > 0 ? actor : 0;
        int card = StoryCard(entry);
        yield return storySession.Prepare(FindStoryResource(storyPlaybackKey), FindStoryResource(storyPlaybackKey + "_resources"),
            Config.Instance.CanDownloadMissingResources, (done, total, path) => { storyLoadDone = done; storyLoadTotal = System.Math.Max(1, total); },
            includeEventTitle: entry.EventTitleStyle > 0, trainee: trainee, support: support?.Character ?? 0,
            homeActor: home ? actor : 0, homeCameraPosition: entry.HomeCameraPosition, homeTheme: storyHomeSetting?.Event ?? 0,
            homeResource: storyHomeSetting?.Resource ?? 0, galleryCard: entry.GalleryFlag > 0 ? card : null,
            traineeModel: entry.Category == "Support Card" && !HasSupportCast(entry) ? null : storyModelOverride,
            supportCard: entry.Category == "Support Card");
        SetStoryCharacter(entry, storySession.Translation);
        string titleIconPath = UmaDatabaseController.Instance.ReadStoryEventTitleIcon(entry, out int dress, support?.Id ?? 0, card);
        var dressIcon = entry.EventTitleStyle == 4 && dress > 0
            ? Main.Costumes.FirstOrDefault(c => c.MasterDressId == dress)?.Icon : null;
        if (!string.IsNullOrEmpty(titleIconPath) && (!Main.AbList.TryGetValue(titleIconPath, out var icon) ||
            !Config.Instance.CanDownloadMissingResources && !UmaViewerDownload.IsAssetCached(icon))) titleIconPath = null;
        var presentationPaths = new List<string>();
        if (!string.IsNullOrEmpty(titleIconPath)) presentationPaths.Add(titleIconPath);
        if (trainee > 0)
        {
            presentationPaths.Add(StoryTimelineView.DialogueCursorPath(1));
            string cursor = StoryTimelineView.DialogueCursorPath(trainee);
            // Optional character decoration must never block an otherwise playable episode.
            if (StoryTimelineView.HasDialogueCursor(cursor)) presentationPaths.Add(cursor);
        }
        if (presentationPaths.Count > 0)
            yield return storySession.Resources.PrepareAdditional(presentationPaths, Config.Instance.CanDownloadMissingResources);
        storySession.Scene.Landscape = landscape;
        CreateStorySurface(landscape);
        storySession.Scene.Camera.enabled = true;
        storySession.Scene.Camera.aspect = landscape ? 16f / 9f : 9f / 16f;
        storyPlan.Bind(entry, storySession.Playback);
        storyView = new StoryTimelineView(storySession, storySession.Resources, storySession.Root, landscape,
            followEventSequence: false,
            trainingCharacterId: trainee,
            releaseForFollowingLive: CloseStoryPlayback);
        storySession.Playback.AutoPlay = storyAutoToggle.isOn;
        // Keep interaction in screen space inside the same fitted region as the image.
        // Nested canvases retain their authored sorting orders above the background.
        var canvasRect = (RectTransform)storyView.Canvas.transform;
        canvasRect.SetParent(storyViewport.transform, false);
        canvasRect.anchorMin = Vector2.zero;
        canvasRect.anchorMax = Vector2.one;
        canvasRect.offsetMin = canvasRect.offsetMax = Vector2.zero;
        storyView.Canvas.overrideSorting = true;
        storyView.Canvas.GetComponent<CanvasScaler>().enabled = false;
        canvasRect.localScale = Vector3.one;
        Canvas.ForceUpdateCanvases();
        if (entry.EventTitleStyle > 0)
            storyView.ShowEventTitle(StoryLocalizedTitle(entry.Key, entry.JapaneseTitle) ?? storySession.Translation.Title,
                StoryEventTypeTitle(entry.EventTitleStyle),
                string.IsNullOrEmpty(titleIconPath) ? null : storySession.Resources.Load<Texture2D>(titleIconPath),
                entry.EventTitleStyle, support?.Rarity ?? 0, dressIcon);
        yield return storyView.PrepareMovieWipes(StorySequenceProgress);
        yield return storyView.PrepareTraining();
    }

}
