using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using StoryEntry = UmaDatabaseController.StoryMenuEntry;
using Support = UmaDatabaseController.StorySupportCard;

public partial class UmaViewerUI
{
    // In support scripts a positive trainee ID marks a visible override (enabled fade-in
    // or Mini). Zero is a dialogue name placeholder with no model to select.
    private Dictionary<string, Dictionary<int, int>> storyCharacterInputs;
    private int storyCharacterOwner, storyTrainee, storyHomeActor;
    private readonly Dictionary<StoryEntry, int> storyCardPicks = new Dictionary<StoryEntry, int>();
    private GameObject storyActorPicker;

    private int storyEntryOwner;
    private sealed class StoryCast
    {
        internal RectTransform Root;
        internal LiveCharacterSelect ModelSlot, TraineeSlot;
        internal Toggle Overdrive;
        internal LiveCharacterLoadData Model;
        internal int Card;
    }

    private StoryCast scenarioCast, movieCast, supportCast;
    private Dictionary<int, LiveCharacterLoadData> scenarioCards;
    private int storyScenarioCard, supportOriginal;
    private StoryCast StoryListCast => storyHomeCategory == "Training Scenario" ? scenarioCast :
        storyHomeCategory == null && supportOriginal > 0 ? supportCast : null;
    private LiveCharacterLoadData storyModelOverride;
    private bool ScenarioEntry => storyEntryOwner == 0 && storySelectedEntry?.Category == "Training Scenario";

    private StoryCast CreateStoryCast(Transform parent, float width, Toggle sharedToggle = null,
        Action<StoryCast, bool> pick = null)
    {
        pick ??= PickScenarioActor;
        var cast = new StoryCast();
        cast.Root = new GameObject("Scenario Cast", typeof(RectTransform)).GetComponent<RectTransform>();
        cast.Root.SetParent(parent, false);
        cast.Root.gameObject.layer = parent.gameObject.layer;
        var background = cast.Root.gameObject.AddComponent<Image>();
        background.color = storyList.GetComponent<Image>().color;
        background.raycastTarget = false;
        var size = LiveSelectList.content.GetComponent<GridLayoutGroup>().cellSize;
        float scale = Mathf.Min(1, (width - (sharedToggle ? 16 : 164)) / (2 * size.x));
        float height = size.y * scale + 12;
        PlaceGachaSetItem(cast.Root, 0, 0, width, height);
        LiveCharacterSelect Slot(bool model)
        {
            var slot = Instantiate(LiveSelectPrefab, cast.Root).GetComponent<LiveCharacterSelect>();
            slot.name = model ? "Scenario Model" : "Scenario Trainee";
            slot.IndexText.text = "";
            var rect = (RectTransform)slot.transform;
            PlaceGachaSetItem(rect, model ? 4 : 12 + size.x * scale, 6, size.x, size.y);
            rect.localScale = Vector3.one * scale;
            var button = slot.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => pick(cast, model));
            slot.gameObject.SetActive(true);
            return slot;
        }
        cast.ModelSlot = Slot(true);
        cast.TraineeSlot = Slot(false);
        cast.Root.gameObject.SetActive(false);
        if (sharedToggle)
        {
            cast.Overdrive = sharedToggle;
            return cast;
        }
        cast.Overdrive = CreateOverdriveToggle(cast.Root);
        PlaceGachaSetItem((RectTransform)cast.Overdrive.transform, 22 + 2 * size.x * scale, (height - 35) / 2, 126, 35);
        var label = cast.Overdrive.transform.Find("Label").GetComponent<Text>();
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 12;
        label.resizeTextMaxSize = 21;
        BindStoryOverdrive(cast);
        return cast;
    }

    private void BindStoryOverdrive(StoryCast cast)
    {
        cast.Overdrive.onValueChanged.AddListener(on =>
        {
            if (storyRoutePanel || storyPlaying)
            {
                cast.Overdrive.SetIsOnWithoutNotify(!on);
                return;
            }
            CloseStoryActorPicker();
            RefreshCast(cast);
        });
    }

    private void ApplyStoryCast(StoryCast cast)
    {
        storyScenarioCard = cast?.Card ?? 0;
        storyTrainee = cast == null ? 0 : scenarioCards[cast.Card].CharaEntry.Id;
        storyModelOverride = cast == supportCast && !cast.Overdrive.isOn ? null : cast?.Model;
    }

    private bool OwnsScenarioEvent(StoryEntry entry, int card) => entry.TraineeCards != null
        ? entry.TraineeCards.ContainsKey(card) : entry.GalleryFlag == 4 && entry.CharacterId == scenarioCards[card].CharaEntry.Id;

    private void OpenScenarioCast(List<StoryEntry> group, bool keepPicker = false)
    {
        RefreshCast(scenarioCast);
        var entries = group.Where(e => e.ScenarioSupport || e.CharacterId == 0 && e.TraineeCards == null ||
            OwnsScenarioEvent(e, scenarioCast.Card));
        ShowStoryEntries(GroupStoryScenarios(entries).SelectMany(list => list), keepPicker: keepPicker);
    }

    private void RefreshCast(StoryCast cast)
    {
        var wardrobe = ScenarioWardrobe();
        bool free = cast.Overdrive.isOn;
        // Card suffixes are not costume IDs. Use the same race-dress mapping as Gacha Set.
        scenarioCards ??= gachaSetCards.Select(row => (
                Card: Convert.ToInt32(row["id"]), Id: Convert.ToInt32(row["chara_id"]), Dress: Convert.ToInt32(row["race_dress_id"])))
            .Where(c => storyTrainees.ContainsKey(c.Id))
            .Select(c => (c.Card, Actor: wardrobe.Outfits(c.Id).FirstOrDefault(a => a.MasterDressId == c.Dress)))
            .Where(c => c.Actor != null).ToDictionary(c => c.Card, c => c.Actor);
        // The trainee card owns the script and resources. Only the displayed model can diverge.
        if (cast == supportCast && (cast.Card == 0 || !SupportTraineeAllowed(scenarioCards[cast.Card].CharaEntry.Id)))
        {
            cast.Card = scenarioCards.Where(c => SupportTraineeAllowed(c.Value.CharaEntry.Id))
                .OrderByDescending(c => c.Value.CharaEntry.Id == supportOriginal).First().Key;
        }
        if (cast.Card == 0) cast.Card = scenarioCards.Keys.First();
        var trainee = scenarioCards[cast.Card];
        if (!free || cast.Model == null) cast.Model = trainee;
        void Show(LiveCharacterSelect slot, LiveCharacterLoadData actor) =>
            SetGachaSetSlotVisual(slot, actor.CharaEntry, actor.MasterDressId == 0 ? null :
                Main.Costumes.FirstOrDefault(c => c.MasterDressId == actor.MasterDressId));
        Show(cast.ModelSlot, cast.Model);
        Show(cast.TraineeSlot, trainee);
        cast.ModelSlot.GetComponent<Button>().interactable = free;
        cast.TraineeSlot.GetComponent<Button>().interactable = true;
        if (cast == trainingCast)
        {
            ApplyStoryCast(cast);
            RefreshTrainingCast();
        }
        else if (cast == movieCast || cast == supportCast || ScenarioEntry) ApplyStoryCast(cast);
    }

    private GachaSetRandom ScenarioWardrobe()
    {
        gachaSetCards ??= UmaDatabaseController.Instance.ReadGachaSetCards();
        return gachaSetRandom ??= new GachaSetRandom(Main, gachaSetCards);
    }

    private List<LiveCharacterLoadData> StoryModelOutfits(CharaEntry character)
    {
        // Keep the Gacha wardrobe and its default order intact. Story also allows shared scene outfits.
        var outfits = ScenarioWardrobe().Outfits(character.Id).ToList();
        var listed = outfits.Select(a => a.MasterDressId).ToHashSet();
        foreach (var dress in UmaDatabaseController.Instance.DressData)
        {
            if (Convert.ToInt32(dress["chara_id"]) != 0 || !listed.Add(Convert.ToInt32(dress["id"]))) continue;
            var actor = GachaSetRandom.CreateOutfit(Main, character, dress);
            if (actor != null) outfits.Add(actor);
        }
        return outfits;
    }

    private bool SupportTraineeAllowed(int id) => storyVisibleEntries[0].SupportMembers?.Contains(id) != true;

    private void PickScenarioActor(StoryCast cast, bool model)
    {
        if (model && !cast.Overdrive.isOn) return;
        bool inPopup = cast != scenarioCast && cast != supportCast;
        PickStoryOutfit(model ? cast.Model : scenarioCards[cast.Card], model, inPopup, (actor, card) =>
        {
            if (model) cast.Model = actor;
            else cast.Card = card;
            if (!model && cast == scenarioCast) OpenScenarioCast(storyGroups[storyCharacterFilter.value], true);
            else RefreshCast(cast);
        }, cast == supportCast);
    }

    private void PickStoryOutfit(LiveCharacterLoadData current, bool model, bool inPopup, Action<LiveCharacterLoadData, int> choose,
        bool support = false)
    {
        if (storyRoutePanel || storyPlaying) return;
        CloseStoryActorPicker();
        if (!inPopup && storyEntryPanel) storyEntryPanel.SetActive(false);
        var root = (RectTransform)LiveSelectPannel.transform;
        var panel = CreateGachaSetWindow("Scenario Character", inPopup ? storyEntryPanel.transform : root.parent, CloseStoryActorPicker);
        storyActorPicker = panel.gameObject;
        if (!inPopup) panel.anchoredPosition = root.anchoredPosition;
        var (characters, costumes) = CreateGachaSetColumns(panel, root.rect.height);
        SetGachaSetLabel(panel.Find("Title_BG"), model
            ? UiLocalization.T("Character model")
            : UiLocalization.T("Trainee"));
        var wardrobe = ScenarioWardrobe();
        var candidates = model ? storyCharacters.Values.Where(c => wardrobe.Outfits(c.Id).Count > 0)
            : scenarioCards.Values.Select(a => a.CharaEntry).Where(c => !support || SupportTraineeAllowed(c.Id)).Distinct();

        void Outfits(CharaEntry character, bool clicked)
        {
            var outfits = model ? StoryModelOutfits(character) : null;
            var choices = model
                ? outfits.Select(a => (Dress: a.MasterDressId, Card: 0, Actor: a)).ToList()
                : scenarioCards.Where(c => c.Value.CharaEntry.Id == character.Id)
                    .Select(c => (Dress: c.Value.MasterDressId, Card: c.Key, Actor: c.Value)).ToList();
            if (clicked)
            {
                if (model) choose(PreferredGachaSetOutfit(character.Id, outfits), 0);
                else choose(choices[0].Actor, choices[0].Card);
            }
            ListGachaSetCostumes(costumes, choices, (actor, card) =>
            {
                choose(actor, card);
                CloseStoryActorPicker();
            });
        }
        ListGachaSetCharacters(characters, costumes, candidates, c => Outfits(c, true), current.CharaEntry.Id);
        if (storyCharacters.TryGetValue(current.CharaEntry.Id, out var selected)) Outfits(selected, false);
    }

    private int SupportTraineeId(StoryEntry entry)
    {
        if (entry.Category != "Support Card") return 0;
        if (FindStoryResource(entry.Key) != null && StoryInput(entry.Key, "trainee", out int id) && id > 0) return id;
        return StoryInput(entry.ShortKey, "trainee", out int shortId) ? shortId : 0;
    }

    private bool StoryInput(StoryEntry entry, string role, out int actor) => StoryInput(RouteKey(entry), role, out actor);

    private bool StoryInput(string key, string role, out int actor)
    {
        actor = 0;
        return key != null && key.StartsWith("storytimeline_", StringComparison.Ordinal) &&
            int.TryParse(key.Substring(14), out int id) && storyCharacterInputs[role].TryGetValue(id, out actor);
    }

    private bool HasSupportCast(StoryEntry entry) => entry.Category == "Support Card" &&
        StoryInput(entry, "trainee", out int original) && original > 0;

    private bool SharedTrainee(StoryEntry entry) => entry.GalleryFlag != 4 && entry.TraineeCards == null &&
        StoryInput(entry, "trainee", out _);

    private Support StorySupport(StoryEntry entry)
    {
        var cards = entry.SupportOptions;
        if (cards == null || cards.Length == 0) return null;
        if (storyCardPicks.TryGetValue(entry, out int id)) return cards.First(card => card.Id == id);
        return cards.FirstOrDefault(card => card.Character == storyEntryOwner) ?? cards[0];
    }

    private int StoryCard(StoryEntry entry)
    {
        if (ScenarioEntry || storyScenarioCard > 0 && HasSupportCast(entry)) return storyScenarioCard;
        if (entry.TraineeCards == null) return entry.CardId;
        if (storyCardPicks.TryGetValue(entry, out int id)) return id;
        int preferred = entry.TraineeCards.FirstOrDefault(pair => pair.Value == storyEntryOwner).Key;
        return preferred > 0 ? preferred : entry.CardId;
    }

    private int StoryActor(StoryEntry entry)
    {
        if (ScenarioEntry) return storyTrainee;
        if (entry.TraineeCards != null && entry.TraineeCards.TryGetValue(StoryCard(entry), out int owner)) return owner;
        if (entry.GalleryFlag == 1 || entry.GalleryFlag == 4 || entry.Category == "Character Story") return entry.CharacterId;
        if (StoryInput(entry, "home", out int home)) return storyHomeActor > 0 ? storyHomeActor : home;
        // Name-only scripts use the group selection when another episode supplies a trainee.
        if (entry.Category == "Support Card" && StoryInput(entry, "trainee", out int original))
        {
            if (storyTrainee > 0) return storyTrainee;
            if (original > 0 && entry.SupportMembers?.Contains(original) != true) return original;
            return storyTrainees.Keys.FirstOrDefault(id => storyCharacters.ContainsKey(id) &&
                entry.SupportMembers?.Contains(id) != true);
        }
        if (SharedTrainee(entry)) return storyTrainee;
        return 0;
    }

    private string StorySupportName(Support card)
    {
        string name = StoryCharacterName(card.Character);
        return card.Group ? string.Format(UiLocalization.T("{0} and friends"), name) : name;
    }

    private void SetStoryCharacter(StoryEntry entry, Gallop.StoryTimelineTranslation translation)
    {
        int id = StoryActor(entry);
        if (storyCharacters.ContainsKey(id))
        {
            translation.CharacterName = StoryCharacterName(id);
            storyTrainees.TryGetValue(id, out translation.Nickname);
        }
        var support = StorySupport(entry);
        if (support != null) translation.SupportName = StorySupportName(support);
    }

    private float AddStoryCharacterControls(List<StoryEntry> route, float y)
    {
        string traineeLabel = UiLocalization.T("Trainee");
        var fields = new List<Action<float, float, float>>();
        float columnWidth = (storyEntryOptions.rect.width - 16) / 2;
        void ActorField(string title, bool home, int[] ids)
        {
            fields.Add((x, top, width) =>
            {
                Button button = null;
                void Set(int id)
                {
                    if (home) storyHomeActor = id;
                    else storyTrainee = id;
                    SetGachaSetLabel(button.transform, title + " · " + StoryCharacterName(id));
                }
                button = CreateGachaSetButton(home ? "Story Home Actor" : "Story Trainee", storyEntryOptions,
                    () => ShowStoryActorPicker(title, ids, home ? storyHomeActor : storyTrainee, Set));
                Set(home ? storyHomeActor : storyTrainee);
                PlaceGachaSetItem((RectTransform)button.transform, x, top + (fields.Count > 1 ? 38 : 0), width, 46);
                storyConditionControls.Add(button.gameObject);
            });
        }
        void CardField(string title, int[] ids, string[] labels, StoryEntry entry, int current)
        {
            fields.Add((x, top, width) =>
            {
                var label = GachaSetText(title, storyEntryOptions, 18);
                label.alignment = TextAnchor.MiddleLeft;
                PlaceGachaSetItem(label.rectTransform, x, top, width, 36);
                var choice = CreateGachaSetChoice(storyEntryOptions, labels);
                choice.name = "Story Card " + entry.StoryId;
                PlaceGachaSetItem((RectTransform)choice.transform, x, top + 38, width, 46);
                choice.SetValueWithoutNotify(Array.IndexOf(ids, current));
                choice.onValueChanged.AddListener(i => storyCardPicks[entry] = ids[i]);
                storyConditionControls.Add(label.gameObject);
                storyConditionControls.Add(choice.gameObject);
            });
        }

        var shared = ScenarioEntry || storySelectedEntry.Category == "Support Card" ? null : route.FirstOrDefault(SharedTrainee);
        if (shared != null)
        {
            StoryInput(shared, "trainee", out int original);
            var ids = storyTrainees.Keys.Where(id => storyCharacters.ContainsKey(id) &&
                shared.SupportMembers?.Contains(id) != true).OrderBy(id => id).ToArray();
            if (!ids.Contains(storyTrainee))
                storyTrainee = ids.Contains(storyEntryOwner) ? storyEntryOwner : ids.Contains(original) ? original : ids.First();
            ActorField(traineeLabel, false, ids);
        }
        var homeEntry = route.FirstOrDefault(e => StoryInput(e, "home", out _));
        if (homeEntry != null)
        {
            if (storyHomeActor == 0) StoryInput(homeEntry, "home", out storyHomeActor);
            ActorField(UiLocalization.T("Home character"), true,
                storyTrainees.Keys.Where(storyCharacters.ContainsKey).OrderBy(id => id).ToArray());
        }
        int buttons = fields.Count;
        foreach (var entry in route)
        {
            if (!(entry.SupportOptions?.Length > 1 || entry.TraineeCards?.Count > 1)) continue;
            string suffix = route.Count > 1 ? " · " + StoryTitle(entry) : "";
            if (entry.SupportOptions?.Length > 1)
            {
                var cards = entry.SupportOptions;
                CardField(UiLocalization.T("Support Card") + suffix,
                    cards.Select(c => c.Id).ToArray(), cards.Select(c => c.Id + " " + StorySupportName(c) + " · " +
                        ((Config.Instance.Language == Language.Cn ? Gallop.LocalizeTables.GetSupportCardName(c.Id) : null)
                        ?? c.JapaneseTitle)).ToArray(), entry, StorySupport(entry).Id);
            }
            if (!ScenarioEntry && entry.TraineeCards?.Count > 1)
            {
                var cards = entry.TraineeCards;
                CardField(traineeLabel + suffix, cards.Keys.ToArray(),
                    cards.Select(c => c.Key + " " + StoryCharacterName(c.Value)).ToArray(), entry, StoryCard(entry));
            }
        }
        for (int i = 0; i < fields.Count; i += 2)
        {
            bool pair = i + 1 < fields.Count;
            float width = pair ? columnWidth : storyEntryOptions.rect.width;
            fields[i](0, y, width);
            if (pair) fields[i + 1](width + 16, y, width);
            y += !pair && i < buttons ? 60 : 98;
        }
        return y;
    }

    private void ShowStoryActorPicker(string title, int[] ids, int selected, Action<int> choose)
    {
        if (storyPlaying || storyActorPicker) return;
        var root = (RectTransform)storyEntryPanel.transform;
        var panel = CreateGachaSetWindow("Story Character", root, CloseStoryActorPicker);
        storyActorPicker = panel.gameObject;
        panel.sizeDelta = root.rect.size;
        SetGachaSetLabel(panel.Find("Title_BG"), title);
        var list = CloneGachaSetList(CharactersList, panel, 0, panel.rect.width);
        foreach (int id in ids)
        {
            var item = Instantiate(UmaContainerPrefab, list.content).GetComponent<UmaUIContainer>();
            item.UseLocalizedText();
            item.Name = StoryCharacterLabel(id);
            item.Image.sprite = storyCharacters[id].Icon ?? CharaIconDefault;
            item.Image.enabled = true;
            UIPressScaleFeedback.AddTo(item.gameObject);
            if (id == selected) HighlightChildImage(list.content, item);
            item.Button.onClick.AddListener(() => { choose(id); CloseStoryActorPicker(); });
        }
        list.verticalNormalizedPosition = 1f;
    }

    private void CloseStoryActorPicker()
    {
        if (!storyActorPicker) return;
        storyActorPicker.SetActive(false);
        Destroy(storyActorPicker);
        storyActorPicker = null;
    }
}
