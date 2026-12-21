using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gallop;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

public partial class UmaViewerUI
{
    private float AddHomeHallOptions(float y)
    {
        var groups = UmaDatabaseController.Instance.HomeSettings().GroupBy(row => row.Event).ToArray();
        if (groups.Length == 0) return y;
        var seasons = new[] { "", UiLocalization.T("Spring"), UiLocalization.T("Summer"),
            UiLocalization.T("Autumn"), UiLocalization.T("Winter"),
            UiLocalization.T("Cherry blossoms") };
        var toggle = Instantiate(storyAutoToggle, storyEntryOptions);
        toggle.name = "Story Customize Hall";
        toggle.onValueChanged = new Toggle.ToggleEvent();
        toggle.SetIsOnWithoutNotify(false);
        SetGachaSetLabel(toggle.transform, UiLocalization.T("Customize hall"));
        PlaceGachaSetItem((RectTransform)toggle.transform, 0, y + 7, 220, 32);
        var themes = CreateGachaSetChoice(storyEntryOptions, groups.Select(group => group.Key == 0
            ? UiLocalization.T("Standard hall")
            : string.Format(UiLocalization.T("Event {0}"), group.Key)).ToArray());
        themes.name = "Story Hall Theme";
        var times = CreateGachaSetChoice(storyEntryOptions, Array.Empty<string>());
        times.name = "Story Hall Season";
        float width = (storyEntryOptions.rect.width - 244) / 2;
        PlaceGachaSetItem((RectTransform)themes.transform, 224, y, width, 46);
        PlaceGachaSetItem((RectTransform)times.transform, 244 + width, y, width, 46);
        storyConditionControls.Add(toggle.gameObject);
        storyConditionControls.Add(themes.gameObject);
        storyConditionControls.Add(times.gameObject);
        var current = UmaDatabaseController.Instance.CurrentHomeSetting(DateTimeOffset.UtcNow, out _);
        UmaDatabaseController.HomeSetting[] choices = null;
        void SelectTime(int index)
        {
            themes.interactable = times.interactable = toggle.isOn;
            storyHomeSetting = toggle.isOn ? choices[index] : null;
        }
        void SelectTheme(int index)
        {
            var previous = storyHomeSetting ?? current;
            choices = groups[index].GroupBy(x => x.Resource).Select(g => g.First()).ToArray();
            times.ClearOptions();
            times.AddOptions(choices.Select(x => seasons[x.Season] + " · " + (x.Night
                ? UiLocalization.T("Night") : UiLocalization.T("Day"))).ToList());
            int next = Array.FindIndex(choices, x => x.Resource == previous?.Resource);
            if (next < 0) next = Array.FindIndex(choices, x => x.Night == previous?.Night);
            times.SetValueWithoutNotify(Mathf.Max(0, next));
            times.RefreshShownValue();
            SelectTime(times.value);
        }
        themes.SetValueWithoutNotify(Mathf.Max(0, Array.FindIndex(groups, g => g.Key == current?.Event)));
        SelectTheme(themes.value);
        toggle.onValueChanged.AddListener(_ => SelectTime(times.value));
        themes.onValueChanged.AddListener(SelectTheme);
        times.onValueChanged.AddListener(SelectTime);
        return y + 62;
    }

    private string StoryEventTypeTitle(int style) => style == 2
        ? UiLocalization.T("Support Card Event")
        : style == 3 ? UiLocalization.T("Training Scenario Event")
        : UiLocalization.T("Trainee Event");

    private GameObject storyEntryPanel;
    private Toggle storyShortToggle, storyAutoToggle;
    private Button storyContinuousButton;
    private Dropdown storyOrientationDropdown;
    private UmaDatabaseController.HomeSetting storyHomeSetting;
    private int storyOrientation;
    private int storyLoadDone, storyLoadTotal = 1;
    private Camera storyMarginCamera;
    private Canvas storyPresentationCanvas;
    private RenderTexture storyTexture;
    private Material storyPresentation;
    private RawImage storyViewport;
    private Canvas storyProgressCanvas;
    private int storyProgressOrder;
    private Text storyEntryTitle, storyEntryStatus;
    private Button storyEntryPlay;
    private RectTransform storyEntryOptions;
    private JObject storyPrerequisites;
    private StoryEntryConditions storyEntryConditions;
    private readonly List<GameObject> storyConditionControls = new List<GameObject>();
    private StoryTimelineSession storySession;
    private StoryTimelineView storyView;
    private readonly Stack<IEnumerator> storyWork = new Stack<IEnumerator>();
    private readonly Dictionary<Canvas, bool> storyCanvases = new Dictionary<Canvas, bool>();
    private readonly Dictionary<Camera, bool> storyCameras = new Dictionary<Camera, bool>();
    private readonly Dictionary<CameraOrbit, bool> storyOrbitStates = new Dictionary<CameraOrbit, bool>();
    private readonly List<AudioSource> storyPausedAudio = new List<AudioSource>();
    private bool storyPlaying, storyReady, storyLoading;
    private bool storyPreviousLiveTime;
    private string storyPlaybackKey;
    private bool storySelectingLive;
    private int storySelectingMusic;
    private readonly Dictionary<int, List<LiveCharacterLoadData>> storyLiveSelections = new Dictionary<int, List<LiveCharacterLoadData>>();

    private void ShowStoryEntry()
    {
        if (storyPlaying || gachaActive) return;
        if (!storyEntryPanel)
        {
            var panel = CreateGachaSetWindow("Story Entry", LiveSelectPannel.transform.parent, () => { if (storyPlaying) CloseStoryPlayback(); else storyEntryPanel.SetActive(false); });
            storyEntryPanel = panel.gameObject;
            var original = (RectTransform)LiveSelectPannel.transform;
            panel.sizeDelta = original.sizeDelta;
            panel.anchoredPosition = original.anchoredPosition;
            SetGachaSetLabel(panel.Find("Title_BG"), UiLocalization.T("Story Playback"));
            storyEntryTitle = GachaSetText("", panel, 24);
            PlaceGachaSetItem(storyEntryTitle.rectTransform, 24, 58, panel.rect.width - 48, 48);
            storyEntryTitle.alignment = TextAnchor.MiddleLeft;
            storyEntryOptions = new GameObject("Story Options", typeof(RectTransform)).GetComponent<RectTransform>();
            storyEntryOptions.SetParent(panel, false);
            PlaceGachaSetItem(storyEntryOptions, 24, 138, panel.rect.width - 48, panel.rect.height - 310);
            storyShortToggle = Instantiate(LiveSelectPannel.transform.Find("StageToggle").GetComponent<Toggle>(), panel);
            storyShortToggle.name = "Story Short Version";
            storyShortToggle.group = null;
            storyShortToggle.onValueChanged = new Toggle.ToggleEvent();
            SetGachaSetLabel(storyShortToggle.transform, UiLocalization.T("Short Version"));
            PlaceGachaSetItem((RectTransform)storyShortToggle.transform, 24, 112, 220, 32);
            var check = storyShortToggle.targetGraphic.rectTransform;
            check.anchorMin = check.anchorMax = check.pivot = new Vector2(0, .5f);
            check.anchoredPosition = Vector2.zero;
            check.sizeDelta = new Vector2(32, 32);
            var shortLabel = storyShortToggle.transform.Find("Label").GetComponent<Text>();
            shortLabel.alignment = TextAnchor.MiddleLeft;
            shortLabel.rectTransform.anchorMin = Vector2.zero;
            shortLabel.rectTransform.anchorMax = Vector2.one;
            shortLabel.rectTransform.offsetMin = new Vector2(44, 0);
            shortLabel.rectTransform.offsetMax = Vector2.zero;
            storyShortToggle.onValueChanged.AddListener(value =>
            {
                UpdateStoryEntryKey(value);
                RefreshStoryConditions();
            });
            storyAutoToggle = Instantiate(storyShortToggle, panel);
            storyAutoToggle.name = "Story Auto Play";
            storyAutoToggle.onValueChanged = new Toggle.ToggleEvent();
            SetGachaSetLabel(storyAutoToggle.transform, UiLocalization.T("Auto play"));
            PlaceGachaSetItem((RectTransform)storyAutoToggle.transform, 264, 112, 240, 32);
            storyAutoToggle.SetIsOnWithoutNotify(false);
            storyContinuousButton = CreateGachaSetButton("Story Continuous Play", panel, OpenStoryRoute);
            SetGachaSetLabel(storyContinuousButton.transform, UiLocalization.T("Continuous play"));
            storyEntryStatus = GachaSetText("", panel, 18);
            storyEntryStatus.alignment = TextAnchor.MiddleLeft;
            PlaceGachaSetItem(storyEntryStatus.rectTransform, 24, panel.rect.height - 156, panel.rect.width - 48, 72);
            storyEntryPlay = CreateGachaSetButton("Play", panel, StartStoryEntry);
            PlaceGachaSetItem((RectTransform)storyEntryPlay.transform, panel.rect.width / 2 - 110, panel.rect.height - 72, 220, 48);
        }
        storyAutoToggle.interactable = true;
        storyEntryOwner = storyHomeCategory == null ? storyCharacterOwner : 0;
        storyAutoToggle.gameObject.SetActive(storySelectedEntry.Training == null);
        bool allowContinuous = !storySelectedEntry.ScenarioSupport && !storySelectedEntry.Commercial && storySelectedEntry.Training == null;
        storyContinuousButton.gameObject.SetActive(allowContinuous);
        var window = (RectTransform)storyEntryPanel.transform;
        PlaceGachaSetItem((RectTransform)storyEntryPlay.transform, window.rect.width / 2 - (allowContinuous ? 234 : 110), window.rect.height - 72, 220, 48);
        PlaceGachaSetItem((RectTransform)storyContinuousButton.transform, window.rect.width / 2 + 14, window.rect.height - 72, 220, 48);
        storyContinuousButton.interactable = true;
        CloseStoryActorPicker();
        storyHomeActor = 0;
        ApplyStoryCast(StoryListCast);
        storyCardPicks.Clear();
        storyEntryTitle.text = StoryListTitle(storySelectedEntry);
        bool normal = storySelectedEntry.StoryType == 1 && FindStoryResource(storySelectedEntry.Key) != null;
        bool shortAvailable = FindStoryResource(storySelectedEntry.ShortKey) != null;
        storyShortToggle.gameObject.SetActive(shortAvailable);
        storyShortToggle.interactable = normal && shortAvailable;
        storyShortToggle.SetIsOnWithoutNotify(!normal && shortAvailable);
        UpdateStoryEntryKey(!normal && shortAvailable);
        storyEntryPanel.SetActive(true);
        storyEntryPanel.transform.SetAsLastSibling();
        storyOrientation = 0;
        storyEntryConditions = null;
        RefreshStoryConditions();
    }

    private Dictionary<string, string> storyResourcePaths;
    private string FindStoryResource(string key) => key != null && storyResourcePaths.TryGetValue(key, out string path) ? path : null;

    private void UpdateStoryEntryKey(bool shortened) => storySelectedKey = shortened ? storySelectedEntry.ShortKey : storySelectedEntry.Key;

    // A forced jump can play another episode, but never makes its slots part of this selector.
    private static IEnumerable<UmaDatabaseController.StoryMenuEntry> StoryEpisodeParts(UmaDatabaseController.StoryMenuEntry first)
    {
        foreach (var part in StoryRoute(first, false, null))
        {
            if (part.SourceRow != first.SourceRow) yield break;
            yield return part;
        }
    }

    private string StoryPartLabel(UmaDatabaseController.StoryMenuEntry part, int script, bool first)
    {
        if (part.Category == "Valentine’s Day")
            return first ? UiLocalization.T("From start · Gift and dialogue")
                : UiLocalization.T("Part 2 · Dialogue");
        string label = part.StoryType switch
        {
            1 => string.Format(UiLocalization.T("Story {0}"), script),
            2 or 6 => UiLocalization.T("Live performance") + " · " + StoryLocalizedTitle("live:" + part.ResourceMusicId, part.LiveJapaneseTitle),
            3 => UiLocalization.T("Race story"),
            5 when first => UiLocalization.T("Opening movie"),
            _ => UiLocalization.T("Movie")
        };
        string start = first ? UiLocalization.T("From start")
            : string.Format(UiLocalization.T("Part {0}"), part.SourceSlot);
        return start + " · " + label;
    }

    private void RefreshStoryConditions()
    {
        var previousConditions = storyEntryConditions?.Inputs.ToDictionary(input => input.Story, input => input.Value);
        foreach (var control in storyConditionControls) { control.SetActive(false); Destroy(control); }
        storyConditionControls.Clear();
        if (trainingCast != null)
        {
            trainingCast.Root.gameObject.SetActive(false);
            trainingCast.Overdrive.gameObject.SetActive(false);
        }
        if (movieCast != null) movieCast.Root.gameObject.SetActive(false);
        if (storySelectedEntry.Training != null)
        {
            storyHomeSetting = null;
            storyPlan = null;
            storyOrientation = 1;
            AddTrainingOptions(storySelectedEntry.Training);
            return;
        }
        storyPrerequisites = storyPrerequisites ?? JObject.Parse(Resources.Load<TextAsset>("Story/entry-prerequisites").text);
        storyEntryConditions = new StoryEntryConditions(storyPrerequisites, storySelectedEntry.StoryId, Config.Instance.TrainerGender == TrainerSex.Female);
        if (previousConditions != null)
            foreach (var input in storyEntryConditions.Inputs)
                if (previousConditions.TryGetValue(input.Story, out int selected) && input.Values.Contains(selected)) input.Value = selected;
        var parts = StoryEpisodeParts(storyEpisodeStart).ToList();
        float width = storyEntryOptions.rect.width;
        if (parts.Count > 1)
        {
            width = (width - 16) * .5f;
            var label = GachaSetText(UiLocalization.T("Start from"), storyEntryOptions, 18);
            label.alignment = TextAnchor.MiddleLeft;
            PlaceGachaSetItem(label.rectTransform, width + 16, 0, width, 38);
            int script = 0;
            var choice = CreateGachaSetChoice(storyEntryOptions, parts.Select((part, index) =>
                StoryPartLabel(part, part.StoryType == 1 ? ++script : script, index == 0)).ToArray());
            choice.name = "Story Start Part";
            PlaceGachaSetItem((RectTransform)choice.transform, width + 16, 40, width, 46);
            choice.SetValueWithoutNotify(parts.IndexOf(storySelectedEntry));
            choice.onValueChanged.AddListener(index =>
            {
                storySelectedEntry = parts[index];
                UpdateStoryEntryKey(false);
                storyEntryConditions = null;
                RefreshStoryConditions();
            });
            storyConditionControls.Add(label.gameObject);
            storyConditionControls.Add(choice.gameObject);
        }
        if (storySelectedEntry.Commercial)
        {
            width = (width - 16) * .5f;
            var cast = movieCast ??= CreateStoryCast(storyEntryOptions, width);
            cast.Root.anchoredPosition = new Vector2(width + 16, -(86 - cast.Root.rect.height) * .5f);
            cast.Root.gameObject.SetActive(true);
            RefreshCast(cast);
        }
        var directionLabel = GachaSetText(UiLocalization.T("Orientation"), storyEntryOptions, 18);
        directionLabel.alignment = TextAnchor.MiddleLeft;
        PlaceGachaSetItem(directionLabel.rectTransform, 0, 0, width, 38);
        storyOrientationDropdown = CreateGachaSetChoice(storyEntryOptions, new[] {
            UiLocalization.T("Original orientation"), UiLocalization.T("Portrait"), UiLocalization.T("Landscape") });
        storyOrientationDropdown.name = "Story Orientation";
        if (storySelectedEntry.Bloom != null || storySelectedEntry.Commercial)
        {
            // Both the CutIn and its Flash overlays have a fixed portrait composition.
            storyOrientation = 1;
            storyOrientationDropdown.interactable = false;
        }
        PlaceGachaSetItem((RectTransform)storyOrientationDropdown.transform, 0, 40, width, 46);
        storyOrientationDropdown.SetValueWithoutNotify(storyOrientation);
        storyOrientationDropdown.onValueChanged.AddListener(value => storyOrientation = value);
        storyConditionControls.Add(directionLabel.gameObject); storyConditionControls.Add(storyOrientationDropdown.gameObject);
        float y = 100;
        var route = StoryRoute(storySelectedEntry, false, null).ToList();
        storyPlan = new StoryRoutePlan(route, false, storyPrerequisites, storyEntryConditions, storySelectedEntry,
            ScenarioEntry ? storyTrainee : 0);
        storyEntryTitle.text = StoryListTitle(storySelectedEntry);
        storyHomeSetting = null;
        if (storySelectedEntry.HomeCameraPosition > 0)
            y = AddHomeHallOptions(y);
        y = AddStoryCharacterControls(route, y);
        if (storySelectedEntry.Commercial) AddCommercialOptions(storyEntryOptions, y, storyConditionControls);
        var dynamicEntries = route
            .Where(entry => entry.StoryType == 6 && entry.ScenarioLiveAfter == null);
        foreach (var dynamicEntry in dynamicEntries.GroupBy(entry => entry.ResourceMusicId).Select(group => group.First()))
        {
            var select = CreateGachaSetButton("Characters", storyEntryOptions, () => BeginStoryLiveSelection(dynamicEntry));
            SetGachaSetLabel(select.transform, UiLocalization.T("Live cast") + " · " +
                StoryLocalizedTitle("live:" + dynamicEntry.ResourceMusicId, dynamicEntry.LiveJapaneseTitle));
            PlaceGachaSetItem((RectTransform)select.transform, 0, y, storyEntryOptions.rect.width, 46);
            storyConditionControls.Add(select.gameObject);
            y += 62;
        }
        foreach (var input in storyEntryConditions.Inputs)
        {
            var prior = storyCatalog.FirstOrDefault(entry => entry.Key == "storytimeline_" + input.Story.ToString("D9"));
            var label = GachaSetText((input.Result ? UiLocalization.T("Prior result") :
                UiLocalization.T("Prior choice")) + " · " +
                (prior == null ? input.Story.ToString() : StoryTitle(prior)), storyEntryOptions, 18);
            label.alignment = TextAnchor.MiddleLeft;
            PlaceGachaSetItem(label.rectTransform, 0, y, storyEntryOptions.rect.width, 42);
            var choice = CreateGachaSetChoice(storyEntryOptions, input.Labels);
            choice.name = (input.Result ? "Prior Result " : "Prior Choice ") + input.Story;
            PlaceGachaSetItem((RectTransform)choice.transform, 0, y + 44, storyEntryOptions.rect.width, 46);
            choice.SetValueWithoutNotify(Array.IndexOf(input.Values, input.Value));
            choice.onValueChanged.AddListener(value => {
                input.Value = input.Values[value];
                storyPlan.Choices.History[input.Story] = input.Value;
                storyPlan.Refresh();
                RefreshStoryEntryAvailability();
            });
            storyConditionControls.Add(label.gameObject); storyConditionControls.Add(choice.gameObject);
            y += 100;
        }
        RefreshStoryEntryAvailability();
    }

    private void RefreshStoryEntryAvailability()
    {
        if (storySelectedEntry.Training != null)
        {
            RefreshTrainingCast();
            return;
        }
        storyEntryConditions.Refresh();
        var start = storyPlan.Steps[0].Selected ?? storySelectedEntry;
        string key = RouteKey(start);
        bool timelineResources = start.StoryType == 1 && FindStoryResource(key) != null && FindStoryResource(key + "_resources") != null;
        if (start.Gift != null) timelineResources &= Main.AbList.ContainsKey(start.Gift.CutPath);
        bool liveResource = (start.StoryType == 2 || start.StoryType == 6) &&
            start.ResourceMusicId > 0 && Main.Lives.Any(live => live.MusicId == start.ResourceMusicId);
        bool movieResource = storySelectedEntry.StoryType == 5 && !string.IsNullOrEmpty(storySelectedEntry.ResourcePath) &&
            Main.AbList.ContainsKey(storySelectedEntry.ResourcePath);
        bool raceResource = storySelectedEntry.StoryType == 3 && !string.IsNullOrEmpty(storySelectedEntry.ResourcePath) &&
            Main.AbList.ContainsKey(storySelectedEntry.ResourcePath);
        bool bloomResource = start.Bloom != null && Main.AbList.ContainsKey(TalentBloom.Opening)
            && Main.AbList.ContainsKey(start.Bloom.Skill);
        bool commercial = start.Commercial && CommercialAvailable();
        bool resources = commercial || bloomResource || timelineResources || liveResource || movieResource || raceResource;
        bool supported = start.Bloom != null || storySelectedEntry.StoryType == 1 || storySelectedEntry.StoryType == 2 || storySelectedEntry.StoryType == 3 ||
            storySelectedEntry.StoryType == 5 || storySelectedEntry.StoryType == 6;
        bool eligible = storyPlan.Steps[0].Selected != null;
        storyEntryPlay.interactable = resources && supported && eligible;
        storyEntryStatus.text = !supported ? UiLocalization.T("This story type is not available") : !resources ? UiLocalization.T("Story or resource list unavailable") :
            !eligible && storyEntryConditions.Unresolved ? UiLocalization.T("Prior choice mapping is unresolved") :
            !eligible ? UiLocalization.T("The selected history does not meet this episode's conditions") :
            string.Empty;
    }

    internal static IEnumerable<UmaDatabaseController.StoryMenuEntry> StoryRoute(
        UmaDatabaseController.StoryMenuEntry selected, bool continuous, List<UmaDatabaseController.StoryMenuEntry> visible)
    {
        if (selected.SourceRow == 0)
        {
            // Standalone movies and character galleries have no chapter graph.
            // Support events require a deck choice and have no fixed turn in the scenario.
            int index = continuous && visible != null && !selected.ScenarioSupport ? visible.IndexOf(selected) : -1;
            if (index < 0) yield return selected;
            else for (; index < visible.Count; ++index)
                if (visible[index] == selected || !visible[index].ScenarioGuide && !visible[index].ScenarioSupport && !visible[index].Commercial)
                    yield return visible[index];
            yield break;
        }
        var seen = new HashSet<UmaDatabaseController.StoryMenuEntry>();
        for (var part = selected; part != null; part = part.NextPart)
        {
            if (!seen.Add(part)) throw new InvalidDataException("Cyclic Story episode link: " + part.Key);
            yield return part;
            if (!continuous && !part.ForceNextEpisode && part.NextPart?.SourceRow != part.SourceRow)
                yield break;
        }
    }

    private void StartStoryEntry()
    {
        if (storyPlaying || gachaActive || storySequenceReleasing || UmaAssetManager.LoadCoroutine != null || storyRoutePanel) return;
        RefreshStoryEntryAvailability();
        if (!storyEntryPlay.interactable) return;
        storyPlaybackKey = storySelectedKey;
        storyPlaying = true;
        storyReady = false;
        storyListenerVolume = AudioListener.volume;
        storyPreviousLiveTime = LiveTime;
        storyRetainedReferences = UmaAssetManager.CaptureReferenceCounts();
        storyLoadDone = 0; storyLoadTotal = 1;
        storyWork.Push(PrepareStoryPlayback());
        storyEntryPlay.interactable = false;
        storyShortToggle.interactable = false;
        storyAutoToggle.interactable = false;
        storyContinuousButton.interactable = false;
        foreach (var control in storyConditionControls) { var choice = control.GetComponent<Dropdown>(); if (choice) choice.interactable = false; }
    }

    private IEnumerator PrepareStoryPlayback()
    {
        var loading = UmaSceneController.instance;
        storyLoading = true;
        storyProgressCanvas = loading.LoadingProgressPanel.GetComponentInParent<Canvas>();
        storyProgressOrder = storyProgressCanvas.sortingOrder;
        storyProgressCanvas.sortingOrder = 601;
        yield return loading.ShowLoadingScreen();
        storyEntryPanel.SetActive(false);
        CaptureStoryPreview();
        storySequenceEntries.Clear();
        if (storySelectedEntry.Training != null) storySequenceEntries.Add(storySelectedEntry);
        else storySequenceEntries.AddRange(storyPlan.Playlist);
        storyPlaylistIndex = 0;
        var start = storySequenceEntries[0];
        storyActivePart = new PreparedStoryPart { Entry = start, Key = RouteKey(start) };
        yield return WarmStoryPart(storyActivePart);
        yield return InitializeStoryPart(storyActivePart);
        BeginStoryNextPreload();
        yield return null;
        loading.LoadingProgressChange(1, 1);
        yield return loading.HideLoadingScreen();
        storyLoading = false;
        storyProgressCanvas.sortingOrder = storyProgressOrder;
        PlayStoryPart(storyActivePart);
        storyReady = true;
    }

    private CutInPlaybackBar storyControls;
    private PlaybackSettings storySettings;
    private FreeCam storyObserver;
    private float storySeek = -1f;

    private void CreateStoryControls(PreparedStoryPart part)
    {
        storyControls = new CutInPlaybackBar(part.CutIn != null || part.Bloom != null ? "CutIn" : "Story", 491, value => storySeek = value);
        if (part.RaceView != null)
            storySettings = new PlaybackSettings(storyControls.Bar, part.RaceView.SetSubtitles, SetStoryCamera, ResetStoryCamera);
        else if (part.Bloom != null)
            storySettings = new PlaybackSettings(storyControls.Bar, part.Bloom.SetSubtitles, SetStoryCamera, ResetStoryCamera);
        else if (part.Entry.Training != null && part.CutIn != null)
            storySettings = new PlaybackSettings(storyControls.Bar, null, SetStoryCamera, ResetStoryCamera);
    }

    private void SetStoryCamera(bool enabled)
    {
        var race = storyActivePart?.RaceView;
        var bloom = storyActivePart?.Bloom;
        var cutIn = storyActivePart?.CutIn;
        if (!storyReady || storySettings == null || enabled == (bool)storyObserver) return;
        if (!enabled)
        {
            storyObserver.enabled = false;
            Destroy(storyObserver.gameObject);
            storyObserver = null;
        }
        else
        {
            storyObserver = FreeCam.CreateObserver(bloom?.Root ?? cutIn?.Root,
                () => storyReady && Application.isFocused && !storyControls.Control.IsDragging && !storySettings.ContainsPointer &&
                    !RectTransformUtility.RectangleContainsScreenPoint(storyControls.Bar, Input.mousePosition),
                race != null ? race.IsPresentationCamera : null);
        }
        if (enabled) ResetStoryCamera();
        else if (cutIn != null)
            cutIn.SetFreeCamera(null, 0f, SetCutInViewport(storyViewport, storyTexture, ref storyActivePart.FreeTexture, false));
        if (bloom != null)
            bloom.SetFreeCamera(storyObserver, SetCutInViewport(storyViewport, storyTexture, ref storyActivePart.FreeTexture, enabled));
        storySettings.SetCamera(enabled);
        if (UnityEngine.EventSystems.EventSystem.current)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
    }

    private void ResetStoryCamera()
    {
        if (!storyObserver) return;
        if (storyActivePart.Bloom != null) storyActivePart.Bloom.ResetFreeCamera(storyObserver);
        else if (storyActivePart.CutIn != null)
        {
            var shot = storyActivePart.CutIn.CurrentShot;
            storyObserver.ResetTo(shot);
            storyActivePart.CutIn.SetFreeCamera(storyObserver.transform, shot.fieldOfView,
                SetCutInViewport(storyViewport, storyTexture, ref storyActivePart.FreeTexture, true));
        }
        else storyObserver.ResetTo(storyActivePart.RaceView.CurrentShot);
    }

    private void UpdateStoryControls()
    {
        if (Input.GetKeyDown(KeyCode.Space)) storyControls.Control.TogglePause();
#if !UNITY_ANDROID || UNITY_EDITOR
        if (storySettings != null && Input.GetKeyDown(KeyCode.C)) SetStoryCamera(!storyObserver);
        if (storyObserver && Input.GetKeyDown(KeyCode.Home)) ResetStoryCamera();
#endif
        if (storyControls.Control.is_Outed)
        {
            storyControls.Control.is_Outed = false;
            if (UnityEngine.EventSystems.EventSystem.current)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        }
        var race = storyActivePart.Race;
        var movie = storyActivePart.Movie;
        var cutIn = storyActivePart.CutIn;
        var bloom = storyActivePart.Bloom;
        if (cutIn != null || bloom != null)
        {
            // Consume the requested time together with the other CutIn inputs.
            storyControls.Refresh(cutIn?.Position ?? bloom.Position, cutIn?.Duration ?? bloom.Duration, storySettings, storySeek >= 0f);
            return;
        }
        float total = (float)(race != null ? race.Playback.Duration : movie.Duration);
        bool hold = storyControls.Held;
        if (race != null)
        {
            var clock = race.Playback;
            if (hold || storySeek >= 0f) clock.Pause();
            // Keep the last frame inspectable. Only advancing past it may
            // finish the part and hand its retained audio to the next Live.
            if (storySeek >= 0f)
                clock.Seek(Mathf.Min(storySeek * total, total - 1f / race.Performance.framePerSec));
            if (!hold && clock.State == StoryRacePlayback.PlaybackState.Paused) clock.Resume();
        }
        else
        {
            if (storySeek >= 0f) movie.Seek(storySeek * total);
            movie.SetPaused(hold);
        }
        storySeek = -1f;
        float current = race != null ? race.Playback.Time : Mathf.Max(0f, (float)movie.Position);
        storyControls.Refresh(current, total, storySettings);
    }

    private void CloseStoryControls()
    {
        if (storyObserver)
        {
            storyObserver.enabled = false;
            Destroy(storyObserver.gameObject);
        }
        storyObserver = null;
        storyControls?.Close();
        storyControls = null;
        storySettings = null;
        storySeek = -1f;
    }

    private void UpdateStoryPlayback()
    {
        if (storyActorPicker)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) CloseStoryActorPicker();
            return;
        }
        if (storySelectingLive)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) CompleteStoryLiveSelection(false);
            return;
        }
        if (storyRoutePanel)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) CloseStoryRoute(false);
            return;
        }
        bool liveOwnsInput = storyReady && storyActivePart?.Live != null;
        if (!liveOwnsInput && storySequenceChangeFrame != Time.frameCount && Input.GetKeyDown(KeyCode.Escape))
        {
            if (storyPlaying) CloseStoryPlayback();
            else if (storyEntryPanel) storyEntryPanel.SetActive(false);
            return;
        }
        if (!storyPlaying) return;
        try
        {
            AdvanceStoryKeptSound();
            if (!storyReady)
            {
                StepStoryWork(storyWork);
                if (storyWork.Count == 0 && !storyReady && storyActivePart == null && storyNextPart == null)
                { CloseStoryPlayback(); return; }
                if (storyLoading) UmaSceneController.instance.LoadingProgressChange(storyLoadDone, storyLoadTotal);
                return;
            }
            AdvanceActiveStory(Time.unscaledDeltaTime);
            AdvanceStoryNextPreload();
            if (storyActivePart.Finished)
            {
                storyReady = false;
                storyWork.Push(AdvanceStoryPlaylist());
            }
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            CloseStoryPlayback();
            ShowMessage(error.Message, UIMessageType.Error);
        }
    }

    internal static bool StoryOriginalLandscape(UmaDatabaseController.StoryMenuEntry entry, StoryTimelineData timeline)
    {
        // Episode and character stories share a timeline for both orientations.
        // A vertical wipe only describes that effect, not the entire episode.
        if (entry.Category == "Valentine’s Day") return false;
        if (entry.SourceRow > 0 || entry.Category == "Character Story") return true;
        if (StoryTimelineView.TrainingCuts(timeline).Any(key => key.IsStoryLandScapeCutt ||
            key.CutInContextList?.Any(context => context.IsStoryLandScapeCutt) == true)) return true;
        var wipes = timeline.BlockList.Where(block => block.WipeTrack?.Enable == true)
            .SelectMany(block => block.WipeTrack.ClipList.OfType<StoryTimelineWipeClipData>());
        return wipes.Any(key => key && key.IsEnableClip && !key.IsVertical);
    }

    private void CreateStorySurface(bool landscape, Transform parent = null)
    {
        // Standalone cuts share Gacha's display. Embedded cuts keep the dialogue canvas aspect.
        var renderSize = parent ? CutInRenderSize() : landscape
            ? new Vector2Int(GachaHeight, GachaWidth) : new Vector2Int(GachaWidth, GachaHeight);
        var root = new GameObject("Story presentation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(parent ? parent : storySession.Root, false);
        storyPresentationCanvas = root.GetComponent<Canvas>();
        storyPresentationCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Authored child UI canvases include negative orders, as in the existing view.
        storyPresentationCanvas.sortingOrder = -1000;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = renderSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        storyMarginCamera = new GameObject("Story presentation camera", typeof(Camera)).GetComponent<Camera>();
        storyMarginCamera.transform.SetParent(root.transform, false);
        storyMarginCamera.clearFlags = CameraClearFlags.SolidColor;
        storyMarginCamera.backgroundColor = Color.black;
        storyMarginCamera.cullingMask = 0;
        storyMarginCamera.depth = parent ? -1 : storySession.Scene.Camera.depth - 1;

        var backdrop = new GameObject("Black margins", typeof(RectTransform), typeof(Image));
        backdrop.transform.SetParent(root.transform, false);
        var backdropRect = (RectTransform)backdrop.transform;
        backdropRect.anchorMin = Vector2.zero;
        backdropRect.anchorMax = Vector2.one;
        backdropRect.offsetMin = backdropRect.offsetMax = Vector2.zero;
        backdrop.GetComponent<Image>().color = Color.black;
        backdrop.GetComponent<Image>().raycastTarget = false;

        var surface = new GameObject("Story viewport", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        surface.transform.SetParent(backdrop.transform, false);
        storyViewport = surface.GetComponent<RawImage>();
        storyPresentation = new Material(Resources.Load<Shader>("GachaPresentation"));
        storyViewport.material = storyPresentation;
        storyViewport.raycastTarget = false;
        var fitter = surface.GetComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = (float)renderSize.x / renderSize.y;
        storyTexture = new RenderTexture(renderSize.x, renderSize.y, 24) { name = "Story playback" };
        storyTexture.Create();
        storyViewport.texture = storyTexture;
        if (parent) return;
        storySession.Scene.Camera.rect = new Rect(0, 0, 1, 1);
        storySession.Scene.Camera.targetTexture = storyTexture;
    }

    private void CloseStoryPlayback()
    {
        if (!storyPlaying && storyActivePart == null && storyNextPart == null && storyWork.Count == 0 && storyNextWork.Count == 0) return;
        storyPlaying = storyReady = false;
#if UNITY_ANDROID && !UNITY_EDITOR
        RestoreCutInOrientation();
#endif
        CloseStoryControls();
        ReleaseStoryKeptSound();
        valentineMusic?.Dispose();
        valentineMusic = null;
        if (storyProgressCanvas) storyProgressCanvas.sortingOrder = storyProgressOrder;
        storyProgressCanvas = null;
        if (storyLoading && UmaSceneController.instance) UmaSceneController.instance.ClearLoadingScreen();
        storyLoading = false;
        while (storyWork.Count > 0) (storyWork.Pop() as IDisposable)?.Dispose();
        while (storyNextWork.Count > 0) (storyNextWork.Pop() as IDisposable)?.Dispose();
        if (storyTransitionCanvas) Destroy(storyTransitionCanvas.gameObject);
        storyTransitionCanvas = null; storyTransitionImage = null;
        var active = storyActivePart; var next = storyNextPart;
        storyActivePart = storyNextPart = null;
        storySequenceEntries.Clear();
        storyNextReady = false; storyNextError = null;
        storyPlaylistIndex = 0;
        storySession = null; storyView = null;
        storyMarginCamera = null; storyPresentationCanvas = null; storyViewport = null;
        storyPresentation = null; storyTexture = null;
        if (!storySequenceReleasing)
        {
            storySequenceReleasing = true;
            if (UmaSceneController.instance)
                UmaSceneController.instance.StartCoroutine(ReleaseStorySequence(active, next));
            else
            {
                // During shutdown the persistent coroutine host may already be gone.
                next?.Dispose();
                active?.Dispose();
                AudioListener.volume = storyListenerVolume;
                storySequenceReleasing = false;
            }
        }
    }

    private void RestoreStoryPreview()
    {
        LiveTime = storyPreviousLiveTime;
        foreach (var pair in storyPreviewRenderers) if (pair.Key) pair.Key.enabled = pair.Value;
        storyPreviewRenderers.Clear();
        foreach (var pair in storyCanvases) if (pair.Key) pair.Key.enabled = pair.Value;
        foreach (var pair in storyCameras) if (pair.Key) pair.Key.enabled = pair.Value;
        foreach (var pair in storyOrbitStates) if (pair.Key) pair.Key.enabled = pair.Value;
        foreach (var source in storyPausedAudio) if (source) source.UnPause();
        storyCanvases.Clear(); storyCameras.Clear(); storyOrbitStates.Clear(); storyPausedAudio.Clear();
        if (storyEntryPanel) storyEntryPanel.SetActive(false);
    }

    private void BeginStoryLiveSelection(UmaDatabaseController.StoryMenuEntry entry)
    {
        storySelectingMusic = entry.ResourceMusicId;
        var live = Main.Lives.Single(value => value.MusicId == storySelectingMusic);
        ShowLiveSelectPanel(live, false);
        if (storyLiveSelections.TryGetValue(storySelectingMusic, out var values))
        {
            var slots = LiveSelectList.content.GetComponentsInChildren<LiveCharacterSelect>();
            for (int i = 0; i < slots.Length && i < values.Count; i++) SetRecommendedSlot(slots[i], values[i]);
        }
        storySelectingLive = true;
        if (storyRoutePanel) storyRoutePanel.gameObject.SetActive(false);
        storyEntryPanel.SetActive(false);
        LiveSelectPannel.transform.SetAsLastSibling();
    }

    private void CompleteStoryLiveSelection(bool apply)
    {
        if (apply)
            storyLiveSelections[storySelectingMusic] = LiveCharacterLoadData.CaptureAll(
                LiveSelectList.content.GetComponentsInChildren<LiveCharacterSelect>());
        storySelectingLive = false;
        CurrentSeletChara = null;
        SelectCharacterPannel.SetActive(false);
        LiveSelectPannel.SetActive(false);
        if (storyRoutePanel)
        {
            storyRoutePanel.gameObject.SetActive(true);
            storyRoutePanel.SetAsLastSibling();
            return;
        }
        storyEntryPanel.SetActive(true);
        storyEntryPanel.transform.SetAsLastSibling();
    }
}
