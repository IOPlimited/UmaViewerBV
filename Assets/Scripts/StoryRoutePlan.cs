using System;
using System.Collections.Generic;
using System.Linq;
using Gallop;
using Newtonsoft.Json.Linq;
using Entry = UmaDatabaseController.StoryMenuEntry;
using Fork = StoryRouteScript.Fork;
using Conditions = StoryEntryConditions;

// One immutable set of possible steps per starting point. Only the selected,
// eligible entries are handed to the existing one-part-ahead preloader.
internal sealed class StoryRoutePlan
{
    internal sealed class Step
    {
        internal readonly List<Entry> Options = new List<Entry>();
        internal bool Optional, Hidden;
        internal Entry First => Options[0];
        internal Entry Selected;
        internal Step Source, ExtraStart;
        internal int EventActor;
        internal bool Linked => Source != null && Source != this;
    }

    internal sealed class Settings
    {
        internal Dictionary<Step, Entry> Variants = new Dictionary<Step, Entry>();
        internal Dictionary<(Entry, int, int), int> Picks = new Dictionary<(Entry, int, int), int>();
        internal Dictionary<int, int> History = new Dictionary<int, int>();
        internal int TeamName;
        internal HashSet<Step> Extras = new();
        internal Dictionary<int, bool> Events = new();
        internal Settings Copy() => new Settings {
            TeamName = TeamName,
            Extras = new HashSet<Step>(Extras),
            Events = new Dictionary<int, bool>(Events),
            Variants = new Dictionary<Step, Entry>(Variants),
            Picks = new Dictionary<(Entry, int, int), int>(Picks), History = new Dictionary<int, int>(History)
        };
    }

    internal readonly List<Step> Steps = new List<Step>();
    internal readonly Dictionary<Entry, StoryRouteScript> Scripts = new Dictionary<Entry, StoryRouteScript>();
    private readonly Dictionary<int, int> requiredHistory = new Dictionary<int, int>();
    internal readonly Dictionary<int, Conditions.Input> Prior = new Dictionary<int, Conditions.Input>();
    internal readonly Dictionary<int, Fork> Sources = new Dictionary<int, Fork>();
    internal readonly Dictionary<Entry, int?> Roots = new Dictionary<Entry, int?>();
    internal readonly HashSet<Entry> Eligible = new HashSet<Entry>();
    internal readonly HashSet<int> Missing = new HashSet<int>();
    internal bool Unresolved(Entry entry) => !Eligible.Contains(entry) && Rules[entry.StoryId].Any(row =>
        Conditions.Unknown(row) || Missing.Contains((int)row["prior"]));
    internal readonly ILookup<int, JToken> Rules;
    internal Settings Choices = new Settings();
    private readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
    private readonly Dictionary<Entry, Step> owners = new Dictionary<Entry, Step>();
    private readonly HashSet<Entry> played = new HashSet<Entry>();
    private readonly Entry start;
    private readonly Entry climaxRace;
    internal IEnumerable<Entry> Playlist => Steps.Select(s => s.Selected).Where(e => e != null);

    internal readonly StoryScenarioBranches Scenario;
    internal readonly int Trainee;
    internal bool PriorTeamName => !Sources.ContainsKey(400002217) &&
        Scripts.Any(pair => pair.Value.Forks.Any(f => TeamChant(pair.Key, f)));
    private static bool TeamChant(Entry entry, Fork fork) => fork.Result && fork.Values.Length == 5 &&
        entry.StoryId is 400002020 or 400002027 or 400002044;
    internal int DressTrainee(Entry e) => Scenario?.Outfits.GetValueOrDefault(e) ?? 0;
    internal bool HasDressVariants(Step step) => step.Options.Count > 1 && step.Options.Any(e => DressTrainee(e) != 0);
    internal bool IncludeEvent(Step step) => Choices.Events.TryGetValue(step.EventActor, out bool enabled)
        ? enabled : step.EventActor == Trainee || Steps[0].EventActor == step.EventActor;

    internal static bool SameVariants(Entry a, Entry b) =>
        a.VariantGroup != 0 && a.VariantGroup == b.VariantGroup && a.Category == b.Category &&
        a.CharacterId == b.CharacterId && a.ScenarioId == b.ScenarioId &&
        // Some before/after race events share a group. Keep different gallery phases separate.
        (a.Category != "Character Card" || a.SortOrder / 1000000L == b.SortOrder / 1000000L);

    internal StoryRoutePlan(IEnumerable<Entry> route, bool continuous, JObject data, Conditions initial, Entry selected, int trainee = 0, StoryScenarioBranches scenario = null)
    {
        Scenario = scenario;
        start = selected;
        Trainee = trainee;
        void Add(Entry entry, bool optional)
        {
            // The gallery sorts first by date and priority. Variants from two
            // different races can interleave at the same date.
            var step = Steps.LastOrDefault(s => SameVariants(s.First, entry) || scenario?.Same(s.First, entry) == true);
            if (step == null || optional)
                Steps.Add(step = new Step { Optional = optional });
            step.Options.Add(entry);
            step.EventActor = scenario?.CharacterEvents.GetValueOrDefault(entry) ?? 0;
            owners.Add(entry, step);
            if (entry.GalleryFlag > 0) entries[entry.StoryId] = entry;
        }
        foreach (var entry in route)
        {
            // Starting directly on a performance bypasses its alternate introductions.
            if (selected.ScenarioLiveAfter != null && SameVariants(selected.ScenarioLiveAfter, entry)) continue;
            Add(entry, false);
            if (continuous && entry.OptionalEpisode != null)
                foreach (var part in UmaViewerUI.StoryRoute(entry.OptionalEpisode, false, null)) Add(part, true);
        }
        if (scenario != null)
        {
            Step extra = null;
            foreach (var step in Steps)
            {
                if (!StoryScenarioChapters.Extra(step.First)) extra = null;
                else step.ExtraStart = extra ??= step;
            }
            var sources = new Dictionary<Entry, Step>();
            foreach (var step in Steps)
                if (scenario.Linked.TryGetValue(step.First, out var link))
                {
                    if (!sources.TryGetValue(link, out var source)) sources[link] = source = step;
                    step.Source = source;
                }
        }
        // The second Climax preview recalls the first race without a condition-table row.
        if (continuous && entries.TryGetValue(400004051, out var race) && entries.TryGetValue(400004060, out var preview)
            && Steps.IndexOf(owners[race]) < Steps.IndexOf(owners[preview]))
            climaxRace = race;
        Rules = data["prerequisites"].Where(r => entries.ContainsKey((int)r["row"]["story_id"]))
            .Where(r => !Conditions.FixedAnswer(r) || (int)r["gain"] == 1 && entries.ContainsKey((int)r["prior"]))
            // The two Yasuda Kinen variants exclude one another. When starting
            // after them expose the Japan Cup outcome directly, not two flags.
            .Where(r => (int)r["row"]["story_id"] != 501129316 || entries.ContainsKey((int)r["prior"]))
            .ToLookup(r => (int)r["row"]["story_id"]);
        foreach (var input in initial.Inputs) Choices.History[input.Story] = input.Value;
        foreach (var row in Rules.SelectMany(group => group))
        {
            int prior = (int)row["prior"];
            if (Conditions.Unknown(row) || entries.ContainsKey(prior) || Prior.ContainsKey(prior)) continue;
            int required = Conditions.Required(row);
            requiredHistory[prior] = required == 0 ? 1 : required;
            if (required == 0)
            {
                Prior.Add(prior, new Conditions.Input { Story = prior, Values = new[] { 0, 1 }, Value = 1 });
                continue;
            }
            var input = initial.Inputs.FirstOrDefault(i => i.Story == prior) ??
                new Conditions(data, (int)row["row"]["story_id"], Config.Instance.TrainerGender == TrainerSex.Female)
                    .Inputs.First(i => i.Story == prior);
            Prior.Add(prior, input);
        }
        Refresh();
    }

    internal void IndexSources()
    {
        Sources.Clear();
        Missing.Clear();
        // Only expose a race result when the script actually has the
        // matching jump. Other rolls (team name, interview etc.) stay local.
        foreach (var entry in entries.Values)
        {
            // The five team-name choices have the same order as the award
            // scripts. Only bind a full, verified selection, never an unrelated roll.
            if (entry.StoryId == 400002217 && Scripts.TryGetValue(entry, out var team))
            {
                var names = team.Forks.FirstOrDefault(f => !f.Result &&
                    (f.Targets.SequenceEqual(new[] { 13, 15, 17, 19, 21 }) || f.Targets.SequenceEqual(new[] { 5, 6, 7, 8, 9 })));
                if (names != null) Sources[entry.StoryId] = names;
            }
            var targets = entry.RaceTargets;
            if (targets == null || !Scripts.TryGetValue(entry, out var race)) continue;
            var finish = race.Forks.FirstOrDefault(f => f.Result && f.Targets.SequenceEqual(targets));
            if (finish != null) Sources[entry.StoryId] = finish;
            else Missing.Add(entry.StoryId);
        }
        foreach (var row in Rules.SelectMany(group => group))
        {
            int id = (int)row["prior"];
            if (Conditions.Required(row) == 0 || Conditions.Unknown(row) || !entries.TryGetValue(id, out var entry)) continue;
            bool result = (int)row["result"] != 0;
            if (Scripts.TryGetValue(entry, out var script))
            {
                var sources = script.Forks.Where(f => f.Result == result && f.Values.Length > 1 && f.Shared == null).ToArray();
                if (sources.Length == 1 && sources[0].Values.Length >= Conditions.Required(row))
                {
                    Sources[id] = sources[0];
                    continue;
                }
            }
            Missing.Add(id);
        }
        Refresh();
    }

    internal int History(int id) => Choices.History.TryGetValue(id, out int value) ? value :
        Prior[id].Values.Contains(requiredHistory[id]) ? requiredHistory[id] : Prior[id].Value;

    private bool Matches(JToken row)
    {
        int id = (int)row["prior"], required = Conditions.Required(row);
        if (!entries.TryGetValue(id, out var prior))
            return Prior.ContainsKey(id) && (required == 0 ? History(id) != 0 : History(id) == required);
        if (!played.Contains(prior)) return false;
        if (required == 0) return true;
        return Sources.TryGetValue(id, out var fork) && Pick(prior, fork) + 1 == required;
    }

    private bool Played(int id) => entries.TryGetValue(id, out var entry) && played.Contains(entry);

    private int? Finish(int id) => Played(id) && Sources.TryGetValue(id, out var fork)
        ? Pick(entries[id], fork) : null;

    private bool UraDefeat => entries.TryGetValue(400001022, out var ending) &&
        Choices.Variants.GetValueOrDefault(owners[ending]) == ending;

    // A direct start has no earlier result. Keep every version available there.
    internal bool ScenarioAllows(Entry entry)
    {
        if (entry.StoryId == 400001022)
            return start.StoryId is not (400001036 or 400001046) && start.ScenarioLiveAfter == null;
        if (entry.StoryId is >= 400002030 and <= 400002035)
            return entry.StoryId == 400002030 ? !Played(400002028) && !Played(400002045) :
                !Played(400002029) && !Played(400002040);
        return true;
    }

    private bool SkipScenarioStep(Entry entry)
    {
        var anchor = entry.ScenarioLiveAfter;
        if (UraDefeat && (anchor?.StoryId is 400001035 or 400001045 || entry.StoryId is 400001036 or 400001046))
            return true;
        if (anchor != null)
            return owners.ContainsKey(anchor) && !played.Contains(anchor) ||
                start.ScenarioLiveAfter != null && SameVariants(start.ScenarioLiveAfter, anchor) && entry != start;
        // Use the actual introduction chosen in this run. Starting on a
        // Live or a result directly does not require the earlier introduction.
        var before = entry.RaceBefore?.Before;
        if (before != null && before.VariantGroup != 0)
        {
            var chosen = owners.TryGetValue(before, out var step) ? step.Selected : start.ScenarioLiveAfter ?? start.RaceBefore?.Before;
            if (chosen != null && SameVariants(chosen, before) && chosen != before) return true;
        }
        switch (entry.StoryId)
        {
            case 400004100: return Finish(400004071) == 0;
            case 400004101: return Played(400004100) || Finish(400004071) == 1;
            // Classic Arc outcome affects the return and New Year scripts.
            case 400006021: return Played(400006020);
            case 400006025: return Played(400006020) || Played(400006022) || Played(400006024);
            case 400006022: case 400006024: return Played(400006019) || Played(400006021);
            case 400006040: return Played(400006037) || Played(400006038);
            case 400006043: return Played(400006037) || Played(400006038) || Played(400006041);
            case 400006044: return Played(400006040) || Played(400006070) || Played(400006038) || Played(400006041) || Played(400006043);
            case 400006045: return Played(400006043) || Played(400006044);
            case 400010023: return Played(400010022);
            case 400010024: return Played(400010022);
            case 400010025: return Played(400010023) || Played(400010024) || Finish(400010022) == 1;
            case 400010026: return Played(400010024) || Played(400010025);
            default: return false;
        }
    }

    internal void Refresh()
    {
        played.Clear();
        Eligible.Clear();
        Roots.Clear();
        int grandMusic = 0;
        foreach (var step in Steps)
        {
            var first = step.First;
            step.Hidden = step != Steps[0] && first.Category == "Training Scenario" &&
                (SkipScenarioStep(first) || step.EventActor > 0 && !IncludeEvent(step) ||
                 step.ExtraStart != null && step.ExtraStart != Steps[0] && !Choices.Extras.Contains(step.ExtraStart));
            if (first.StoryId == 400003017 && grandMusic == 1029 ||
                first.StoryId == 400003022 && grandMusic == 1036)
                step.Hidden = true;
            if (step.Hidden)
            {
                step.Selected = null;
                continue;
            }
            foreach (var entry in step.Options)
            {
                if (!ScenarioAllows(entry)) continue;
                if (Conditions.Evaluate(Rules[entry.StoryId], Matches, out int? index)) Eligible.Add(entry);
                // Bourbon's second/third crowns have dedicated winning scripts.
                // In the fallback script, a win is possible only if an earlier
                // crown is already missing. Keep the selected race history coherent.
                int priorCrown = entry.StoryId == 501026309 ? 501026306 :
                    entry.StoryId == 501026311 ? 501026308 : 0;
                if (priorCrown != 0 && entries.TryGetValue(priorCrown, out var prior) && played.Contains(prior))
                    index = 1;
                if (entry.StoryId == 400004060 && climaxRace != null && played.Contains(climaxRace) &&
                    Sources.TryGetValue(climaxRace.StoryId, out var finish))
                    index = Pick(climaxRace, finish);
                Roots[entry] = index;
            }
            // Manual choices and the episode explicitly opened by the user take priority.
            var preferred = Trainee > 0 && HasDressVariants(step)
                ? step.Options.FirstOrDefault(e => DressTrainee(e) == Trainee && Eligible.Contains(e)) : null;
            step.Selected = Choices.Variants.TryGetValue(step, out var value) && value != null && Eligible.Contains(value)
                ? value : step.Optional ? null : step == Steps[0] && Eligible.Contains(start) ? start :
                preferred ?? step.Options.FirstOrDefault(Eligible.Contains);
            if (first.StoryId == 400002030 && step != Steps[0] && (Sources.ContainsKey(400002217) || PriorTeamName))
            {
                int award = 400002031 + Choices.TeamName;
                step.Selected = step.Options.FirstOrDefault(e => e.StoryId == award && Eligible.Contains(e)) ?? step.Selected;
            }
            if (step.Linked)
            {
                var chosen = step.Source.Selected;
                step.Selected = chosen == null ? null : step.Options.FirstOrDefault(e =>
                    Eligible.Contains(e) && Scenario.Linked[e] == Scenario.Linked[chosen]);
            }
            if (step.Selected != null)
            {
                played.Add(step.Selected);
                if (step.Selected.ScenarioLiveAfter != null && step.Selected.ScenarioId == 3)
                    grandMusic = step.Selected.ResourceMusicId;
                else if (first.StoryId == 400003017) grandMusic = 1036;
            }
        }
    }

    // Work backwards through AND/OR groups. A failed option must leave no
    // partial selection behind, including an incompatible earlier variant.
    internal bool Require(Entry entry)
    {
        var step = owners[entry];
        if (!ScenarioAllows(entry)) return false;
        if (entry.StoryId is >= 400002031 and <= 400002035 && (Sources.ContainsKey(400002217) || PriorTeamName))
        {
            Choices.TeamName = entry.StoryId - 400002031;
            Refresh();
            return played.Contains(entry);
        }
        if (step.Linked)
            entry = step.Source.Options.Single(e => Scenario.Linked[e] == Scenario.Linked[entry]);
        return Require(entry, new HashSet<Entry>());
    }
    private bool Require(Entry entry, HashSet<Entry> visiting)
    {
        if (played.Contains(entry)) return true;
        if (!visiting.Add(entry)) return false;
        var original = Choices.Copy();
        bool Apply(JToken row)
        {
            if (Conditions.Unknown(row)) return false;
            int id = (int)row["prior"], required = Conditions.Required(row);
            if (!entries.TryGetValue(id, out var prior))
                Choices.History[id] = required == 0 ? 1 : required;
            else
            {
                if (!Require(prior, visiting)) return false;
                if (required != 0)
                {
                    if (!Sources.TryGetValue(id, out var fork)) return false;
                    SetPick(prior, fork, required - 1);
                }
            }
            return true;
        }
        bool TrySelect()
        {
            Choices.Variants[owners[entry]] = entry;
            Refresh();
            return played.Contains(entry);
        }
        try
        {
            if (TrySelect()) return true;
            foreach (var group in Conditions.Groups(Rules[entry.StoryId]))
            {
                bool any = (int)group.First()["row"]["condition_type"] == 2;
                foreach (var row in group)
                {
                    Choices = original.Copy();
                    Refresh();
                    if ((any ? Apply(row) : group.All(Apply)) && TrySelect()) return true;
                    if (!any) break;
                }
            }
            Choices = original;
            Refresh();
            return false;
        }
        finally { visiting.Remove(entry); }
    }

    internal bool ChangesRoute(Entry entry, Fork fork) =>
        Sources.TryGetValue(entry.StoryId, out var source) && source == fork.Selection;

    // A new localization or actor changes the labels, not the selected transitions.
    internal void SetPick(Entry entry, Fork fork, int value)
    {
        if (entry.StoryId == 400002217 && ChangesRoute(entry, fork)) Choices.TeamName = value;
        else Choices.Picks[(entry, fork.Selection.Block, fork.Selection.RollStart)] = value;
    }

    internal int? Pick(Entry entry, Fork fork)
    {
        if (entry.StoryId == 400002217 && ChangesRoute(entry, fork) || TeamChant(entry, fork))
            return Choices.TeamName;
        // Each proposal's second result actually names the team. The first
        // result forgets or withdraws the suggestion. Follow the registration.
        if (fork.Result && entry.StoryId is >= 400002219 and <= 400002222 && fork.Values.Length == 2 &&
            Sources.ContainsKey(400002217))
            return Choices.TeamName == entry.StoryId - 400002219 ? 1 : 0;
        if (!fork.Result && !ChangesRoute(entry, fork)) return null;
        if (fork.Result && Roots.TryGetValue(entry, out int? root) && root.HasValue) return root;
        return Choices.Picks.TryGetValue((entry, fork.Selection.Block, fork.Selection.RollStart), out int pick) ? pick : 0;
    }

    internal void Bind(Entry entry, StoryTimelinePlayback playback)
    {
        playback.EntrySelectIndex = Roots[entry];
        if (!Scripts.TryGetValue(entry, out var script)) return;
        var choices = new Dictionary<int, int>();
        var results = new Dictionary<(int, int), int>();
        foreach (var fork in script.Reachable(f => Pick(entry, f)))
        {
            int? pick = Pick(entry, fork);
            if (!pick.HasValue) continue;
            if (fork.Result) results[(fork.Block, fork.RollStart)] = fork.Values[pick.Value];
            else choices[fork.Block] = fork.Values[pick.Value];
        }
        playback.PlannedChoices = choices;
        playback.PlannedResults = results;
    }
}
