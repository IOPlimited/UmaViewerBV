using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

internal sealed class TrainingBranch
{
    internal const string Category = "Training CutIn";
    internal const int Exercise = 1, Outing = 3, Song = 10, Promotion = 12;
    internal const int Bath = 201, Checkpoint = 202, Team = 203, Ramen = 204, Upgrade = 205, Advertisement = 206, Poster = 207;
    internal const int Fan = 208, PhotoBook = 209, RamenFestival = 210, FestaReport = 211, PhotoBookPage = 212, Commercial = 213;
    internal (string Sheet, string Cue)? Sound;
    internal bool IsSet => Kind >= Bath;
    internal int Kind, Command, Cut, Sub, Group, Segment, Level, Dress, Members, Result, Index, Target;
    internal int[] Types;
    internal string Title, Path;
    internal bool Success => Result != 1;

    // Riverside has cloudy/rainy parameter files but no texture bindings for
    // any of its six stage materials. Other stages can use baked textures.
    internal bool SupportsScene(int scene) => Cut != 103010 || Sub != 1 || scene / 10 % 10 is not (2 or 3);

    // Resource member counts include off-camera actors, but exclude fixed mobs.
    internal bool OffCamera => Members == 2 && Cut switch
    {
        106150 or 106250 => true,
        106020 or 106130 or 106220 => Success,
        _ => false
    };

    // GenerateShimaTrainingCut resolves 3101 to a facility command and its
    // level. IsShimaTrainingCutMember inserts 9049 even for User/FixRank tracks.
    internal int Facility;
    private bool FixedIsland => Members == 2 && (Facility != 0 && Level > 0 || Cut == 107010 && Success);

    internal int MechaDress { get; private set; }
    internal TrainingBranch WithMecha(int dress)
    {
        var branch = (TrainingBranch)MemberwiseClone();
        branch.MechaDress = dress;
        return branch;
    }

    internal static readonly int[] BathPartners = { 1003, 1026, 1080, 1099, 1100 };
    internal bool SelectPartner => Members > 1 && (Kind != Bath || Members < 6) && Kind != Promotion && !OffCamera && !FixedIsland && MechaDress == 0;

    internal int[] FixedCharacters(int trainee)
    {
        if (Kind == Bath)
        {
            if (Members < 6) return Array.Empty<int>();
            var links = (int[])BathPartners.Clone();
            // Bathing and schedule helpers replace duplicate linked cast differently.
            int duplicate = Array.IndexOf(links, trainee);
            if (duplicate >= 0)
                links[duplicate] = (Command == 3 ? new[] { 1069, 1044, 1106, 1075, 1022 }
                    : new[] { 1075, 1006, 1015, 1096, 1033 })[duplicate];
            return links;
        }
        if (MechaDress != 0) return new[] { 2008 };
        if (FixedIsland) return new[] { Cut == 107010 ? 1010 : 9049 };
        // Onsen assistant command 4001 uses authored Mob tracks. The other two
        // commands supply a fixed context roster, substituting a duplicate trainee.
        switch (Command)
        {
            case 4001:
                return Index switch { 1 => new[] { 20000, 20004 }, 2 => new[] { 20001, 20002 },
                    3 => new[] { 20008, 20007 }, _ => Array.Empty<int>() };
            case 4002: return new[] { trainee == 1099 ? 1100 : 1099 };
            case 4003:
                return new[] { trainee == 1003 ? 1024 : 1003, trainee == 1100 ? 1022 : 1100,
                    trainee == 1026 ? 1006 : 1026, trainee == 1099 ? 1031 : 1099, trainee == 1080 ? 1028 : 1080 };
            default: return Array.Empty<int>();
        }
    }
}

public partial class UmaDatabaseController
{
    internal (int Character, int Dress, int Timeline, int Index, bool Prop, int Selector)[] TrainingCharacterRules(
        Gallop.StoryTimelineTypes.SerializableContext context) =>
        ReadMaster(masterDb, $@"SELECT * FROM training_cutt_chara_data WHERE command_id={context.CommandId}
            AND sub_id={context.SubId} AND chara_num={context.CharaNum} ORDER BY chara_id,id")
            .Select(r => (Convert.ToInt32(r["chara_id"]), Convert.ToInt32(r["dress_id"]),
                Convert.ToInt32(r["target_timeline"]), Convert.ToInt32(r["target_list_index"]),
                Convert.ToInt32(r["prop_target"]) != 0, Convert.ToInt32(r["selector_label"]))).ToArray();

    internal int ReadSetVariation(int scene, int cut, int character, int target = 0)
    {
        var rows = ReadMaster(masterDb, $"SELECT value FROM chara_type WHERE target_scene={scene} AND target_cut={cut} AND target_type={target} AND chara_id={character} LIMIT 1");
        return rows.Count == 0 ? 0 : Convert.ToInt32(rows[0]["value"]);
    }

    internal Gallop.StoryTimelineTypes.StoryTimelineAudienceColorData AudienceColors(int dress, int hair)
    {
        var row = ReadMaster(masterDb, $@"SELECT h.*, d.color_r1,d.color_r2,d.color_g1,d.color_g2,d.color_b1,d.color_b2,
            d.toon_color_r1,d.toon_color_r2,d.toon_color_g1,d.toon_color_g2,d.toon_color_b1,d.toon_color_b2
            FROM audience_dress_color_set d CROSS JOIN audience_hair_color_set h
            WHERE d.id={dress} AND h.id={hair}").SingleOrDefault();
        return Gallop.StoryRaceAudience.ReadColors(row ??
            throw new InvalidOperationException($"Missing audience palette: {dress}/{hair}"));
    }

    // The current training seasons map to the summer uniform only in season 2.
    // The trainee's original card alone can replace a normal swimsuit.
    internal (int Dress, int Head) TrainingOutfit(TrainingBranch branch, int season, int character, int card)
    {
        if (branch.MechaDress != 0 && character == 2008)
            return (branch.MechaDress, Convert.ToInt32(ReadDressData(branch.MechaDress)["head_sub_id"]));
        // Shima training keeps the facility's outfit even for swimsuit cards.
        if (branch.Facility != 0)
            return (character == 9049 ? 904901 : branch.Dress, 0);
        int dress = HomeSeasonDress(branch.Dress, season);
        // Sport training keeps the trainee's training outfit and has a dedicated NPC uniform.
        if (branch.Command / 100 is 21 or 22 or 23)
        {
            if (card > 0) return (dress, 0);
            if (character == 2007 && dress is not (4 or 25 or 30)) return (200701, 0);
        }
        if (card > 0 && dress is 4 or 25 or 30)
        {
            var selected = StoryGalleryDress(character, card);
            if (selected.Swimsuit) return (selected.Id, selected.Head);
        }
        if (dress is 2 or 5 && character is >= 9046 and <= 9048)
            dress = character * 100 + 1;
        return (dress, 0);
    }

    internal string TrainingFlashPath(int command, int index)
    {
        var row = ReadMaster(masterDb, $"SELECT * FROM training_cutt_flash WHERE command_id={command}").SingleOrDefault();
        if (row == null || Convert.ToInt32(row["control_type"]) != 1)
            throw new InvalidOperationException($"Unsupported training Flash: {command}");
        string file = string.Format((string)row["file_format"], index);
        return $"uianimation/flash/singlemode/{row["sub_folder"]}/{file}".ToLowerInvariant();
    }

    internal TrainingBranch[] FanExchange(int character)
    {
        var sounds = ReadMaster(masterDb, "SELECT * FROM single_mode_10_staging_sound WHERE staging_type=1")
            .ToDictionary(r => (Convert.ToInt32(r["cut_number"]), Convert.ToInt32(r["motion_type"])));
        return Enumerable.Range(1, 6).Select(part =>
        {
            int type = ReadSetVariation(9, 6, character, part == 1 ? 0 : part == 6 ? 2 : 1);
            sounds.TryGetValue((part, type), out var sound);
            return new TrainingBranch {
                Kind = TrainingBranch.Fan, Members = 1, Sub = part,
                Path = $"cutt/cutin/set/set_008_01_legend_reputa01_fan01_{part:D2}/type{type:D2}",
                Sound = sound == null ? null : (sound["se_cuesheet_name"].ToString(), sound["se_cue_name"].ToString())
            };
        }).ToArray();
    }

    internal List<StoryMenuEntry> ReadTrainingEntries(UmaViewerMain main)
    {
        static int Int(DataRow row, string key) => Convert.ToInt32(row[key]);
        var scenarios = ReadMaster(masterDb, @"SELECT s.id,s.sort_id,s.scenario_image_id,t.text
            FROM single_mode_scenario s LEFT JOIN text_data t ON t.category=119 AND t.""index""=s.id")
            .ToDictionary(r => Int(r, "id"));
        var rules = ReadMaster(masterDb, @"SELECT * FROM training_cutt_data ORDER BY cutt_index")
            .ToLookup(r => (Int(r, "command_id"), Int(r, "sub_id"), Int(r, "chara_num")));
        var rows = ReadMaster(masterDb, @"SELECT t.command_id,t.base_command_id,t.command_level,t.command_type,
                COALESCE(g.command_id,t.cutin_file_id) cut, COALESCE(g.[order],0) segment, COALESCE(v.sub_id,1) sub,
                t.group_id,t.max_chara_num,t.dress_id,n.text,s.success_cutin_name,s.failure_cutin_name,
                COALESCE(f.facility_id,0) facility_id,
                CASE t.command_type WHEN 10 THEN 3 WHEN 12 THEN 12 ELSE COALESCE(e.scenario,0) END scenario
            FROM single_mode_training t
            LEFT JOIN single_mode_11_facility_kind f ON f.command_id=t.command_id AND f.command_id<>0
            LEFT JOIN training_cutt_group_data g ON g.group_id=t.group_id
            LEFT JOIN (SELECT DISTINCT command_id,sub_id FROM training_cutt_data) v
                ON v.command_id=COALESCE(g.command_id,t.cutin_file_id) AND (g.sub_id IS NULL OR v.sub_id=g.sub_id)
            LEFT JOIN (SELECT command_id,CASE WHEN MIN(scenario_id)=MAX(scenario_id) THEN MIN(scenario_id) ELSE 0 END scenario
                FROM single_mode_training_effect GROUP BY command_id) e ON e.command_id=t.command_id
            LEFT JOIN text_data n ON n.category=CASE t.command_type WHEN 10 THEN 210 ELSE 55 END AND n.""index""=t.command_id
            LEFT JOIN single_mode_sport_training_cut s ON s.command_id=t.command_id AND s.training_level=t.command_level
            WHERE (t.command_type=1 AND t.base_command_id IN (101,105,102,103,106)) OR t.command_type IN (3,10,12)
            ORDER BY t.command_id,t.command_level,segment,sub");
        var entries = new Dictionary<(int Scenario, int Stat), StoryMenuEntry>();
        StoryMenuEntry Entry(int scenario, int stat)
        {
            if (entries.TryGetValue((scenario, stat), out var entry)) return entry;
            entry = new StoryMenuEntry { Category = TrainingBranch.Category, Key = $"training:{scenario}:{stat}",
                ScenarioId = scenario, GroupId = stat, Training = new List<TrainingBranch>() };
            if (scenarios.TryGetValue(scenario, out var info))
            {
                entry.ScenarioJapaneseTitle = info["text"].ToString();
                entry.ScenarioImageId = Int(info, "scenario_image_id");
                entry.ScenarioOrder = Int(info, "sort_id");
            }
            entries.Add((scenario, stat), entry);
            return entry;
        }
        foreach (var row in rows)
        {
            int command = Int(row, "command_id"), kind = Int(row, "command_type"), cut = Int(row, "cut"), sub = Int(row, "sub");
            int stat = kind == TrainingBranch.Exercise ? Int(row, "base_command_id") : kind;
            int scenario = Int(row, "scenario");
            foreach (bool success in new[] { true, false })
            for (int count = kind == TrainingBranch.Exercise ? 1 : Int(row, "max_chara_num"); count <= Int(row, "max_chara_num"); count++)
            {
                if (!success && kind != TrainingBranch.Exercise) continue;
                string stem = $"training_{cut:D6}_{sub:D3}_{count:D2}";
                string name = row[success ? "success_cutin_name" : "failure_cutin_name"].ToString();
                if (string.IsNullOrEmpty(name)) name = stem + (success ? "_suc01" : "_bad01");
                if (!name.StartsWith(stem + "_", StringComparison.Ordinal)) continue;
                int result = !success ? 1 : name.EndsWith("_suc02", StringComparison.Ordinal) ? 3 : 2;
                var variants = rules[(cut, sub, count)].Where(r => Int(r, "success_flg") == 0 || Int(r, "success_flg") == result)
                    .GroupBy(r => Int(r, "cutt_index")).DefaultIfEmpty();
                // The island outing also ships an unassigned sheet 000. Offer it manually only.
                if (cut == 108010 && !rules[(cut, sub, count)].Any(r => Int(r, "cutt_index") == 0))
                    variants = variants.Append(null);
                foreach (var variant in variants)
                {
                    int index = variant?.Key ?? 0;
                    string path = $"cutt/cutin/training/{stem}/{name}_{index:D3}";
                    if (!main.AbList.ContainsKey(path)) continue;
                    Entry(scenario, stat).Training.Add(new TrainingBranch { Command = command, Cut = cut, Kind = kind,
                        Facility = Int(row, "facility_id"),
                        Sub = sub, Group = Int(row, "group_id"), Segment = Int(row, "segment"), Level = Int(row, "command_level"),
                        Dress = Int(row, "dress_id"), Members = count, Result = result, Title = row["text"].ToString(),
                        Path = path, Index = index, Target = variant == null ? 0 : Int(variant.First(), "target_chara_index"),
                        Types = variant?.Select(r => Int(r, "target_value")).ToArray() ?? Array.Empty<int>() });
                }
            }
        }
        // Scenario helpers use set timelines outside single_mode_training.
        void AddSet(int scenario, int kind, int command, int version, string file, int members, int dress,
            string folder = null, int index = 0)
        {
            string path = $"cutt/cutin/set/set_{folder ?? file}/set_{file}";
            if (!main.AbList.ContainsKey(path)) return;
            Entry(scenario, kind).Training.Add(new TrainingBranch {
                Kind = kind, Command = command, Sub = version, Members = members, Dress = dress, Index = index,
                Sound = kind switch {
                    TrainingBranch.Checkpoint => ("snd_sfx_training_011", "snd_sfx_tra_addon11_report"),
                    TrainingBranch.Upgrade => ("snd_sfx_training_009", "snd_sfx_tra_addon09_uge"),
                    _ => null
                },
                Path = path, Types = Array.Empty<int>()
            });
        }
        for (int mode = 1; mode <= 2; ++mode)
            for (int i = 1; i <= 3; ++i)
                AddSet(12, TrainingBranch.Bath, mode, i, $"012_01_onsencommand{mode - 1}{i}", i == 3 ? 6 : i, 47);
        for (int i = 1; i <= 2; ++i)
            AddSet(12, TrainingBranch.Bath, 3, i, $"012_02_onsenchukan0{i}", i * 3, 47);

        for (int report = 1; report <= 5; ++report)
            AddSet(11, TrainingBranch.Checkpoint, 1, report, "011_01_pioneerchukan", 1, 6);
        Entry(10, TrainingBranch.Fan).Training.Add(new TrainingBranch {
            Kind = TrainingBranch.Fan, Members = 1, Path = "cutt/cutin/set/set_008_01_legend_reputa01_fan01_01/type01"
        });
        Entry(10, TrainingBranch.PhotoBook).Training.Add(new TrainingBranch {
            Kind = TrainingBranch.PhotoBook, Members = 1, Path = "cutt/cutin/set/set_008_01_03_legend_reputa_photo/type01"
        });
        foreach (string replay in StoryRaceCutIn.ReplayPaths(main))
            if (main.AbList.ContainsKey(StoryPoster.Slogan(replay)))
                Entry(10, TrainingBranch.Poster).Training.Add(new TrainingBranch {
                    Kind = TrainingBranch.Poster, Members = 1, Path = replay
                });
        AddSet(9, TrainingBranch.Upgrade, 1, 1, "007_03_mecha_upgrade01", 1, 0);
        for (int i = 1; i <= 3; ++i)
        {
            AddSet(10, TrainingBranch.Advertisement, 1, i, $"008_01_legend_reputa01_ad_0{i}", 1, 0,
                "008_01_legend_reputa01_ad", i);
            AddSet(13, TrainingBranch.Team, 1, i, $"013_04_bc_teamunion0{i}", 4, i == 1 ? 5 : i == 2 ? 26 : 6);
        }
        AddSet(13, TrainingBranch.Team, 2, 1, "013_05_bc_teamreviewdeliv01", 4, 6);
        AddSet(13, TrainingBranch.Team, 3, 1, "013_06_bc_teamsptrainingactivate01", 4, 3);
        for (int step = 1; step <= 5; ++step)
        {
            string folder = $"014_01_ramen_makingscene0{step}";
            for (int i = 1; i <= (step == 1 ? 8 : 4); ++i)
                AddSet(14, TrainingBranch.Ramen, step, i, $"{folder}_{i:D2}",
                    step == 5 ? 4 : step == 2 && i is 1 or 3 ? 3 : 1, 56, folder);
        }
        AddSet(14, TrainingBranch.RamenFestival, 1, 1, "014_02_ramen_rmj01", 4, 56);
        for (int i = 1; i <= 2; ++i)
        {
            AddSet(14, TrainingBranch.RamenFestival, 2, i, $"014_02_ramen_rmjfinal0{i}", 3, 56);
            string top = $"014_03_ramen_rmjfinaltop0{i}";
            for (int version = 1; version <= 3; ++version)
                AddSet(14, TrainingBranch.RamenFestival, 3 + i, version, $"{top}_0{version}", 4 + i, 56, top);
            AddSet(15, TrainingBranch.FestaReport, i, 1, $"015_01_festa_preshuntaisai0{i}", 1, 63);
        }
        for (int i = 1; i <= 4; ++i)
            AddSet(14, TrainingBranch.RamenFestival, 3, i, $"014_02_ramen_rmjfinal03_0{i}", 1, 56, "014_02_ramen_rmjfinal03");
        if (main.AbList.ContainsKey(StoryCommercial.Settings))
        {
            var cm = Entry(10, TrainingBranch.Commercial);
            cm.Training = null;
            cm.Commercial = true;
            cm.StoryType = 5;
            cm.JapaneseTitle = "The Twinkle Legends CM";
        }
        int[] order = { 101, 105, 102, 103, 106, TrainingBranch.Outing, TrainingBranch.Song, TrainingBranch.Promotion,
            TrainingBranch.Bath, TrainingBranch.Checkpoint, TrainingBranch.Team, TrainingBranch.Ramen,
            TrainingBranch.Upgrade, TrainingBranch.Fan, TrainingBranch.Poster, TrainingBranch.PhotoBook,
            TrainingBranch.Advertisement, TrainingBranch.Commercial, TrainingBranch.RamenFestival, TrainingBranch.FestaReport };
        // Mecha uses the normal stamina and guts commands. Share the branches without copying summer camp.
        foreach (var row in ReadMaster(masterDb, @"SELECT DISTINCT scenario_id,command_id FROM single_mode_training_bg_chara
            WHERE command_id IN (101,105,102,103,106)"))
        {
            int scenario = Int(row, "scenario_id"), stat = Int(row, "command_id");
            if (entries.ContainsKey((scenario, stat)) || !entries.TryGetValue((0, stat), out var common)) continue;
            var shared = common.Training.Where(b => b.Command == stat).ToList();
            if (shared.Count > 0) Entry(scenario, stat).Training.AddRange(shared);
        }
        return entries.Values.OrderBy(e => Array.IndexOf(order, e.GroupId)).ToList();
    }
}
