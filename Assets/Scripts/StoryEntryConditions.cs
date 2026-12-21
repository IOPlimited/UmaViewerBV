using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Gallop;

// Gallery history is a different input from choices made inside this story.
internal sealed class StoryEntryConditions
{
    internal sealed class Input
    {
        internal int Story, Value;
        internal bool Result;
        internal string[] Labels;
        internal int[] Values;
    }

    internal readonly List<Input> Inputs = new List<Input>();
    private readonly List<JToken> relations;
    internal bool Unresolved { get; private set; }
    internal int? SelectIndex { get; private set; }
    internal bool Eligible { get; private set; }

    internal StoryEntryConditions(JObject data, int story, bool female)
    {
        relations = data["prerequisites"].Where(row => (int)row["row"]["story_id"] == story).ToList();
        using var translations = relations.Count != 0 && Config.Instance.Language == Language.Cn ? new StoryTranslationCatalog() : null;
        foreach (var group in relations.GroupBy(row => (int)row["prior"]))
        {
            var row = group.FirstOrDefault(item => (string)item["classification"] == "unique-visible-choice") ?? group.First();
            string kind = (string)row["classification"];
            if (kind == "prior-occurrence") continue;
            if (kind == "unresolved-choice-history") continue;
            var input = new Input { Story = group.Key, Result = kind == "prior-result" };
            if (input.Result)
            {
                var candidates = row["resultCandidates"].ToArray();
                input.Labels = candidates.Select(item => Clean(translations?.EntryText((string)row["sourceKey"], (int)item["block"]) ?? (string)item["text"])).ToArray();
                // Native gallery result history is one-based; it is not a ChoiceDataList index.
                input.Values = Enumerable.Range(1, candidates.Length).ToArray();
            }
            else
            {
                var variant = row["variants"].First(item => (string)item["gender"] == (female ? "female" : "male"));
                var options = variant["candidates"][0]["options"].ToArray();
                input.Labels = options.Select(item => Clean(translations?.EntryText((string)row["sourceKey"], (int)variant["candidates"][0]["block"], (int)item["rawIndex"]) ?? (string)item["text"])).ToArray();
                input.Values = options.Select(item => (int)item["choiceIndex"]).ToArray();
            }
            int required = (int)row[input.Result ? "result" : "gain"];
            input.Value = input.Values.Contains(required) ? required : input.Values.FirstOrDefault();
            Inputs.Add(input);
        }
        Refresh();
    }

    // Dialogue font sizes belong to the playback canvas, not the compact route labels.
    internal static string Clean(string text) => System.Text.RegularExpressions.Regex
        .Replace(text ?? "", @"<size=[0-9]+>|</size>", "").Replace("\r", "").Replace("\n", " ");

    internal void Refresh()
    {
        bool Match(JToken relation)
        {
            var input = Inputs.FirstOrDefault(item => item.Story == (int)relation["prior"]);
            // Outside continuous play the editable sibling represents this history.
            if (FixedAnswer(relation)) return false;
            return Required(relation) == 0 || input?.Value == Required(relation);
        }
        Eligible = Evaluate(relations, Match, out var index);
        SelectIndex = index;
        Unresolved = !Eligible && relations.Any(Unknown);
    }

    // The OR rows also list the single-answer versions of these events.
    // 501031325 ends at the Japan Cup (block 18), 501137118 at the normal
    // front-runner answer (block 61). Neither offers its sibling's second choice.
    internal static bool FixedAnswer(JToken row) =>
        (int)row["prior"] is 501031325 or 501137118 && (int)row["gain"] > 0;

    internal static int Required(JToken row) => FixedAnswer(row) ? 0 :
        (int)row["gain"] != 0 ? (int)row["gain"] : (int)row["result"];
    internal static bool Unknown(JToken row) => (string)row["classification"] == "unresolved-choice-history" && !FixedAnswer(row);
    internal static IEnumerable<IGrouping<int, JToken>> Groups(IEnumerable<JToken> rows, bool roots = false) =>
        rows.Where(row => (string)row["table"] == (roots ? "single_mode_story_root" : "single_mode_story_condition_set"))
            .GroupBy(row => (int)row["row"]["id"]);

    internal static bool Evaluate(IEnumerable<JToken> rows, Func<JToken, bool> match, out int? index)
    {
        bool Matches(JToken row) => !Unknown(row) && match(row);
        bool RowMatches(IGrouping<int, JToken> group) => (int)group.First()["row"]["condition_type"] == 2
            ? group.Any(Matches) : group.All(Matches);
        var conditions = Groups(rows).ToArray();
        var roots = Groups(rows, true).ToArray();
        var root = roots.FirstOrDefault(RowMatches);
        // JP suggest_index starts at 1. The two Almond Eye rows select
        // blocks 12/13, and the Vivlos challenge selects the first of 2/33.
        index = root != null ? (int)root.First()["row"]["suggest_index"] - 1 :
            roots.Length == 1 && (int)roots[0].First()["row"]["story_id"] == 501091206 ? 1 : (int?)null;
        return conditions.Length == 0 || conditions.Any(RowMatches);
    }
}
