using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using StoryEntry = UmaDatabaseController.StoryMenuEntry;
using UnityEngine;
using UnityEngine.UI;

public partial class UmaViewerUI
{
    private GameObject storyPanel;
    private Button[] storyTabs;
    private ScrollRect storyCategories, storyList;
    private PageManager storyPageCtrl;
    private GameObject storyIllustratedPrefab;
    private Dropdown storyCharacterFilter, storyScenarioFilter;
    private float storyFilterHeight, storyFilterListHeight, storyFilterRowHeight, storyFilterContentHeight;
    private Color storyFilterTextColor;
    private float storyCaptionRight, storyItemRight;
    private List<List<StoryEntry>> storyGroups;
    private StoryEntry storySelectedEntry, storyEpisodeStart;
    private string storySelectedKey;
    private readonly Dictionary<StoryEntry, (int Number, string Suffix)> storyChapters = new Dictionary<StoryEntry, (int, string)>();
    private Vector2 storyListTop;
    private List<StoryEntry> storyCategoryEntries;
    private List<string> storyAvailableCategories;
    private string storyHomeCategory, storyCharacterFilterKey = "Home Talk";
    private readonly Dictionary<string, Sprite> storyIcons = new Dictionary<string, Sprite>();
    private List<StoryEntry> storyCatalog, storyVisibleEntries;
    private ILookup<int, StoryEntry> storyByCharacter;
    private Cute.UI.AtlasReference storyHomeIcons, storyCommonIcons, storyHeartIcons;
    private Dictionary<int, CharaEntry> storyCharacters;
    private Dictionary<int, string> storyTrainees, storyEnglishNames;
    private Dictionary<string, string[]> storyTitles;
    private readonly string[] storyHomeCategories = { "Main Story", "Extra Story", "Training Scenario", TrainingBranch.Category };
    private readonly string[] storyExtraCategories = { "Story Events", "Anniversary", "Story Movies", "Seasonal Events" };
    private readonly string[] storyCharacterCategories =
        { "Home Talk", "Own Birthday", "Others’ Birthdays", "Valentine’s Day", "Talent Bloom", "Character Story", "Character Card", "Support Card" };

    private static string StoryCategoryLabel(string category) => UiLocalization.T(category switch
    {
        TrainingBranch.Category => "Training",
        "Story Movies" => "Movies",
        _ => category
    });

    private void SetupStoryMenu()
    {
        var template = canvasScaler.GetComponentsInChildren<Button>(true)
            .FirstOrDefault(button => button.name == "Scenes");
        if (!template) return;

        var scenes = (RectTransform)TogglablePanels.First(panel => panel.name == "Scenes").transform;
        storyPanel = new GameObject("Story", typeof(RectTransform));
        var storyRect = (RectTransform)storyPanel.transform;
        storyRect.SetParent(scenes.parent, false);
        storyRect.anchorMin = scenes.anchorMin;
        storyRect.anchorMax = scenes.anchorMax;
        storyRect.pivot = scenes.pivot;
        storyRect.offsetMin = scenes.offsetMin;
        storyRect.offsetMax = scenes.offsetMax;
        storyPanel.SetActive(false);
        TogglablePanels.Add(storyPanel);

        var animations = TogglablePanels.First(panel => panel.name == "Animations").transform;
        var header = Instantiate(animations.Find("Type"), storyRect);
        header.name = "Type";
        var buttons = header.GetComponentsInChildren<Button>(true);
        storyTabs = buttons.Take(2).ToArray();
        for (int index = 0; index < buttons.Length; index++)
        {
            var button = buttons[index];
            button.onClick = new Button.ButtonClickedEvent();
            button.gameObject.SetActive(index < 2);
            if (index >= 2) continue;
            int tab = index;
            string label = index == 0 ? "Story Home" : "Characters";
            button.name = label;
            SetGachaSetLabel(button.transform, label);
            button.onClick.AddListener(() => ShowStoryTab(tab));
        }

        var lists = Instantiate(AnimationSetList.transform.parent, storyRect);
        lists.name = "Story Lists";
        lists.gameObject.SetActive(true);
        storyCategories = lists.Find("Animation Set List").GetComponent<ScrollRect>();
        storyList = lists.Find("Animation List").GetComponent<ScrollRect>();
        storyPageCtrl = lists.GetComponentInChildren<PageManager>(true);
        storyPageCtrl.ScrollRect = storyList;
        storyListTop = ((RectTransform)storyList.transform).offsetMax;
        storyCharacterFilter = CreateGachaSetChoice(lists, new string[0]);
        storyCharacterFilter.name = "Story Category";
        var filterRect = (RectTransform)storyCharacterFilter.transform;
        storyFilterHeight = filterRect.rect.height;
        var listRect = (RectTransform)storyList.transform;
        filterRect.anchorMin = filterRect.anchorMax = new Vector2(0, 1);
        filterRect.pivot = new Vector2(0, 1);
        filterRect.anchoredPosition = new Vector2(listRect.offsetMin.x, storyListTop.y);
        filterRect.sizeDelta = new Vector2(listRect.rect.width, storyFilterHeight);
        storyCharacterFilter.onValueChanged.AddListener(_ => ShowStoryCategory());
        storyCharacterFilter.gameObject.SetActive(false);
        storyScenarioFilter = CreateGachaSetChoice(lists, new string[0]);
        storyScenarioFilter.name = "Story Scenario";
        storyScenarioFilter.onValueChanged.AddListener(_ => ShowStoryGroup());
        scenarioCast = CreateStoryCast(lists, listRect.rect.width);
        supportCast = CreateStoryCast(lists, listRect.rect.width);
        storyScenarioFilter.gameObject.SetActive(false);
        storyFilterListHeight = storyCharacterFilter.template.rect.height;
        storyFilterTextColor = storyCharacterFilter.captionText.color;
        storyCaptionRight = storyCharacterFilter.captionText.rectTransform.offsetMax.x;
        storyItemRight = storyCharacterFilter.itemText.rectTransform.offsetMax.x;
        storyFilterRowHeight = ((RectTransform)storyCharacterFilter.itemText.transform.parent).rect.height;
        storyFilterContentHeight = storyCharacterFilter.template.GetComponent<ScrollRect>().content.rect.height;
        float iconSize = UmaContainerCostumePrefab.GetComponent<UmaUIContainer>().Image.rectTransform.rect.width;
        foreach (var dropdown in new[] { storyCharacterFilter, storyScenarioFilter })
        {
            dropdown.captionImage = CreateStoryFilterImage(dropdown.captionText, iconSize);
            dropdown.itemImage = CreateStoryFilterImage(dropdown.itemText, iconSize);
            dropdown.itemText.resizeTextForBestFit = true;
            dropdown.itemText.resizeTextMinSize = dropdown.captionText.resizeTextMinSize;
            dropdown.itemText.resizeTextMaxSize = dropdown.captionText.resizeTextMaxSize;
        }
        ClearStoryRows(storyCategories);
        ResetStoryList();

        var entry = Instantiate(template, template.transform.parent);
        entry.name = "Story";
        entry.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
        SetGachaSetLabel(entry.transform, "Story");
        entry.onClick = new Button.ButtonClickedEvent();
        entry.onClick.AddListener(() =>
        {
            if (gachaActive) return;
            if (!Main.IsInitialized)
            {
                ShowMessage(UiLocalization.T("Loading..."), UIMessageType.Warning);
                return;
            }
            ToggleUIPanel(storyPanel);
            if (!storyPanel.activeSelf || storyCatalog != null) return;
            try
            {
                LoadStoryCatalog();
                ShowStoryTab(0);
            }
            catch (Exception error)
            {
                storyCatalog = null;
                Debug.LogException(error);
                ShowMessage(UiLocalization.T("Could not load story catalog.") + " " + error.Message, UIMessageType.Error);
            }
        });
    }

    private void LoadStoryCatalog()
    {
        storyResourcePaths = Main.AbList.Keys
            .Where(path => path.StartsWith("story/data/", StringComparison.Ordinal) ||
                path.StartsWith("home/data/", StringComparison.Ordinal))
            .GroupBy(Path.GetFileName, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First());
        var resources = storyResourcePaths.Keys;
        var database = UmaDatabaseController.Instance;
        var entries = database.ReadStoryMenuEntries().Where(entry => entry.StoryType != 1 || resources.Contains(entry.Key) ||
            entry.ShortKey != null && resources.Contains(entry.ShortKey)).ToList();
        foreach (var entry in entries)
            if (entry.ShortKey != null && !resources.Contains(entry.ShortKey)) entry.ShortKey = null;
        storyTrainees = database.ReadStoryPlayableCharacters();
        storyEnglishNames = database.ReadStoryEnglishNames();
        storyCharacterInputs = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<int, int>>>(
            Resources.Load<TextAsset>("Story/character-inputs").text);
        storyCharacters = Main.Characters.Where(character => !character.IsMob).ToDictionary(character => character.Id);
        var titles = Resources.Load<TextAsset>("Localize/story-menu-titles");
        storyTitles = titles ? JsonConvert.DeserializeObject<Dictionary<string, string[]>>(titles.text) :
            new Dictionary<string, string[]>();
        var groups = Resources.Load<TextAsset>("Localize/story-menu-groups");
        if (groups)
            foreach (var group in JsonConvert.DeserializeObject<Dictionary<string, string[]>>(groups.text))
                storyTitles[group.Key] = group.Value;
        storyCatalog = entries;
        storyByCharacter = entries.SelectMany(entry => StoryOwners(entry), (entry, owner) => (entry, owner))
            .Where(pair => pair.owner > 0).ToLookup(pair => pair.owner, pair => pair.entry);
    }

    private static IEnumerable<int> StoryOwners(StoryEntry entry)
    {
        switch (entry.Category)
        {
            // gallery_chara_id identifies the birthday character, regardless of speaking order.
            case "Home Birthday Talk":
                return entry.TalkParticipants.Append(entry.CharacterId).Distinct();
            case "Support Card":
                return entry.SupportMembers;
            case "Home Talk":
            case "Talent Bloom":
            case "Valentine’s Day":
            case "Character Story":
            case "Character Card":
                return new[] { entry.CharacterId };
            default:
                return Array.Empty<int>();
        }
    }

    private List<List<StoryEntry>> GroupStoryScenarios(IEnumerable<StoryEntry> entries)
    {
        storyChapters.Clear();
        var scenarios = new List<List<StoryEntry>>();
        foreach (var scope in entries.OrderBy(entry => entry.ScenarioOrder).GroupBy(entry => entry.ScenarioId))
        {
            var rows = StoryScenarioChapters.Order(scope);
            var members = UmaDatabaseController.Instance.ScenarioMembers(scope.Key).ToHashSet();
            IndexScenarioCasts(rows, members);
            var branches = new StoryScenarioBranches(rows, routeCasts, members, storyTrainees.Keys.ToHashSet());
            var list = new List<StoryEntry>();
            int number = 0;
            foreach (var phase in rows.GroupBy(e => StoryScenarioChapters.Phase(e, branches)))
            {
                var first = phase.First();
                bool numbered = !first.ScenarioGuide && !StoryScenarioChapters.Extra(first) &&
                    !branches.CharacterEvents.ContainsKey(first);
                int chapter = numbered ? ++number : 0;
                foreach (var entry in phase)
                {
                    list.Add(entry);
                    storyChapters[entry] = (chapter, ScenarioVariant(entry, branches, phase));
                    int music = ScenarioLiveMusic(entry);
                    if (music == 0) continue;
                    void AddLive(int id)
                    {
                        string title = UmaDatabaseController.Instance.ReadLiveTitle(id);
                        if (string.IsNullOrEmpty(title)) return;
                        var live = new StoryEntry {
                            Category = entry.Category, ScenarioId = entry.ScenarioId, ScenarioLiveAfter = entry,
                            Key = $"scenario_live:{entry.StoryId}:{id}", StoryType = 6, ResourceId = id, ResourceMusicId = id,
                            JapaneseTitle = title, LiveJapaneseTitle = title, TitleKey = "live:" + id,
                            VariantGroup = entry.ScenarioId == 3 ? entry.StoryId : 0
                        };
                        string suffix = storyChapters[entry].Suffix;
                        if (string.IsNullOrEmpty(suffix) && phase.Count() > 1)
                            suffix = StoryLocalizedTitle(entry.Key, entry.JapaneseTitle) ?? entry.JapaneseTitle;
                        storyChapters[live] = (chapter, suffix);
                        list.Add(live);
                    }
                    AddLive(music);
                    if (music == 1036) AddLive(1029);
                }
            }
            // Preserve distinct scripts with the same localized label. Never infer
            // a playback exclusion from a title (some pairs are consecutive parts).
            foreach (var duplicate in list.GroupBy(e => StoryTitle(e)).Where(g => g.Count() > 1))
            {
                int i = 0;
                foreach (var e in duplicate)
                {
                    var chapter = storyChapters[e];
                    string tag = chapter.Number == 0 ? (++i).ToString() : ((char)('A' + i++)).ToString();
                    storyChapters[e] = (chapter.Number, string.IsNullOrEmpty(chapter.Suffix) ? tag : chapter.Suffix + " · " + tag);
                }
            }
            scenarios.Add(list);
        }
        return scenarios;
    }

    private string ScenarioVariant(StoryEntry e, StoryScenarioBranches branches, IEnumerable<StoryEntry> phase)
    {
        if (branches.Partners.TryGetValue(e, out int partner) && partner > 0) return StoryCharacterName(partner);
        if (branches.CharacterEvents.TryGetValue(e, out int actor)) return StoryCharacterName(actor);
        if (branches.Field.TryGetValue(e, out int rival))
            return string.Format(UiLocalization.T(phase.First() == e ? "{0} absent" : "{0} racing"), StoryCharacterName(rival));
        if (StoryScenarioChapters.Team(e) && routeCasts.TryGetValue(e.StoryId, out var team))
            return string.Join(UiLocalization.T(", "), team.Actors.Select(StoryCharacterName));
        if (branches.Outfits.TryGetValue(e, out int outfit)) return StoryCharacterName(outfit);
        if (phase.Any(v => v.ChapterGroup == e.ChapterGroup && branches.Outfits.ContainsKey(v)))
            return UiLocalization.T("Shared version");
        switch (e.StoryId)
        {
            case 400001035: case 400001036: case 400002022: case 400002027:
                return UiLocalization.T("Standard");
            case 400001045: case 400001046: case 400002042: case 400002044:
                return UiLocalization.T("Extended");
            case 400002043: case 400002045:
                return UiLocalization.T("Extended · Win");
            case 400002030: return UiLocalization.T("No title");
            case >= 400002031 and <= 400002035:
                // Team names use the original registration text from text_data 195.
                return UiLocalization.T(e.AwardTeam);
            case 400003231: return UiLocalization.T("With the walk home");
            case 400003202: return UiLocalization.T("Without the walk home");
            case 400006030: return UiLocalization.T("Win");
            case 400006031: return UiLocalization.T("Loss");
            case 400010024: return UiLocalization.T("Beat Almond Eye");
            case 400010025: return UiLocalization.T("Standard");
            case 400007013: case 400007017: return UiLocalization.T("Venue leader");
            case 400007014: return UiLocalization.T("Qualified");
            case 400007018: return UiLocalization.T("Rival leads");
            case 400010022: case 400010023: return e.RaceBefore?.Before is { } intro ? RaceVariant(intro) : "";
            case 400010105: case 400010107: case 400010113: case 400010202:
                return UiLocalization.T("Academy");
            case 400010106: case 400010108: return UiLocalization.T("Beach");
            case 400010114: case 400010203: return UiLocalization.T("Camp");
            case >= 400010115 and <= 400010122:
                return e.StoryId % 2 == 1 ? UiLocalization.T("Part 1") : UiLocalization.T("Part 2");
            case 400011027: return UiLocalization.T("Long");
            case 400011028: return UiLocalization.T("Short");
        }
        if (e.ScenarioId == 11 && e.VariantGroup != 0)
            return e.VariantGroup == e.StoryId ? UiLocalization.T("Great success") :
                UiLocalization.T("Success");
        string outcome = RaceVariant(e);
        if (e.RaceBefore?.Before is { } before && branches.Field.ContainsKey(before))
            return RaceVariant(before) + " · " + outcome;
        return outcome ?? "";
    }

    // JP single_mode_race_live (race result before the out-event), Grand Live
    // turn 72, and the scenario-specific post-event Live controllers.
    private static int ScenarioLiveMusic(StoryEntry entry) => entry.StoryId switch
    {
        _ when entry.ScenarioId == 3 && entry.GalleryFlag == 4 => 1036,
        400007022 or 400007023 => 1088,
        400008025 or 400008026 or 400008027 => 1092,
        400009028 or 400009029 => 1094,
        400011026 => 1154,
        400012021 => 1157,
        400014019 or 400014020 or 400014021 => 1181,
        400015026 => 1195,
        _ => entry.RaceAfter?.Music ?? 0
    };

    private void ShowStoryTab(int tab)
    {
        if (storyCatalog == null) return;
        for (int index = 0; index < storyTabs.Length; index++)
            storyTabs[index].interactable = index != tab;
        ClearStoryRows(storyCategories);
        ResetStoryList();
        storyCategoryEntries = null;
        storyHomeCategory = null;
        scenarioCast.Root.gameObject.SetActive(false);
        storyGroups = null;
        storyScenarioFilter.gameObject.SetActive(false);
        storyCharacterFilter.gameObject.SetActive(false);
        ((RectTransform)storyList.transform).offsetMax = storyListTop;
        if (tab == 0)
        {
            foreach (string category in storyHomeCategories)
            {
                var row = CreateStoryCategory(StoryCategoryLabel(category));
                row.Button.onClick.AddListener(() =>
                {
                    HighlightChildImage(storyCategories.content, row);
                    OpenStoryHomeCategory(category);
                });
            }
        }
        else
        {
            foreach (int owner in storyByCharacter.Select(group => group.Key).OrderBy(id => id))
            {
                var row = CreateStoryCategory(StoryCharacterLabel(owner));
                row.Id = owner.ToString();
                storyCharacters.TryGetValue(owner, out var character);
                row.Image.sprite = character?.Icon ? character.Icon : CharaIconDefault;
                row.Image.enabled = true;
                row.Button.onClick.AddListener(() =>
                {
                    HighlightChildImage(storyCategories.content, row);
                    OpenStoryCharacter(owner);
                });
            }
        }
        storyCategories.verticalNormalizedPosition = 1f;
        Canvas.ForceUpdateCanvases();
    }

    private string StoryCharacterName(int id)
    {
        if (!storyCharacters.TryGetValue(id, out var character)) return id.ToString();
        var name = character.GetName();
        // The offline English table also contains Chinese names.
        if (Config.Instance.Language == Language.En && (string.IsNullOrWhiteSpace(name) || name == character.Name ||
            name.Any(c => c >= '\u4e00' && c <= '\u9fff')))
            return storyEnglishNames.TryGetValue(id, out var english) ? english : character.Name;
        return string.IsNullOrWhiteSpace(name) ? character.Name : name;
    }

    private string StoryCharacterLabel(int id) =>
        storyCharacters.ContainsKey(id) ? $"{id} {StoryCharacterName(id)}" : id.ToString();

    private string StorySubcategory(StoryEntry entry) => entry.Category switch
    {
        "Home Birthday Talk" => entry.CharacterId == storyCharacterOwner ? "Own Birthday" : "Others’ Birthdays",
        "Extra Story" => entry.ExtraType == 2 ? "Seasonal Events" : "Anniversary",
        "Event Live" => "Story Movies",
        _ => entry.Category
    };

    private void OpenStoryHomeCategory(string category)
    {
        storyHomeCategory = category;
        if (category == "Extra Story")
        {
            storyCategoryEntries = storyCatalog.Where(entry => storyExtraCategories.Contains(StorySubcategory(entry))).ToList();
            SetStoryCategories(storyExtraCategories);
            return;
        }
        var entries = category == TrainingBranch.Category
            ? trainingEntries ??= UmaDatabaseController.Instance.ReadTrainingEntries(Main)
            : storyCatalog.Where(entry => entry.Category == category);
        storyGroups = category is "Training Scenario" or TrainingBranch.Category
            ? entries.OrderBy(entry => entry.ScenarioOrder).GroupBy(entry => entry.ScenarioId)
                .Select(group => group.ToList()).ToList()
            : entries.OrderBy(entry => entry.SortOrder).ThenBy(entry => entry.EpisodeIndex)
                .GroupBy(entry => entry.GroupId).Select(group => group.ToList()).ToList();
        SetStoryGroupOptions(storyCharacterFilter);
        ShowStoryGroup();
    }

    private void OpenStoryCharacter(int owner)
    {
        storyHomeCategory = null;
        storyCharacterOwner = owner;
        storyCategoryEntries = storyByCharacter[owner].ToList();
        SetStoryCategories(storyCharacterCategories);
    }

    private void SetStoryCategories(string[] categories)
    {
        var available = new HashSet<string>(storyCategoryEntries.Select(StorySubcategory));
        storyAvailableCategories = categories.Where(available.Contains).ToList();
        int selected = storyHomeCategory == null ? storyAvailableCategories.IndexOf(storyCharacterFilterKey) : 0;
        var options = storyAvailableCategories.Select(key =>
        {
            if (storyHomeCategory == null)
                return new Dropdown.OptionData(StoryCategoryLabel(key), StoryCharacterIcon(key));
            string category = key switch
            {
                "Story Events" => "event",
                "Anniversary" => "anniversary",
                "Story Movies" => "movie",
                "Seasonal Events" => "season",
                _ => null
            };
            return StoryFilterOption(StoryCategoryLabel(key), category == null ? null :
                $"story/extrastorythumb/categorytop/extra_story_{category}_category_top_thumb");
        }).ToList();
        SetStoryFilterOptions(storyCharacterFilter, options, Mathf.Max(0, selected));
        ShowStoryCategory();
    }

    private Sprite StoryCharacterIcon(string category)
    {
        Cute.UI.AtlasReference Atlas(ref Cute.UI.AtlasReference atlas, string name)
        {
            if (atlas) return atlas;
            string path = $"atlas/{name}/{name}";
            if (!Main.AbList.TryGetValue(path, out var entry) || !UmaViewerDownload.IsAssetCached(entry)) return null;
            try
            {
                // Release the bundle handles, retaining the native sprites with their atlas.
                using var resources = new Gallop.StoryTimelineResources();
                return atlas = resources.Load<Cute.UI.AtlasReference>(path);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Could not load story menu icons {path}: {error.Message}");
                return null;
            }
        }

        return category switch
        {
            "Home Talk" => Atlas(ref storyCommonIcons, "common")?.GetSprite("utx_ico_menu_09"),
            "Talent Bloom" => Atlas(ref storyCommonIcons, "common")?.GetSprite("utx_ico_strong_star_00"),
            "Valentine’s Day" => Atlas(ref storyHeartIcons, "story")?.GetSprite("utx_ico_streaming_tap_heart_00"),
            "Own Birthday" => Atlas(ref storyHomeIcons, "home")?.GetSprite("utx_ico_present_00"),
            "Others’ Birthdays" => Atlas(ref storyHomeIcons, "home")?.GetSprite("utx_ico_title_05"),
            "Character Story" => Atlas(ref storyCommonIcons, "common")?.GetSprite("utx_ico_menu_14"),
            "Character Card" => Atlas(ref storyHomeIcons, "home")?.GetSprite("utx_ico_home_umamusume_05"),
            "Support Card" => Atlas(ref storyHomeIcons, "home")?.GetSprite("utx_ico_home_umamusume_07"),
            _ => null
        };
    }

    private UmaUIContainer CreateStoryCategory(string label)
    {
        var row = Instantiate(UmaContainerPrefab, storyCategories.content).GetComponent<UmaUIContainer>();
        row.UseLocalizedText();
        row.Name = row.name = label;
        return row;
    }

    private string StoryListTitle(StoryEntry entry)
    {
        if (entry.SourceRow == 0 || entry.NextPart?.SourceRow != entry.SourceRow) return StoryTitle(entry);
        int count = StoryEpisodeParts(entry).Count();
        return StoryTitle(entry, true) + "  ·  " + string.Format(UiLocalization.T("{0} parts"), count);
    }

    private string StoryTitle(StoryEntry entry, bool episode = false)
    {
        if (entry.Training != null) return TrainingTitle(entry);
        if (entry.Commercial) return entry.JapaneseTitle;
        if (entry.Category is "Valentine’s Day" or "Talent Bloom")
            return (StoryLocalizedTitle("Character Card:" + entry.CardId, entry.JapaneseTitle) ?? entry.CardId.ToString()) +
                " " + StoryCharacterName(entry.CharacterId);
        if (entry.Category == "Home Birthday Talk")
        {
            string name = StoryCharacterName(entry.CharacterId);
            string birthday = string.Format(UiLocalization.T("{0}’s Birthday"), name);
            var guests = entry.TalkParticipants.Where(id => id != entry.CharacterId).Select(StoryCharacterName);
            return birthday + "  ·  " + string.Join(" / ", guests);
        }
        if (entry.HomeTriggerId > 0)
            return $"{StoryCategoryLabel(entry.Category)} {entry.DisplayOrder}  ·  " +
                string.Join(" / ", entry.TalkParticipants.Select(StoryCharacterName));
        string title = StoryLocalizedTitle(entry.TitleKey ?? entry.Key, entry.JapaneseTitle) ?? StoryCategoryLabel(entry.Category) + " " + entry.DisplayOrder;
        if (!episode && (entry.StoryType == 2 || entry.StoryType == 6))
        {
            string liveTitle = entry.LiveJapaneseTitle;
            if (!string.IsNullOrWhiteSpace(liveTitle))
                title = StoryLocalizedTitle("live:" + entry.ResourceMusicId, liveTitle) ?? liveTitle;
        }
        if (entry.ScenarioLiveAfter != null && entry.ScenarioId == 3)
            title += " · " + UiLocalization.T(entry.ResourceMusicId == 1029 ? "Special Version" : "Normal Version");
        if (entry.Category == "Story Movies")
            title = entry.ResourceId == 1 ? UiLocalization.T("Opening film") :
                entry.ResourceId == 2 ? UiLocalization.T("Ending") : title;
        if (!episode && entry.StoryType != 1)
            title += "  · " + (entry.StoryType == 2 || entry.StoryType == 6 ? UiLocalization.T("Live performance") :
                entry.StoryType == 3 ? UiLocalization.T("Race story") : UiLocalization.T("Movie"));
        if (entry.Category == "Training Scenario" && storyChapters.TryGetValue(entry, out var chapter))
        {
            if (entry.ScenarioGuide)
                return entry.JapaneseTitle == "チュートリアル" ? UiLocalization.T("Tutorial") :
                    UiLocalization.T("Tutorial") + "  " + title;
            string prefix = chapter.Number > 0 ? string.Format(UiLocalization.T("Chapter {0}"), chapter.Number) :
                StoryScenarioChapters.Extra(entry) ? UiLocalization.T("Other event") :
                UiLocalization.T("Character event");
            if (StoryScenarioBranches.Tagged(entry) && !string.IsNullOrEmpty(chapter.Suffix))
                title = title.Split('＜', '<')[0].TrimEnd();
            return prefix + "  " + title + (string.IsNullOrEmpty(chapter.Suffix) ? "" : " · " + chapter.Suffix);
        }
        if (entry.Category == "Main Story")
        {
            string episodeTitle = entry.EpisodeJapaneseTitle;
            if (string.IsNullOrWhiteSpace(episodeTitle)) return title;
            var number = Regex.Match(episodeTitle, @"^第(\d+)話(.*)$");
            if (number.Success)
                episodeTitle = string.Format(UiLocalization.T("Episode {0}"), number.Groups[1].Value) + number.Groups[2].Value;
            return episodeTitle + "  " + title;
        }
        return entry.EpisodeIndex > 0 ? string.Format(UiLocalization.T("Episode {0}"), entry.EpisodeIndex) + "  " + title : title;
    }

    private string StoryGroupTitle(UmaDatabaseController.StoryMenuEntry entry)
    {
        return entry.Category == "Story Movies" ? StoryCategoryLabel(entry.Category) : StoryLocalizedTitle(entry.Category + ":" + entry.GroupId, entry.GroupJapaneseTitle) ??
            StoryCategoryLabel(entry.Category) + " " + entry.GroupId;
    }

    private string StoryLocalizedTitle(string key, string japaneseTitle)
    {
        if (storyTitles.TryGetValue(key, out var titles))
        {
            int language = Config.Instance.Language == Language.Cn ? 1 : Config.Instance.Language == Language.En ? 2 : 0;
            string title = language < titles.Length ? titles[language] : null;
            if (string.IsNullOrWhiteSpace(title)) title = titles[0];
            if (!string.IsNullOrWhiteSpace(title)) return title.Replace("<username>", Config.Instance.TrainerName);
        }
        // A race/movie slot can share an episode title with a normal Story slot.
        // Reuse its existing translation without treating its resource ID as a Story ID.
        if (!string.IsNullOrWhiteSpace(japaneseTitle) && Config.Instance.Language != Language.Jp)
        {
            int language = Config.Instance.Language == Language.Cn ? 1 : 2;
            var match = storyTitles.Values.FirstOrDefault(value => value.Length > language && value[0] == japaneseTitle &&
                !string.IsNullOrWhiteSpace(value[language]));
            if (match != null) return match[language].Replace("<username>", Config.Instance.TrainerName);
        }
        return string.IsNullOrWhiteSpace(japaneseTitle) ? null : japaneseTitle.Replace("\\n", " ").Replace("\n", " ");
    }

    private static Image CreateStoryFilterImage(Text label, float size)
    {
        var image = new GameObject("Story Cover", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.gameObject.layer = label.gameObject.layer;
        image.raycastTarget = false;
        image.preserveAspect = true;
        var rect = image.rectTransform;
        rect.SetParent(label.transform.parent, false);
        rect.SetSiblingIndex(label.transform.GetSiblingIndex());
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 0.5f);
        rect.anchoredPosition = new Vector2(label.rectTransform.offsetMin.x, 0);
        rect.sizeDelta = new Vector2(size, size);
        return image;
    }

    private Dropdown.OptionData StoryFilterOption(string title, string path)
    {
        var icon = LoadStoryIcon(path);
        return new Dropdown.OptionData(title, icon == CharaIconDefault ? null : icon);
    }

    private void SetStoryGroupOptions(Dropdown dropdown)
    {
        var options = storyGroups.Select(group =>
        {
            var entry = group[0];
            if (entry.Category == "Character Card" || entry.Category == "Support Card")
            {
                string path = entry.CardId > 0 || entry.SupportCardId > 0
                    ? UmaDatabaseController.Instance.ReadStoryEventTitleIcon(entry, out _) : null;
                if (path != null && (!Main.AbList.TryGetValue(path, out var icon) || !UmaViewerDownload.IsAssetCached(icon))) path = null;
                var option = StoryFilterOption(StoryFilterLabel(entry), path);
                if (!option.image) option.image = StoryCharacterIcon(entry.Category);
                return option;
            }
            return StoryFilterOption(StoryFilterLabel(entry),
                entry.Category is "Training Scenario" or TrainingBranch.Category ? entry.ScenarioIconPath : entry.GroupIconPath);
        }).ToList();
        SetStoryFilterOptions(dropdown, options);
    }

    private void SetStoryFilterOptions(Dropdown dropdown, List<Dropdown.OptionData> options, int selected = 0)
    {
        bool icons = options.Any(option => option.image);
        bool banner = icons && storyHomeCategory == "Main Story";
        bool cover = icons && storyHomeCategory == "Extra Story";
        bool character = icons && storyHomeCategory == null;
        void Align(Text label, Image image, float right)
        {
            var rect = image.rectTransform;
            float left = rect.anchoredPosition.x;
            float width = rect.rect.height * (cover ? 2 : 1);
            if (banner)
            {
                // The native chapter art reserves its right side for the localized title.
                width = ((RectTransform)rect.parent).rect.width + right - left;
                left += Mathf.Round(width * 0.52f);
                right -= 8;
            }
            else if (icons) left += width + 6;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            label.rectTransform.offsetMin = new Vector2(left, label.rectTransform.offsetMin.y);
            label.rectTransform.offsetMax = new Vector2(right, label.rectTransform.offsetMax.y);
            label.alignment = banner || cover || character ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            // Unity clamps the minimum to fontSize when it clones each dropdown row.
            label.fontSize = cover ? 18 : 15;
            label.resizeTextMaxSize = banner ? 17 : character && dropdown == storyCharacterFilter ? 22 : icons ? 19 : label.fontSize;
            label.resizeTextMinSize = banner ? 15 : cover ? 16 : 9;
            label.lineSpacing = banner ? 0.85f : cover ? 0.92f : 1f;
            label.color = banner ? Color.white : storyFilterTextColor;
            var outline = label.GetComponent<Outline>();
            if (banner && !outline)
            {
                outline = label.gameObject.AddComponent<Outline>();
                outline.effectColor = Color.black;
            }
            if (outline) outline.enabled = banner;
        }
        Align(dropdown.captionText, dropdown.captionImage, storyCaptionRight);
        Align(dropdown.itemText, dropdown.itemImage, storyItemRight);
        var rect = (RectTransform)dropdown.transform;
        var item = (RectTransform)dropdown.itemText.transform.parent;
        var content = dropdown.template.GetComponent<ScrollRect>().content;
        float rowHeight = dropdown.itemImage.rectTransform.rect.height + 4;
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, icons ? rowHeight : storyFilterHeight);
        item.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, icons ? rowHeight : storyFilterRowHeight);
        // Dropdown infers the first and last row insets from the template content.
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, icons ? rowHeight + 4 : storyFilterContentHeight);
        dropdown.ClearOptions();
        dropdown.AddOptions(options);
        dropdown.SetValueWithoutNotify(selected);
        dropdown.gameObject.SetActive(options.Count > 0);
        if (dropdown == storyCharacterFilter) storyScenarioFilter.gameObject.SetActive(false);
        LayoutStoryFilters();
        float available = ((RectTransform)rect.parent).rect.height + rect.anchoredPosition.y - rect.rect.height
            - ((RectTransform)storyList.transform).offsetMin.y;
        bool illustrated = storyHomeCategory != null || icons;
        dropdown.template.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
            illustrated ? Mathf.Max(storyFilterListHeight, available) : storyFilterListHeight);
    }

    private void LayoutStoryFilters()
    {
        var listRect = (RectTransform)storyList.transform;
        float height = 0;
        foreach (var dropdown in new[] { storyCharacterFilter, storyScenarioFilter })
        {
            if (!dropdown.gameObject.activeSelf) continue;
            var rect = (RectTransform)dropdown.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(listRect.offsetMin.x, storyListTop.y - height);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, listRect.rect.width);
            height += rect.rect.height;
        }
        var cast = StoryListCast;
        scenarioCast.Root.gameObject.SetActive(cast == scenarioCast);
        supportCast.Root.gameObject.SetActive(cast == supportCast);
        if (cast != null)
        {
            cast.Root.anchoredPosition = new Vector2(listRect.offsetMin.x, storyListTop.y - height);
            height += cast.Root.rect.height;
        }
        listRect.offsetMax = storyListTop - new Vector2(0, height);
    }

    private void ShowStoryCategory()
    {
        if (storyHomeCategory is "Main Story" or "Training Scenario" or TrainingBranch.Category)
        {
            ShowStoryGroup();
            return;
        }
        storyScenarioFilter.gameObject.SetActive(false);
        storyGroups = null;
        if (storyAvailableCategories.Count == 0)
        {
            ShowStoryEntries(Array.Empty<StoryEntry>());
            return;
        }
        string category = storyAvailableCategories[storyCharacterFilter.value];
        if (storyHomeCategory == null) storyCharacterFilterKey = category;
        var entries = storyCategoryEntries.Where(entry => StorySubcategory(entry) == category).ToList();
        switch (category)
        {
            case "Talent Bloom":
            case "Valentine’s Day":
                ShowStoryEntries(entries, illustrated: true);
                return;
            case "Character Story":
                ShowStoryEntries(entries.OrderBy(entry => entry.EpisodeIndex));
                return;
            case "Character Card":
                storyGroups = entries.OrderBy(entry => entry.CharacterId).ThenBy(entry => entry.CardId)
                    .ThenBy(entry => entry.EventCategory).ThenBy(entry => entry.SortOrder).ThenBy(entry => entry.Key)
                    .GroupBy(entry => (entry.CharacterId, entry.CardId, Event: entry.CardId == 0 ? entry.EventCategory : 0))
                    .Select(group => group.ToList()).ToList();
                break;
            case "Support Card":
                storyGroups = entries.OrderBy(entry => entry.SupportCardId).ThenBy(entry => entry.SortOrder)
                    .GroupBy(entry => entry.SupportCardId).Select(group => group.ToList()).ToList();
                break;
            default:
                if (storyHomeCategory == null)
                {
                    ShowStoryEntries(entries);
                    return;
                }
                storyGroups = entries.OrderBy(entry => entry.SortOrder)
                    .GroupBy(entry => (entry.Category, entry.GroupId)).Select(group => group.ToList()).ToList();
                break;
        }
        SetStoryGroupOptions(storyScenarioFilter);
        ShowStoryGroup();
    }

    private string StoryFilterLabel(StoryEntry entry)
    {
        switch (entry.Category)
        {
            case "Main Story":
                // Keep the chapter heading on its own line, including Japanese headings like 前 編.
                string title = Regex.Replace(StoryGroupTitle(entry), @"^(.+?[章篇編]|Chapter \d+)\s+", "$1\n");
                return Regex.Replace(title, @"(\n.{4,}?[，、])(.{5,})$", "$1\n$2");
            case "Story Events":
            case "Extra Story":
                // Avoid splitting a Latin subtitle in the middle of a word after CJK text.
                return Regex.Replace(StoryGroupTitle(entry).Replace('　', '\n'), @"(?<=[\u3040-\u9fff])(?=[A-Za-z]{5,})", "\n");
            case "Character Card":
                return entry.CardId == 0 ? UiLocalization.T(entry.EventCategory == 2 ? "Common Fixed Events" :
                    entry.EventCategory == 3 ? "Common Random Events" : "Common Events") :
                    entry.CardId + " " + (StoryLocalizedTitle("Character Card:" + entry.CardId, entry.CardJapaneseTitle) ?? UiLocalization.T("Character Card"));
            case "Support Card":
                string translated = Config.Instance.Language == Language.Cn
                    ? Gallop.LocalizeTables.GetSupportCardName(entry.SupportCardId) : null;
                return entry.SupportCardId + " " + (translated ?? entry.CardJapaneseTitle ?? StoryCharacterName(entry.CharacterId));
            case TrainingBranch.Category when entry.ScenarioId == 0:
                return UiLocalization.T("Common");
            case TrainingBranch.Category:
            case "Training Scenario":
                string scenario = StoryLocalizedTitle("Training Scenario:" + entry.ScenarioId, entry.ScenarioJapaneseTitle) ??
                    UiLocalization.T("Training Scenario") + " " + entry.ScenarioId;
                return scenario.Replace("\\n", " ").Replace("\n", " ");
            case "Event Live":
                return UiLocalization.T("Event Live");
            default:
                return StoryGroupTitle(entry);
        }
    }

    private void ShowStoryGroup()
    {
        int index = storyScenarioFilter.gameObject.activeSelf ? storyScenarioFilter.value : storyCharacterFilter.value;
        if (storyHomeCategory == "Training Scenario" && storyGroups.Count > 0)
        {
            OpenScenarioCast(storyGroups[index]);
            return;
        }
        ShowStoryEntries(storyGroups.Count > 0 ? storyGroups[index] : Enumerable.Empty<StoryEntry>(),
            storyHomeCategory == "Main Story" || storyHomeCategory == "Extra Story");
    }

    private void SelectStoryEntry(StoryEntry entry)
    {
        if (storyRoutePanel || storyPlaying) return;
        storyEpisodeStart = storySelectedEntry = entry;
        ShowStoryEntry();
    }

    private void ShowStoryEntries(IEnumerable<StoryEntry> entries, bool illustrated = false, bool keepPicker = false)
    {
        ResetStoryList(keepPicker);
        // Only collapse slots that belong to the same source row. IF branches and
        // forced transitions remain distinct selectable episodes.
        var seen = new HashSet<(string, int)>();
        storyVisibleEntries = entries.Where(entry => entry.SourceRow == 0 || seen.Add((entry.Category, entry.SourceRow))).ToList();
        if (storyHomeCategory == null)
        {
            supportOriginal = storyVisibleEntries.Select(SupportTraineeId).FirstOrDefault(id => id > 0);
            if (supportOriginal > 0) RefreshCast(supportCast);
        }
        LayoutStoryFilters();
        storyPageCtrl.ContainerPrefab = illustrated ? GetStoryIllustratedPrefab() : UmaContainerPrefab;
        var rows = storyVisibleEntries.Select(entry =>
        {
            return new PageManager.Entry
            {
                Name = StoryListTitle(entry),
                UseLocalizedText = !illustrated,
                OnCreate = row =>
                {
                    row.Id = entry.HomeTriggerId > 0 ? entry.HomeTriggerId.ToString() : entry.Key;
                    if (!illustrated) return;
                    row.gameObject.SetActive(true);
                    row.Text.font = GachaSetFont;
                    row.Image.sprite = LoadStoryEntryIcon(entry);
                    row.Image.enabled = row.Image.sprite;
                    row.Image.preserveAspect = true;
                },
                OnClick = row =>
                {
                    HighlightChildImage(storyList.content, row);
                    SelectStoryEntry(entry);
                }
            };
        }).ToList();
        Canvas.ForceUpdateCanvases();
        storyPageCtrl.Initialize(rows, storyList);
        storyList.verticalNormalizedPosition = 1f;
    }

    private GameObject GetStoryIllustratedPrefab()
    {
        if (storyIllustratedPrefab) return storyIllustratedPrefab;
        storyIllustratedPrefab = Instantiate(UmaContainerLivePrefab, storyPanel.transform);
        storyIllustratedPrefab.name = "Story Illustrated Template";
        storyIllustratedPrefab.SetActive(false);
        var container = storyIllustratedPrefab.GetComponent<UmaUIContainer>();
        container.UseLegacyText();
        var imageRect = container.Image.rectTransform;
        float height = imageRect.rect.width / 2f;
        float difference = height - imageRect.rect.height;
        imageRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        var frame = (RectTransform)storyIllustratedPrefab.transform.Find("Image_BG");
        frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, frame.rect.height + difference);
        var row = (RectTransform)storyIllustratedPrefab.transform;
        row.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, row.rect.height + difference);
        return storyIllustratedPrefab;
    }

    private Sprite LoadStoryEntryIcon(UmaDatabaseController.StoryMenuEntry entry)
    {
        if (entry.SourceRow == 0 && (entry.StoryType == 2 || entry.StoryType == 6))
        {
            var live = Main.Lives.FirstOrDefault(value => value.MusicId == entry.ResourceMusicId);
            if (live?.Icon) return live.Icon;
            string key = "live:" + entry.ResourceMusicId;
            if (storyIcons.TryGetValue(key, out var cached) && cached) return cached;
            var icon = Builder.LoadLiveIcon(entry.ResourceMusicId);
            if (icon) storyIcons[key] = icon;
            return icon ?? CharaIconDefault;
        }
        return LoadStoryIcon(entry.IconPath);
    }

    private Sprite LoadStoryIcon(string path)
    {
        if (string.IsNullOrEmpty(path) || !Main.AbList.TryGetValue(path, out var resource)) return CharaIconDefault;
        if (storyIcons.TryGetValue(path, out var cached) && cached) return cached;
        try
        {
            var icon = Builder.LoadSprite(resource);
            if (icon) storyIcons[path] = icon;
            return icon ? icon : CharaIconDefault;
        }
        catch (Exception error)
        {
            Debug.LogWarning($"Could not load story thumbnail {path}: {error.Message}");
            return CharaIconDefault;
        }
    }

    private void ClearStoryIcons()
    {
        foreach (var icon in storyIcons.Values)
        {
            if (!icon) continue;
            Resources.UnloadAsset(icon.texture);
            Destroy(icon);
        }
        storyIcons.Clear();
    }

    private void ResetStoryList(bool keepPicker = false)
    {
        if (!keepPicker) CloseStoryActorPicker();
        if (storyRoutePanel) CloseStoryRoute(false);
        if (storyEntryPanel && !storyPlaying) storyEntryPanel.SetActive(false);
        storyEpisodeStart = storySelectedEntry = null;
        storySelectedKey = null;
        supportOriginal = 0;
        supportCast.Root.gameObject.SetActive(false);
        storyPageCtrl.SearchText.SetTextWithoutNotify("");
        storyPageCtrl.PageText.SetTextWithoutNotify("");
        storyPageCtrl.ResetCtrl();
        ClearStoryRows(storyList);
    }

    private void ClearStoryRows(ScrollRect list)
    {
        foreach (Transform child in list.content)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }
}
