using System.Collections.Generic;
using System.Linq;
using Gallop;
using Newtonsoft.Json.Linq;
using Entry = UmaDatabaseController.StoryMenuEntry;

// Value snapshots of full-length scripts. Never retain a timeline or the model override.
internal sealed class StoryScenarioBranches
{
    internal sealed class Cast
    {
        internal readonly int[] Actors, Outfits;
        internal readonly bool Dynamic;
        internal readonly int[] Speakers;

        internal Cast(JToken data)
        {
            Actors = data["Actors"].Values<int>().ToArray();
            Outfits = data["Outfits"].Values<int>().ToArray();
            Dynamic = (bool)data["Dynamic"];
            Speakers = data["Speakers"]?.Values<int>().ToArray();
        }

        internal Cast(StoryTimelineData timeline, bool readSpeakers)
        {
            var tracks = timeline.BlockList[0].CharacterTrackList.Where(t => t.Enable && t.CharaId > 0).ToArray();
            Dynamic = tracks.Any(t => t.IsTrainingOverride);
            Actors = tracks.Where(t => !t.IsTrainingOverride).Select(t => t.CharaId).Distinct().ToArray();
            Outfits = tracks.Where(t => !t.IsTrainingOverride && t.IsTrainingDressOverride)
                .Select(t => t.CharaId).Distinct().ToArray();
            if (readSpeakers)
                Speakers = timeline.BlockList.SelectMany(block => StoryTimelinePlayback.Texts(block))
                    .Where(t => !string.IsNullOrEmpty(t.Text)).Select(t => t.CharaId).ToArray();
        }
    }

    internal readonly Dictionary<Entry, int> Outfits = new();
    internal readonly Dictionary<Entry, int> CharacterEvents = new();
    internal readonly Dictionary<Entry, int> Partners = new();
    internal readonly Dictionary<Entry, Entry> Groups = new();
    internal readonly Dictionary<Entry, Entry> Linked = new();
    internal readonly Dictionary<Entry, int> Field = new();

    internal bool Same(Entry a, Entry b) => Groups.TryGetValue(a, out var first) && Groups.GetValueOrDefault(b) == first;
    internal static bool Tagged(Entry e) => e.JapaneseTitle?.Contains("＜From ") == true;

    internal StoryScenarioBranches(List<Entry> visible, Dictionary<int, Cast> casts, HashSet<int> members, HashSet<int> trainees)
    {
        Cast Read(Entry entry) => casts.GetValueOrDefault(entry.StoryId);
        foreach (var group in visible.Where(e => e.GalleryFlag == 5).GroupBy(e => e.ChapterGroup))
        {
            var marked = group.Where(e => Read(e)?.Outfits.Length > 0).ToList();
            var assigned = marked.Where(e => Read(e).Outfits.Length == 1).Select(e => Read(e).Outfits[0]).ToHashSet();
            foreach (var e in marked)
            {
                var ids = Read(e).Outfits;
                if (ids.Length > 1) ids = ids.Where(id => !assigned.Contains(id)).ToArray();
                if (ids.Length == 1 && members.Contains(ids[0])) Outfits[e] = ids[0];
            }
        }

        var rows = visible.Where(e => e.GalleryFlag == 3).ToList();
        // Match recurring character alternatives by their common suffix. Validate
        // the actor against the speakers after the shared opening, in any phase.
        var phases = rows.Where(Tagged).GroupBy(e => e.JapaneseTitle.Split('＜')[0]).Select(g => g.ToList()).ToList();
        foreach (var series in phases.GroupBy(g => string.Join("|", g.Select(e => e.JapaneseTitle.Split('＜').Last()))))
        {
            var first = series.First();
            if (first.Count < 2 || series.Count() < 2 || first.Count != members.Count) continue;
            var actors = new int[first.Count];
            foreach (var phase in series)
            {
                var lines = phase.Select(e => Read(e)?.Speakers).ToArray();
                if (lines.Any(a => a == null)) continue;
                int skip = 0;
                while (lines.All(a => skip < a.Length && a[skip] == lines[0][skip])) ++skip;
                var ids = lines.Select(a => a.Skip(skip).Where(members.Contains).GroupBy(id => id)
                    .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()).ToArray();
                if (members.SetEquals(ids)) { actors = ids; break; }
            }
            foreach (var phase in series)
                for (int i = 0; i < phase.Count; ++i)
                {
                    Groups[phase[i]] = phase[0];
                    Linked[phase[i]] = first[i];
                    Partners[phase[i]] = actors[i];
                }
        }

        // Two introductions can disclose the same race field several episodes
        // before the actual race. Match both sets using the extra fixed rival.
        var fields = rows.Where(e => e.RaceAfter != null && e.VariantGroup != 0).GroupBy(e => e.VariantGroup);
        foreach (var pair in fields.Where(g => g.Count() == 2))
        {
            var normal = pair.First();
            var extra = pair.Last();
            if (Read(normal) == null || Read(extra) == null) continue;
            var rival = Read(extra).Actors.Except(Read(normal).Actors).ToArray();
            if (rival.Length != 1 || Read(normal).Actors.Except(Read(extra).Actors).Any()) continue;
            var before = rows.TakeWhile(e => e != normal).ToList();
            int index = before.FindLastIndex(e => Read(e)?.Actors.Contains(rival[0]) == true);
            if (index < 1) continue;
            var a = before[index - 1];
            var b = before[index];
            if (a.RaceEvent || b.RaceEvent || a.VariantGroup != 0 || b.VariantGroup != 0 || Read(a) == null ||
                Read(a).Actors.Contains(rival[0]) || !Read(a).Actors.ToHashSet().SetEquals(Read(b).Actors.Except(rival))) continue;
            Groups[a] = Groups[b] = a;
            Linked[a] = Linked[normal] = a;
            Linked[b] = Linked[extra] = b;
            Field[a] = Field[b] = Field[normal] = Field[extra] = rival[0];
        }

        // A unique complete run of equal-size groups, each sharing one different
        // playable scenario member. Do not infer a race turn from gallery order.
        members.IntersectWith(trainees);
        int count = members.Count;
        if (count < 2) return;
        var candidates = rows.Select(e => e.EventCategory == 1 && e.ShowClear == 0 && e.VariantGroup == 0 &&
            Read(e)?.Dynamic == false ? Read(e).Actors.Where(members.Contains).ToArray() : new int[0]).ToArray();
        Dictionary<Entry, int> match = null;
        for (int i = 0; i + 2 * count <= rows.Count; i++)
        {
            if (candidates[i].Length == 0) continue;
            for (int size = 2; i + count * size <= rows.Count; size++)
            {
                var ids = new HashSet<int>();
                var run = new Dictionary<Entry, int>();
                for (int j = i; j < i + count * size; j += size)
                {
                    var common = candidates[j].ToHashSet();
                    for (int k = 1; k < size && common.Count > 0; k++) common.IntersectWith(candidates[j + k]);
                    if (common.Count != 1 || !ids.Add(common.First())) break;
                    for (int k = 0; k < size; k++) run.Add(rows[j + k], common.First());
                }
                if (ids.Count != count) continue;
                if (match != null) return;
                match = run;
            }
        }
        if (match != null) CharacterEvents = match;
    }
}
