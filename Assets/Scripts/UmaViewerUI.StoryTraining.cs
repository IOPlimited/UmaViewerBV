using System;
using System.Collections.Generic;
using System.Linq;
using Gallop;
using UnityEngine;
using UnityEngine.UI;
using Entry = UmaDatabaseController.StoryMenuEntry;

public partial class UmaViewerUI
{
    private List<Entry> trainingEntries;
    private StoryCast trainingCast;
    private int[] trainingPartners;
    private Dropdown trainingVariant;
    private TrainingBranch[] trainingVariants;
    private TrainingBranch[][] trainingSegments;
    private TrainingBranch[] trainingSequence;
    private TrainingBranch trainingBranch;
    private int trainingEnvironment, trainingRamenChoice;

    private string TrainingTitle(Entry entry) => entry.GroupId switch
    {
        TrainingBranch.Outing when entry.ScenarioId == 6 => UiLocalization.T("Paris sightseeing"),
        TrainingBranch.Outing when entry.ScenarioId == 11 => UiLocalization.T("Island outing"),
        TrainingBranch.Outing => UiLocalization.T("Outing"),
        TrainingBranch.Song => UiLocalization.T("Five-member performances"),
        TrainingBranch.Promotion => UiLocalization.T("Hot spring promotion"),
        TrainingBranch.Bath => UiLocalization.T("Hot spring baths"),
        TrainingBranch.Checkpoint => UiLocalization.T("Island checkpoint"),
        TrainingBranch.Team => UiLocalization.T("Team activities"),
        TrainingBranch.Ramen => UiLocalization.T("Making ramen"),
        TrainingBranch.Upgrade => UiLocalization.T("Mecha upgrade"),
        TrainingBranch.Fan => UiLocalization.T("Fan meeting"),
        TrainingBranch.PhotoBook => UiLocalization.T("Photo book"),
        TrainingBranch.RamenFestival => UiLocalization.T("Ramen festival"),
        TrainingBranch.FestaReport => UiLocalization.T("Progress briefing"),
        TrainingBranch.Poster => UiLocalization.T("Poster shoot"),
        TrainingBranch.Advertisement => UiLocalization.T("Advertising"),
        101 => UiLocalization.T("Speed training"),
        105 => UiLocalization.T("Stamina training"),
        102 => UiLocalization.T("Power training"),
        103 => UiLocalization.T("Guts training"),
        _ => UiLocalization.T("Wit training")
    };

    private string TrainingMode(TrainingBranch row)
    {
        if (row.Kind == TrainingBranch.Bath) return row.Command switch
        {
            1 => UiLocalization.T("Bath · Full"),
            2 => UiLocalization.T("Bath · Short"),
            _ => UiLocalization.T("Midseason bath")
        };
        if (row.Kind == TrainingBranch.Team) return row.Command switch
        {
            1 => UiLocalization.T("Team bonding"),
            2 => UiLocalization.T("Team review"),
            _ => UiLocalization.T("Special training")
        };
        if (row.Kind == TrainingBranch.FestaReport)
            return row.Command == 1 ? UiLocalization.T("Regular") : UiLocalization.T("Final");
        if (row.Kind == TrainingBranch.RamenFestival) return row.Command switch
        {
            1 => UiLocalization.T("Regular"),
            2 => UiLocalization.T("Final · Opening"),
            3 => UiLocalization.T("Final · Result"),
            _ => UiLocalization.T("Final · Group") + " · " + row.Members
        };
        if (row.Kind == TrainingBranch.Ramen)
            return string.Format(UiLocalization.T("Step {0}"), row.Command);
        if (row.IsSet) return TrainingTitle(storySelectedEntry);
        if (row.Kind == TrainingBranch.Song) return StoryLocalizedTitle("live:" + row.Command, row.Title) ?? row.Title;
        if (row.Kind == TrainingBranch.Outing) return row.Command switch
        {
            301 => UiLocalization.T("Riverside"),
            302 => UiLocalization.T("Karaoke"),
            303 => UiLocalization.T("Shrine"),
            304 => UiLocalization.T("Seaside"),
            305 => UiLocalization.T("Hot springs"),
            _ => TrainingTitle(storySelectedEntry)
        };
        if (row.Kind == TrainingBranch.Promotion) return row.Command switch
        {
            4001 => UiLocalization.T("Promotion · Two extras"),
            4002 => UiLocalization.T("Promotion · Duo"),
            _ => UiLocalization.T("Promotion · Six")
        };
        string title = StoryLocalizedTitle("Training:" + row.Command, row.Title) ?? row.Title;
        return (row.Command / 100) switch
        {
            1 => storySelectedEntry.ScenarioId == 0 ? UiLocalization.T("Normal training") :
                UiLocalization.T("Normal (shared)"),
            6 => UiLocalization.T("Summer camp"),
            9 => UiLocalization.T("Mecha training"),
            11 => UiLocalization.T("Overseas expedition"),
            21 => UiLocalization.T("Ball sports") + " · " + title,
            22 => UiLocalization.T("Combat") + " · " + title,
            23 => UiLocalization.T("Athletics") + " · " + title,
            _ => title
        };
    }

    private string TrainingEnvironmentLabel(int id)
    {
        string season = (id / 100) switch
        {
            1 => UiLocalization.T("Spring"), 2 => UiLocalization.T("Summer"),
            3 => UiLocalization.T("Autumn"), 4 => UiLocalization.T("Winter"),
            _ => UiLocalization.T("Cherry blossoms")
        };
        return season + (id % 10 == 4 ? " · " + UiLocalization.T("Night") : "");
    }

    private string TrainingWeatherLabel(int weather) => weather switch
    {
        1 => UiLocalization.T("Sunny"), 2 => UiLocalization.T("Cloudy"),
        3 => UiLocalization.T("Rain"), _ => UiLocalization.T("Snow")
    };

    private void AddTrainingOptions(List<TrainingBranch> rows)
    {
        trainingPartners ??= UmaDatabaseController.Instance.ReadAvailableSceneCards(DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            .Select(c => c.Character).Distinct().Where(storyCharacters.ContainsKey).OrderBy(id => id).ToArray();
        bool exercise = rows[0].Kind == TrainingBranch.Exercise;
        bool ramen = rows[0].Kind == TrainingBranch.RamenFestival;
        Dropdown Choice(int row, int column, string name, string title)
        {
            int columns = (exercise || ramen ? 3 : 2) + row;
            float stride = (storyEntryOptions.rect.width + 16) / columns;
            return StoryOption(storyEntryOptions, storyConditionControls,
                "Training " + name, title, column * stride, row * 98, stride - 16, Array.Empty<string>(), 0);
        }
        var mode = Choice(0, 0, "Mode", exercise ? UiLocalization.T("Exercise") :
            rows[0].Kind == TrainingBranch.Song ? UiLocalization.T("Song") : UiLocalization.T("Activity"));
        var result = exercise ? Choice(0, 1, "Result", UiLocalization.T("Result")) : null;
        var level = Choice(0, exercise ? 2 : 1, "Level", exercise ? UiLocalization.T("Level") :
            rows[0].Kind == TrainingBranch.Poster ? UiLocalization.T("Poster / studio race") :
            UiLocalization.T("Part"));
        var members = exercise ? Choice(1, 0, "Members", UiLocalization.T("Participants")) : null;
        if (rows[0].IsSet)
        {
            var recipe = ramen ? Choice(0, 2, "Recipe", UiLocalization.T("Ramen")) : null;
            if (recipe) recipe.onValueChanged.AddListener(i => trainingRamenChoice = i);
            var activities = rows.GroupBy(b => b.Command).OrderBy(g => g.Key).Select(g => g.ToArray()).ToArray();
            CreateTrainingRows(rows);
            trainingEnvironment = 0;
            trainingVariant = null;
            trainingSequence = null;
            trainingSegments = null;
            void ChooseVersion(int i)
            {
                trainingVariants = new[] { activities[mode.value][i] };
                RefreshCast(trainingCast);
            }
            void ChooseActivity(int i)
            {
                if (recipe)
                {
                    int command = activities[i][0].Command;
                    bool region = command == 1;
                    var labels = region
                        ? Enumerable.Range(1, 10).Select(n => string.Format(UiLocalization.T("Region {0:D2}"), n))
                        : new[] { "A", "B", "C" };
                    // Group portraits have no external background keys.
                    Fill(recipe, command <= 3 ? labels : new[] { UiLocalization.T("Default") });
                    trainingRamenChoice = recipe.value;
                }
                Fill(level, activities[i].Select(b => b.Kind == TrainingBranch.Bath
                    ? string.Format(UiLocalization.T("{0} members"), b.Members)
                    : b.Kind == TrainingBranch.Poster ? CommercialReplayLabel(b.Path)
                    : b.Kind == TrainingBranch.Checkpoint ? string.Format(UiLocalization.T("Report {0}"), b.Sub)
                    : activities[i].Length == 1 ? UiLocalization.T("Full cut")
                    : string.Format(UiLocalization.T("Version {0}"), b.Sub)));
                ChooseVersion(0);
            }
            Fill(mode, activities.Select(g => TrainingMode(g[0])));
            mode.onValueChanged.AddListener(ChooseActivity);
            level.onValueChanged.AddListener(ChooseVersion);
            ChooseActivity(0);
            return;
        }
        var weather = Choice(1, exercise ? 1 : 0, "Weather", UiLocalization.T("Weather"));
        var environment = Choice(1, exercise ? 2 : 1, "Environment", UiLocalization.T("Season"));
        trainingVariant = Choice(1, exercise ? 3 : 2, "Variant", UiLocalization.T("Variation"));

        CreateTrainingRows(rows);

        void Fill(Dropdown field, IEnumerable<string> labels, int selected = 0)
        {
            field.ClearOptions();
            field.AddOptions(labels.ToList());
            field.SetValueWithoutNotify(Mathf.Max(0, selected));
            field.RefreshShownValue();
            field.interactable = field.options.Count > 1;
        }
        var modes = rows.GroupBy(r => r.Command).ToArray();
        trainingEnvironment = 211;
        Fill(mode, modes.Select(g => TrainingMode(g.First())));
        bool[] outcomes = null;
        TrainingBranch[][] levels = null;
        (int Count, int MechaDress)[] casts = null;
        int[] scenes = null, weatherTypes = null, seasons = null;
        void SetWeather(int index)
        {
            // Keep snow directly selectable even when only winter has a snow scene.
            seasons = scenes.Where(id => id / 10 % 10 == weatherTypes[index]).ToArray();
            int selected = Array.FindIndex(seasons, id => id / 100 == trainingEnvironment / 100 &&
                id % 10 == trainingEnvironment % 10);
            Fill(environment, seasons.Select(TrainingEnvironmentLabel), selected);
            trainingEnvironment = seasons.ElementAtOrDefault(environment.value);
        }
        void SetMembers(int index)
        {
            trainingSegments = level.value == levels.Length ? levels : null;
            var group = levels[trainingSegments == null ? level.value : 0];
            var cast = casts[index];
            trainingVariants = group.Where(b => b.Level == group[0].Level && b.Members == cast.Count)
                .Select(b => cast.MechaDress == 0 ? b : b.WithMecha(cast.MechaDress)).ToArray();
            var first = trainingVariants[0];
            string target = first.Target == 1 ? UiLocalization.T("Partner") : UiLocalization.T("Main character");
            var automatic = UiLocalization.T("By character");
            Fill(trainingVariant, trainingSegments != null || trainingVariants.Length == 1 ? new[] { automatic } :
                trainingVariants.Select(b => b.Types.Length == 0 ? UiLocalization.T("Extra 000") :
                    target + " · " + string.Join(" / ", b.Types)).Prepend(automatic));
            RefreshCast(trainingCast);
        }
        void SetLevel(int index)
        {
            var group = levels[index == levels.Length ? 0 : index];
            casts = group.Select(b => (Count: b.Members, MechaDress: 0)).Distinct().ToArray();
            if (storySelectedEntry.ScenarioId == 9 && group.Any(b => b.Members == 2))
                casts = casts.Concat(new[] { (2, 200801), (2, 200802), (2, 200803) }).ToArray();
            if (members) Fill(members, casts.Select(c => c.MechaDress != 0
                ? UiLocalization.T("Mecha Overdrive") + " · " + (c.MechaDress % 100)
                : c.Count == 1 ? UiLocalization.T("Solo") : UiLocalization.T("Pair")),
                Array.IndexOf(casts, (trainingBranch?.Members ?? 1, trainingBranch?.MechaDress ?? 0)));
            var parts = (index == levels.Length ? levels : new[] { group }).Select(g => g[0]).ToArray();
            scenes = Enumerable.Range(1, 5).SelectMany(s => Enumerable.Range(1, 4).Select(w => 100 * s + 10 * w + 1))
                .Append(414).Where(code => parts.All(part => part.SupportsScene(code) &&
                    Main.AbList.ContainsKey(TrainingEnvParam.Prefix(part.Cut, part.Sub) + code))).ToArray();
            weatherTypes = scenes.Select(id => id / 10 % 10).Distinct().OrderBy(id => id).ToArray();
            Fill(weather, weatherTypes.Select(TrainingWeatherLabel), Array.IndexOf(weatherTypes, trainingEnvironment / 10 % 10));
            SetWeather(weather.value);
            SetMembers(members ? members.value : 0);
        }
        string LevelLabel(TrainingBranch[] group)
        {
            var row = group[0];
            if (exercise)
            {
                string range = row.Level == group[^1].Level ? $"Lv.{row.Level}" : $"Lv.{row.Level}–{group[^1].Level}";
                return row.Facility == 0 ? range : string.Format(UiLocalization.T("Facility {0}"), range);
            }
            if (row.Segment > 0) return string.Format(UiLocalization.T("Part {0}"), row.Segment);
            // Shrine sub_id selects the fortune slip (prop1034_00..02).
            // The five character variations are selected independently.
            if (row.Command == 303 && row.Cut == 103030)
            {
                if (row.Sub == 1) return UiLocalization.T("Great blessing");
                if (row.Sub == 2) return UiLocalization.T("Medium blessing");
                if (row.Sub == 3) return UiLocalization.T("Small blessing");
            }
            if (levels.Length > 1) return string.Format(UiLocalization.T("Version {0}"), row.Sub);
            return UiLocalization.T("Full cut");
        }
        void SetResult(int index)
        {
            levels = modes[mode.value].Where(r => r.Success == outcomes[index])
                .GroupBy(r => (r.Cut, r.Sub, r.Result, r.Dress)).Select(g => g.ToArray()).ToArray();
            var labels = levels.Select(LevelLabel);
            if (levels[0][0].Segment > 0)
                labels = labels.Append(UiLocalization.T("Full cut"));
            Fill(level, labels, exercise ?
                Array.FindIndex(levels, g => g.Any(b => b.Level == trainingBranch?.Level)) : 0);
            SetLevel(level.value);
        }
        void SetMode(int index)
        {
            outcomes = modes[index].Select(b => b.Success).Distinct().ToArray();
            if (result) Fill(result, outcomes.Select(ok => ok ? UiLocalization.T("Success") :
                UiLocalization.T("Failure")), Array.IndexOf(outcomes, trainingBranch?.Success ?? true));
            SetResult(result ? result.value : 0);
        }
        mode.onValueChanged.AddListener(SetMode);
        if (result) result.onValueChanged.AddListener(SetResult);
        level.onValueChanged.AddListener(SetLevel);
        if (members) members.onValueChanged.AddListener(SetMembers);
        environment.onValueChanged.AddListener(i =>
        {
            trainingEnvironment = seasons[i];
            RefreshTrainingRows(trainingBranch ?? trainingVariants[0]);
        });
        weather.onValueChanged.AddListener(i =>
        {
            SetWeather(i);
            RefreshTrainingRows(trainingBranch ?? trainingVariants[0]);
        });
        trainingVariant.onValueChanged.AddListener(_ => RefreshTrainingCast());
        trainingBranch = null;
        SetMode(0);
    }

    private int[] trainingCompanions = Array.Empty<int>();
    private readonly int[] trainingSupport = new int[1], trainingPerformers = new int[4], bathPartners = new int[2], setPartners = new int[5];
    private int[] trainingPicks => trainingVariants[0].Kind switch
    {
        TrainingBranch.Song => trainingPerformers,
        TrainingBranch.Bath => bathPartners,
        _ => trainingVariants[0].IsSet ? setPartners : trainingSupport
    };
    private StoryCast[] trainingGuests;
    private Text[] trainingGuestLabels;

    private void CreateTrainingRows(List<TrainingBranch> rows)
    {
        float stride = (storyEntryOptions.rect.width + 16) / 3;
        float width = stride - 16;
        Text Label(int index)
        {
            var text = GachaSetText("", storyEntryOptions, 18);
            text.alignment = TextAnchor.MiddleLeft;
            PlaceGachaSetItem(text.rectTransform, index % 3 * stride, 194 + index / 3 * 98, width, 22);
            storyConditionControls.Add(text.gameObject);
            return text;
        }

        if (trainingCast == null)
        {
            var toggle = CreateOverdriveToggle(storyEntryOptions);
            PlaceGachaSetItem((RectTransform)toggle.transform, storyEntryOptions.rect.width - 160, -73, 160, 35);
            trainingCast = CreateStoryCast(storyEntryOptions, width, toggle);
            BindStoryOverdrive(trainingCast);
            trainingCast.Root.anchoredPosition = new Vector2(0, -216);
        }
        trainingCast.Root.gameObject.SetActive(true);
        trainingCast.Overdrive.gameObject.SetActive(true);
        Label(0).text = UiLocalization.T("Trainee");

        trainingCompanions = Array.Empty<int>();
        int count = rows.Max(r => Mathf.Max(r.Members - 1, r.FixedCharacters(0).Length));
        trainingGuests = new StoryCast[count];
        trainingGuestLabels = new Text[count];
        for (int i = 0; i < count; ++i)
        {
            int index = i;
            var cast = trainingGuests[i] = CreateStoryCast(storyEntryOptions, width, trainingCast.Overdrive,
                (c, model) => PickTrainingGuest(c, index, model));
            trainingGuestLabels[i] = Label(i + 1);
            cast.Root.anchoredPosition = new Vector2((i + 1) % 3 * stride, -216 - (i + 1) / 3 * 98);
            storyConditionControls.Add(cast.Root.gameObject);
        }
    }

    private void PickTrainingGuest(StoryCast cast, int index, bool model)
    {
        if (model)
        {
            if (!cast.Overdrive.isOn) return;
            PickStoryOutfit(cast.Model ?? LiveCharacterLoadData.Capture(cast.TraineeSlot), true, true, (actor, _) =>
            {
                cast.Model = actor;
                SetRecommendedSlot(cast.ModelSlot, actor);
            });
        }
        else if (trainingVariants[0].SelectPartner)
            ShowStoryActorPicker(trainingGuestLabels[index].text, TrainingCandidates(index), trainingPicks[index],
                id => { trainingPicks[index] = id; RefreshTrainingCast(); });
    }

    private int[] TrainingCandidates(int index)
    {
        IEnumerable<int> pool = trainingVariants[0].Kind switch
        {
            TrainingBranch.Song => storyCharacters.Keys.OrderBy(id => id),
            TrainingBranch.Bath => TrainingBranch.BathPartners,
            _ => trainingPartners
        };
        return pool.Where(id => id != storyTrainee && !trainingCompanions.Where((_, i) => i != index).Contains(id)).ToArray();
    }

    private Dictionary<int, LiveCharacterLoadData> CaptureTrainingModels()
    {
        var models = new Dictionary<int, LiveCharacterLoadData>();
        if (!trainingCast.Overdrive.isOn) return models;
        models.Add(0, trainingCast.Model);
        for (int i = 0; i < trainingCompanions.Length; ++i)
            if (trainingGuests[i].Model is { } model) models.Add(i + 1, model);
        return models;
    }

    private void RefreshTrainingCast()
    {
        var first = trainingVariants[0];
        if (first.SelectPartner)
        {
            int n = first.Members - 1;
            trainingCompanions = trainingPicks.Take(n).ToArray();
            for (int i = 0; i < n; i++)
                if (trainingPicks[i] == 0 || trainingPicks[i] == storyTrainee ||
                    trainingCompanions.Take(i).Contains(trainingPicks[i]))
                    trainingPicks[i] = trainingCompanions[i] = TrainingCandidates(i).FirstOrDefault();
        }
        trainingBranch = first;
        trainingSequence = null;
        if (trainingSegments != null)
        {
            trainingSequence = trainingSegments.Select(group =>
            {
                int type = UmaDatabaseController.Instance.ReadTrainingVariation(storyTrainee, group[0].Cut, 0);
                return group.FirstOrDefault(b => b.Types.Contains(type));
            }).ToArray();
            trainingBranch = trainingSequence.All(b => b != null) ? trainingSequence[0] : null;
        }
        else if (trainingVariants.Length > 1)
        {
            int partner = first.SelectPartner ? trainingPicks[0] : first.FixedCharacters(storyTrainee).FirstOrDefault();
            int type = UmaDatabaseController.Instance.ReadTrainingVariation(first.Target == 1 ? partner : storyTrainee, first.Cut, first.Target);
            trainingBranch = trainingVariant.value > 0 ? trainingVariants[trainingVariant.value - 1] :
                trainingVariants.FirstOrDefault(r => r.Types.Contains(type));
        }
        if (!first.SelectPartner) trainingCompanions = (trainingBranch ?? first).FixedCharacters(storyTrainee);
        RefreshTrainingRows(trainingBranch ?? first);
        storyEntryPlay.interactable = trainingBranch != null && (first.IsSet || trainingEnvironment != 0) && !trainingCompanions.Contains(0);
        storyEntryStatus.text = trainingBranch == null ? UiLocalization.T("Choose a variation for this character") :
            !storyEntryPlay.interactable ? UiLocalization.T("Missing environment or partner") :
            first.OffCamera ? UiLocalization.T("Partner off camera") :
            trainingBranch.Cut == 108010 && trainingBranch.Index == 0 ? UiLocalization.T("Unassigned cut without a sound cue") :
            "";
    }

    private StoryCutIn CreateTrainingCut(StoryTimelineResources assets)
    {
        if (trainingBranch.Kind == TrainingBranch.Poster)
            return new StoryPoster(assets, storyRetainedReferences, scenarioCards[trainingCast.Card],
                trainingCast.Model, trainingBranch.Path, GachaSetFont);
        var models = CaptureTrainingModels();
        StoryTrainingCutIn Part(TrainingBranch branch) => new StoryTrainingCutIn(assets, branch, trainingEnvironment,
            storyTrainee, trainingCompanions, models, trainingCast.Card, trainingRamenChoice,
            branch.Kind == TrainingBranch.PhotoBook ? GachaSetFont : null);
        var sequence = trainingBranch.Kind == TrainingBranch.Fan
            ? UmaDatabaseController.Instance.FanExchange(storyTrainee) : trainingSequence;
        return sequence == null ? Part(trainingBranch) :
            new StoryTrainingGroup(assets, sequence.Select(Part).ToArray());
    }

    private void RefreshTrainingRows(TrainingBranch branch)
    {
        bool free = trainingCast.Overdrive.isOn;
        void SetModelEnabled(StoryCast cast)
        {
            cast.ModelSlot.GetComponent<Button>().interactable = free;
            if (!cast.ModelSlot.TryGetComponent<CanvasGroup>(out var group))
                group = cast.ModelSlot.gameObject.AddComponent<CanvasGroup>();
            group.alpha = free ? 1f : .5f;
        }

        SetModelEnabled(trainingCast);
        string role = !branch.SelectPartner ? UiLocalization.T("Fixed cast") :
            branch.Kind == TrainingBranch.Song || branch.IsSet ? UiLocalization.T("Performers") :
            UiLocalization.T("Support character");
        for (int i = 0; i < trainingGuests.Length; ++i)
        {
            var cast = trainingGuests[i];
            bool visible = i < trainingCompanions.Length;
            cast.Root.gameObject.SetActive(visible);
            trainingGuestLabels[i].gameObject.SetActive(visible);
            var source = cast.TraineeSlot;
            var button = source.GetComponent<Button>();
            if (!free || !visible || button.interactable != branch.SelectPartner ||
                !branch.SelectPartner && source.CharaEntry?.Id != trainingCompanions[i])
                cast.Model = null;
            if (!visible) continue;
            SetModelEnabled(cast);
            trainingGuestLabels[i].text = trainingCompanions.Length > 1 ? role + " " + (i + 1) : role;
            button.interactable = branch.SelectPartner;
            int id = trainingCompanions[i];
            if (id == 0) continue;
            var character = UmaViewerBuilder.Instance.ResolveStoryLiveCharacter(id, branch.Command == 4001);
            if (character.IsMob && !character.Icon)
                character.Icon = LoadStoryIcon($"mob/trained_mob_chr_icon_{id}_col01_01");
            int dress = branch.IsSet ? branch.Dress : branch.Command == 4001 ? 5 : id == 9049 && !branch.SelectPartner ? 904901 :
                UmaDatabaseController.Instance.TrainingOutfit(branch, trainingEnvironment / 100, id, 0).Dress;
            var native = new LiveCharacterLoadData { CharaEntry = character, MasterDressId = dress };
            SetRecommendedSlot(source, native);
            SetRecommendedSlot(cast.ModelSlot, cast.Model ?? native);
        }
    }
}
