using System;
using System.Collections.Generic;
using System.Linq;
using Gallop;

// Keep only value data after the timeline bundle has been released.
internal sealed class StoryRouteScript
{
    internal sealed class Fork
    {
        internal int Block;
        internal bool Result;
        internal int RollStart = -1;
        internal Fork Shared;
        internal Fork Selection => Shared ?? this;
        internal string Prompt;
        internal string[] Labels;
        internal int[] Values, Targets, Exits;
        // Aligned with visible replies. Only the selected reply can start its roll.
        internal Fork[] Outcomes;
    }

    internal readonly List<Fork> Forks = new List<Fork>();
    private readonly Dictionary<int, (Fork Source, int[] Targets)> deferred = new();
    private readonly Dictionary<int, int> next = new Dictionary<int, int>();

    internal StoryRouteScript(StoryTimelineData timeline, StoryTimelineTranslation translation, int flags)
    {
        var blocks = timeline.BlockList;
        var texts = blocks.Select(block => StoryTimelinePlayback.Texts(block).FirstOrDefault()).ToArray();
        bool Visible(int mask) => mask <= 0 || (mask & flags) == mask;
        int Target(int start)
        {
            if (start < 0) return -1;
            for (int n = start; n < blocks.Count; ++n)
                if (texts[n] == null || Visible(texts[n].DifferenceFlag)) return blocks[n].BlockIndex;
            return -1;
        }
        string Label(StoryTimelineTextClipData text) => StoryEntryConditions.Clean(translation.Text(text));
        Fork deferredSource = null;
        for (int i = 0; i < blocks.Count; i++)
        {
            int block = blocks[i].BlockIndex;
            var text = texts[i];
            next[block] = text == null ? (i + 1 < blocks.Count ? blocks[i+1].BlockIndex : -1) : Target(text.NextBlock);
            if (text == null || !Visible(text.DifferenceFlag)) continue;
            if (text.UsesDeferredChoice && deferredSource != null)
            {
                var targets = StoryTimelinePlayback.DeferredOrdinals(text.NextBlock, texts.Length, flags, j => texts[j])
                    .Take(deferredSource.Values.Length).Select(j => blocks[j].BlockIndex).ToArray();
                deferred.Add(block, (deferredSource, targets));
            }
            var choices = text.ChoiceDataList;
            var visible = Enumerable.Range(0, choices?.Count ?? 0).Where(j => Visible(choices[j].DifferenceFlag)).ToArray();
            Fork dialogue = null;
            if (visible.Length > 0)
            {
                Forks.Add(dialogue = new Fork {
                    Block = block, Prompt = Label(text), Values = visible,
                    Labels = visible.Select(j => StoryEntryConditions.Clean(translation.Choice(text, j))).ToArray(),
                    Targets = visible.Select(j => Target(choices[j].NextBlock)).ToArray(),
                    Exits = visible.Select(j => Target(choices[j].LoopExitNextBlock)).ToArray()
                });
            }
            if (text.DefersChoice) deferredSource = dialogue;
            // The player uses the reply's own flags and target when a reply is
            // present. A neighbouring reply can lead to a different roll or none.
            Fork AddRoll(int start)
            {
                var results = StoryTimelinePlayback.ResultOrdinals(text, start, texts.Length, flags, j => texts[j]).ToList();
                if (results.Count < 2) return null;
                var roll = new Fork {
                    Block = block, Result = true, RollStart = start, Prompt = Label(text),
                    Labels = results.Select(j => Label(texts[j])).ToArray(),
                    Values = Enumerable.Range(0, results.Count).ToArray(),
                    Targets = results.Select(j => blocks[j].BlockIndex).ToArray()
                };
                Forks.Add(roll);
                return roll;
            }
            if (dialogue == null)
            {
                if ((text.DifferenceFlag & 32) != 0) AddRoll(text.NextBlock);
                continue;
            }
            foreach (var group in Enumerable.Range(0, visible.Length)
                .Where(j => (choices[visible[j]].DifferenceFlag & 32) != 0)
                .GroupBy(j => choices[visible[j]].NextBlock))
            {
                var roll = AddRoll(group.Key);
                if (roll == null) continue;
                dialogue.Outcomes ??= new Fork[visible.Length];
                foreach (int j in group) dialogue.Outcomes[j] = roll;
            }
        }
        // Different replies can lead to exactly the same result list (e.g. URA's
        // six training challenges). Keep each transition but share one selection.
        foreach (var roll in Forks.Where(f => f.Result))
        {
            var shared = Forks.First(f => f.Result && f.Targets.SequenceEqual(roll.Targets));
            if (shared == roll) continue;
            roll.Shared = shared;
            shared.Prompt = null;
        }
    }

    // Manual dialogue can visit any visible edge. A loop also has an authored exit.
    internal HashSet<Fork> Reachable(Func<Fork, int?> selection)
    {
        var reachable = new HashSet<Fork>();
        var seen = new HashSet<int>();
        var work = new Stack<int>();
        void Visit(Fork fork)
        {
            if (!reachable.Add(fork)) return;
            int? selected = selection(fork);
            for (int i = 0; i < fork.Values.Length; ++i)
            {
                if (selected.HasValue && selected.Value != i) continue;
                var roll = fork.Outcomes?[i];
                if (roll != null) Visit(roll);
                else work.Push(fork.Targets[i]);
                if (fork.Exits != null && fork.Exits[i] >= 0) work.Push(fork.Exits[i]);
            }
        }
        work.Push(0);
        while (work.Count > 0)
        {
            int block = work.Pop();
            if (!next.TryGetValue(block, out int target) || !seen.Add(block)) continue;
            // Dialogue precedes any result fork that it owns at the same block.
            var fork = Forks.FirstOrDefault(f => f.Block == block);
            if (fork != null) Visit(fork);
            else if (deferred.TryGetValue(block, out var branch))
            {
                int? selected = selection(branch.Source);
                for (int i = 0; i < branch.Targets.Length; i++)
                    if (!selected.HasValue || selected.Value == i) work.Push(branch.Targets[i]);
            }
            else work.Push(target);
        }
        return reachable;
    }
}
