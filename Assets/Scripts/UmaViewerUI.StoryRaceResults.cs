using System;
using System.Linq;
using System.Collections.Generic;
using Gallop;
using UnityEngine;
using Entry = UmaDatabaseController.StoryMenuEntry;

public partial class UmaViewerUI
{
    private string RaceHeading(StoryRoutePlan.Step step)
    {
        if (!step.Options.All(e => e.RaceEvent))
            return UiLocalization.T("Event variants");
        int goal = step.First.RaceGoal;
        string label = step.First.RaceBefore != null
            ? ScenarioRaceHeading(step.First) : UiLocalization.T("Race variants");
        if (goal <= 0 || !step.Options.All(e => e.RaceGoal == goal)) return label;
        return label + "   ·   " + (goal == 1 ? UiLocalization.T("Goal: win") :
            string.Format(UiLocalization.T("Goal: top {0}"), goal));
    }

    private string ScenarioRaceHeading(Entry entry)
    {
        string label = entry.StoryId == 400010009 ? UiLocalization.T("Race goal") :
            entry.StoryId == 400004061 ? UiLocalization.T("After the race") :
            entry.RaceAfter != null ? UiLocalization.T("Pre-race interview") :
            UiLocalization.T("Race result");
        return label + " · " + StoryTitle(entry.RaceBefore?.Before ?? entry, true);
    }

    // The server supplies a story ID for many finishes without disclosing a
    // rank threshold. In that case show the authored recap, never a guessed rank.
    private readonly Dictionary<(string, int, Language, string, int, int), string[]> raceSummaries =
        new Dictionary<(string, int, Language, string, int, int), string[]>();

    private static IEnumerable<string> SummaryLines(StoryTimelineData timeline, StoryTimelineTranslation translation) =>
        timeline.BlockList.SelectMany(block => StoryTimelinePlayback.Texts(block))
            .Where(t => t.DifferenceFlag == 0)
            .Select(t => StoryEntryConditions.Clean(translation.Text(t)).Trim())
            .Where(t => t.Length > 0);

    private void ReadRaceSummary(Entry entry, (string, int, Language, string, int, int) cache, StoryTranslationCatalog translations)
    {
        string key = entry.ShortKey;
        string path = FindStoryResource(key);
        if (path == null || !UmaViewerDownload.IsAssetCached(Main.AbList[path])) return;
        try
        {
            using var resources = new StoryTimelineResources();
            var timeline = resources.Load<StoryTimelineData>(path);
            var translation = translations?.Load(path, timeline) ?? StoryTimelineTranslation.Untranslated(timeline);
            SetStoryCharacter(entry, translation);
            raceSummaries[cache] = SummaryLines(timeline, translation).ToArray();
        }
        catch (Exception error)
        {
            Debug.LogWarning("[Story] Recap unavailable for " + key + ": " + error.Message);
        }
    }

    private string DistinctRaceSummary(StoryRoutePlan.Step step, Entry option)
    {
        string[] Lines(Entry entry)
        {
            return raceSummaries.TryGetValue(RouteCacheKey(entry),
                out var lines) ? lines : Array.Empty<string>();
        }
        var others = step.Options.Where(e => e != option).SelectMany(Lines).ToHashSet();
        var value = Lines(option).FirstOrDefault(line => line.Length >= 6 && !others.Contains(line));
        if (value == null || value.Length <= 42) return value;
        int end = value.IndexOfAny(new[] { '。', '！', '？' });
        return end >= 6 && end < 42 ? value.Substring(0, end + 1) : value.Substring(0, 41) + "…";
    }

    // JP race 25, bonus group 16: HaveSkill(202061) grants 300131, the
    // gimmick trigger. The rank gate is common to both replay outcomes.
    private void DrawOptionalEpisode(StoryRoutePlan.Step step)
    {
        var first = step.First;
        bool arima = first.SourceRow == 713 && first.StoryId == 20006231;
        string normal = UiLocalization.T("Standard route");
        string special = StoryTitle(first, true);
        if (arima)
        {
            RouteHeading(UiLocalization.T("Arima Kinen  ·  Finish in the top 2"));
            RouteHeading(UiLocalization.T("Japan’s #1 Uma grants Japan’s Supreme Commander"), true);
            normal = UiLocalization.T("No skill activation · Special Week 2nd") + "  ·  " + normal;
            special = UiLocalization.T("Skill activated · Special Week 1st") + "  ·  " + special;
        }
        else RouteHeading(UiLocalization.T("Story branch"));
        DrawBranches(new List<BranchNode> {
            new BranchNode(normal, step.Selected == null, () => storyPlan.Choices.Variants.Remove(step)),
            new BranchNode(special, step.Selected != null, () => storyPlan.Choices.Variants[step] = first, first)
        });
    }

    private string RaceStanding(bool win, int goal = 0) => win ? UiLocalization.T("1st") :
        goal == 2 ? UiLocalization.T("2nd") :
        goal > 2 ? string.Format(UiLocalization.T("Places 2–{0}"), goal) :
        UiLocalization.T("Did not win");

    // A gallery variant selects a story ID. Gallery sort order and the
    // suggested replay are not indicators of victory.
    private string RaceVariant(Entry entry)
    {
        string Ahead(int rival, bool ahead)
        {
            string name = StoryCharacterName(rival);
            return ahead ? string.Format(UiLocalization.T("Ahead of {0}"), name) :
                string.Format(UiLocalization.T("Behind {0}"), name);
        }
        if (entry.RaceBefore is { } race && race.Results.Length > 1)
        {
            if (race.Before.StoryId == 400006029) return null;
            if (race.Before.StoryId == 400006026)
                return entry.StoryId == 400006027 ? UiLocalization.T("Beat Venus Paques")
                    : UiLocalization.T("Other result");
            if (race.Before.ScenarioId == 2 && race.Results.Length == 3)
                return entry.StoryId == race.Results[0] ? UiLocalization.T("Win") :
                    entry.StoryId == race.Results[1] ? UiLocalization.T("Draw") :
                    UiLocalization.T("Loss");
            return RaceStanding(entry.StoryId != race.Results.Last(), race.Goal);
        }
        switch (entry.StoryId)
        {
            case 400006036: return UiLocalization.T("Standard field");
            case 400006039: return UiLocalization.T("With Montjeu");
            case 400010020: return UiLocalization.T("Standard field");
            case 400010021: return UiLocalization.T("With Almond Eye");
            case 400013030: return UiLocalization.T("Multiple wins for Japan");
            case 400013031: return UiLocalization.T("Japan’s first win");
            case 400001022: return UiLocalization.T("No URA title");
            case 400001030: return UiLocalization.T("URA champion");
            case 501001305: case 501003305: case 501005306: case 501005310: case 501005314: case 501005318:
            case 501008309: case 501009304: case 501009307: case 501009314: case 501009319:
            case 501026306: case 501031313: case 501091305:
                return RaceStanding(true);
            case 501001306: case 501003306: case 501005307: case 501005315: case 501005319:
            case 501008310: case 501009315: case 501009320: case 501026307: case 501091306:
                return RaceStanding(false, entry.RaceGoal);
            case 501001307: case 501001309: return Ahead(1020, true);
            case 501001308: case 501001310: return Ahead(1020, false);
            case 501001311: return Ahead(1014, true);
            case 501001312: return Ahead(1014, false);
            case 501003307: case 501026308: return UiLocalization.T("Double crown");
            case 501026309: case 501026311:
                if (storyPlan.Roots.TryGetValue(entry, out int? index) && index == 1) return RaceStanding(false, entry.RaceGoal);
                return entry.StoryId == 501026309 ? UiLocalization.T("No double crown") :
                    UiLocalization.T("No Triple Crown");
            case 501003308: return UiLocalization.T("No double crown");
            case 501003204: return UiLocalization.T("Triple Crown bid");
            case 501003309: case 501026310: return UiLocalization.T("Triple Crown");
            case 501003205: case 501003310:
                return UiLocalization.T("No Triple Crown");
            case 501005311: return UiLocalization.T("Mayano Top Gun wins");
            case 501005312: return UiLocalization.T("Another runner wins");
            case 501006118: return UiLocalization.T("Spectate");
            case 501006119: return UiLocalization.T("Race");
            case 501007309: return UiLocalization.T("No repeat title");
            case 501007310: return UiLocalization.T("Second straight Takarazuka Kinen");
            case 501008305: case 501008307: case 501008315: return Ahead(1009, true);
            case 501008306: case 501008308: case 501008316: return Ahead(1009, false);
            case 501009305: case 501009308: return UiLocalization.T("Winless") + " · " + Ahead(1008, true);
            case 501009306: case 501009309: case 501009311: case 501009317: return Ahead(1008, false);
            case 501009310: case 501009316: return Ahead(1008, true);
            case 501031314: return UiLocalization.T("Defeat · Oguri visits");
            case 501031315: return UiLocalization.T("Defeat · No visit");
            case 501031324: return UiLocalization.T("Japan Cup or Arima Kinen");
            case 501031325: return UiLocalization.T("Japan Cup only");
            case 501091307: return UiLocalization.T("Double Tiara");
            case 501091311: return UiLocalization.T("Triple Tiara");
            case 501091308: case 501091312: return UiLocalization.T("Win this race");
            case 501091309: case 501091313: return RaceStanding(false, entry.RaceGoal);
            case 501091117: return UiLocalization.T("Triple Tiara won");
            case 501091118: return UiLocalization.T("No Triple Tiara");
            case 501129312: return UiLocalization.T("7 turf G1 wins after Yasuda Kinen");
            case 501129313: return UiLocalization.T("Other Yasuda Kinen win");
            case 501137117: return UiLocalization.T("Choose front or runaway");
            case 501137118: return UiLocalization.T("Front runner only");
            case 501137205: return UiLocalization.T("Front runner");
            case 501137206: return UiLocalization.T("Runaway");
            case 501137310: return UiLocalization.T("Front runner · 1st");
            case 501137311: return UiLocalization.T("Front runner · 2nd");
            case 501137312: return UiLocalization.T("Runaway · 1st");
            case 501137313: return UiLocalization.T("Runaway · 2nd");
            default: return null;
        }
    }

    // Parameter branches instead select a target within the same timeline.
    // Match the actual target blocks, including the different short versions.
    private string[] RaceResults(Entry entry, StoryRouteScript.Fork fork)
    {
        if (!fork.Result) return null;
        bool Pair(int a, int b) => fork.Targets.Length == 2 && fork.Targets[0] == a && fork.Targets[1] == b;
        string[] WinLose(int goal = 0) => new[] { RaceStanding(true), RaceStanding(false, goal) };
        switch (RouteKey(entry))
        {
            case "storytimeline_501130209" when fork.Targets.SequenceEqual(new[] { 20, 37, 54, 68, 84 }):
                return new[] { UiLocalization.T("Winless against Almond Eye"),
                    UiLocalization.T("Losing record against Almond Eye"),
                    UiLocalization.T("Winning record against Almond Eye"),
                    UiLocalization.T("Unbeaten against Almond Eye"),
                    UiLocalization.T("Even record against Almond Eye") };
            case "storytimeline_501130204" when Pair(2, 31):
                return new[] { UiLocalization.T("No Double Tiara"),
                    UiLocalization.T("Double Tiara · Triple Tiara bid") };
            case "storytimeline_501075306" when Pair(9, 11):
            case "storytimeline_501075307" when Pair(9, 15):
                return new[] { UiLocalization.T("Undefeated champion"),
                    UiLocalization.T("Won after a previous loss") };
            case "storytimeline_501081311" when fork.Targets.SequenceEqual(new[] { 46, 66, 86 }):
                return new[] { UiLocalization.T("Usually pace chasing"),
                    UiLocalization.T("Usually held back"),
                    UiLocalization.T("Usually front running") };
            case "storytimeline_501116210" when Pair(5, 8):
                return new[] { UiLocalization.T("First race at Nakayama"),
                    UiLocalization.T("Has raced at Nakayama") };
            case "storytimeline_501129316" when Pair(12, 13):
                return new[] { UiLocalization.T("9 turf G1 wins"),
                    UiLocalization.T("Other winning record") };
            case "storytimeline_400006010" when Pair(8, 9):
                return new[] { UiLocalization.T("Classic · Prix Niel"),
                    UiLocalization.T("Senior · Prix Foy") };
            case "storytimeline_400010009" when Pair(42, 63):
                return new[] { UiLocalization.T("Derby is a goal"),
                    UiLocalization.T("Derby is not a goal") };
            case "storytimeline_501007424" when Pair(6, 7):
            case "storytimeline_501007310" when Pair(28, 30):
                return new[] { UiLocalization.T("Asks for more praise"),
                    UiLocalization.T("Fired up for next year") };
            case "storytimeline_400004051" when Pair(2, 6):
            case "storytimeline_400004060" when Pair(5, 7):
                return new[] { UiLocalization.T("First race won"),
                    UiLocalization.T("First race lost · Rally") };
            case "storytimeline_400004061" when Pair(5, 7):
                return new[] { UiLocalization.T("Looking forward to the next race"),
                    UiLocalization.T("Cheering for the next race") };
            case "storytimeline_400004070" when Pair(6, 9):
                return new[] { UiLocalization.T("Interview as a favorite"),
                    UiLocalization.T("Regular interview") };
            case "storytimeline_400004071" when Pair(3, 9):
                return new[] { UiLocalization.T("Overall champion"),
                    UiLocalization.T("Miss the overall title") };
            case "storytimeline_400010007" when Pair(2, 3):
            case "storytimeline_400010013" when Pair(2, 6):
            case "storytimeline_400010022" when Pair(2, 6):
                return WinLose();
            case "storytimeline_501006119" when Pair(3, 8):
            case "storytimeline_501006418" when Pair(1, 3):
                return new[] { UiLocalization.T("Oguri Cap ahead"),
                    UiLocalization.T("Tamamo Cross ahead") };
            case "storytimeline_501026309" when Pair(2, 8):
            case "storytimeline_501026424" when Pair(2, 5):
            case "storytimeline_501026311" when Pair(3, 20):
            case "storytimeline_501026426" when Pair(2, 6):
                return WinLose(entry.RaceGoal);
            case "storytimeline_400001043" when fork.Targets.SequenceEqual(new[] { 13, 17, 22 }):
            case "storytimeline_400001418" when fork.Targets.SequenceEqual(new[] { 9, 10, 11 }):
                return new[] { UiLocalization.T("Beat Happy Meek"),
                    UiLocalization.T("Win again against Happy Meek"),
                    UiLocalization.T("Lose to Happy Meek") };
            case "storytimeline_400001022" when Pair(10, 17):
            case "storytimeline_400001411" when Pair(3, 4):
                return new[] { UiLocalization.T("Thanks and encouragement"),
                    UiLocalization.T("Thanks") };
            case "storytimeline_400001030" when Pair(38, 39):
            case "storytimeline_400001412" when Pair(3, 4):
                return new[] { UiLocalization.T("End of celebration"),
                    UiLocalization.T("Receive the fan after the party") };
            case "storytimeline_400001017" when Pair(70, 91):
            case "storytimeline_400001406" when Pair(3, 7):
                return new[] { UiLocalization.T("Receive the trainer handbook"),
                    UiLocalization.T("No handbook") };
            default: return null;
        }
    }
}
