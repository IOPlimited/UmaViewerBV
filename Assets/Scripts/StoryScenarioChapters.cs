using System.Collections.Generic;
using System.Linq;
using Entry = UmaDatabaseController.StoryMenuEntry;

// The gallery has no story graph. Keep its order except for verified dependencies.
// ChapterGroup is the original gallery script. VariantGroup is a playback choice.
// Phase is only a display key, including parallel steps controlled by another choice.
internal static class StoryScenarioChapters
{
    internal static bool Team(Entry e) => e.StoryId is >= 400013200 and <= 400013209;
    internal static bool Extra(Entry e) => e.GalleryFlag != 0 && !e.ScenarioGuide &&
        !Team(e) && (e.ScenarioSupport || e.EventCategory == 0 || e.EventCategory == 3 || e.GalleryFlag == 6 ||
         // Repeatable goals, publicity, training and excavation events
         // are gallery appendices even when classified Main for skipping.
         e.StoryId is >= 400010100 and < 400010300 or 400012104 or >= 400012108 and <= 400012110);

    internal static List<Entry> Order(IEnumerable<Entry> scope)
    {
        var groups = scope.GroupBy(e => e.ChapterGroup)
            .Select(g => g.OrderBy(e => e.GalleryFlag == 5).ThenBy(e => e.StoryId).ToList())
            .OrderBy(g => g.Min(e => e.SortOrder)).ThenBy(g => g[0].StoryId).ToList();
        var rows = groups.SelectMany(g => g).ToList();
        foreach (var group in groups)
        foreach (var e in group)
        {
            var race = e.RaceBefore;
            if (race != null)
            {
                e.RaceEvent = true;
                e.RaceGoal = race.Goal;
            }
            e.VariantGroup = race?.Results.Length > 1 ? race.Results[0] : group.Count > 1 ? e.ChapterGroup : 0;
        }

        // Multiple introductions to a race or Live, and alternatives with no race FK.
        foreach (var e in rows)
            e.VariantGroup = e.StoryId switch {
                400001022 or 400001030 => 400001030,
                400001035 or 400001045 => 400001035,
                400002022 or 400002042 => 400002022,
                400002027 or 400002044 => 400002027,
                >= 400002030 and <= 400002035 => 400002030,
                400006036 or 400006039 => 400006036,
                400007004 or 400007005 => 400007004,
                400007008 or 400007009 => 400007008,
                400007013 or 400007014 => 400007013,
                400007017 or 400007018 => 400007017,
                400007024 or 400007025 => 400007024,
                400008025 or 400008026 or 400008027 => 400008025,
                400008028 or 400008029 => 400008028,
                400009028 or 400009029 => 400009028,
                400010020 or 400010021 => 400010020,
                400010200 or 400010201 => 400010200,
                400011027 or 400011028 => 400011027,
                400013030 or 400013031 => 400013030,
                400014019 or 400014020 or 400014021 => 400014019,
                400014022 or 400014023 => 400014022,
                400015030 or 400015031 => 400015030,
                _ when Team(e) => 400013200,
                _ => e.VariantGroup
            };

        // show_clear marks the review followed by two outcomes, or is on the
        // outcomes themselves. Restrict to the verified types and contiguous rows.
        var main = rows.Where(e => e.GalleryFlag == 3 && !e.ScenarioGuide && e.EventCategory == 1).ToList();
        for (int i = 0; i < main.Count; i++)
        {
            var review = main[i];
            if (review.ShowClear == 1201)
            {
                while (i + 1 < main.Count && main[i + 1].ShowClear == 1201)
                {
                    review.VariantGroup = review.StoryId;
                    main[++i].VariantGroup = review.StoryId;
                }
                continue;
            }
            if (i + 2 >= main.Count || review.ShowClear is not (802 or 901 or 1101 or 1301)) continue;
            var a = main[i + 1];
            var b = main[i + 2];
            if (a.VariantGroup != 0 || b.VariantGroup != 0 || b.StoryId != a.StoryId + 1) continue;
            bool pair = review.ShowClear switch {
                802 => a.JapaneseTitle != null && a.JapaneseTitle.Replace("大", "") == b.JapaneseTitle,
                901 => a.ShowClear == 902 && b.ShowClear == 902,
                1101 => a.JapaneseTitle != null && a.JapaneseTitle == b.JapaneseTitle,
                1301 => a.JapaneseTitle?.Contains("Excellent") == true && b.JapaneseTitle?.Contains("Good") == true,
                _ => false
            };
            if (pair) a.VariantGroup = b.VariantGroup = a.StoryId;
        }

        void Move(int target, bool after, params int[] ids)
        {
            var anchor = rows.Find(e => e.StoryId == target);
            if (anchor == null) return;
            foreach (int id in after ? ids.Reverse() : ids)
            {
                var row = rows.Find(e => e.StoryId == id);
                if (row == null) continue;
                rows.Remove(row);
                rows.Insert(rows.IndexOf(anchor) + (after ? 1 : 0), row);
            }
        }
        void Before(int target, params int[] ids) => Move(target, false, ids);
        // Transfer gallery additions to the race they describe. The closing
        // address explicitly takes place after the finals have ended.
        switch (rows[0].ScenarioId)
        {
            case 1:
                Before(400001036, 400001045);
                Move(400001036, true, 400001046, 400001030, 400001022);
                break;
            case 2:
                Before(400002005, 400002219, 400002220, 400002221, 400002222, 400002217);
                Before(400002023, 400002042);
                Before(400002025, 400002043);
                Before(400002027, 400002117);
                Before(400002028, 400002044);
                Before(400002030, 400002045, 400000107, 400000108, 400000109);
                break;
            case 7:
                Before(400007021, 400007106); // The ceremony Live is proposed before the final.
                break;
            case 15:
                Before(400015004, 400015104, 400015105);
                break;
            case 13:
                // Introductions follow the team assignment and precede Season 1.
                Before(400013003, rows.Where(Team).Select(e => e.StoryId).ToArray());
                break;
        }
        return rows.OrderBy(e => e.ScenarioGuide).ToList();
    }

    internal static int Phase(Entry e, StoryScenarioBranches branches)
    {
        if (branches.Groups.TryGetValue(e, out var first)) return first.StoryId;
        // These remain distinct playback steps (e.g. after a specific lineup).
        if (e.RaceBefore?.Before is { VariantGroup: > 0 } intro)
            return intro.VariantGroup * -1;
        return e.ChapterGroup switch {
            400003022 => 400003017,
            400004101 => 400004100,
            400006022 => 400006021,
            400006025 => 400006024,
            400006044 or 400006045 => 400006043,
            400010025 or 400010026 => 400010024,
            _ => e.VariantGroup != 0 ? e.VariantGroup : e.ChapterGroup
        };
    }
}
