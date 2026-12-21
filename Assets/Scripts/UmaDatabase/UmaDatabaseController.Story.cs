using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Mono.Data.Sqlite;

public partial class UmaDatabaseController
{
    internal int LegendPosterType(int charaId)
    {
        var rows = ReadMaster(masterDb, $"SELECT value FROM chara_type WHERE target_scene=9 AND target_cut=5 AND target_type=0 AND chara_id={charaId} LIMIT 1");
        return rows.Count == 0 ? 1 : Convert.ToInt32(rows[0]["value"]);
    }

    internal sealed class StorySupportCard
    {
        internal int Id, Character, Rarity;
        internal bool Group;
        internal string JapaneseTitle;
    }

    // Gallery rows have no race-program foreign key. These links join the
    // before/after scripts to the corresponding JP race groups. Result IDs
    // are in win, [draw], other order, or a single script with an internal fork.
    internal sealed class ScenarioRace
    {
        internal StoryMenuEntry Before;
        internal int[] Results, ResultTargets, PreviewTargets;
        internal int Music, Goal;
    }

    private void BindScenarioRaces(IEnumerable<StoryMenuEntry> entries)
    {
        var stories = entries.Where(e => e.Category == "Training Scenario").ToLookup(e => e.StoryId);
        var groups = ReadMaster(masterDb, @"SELECT g.race_group_id, COALESCE(MIN(l.music_id),0) music,
                COALESCE(MAX(r.condition_value_1),0) goal
            FROM single_mode_race_group g JOIN single_mode_program p ON p.id=g.race_program_id
            LEFT JOIN single_mode_race_live l ON l.race_instance_id=p.race_instance_id
            LEFT JOIN single_mode_route_race r ON r.condition_id=g.race_group_id AND r.condition_type=1
                AND r.race_set_id=20000
            GROUP BY g.race_group_id HAVING COUNT(DISTINCT l.music_id)<=1")
            .ToDictionary(row => Convert.ToInt32(row["race_group_id"]));
        int teamMusic = ReadMaster(masterDb, @"SELECT DISTINCT l.music_id FROM single_mode_team_race_set t
            JOIN single_mode_race_live l ON l.race_instance_id=t.race_instance_id_1")
            .Select(r => Convert.ToInt32(r["music_id"])).SingleOrDefault();
        ScenarioRace Race(int group, int before, params int[] results)
        {
            var start = stories[before].FirstOrDefault();
            groups.TryGetValue(group, out var row);
            var race = new ScenarioRace {
                Before = start, Results = results,
                Music = group == -1 ? teamMusic : row == null ? 0 : Convert.ToInt32(row["music"]),
                Goal = group == 130001 ? 1 : row == null ? 0 : Convert.ToInt32(row["goal"])
            };
            if (start == null) return race;
            start.RaceAfter = race;
            foreach (int id in results)
                foreach (var result in stories[id]) result.RaceBefore = race;
            return race;
        }
        Race(10001, 400001031, 400001032);
        Race(10002, 400001033, 400001034);
        Race(10003, 400001035, 400001036);
        Race(10003, 400001045, 400001046);
        // Team rounds use sets of five races. Only the two final sets supply Live.
        Race(0, 400002005, 400002006, 400002036, 400002007);
        Race(0, 400002009, 400002010, 400002037, 400002011);
        Race(0, 400002016, 400002017, 400002038, 400002018);
        Race(0, 400002022, 400002023, 400002039, 400002024);
        Race(-1, 400002027, 400002028, 400002040, 400002029);
        Race(10003, 400000107, 400000108, 400000109);
        Race(0, 400002042, 400002043);
        Race(-1, 400002044, 400002045);
        Race(40001, 400004050, 400004051).ResultTargets = new[] { 2, 6 };
        Race(40002, 400004060, 400004061).ResultTargets = new[] { 5, 7 };
        var climax = Race(40003, 400004070, 400004071);
        climax.PreviewTargets = new[] { 6, 9 };
        climax.ResultTargets = new[] { 3, 9 };
        Race(50001, 400005007, 400005008, 400005009);
        Race(50002, 400005015, 400005016, 400005017);
        Race(50003, 400005023, 400005024, 400005025);
        Race(50004, 400005027, 400005028, 400005030);
        Race(60001, 400006006, 400006007, 400006008);
        Race(166, 400006071, 400006072, 400006073);
        Race(60002, 400006011, 400006012, 400006013);
        Race(60005, 400006015, 400006016, 400006017);
        Race(60006, 400006018, 400006019, 400006020);
        Race(60003, 400006026, 400006027, 400006028);
        Race(74, 400006074, 400006075, 400006076);
        Race(60004, 400006029, 400006030, 400006031);
        Race(60007, 400006032, 400006033, 400006034);
        Race(60008, 400006036, 400006037, 400006038);
        Race(60008, 400006039, 400006040, 400006070, 400006041);
        Race(0, 400007021, 400007022, 400007023);
        Race(100001, 400010006, 400010007).ResultTargets = new[] { 2, 3 };
        Race(100002, 400010012, 400010013).ResultTargets = new[] { 2, 6 };
        Race(100003, 400010020, 400010022).ResultTargets = new[] { 2, 6 };
        Race(100003, 400010021, 400010023);
        // The BC course is determined by the run. Require the shared song.
        var bc = Race(130001, 400013028, 400013029);
        if (groups.Where(g => g.Key >= 130001 && g.Key <= 130018).Any(g => Convert.ToInt32(g.Value["music"]) != bc.Music))
            bc.Music = 0;
    }

    internal sealed class StoryMenuEntry
    {
        internal string Category, Key, JapaneseTitle, IconPath, GroupIconPath, GroupJapaneseTitle, ShortKey, ScenarioJapaneseTitle, CardJapaneseTitle;
        internal int CharacterId, DisplayOrder, GroupId, EpisodeIndex, ScenarioId, ScenarioOrder, GalleryFlag, CardId, EventCategory, ChapterGroup;
        internal int EventTitleStyle, EventTitleCharaId, SupportCardId, ScenarioImageId;
        internal string ScenarioIconPath => ScenarioImageId > 0 ? $"single/banner/bnr_ico_{ScenarioImageId:D3}" : null;
        internal int HomeTriggerId, HomeCameraPosition, ExtraType;
        internal int[] TalkParticipants, SupportMembers;
        internal StorySupportCard[] SupportOptions;
        // The gallery owner is the support character, independent of the selected trainee.
        internal bool ScenarioSupport => Category == "Training Scenario" && SupportOptions is { Length: > 0 };
        internal Dictionary<int, int> TraineeCards;
        internal int StoryType = 1, ResourceId, ResourceMusicId, SourceRow, SourceSlot;
        internal string TitleKey, ResourcePath, LiveJapaneseTitle, EpisodeJapaneseTitle, AwardTeam;
        internal long SortOrder;
        internal ValentineGift Gift;
        internal TalentBloom Bloom;
        internal List<TrainingBranch> Training;
        internal bool Commercial;
        internal StoryMenuEntry NextPart, OptionalEpisode, ScenarioLiveAfter;
        internal int VariantGroup, RaceGoal, ShowClear;
        internal bool RaceEvent, ScenarioGuide;
        internal ScenarioRace RaceBefore, RaceAfter;
        // To Glory checks the Derby goal before the race (goal / non-goal).
        private static readonly int[] DerbyGoalTargets = { 42, 63 };
        internal int[] RaceTargets => StoryId == 400010009 ? DerbyGoalTargets : RaceBefore?.ResultTargets ?? RaceAfter?.PreviewTargets;
        internal int StoryId => Key != null && Key.StartsWith("storytimeline_", StringComparison.Ordinal)
            && int.TryParse(Key.Substring(14), out int id) ? id : 0;
        internal bool ForceNextEpisode;
        internal int CustomLoadEffect, CustomLoadWaitMs;
        internal string CustomLoadImage, KeepSound;
        internal bool WaitForTap, UseActionCue;
    }

    internal string CommercialRaceTitle(int instance) => ReadLiveTitleText(28, instance);

    internal IEnumerable<(int Route, int Voice, int Type, int Value, int TextId, string Name)> CommercialDetails()
    {
        foreach (var row in ReadMaster(masterDb, @"SELECT d.route_id,d.voice_id,d.condition_type,d.condition_value,
            t.[index] AS text_id,t.text AS label FROM single_mode_10_cm_detail d
            LEFT JOIN text_data t ON t.category=CASE d.condition_type WHEN 1 THEN 111 WHEN 2 THEN 28 END
            AND t.[index]=CASE d.condition_type
              WHEN 1 THEN (SELECT s.id FROM single_mode_wins_saddle s WHERE s.group_id=d.condition_value ORDER BY s.id LIMIT 1)
              WHEN 2 THEN (SELECT p.race_instance_id FROM single_mode_race_group g JOIN single_mode_program p
                ON p.id=g.race_program_id WHERE g.race_group_id=d.condition_value ORDER BY p.id LIMIT 1)
            END ORDER BY d.route_id,d.id"))
            yield return (Convert.ToInt32(row["route_id"]), Convert.ToInt32(row["voice_id"]),
                Convert.ToInt32(row["condition_type"]), Convert.ToInt32(row["condition_value"]),
                row.IsNull("text_id") ? 0 : Convert.ToInt32(row["text_id"]), row["label"].ToString());
    }

    internal IEnumerable<int> ScenarioLiveMembers(int scenario) => ScenarioMembers(scenario).Where(id => id < 2000);

    internal IEnumerable<int> ScenarioMembers(int scenario) =>
        ReadMaster(masterDb, "SELECT chara_id FROM single_mode_special_chara WHERE scenario_id=" + scenario + " ORDER BY id")
            .Select(row => Convert.ToInt32(row["chara_id"]));

    internal string ReadStoryEventTitleIcon(StoryMenuEntry entry, out int dress, int supportId = 0, int traineeCard = 0)
    {
        dress = 0;
        if (entry.EventTitleStyle == 3)
            return entry.ScenarioIconPath;
        if (entry.EventTitleStyle == 2)
        {
            if (supportId == 0) supportId = entry.SupportCardId;
            return supportId > 0 ? $"supportcard/support{supportId}/support_thumb_{supportId}" : null;
        }
        if (entry.EventTitleStyle != 1 && entry.EventTitleStyle != 4) return null;
        if (traineeCard == 0) traineeCard = entry.CardId;
        int character = entry.EventTitleCharaId > 0 ? entry.EventTitleCharaId : entry.CharacterId;
        var card = ReadMaster(masterDb, "SELECT card.chara_id,card.default_rarity,rarity.race_dress_id FROM card_data card " +
            "JOIN card_rarity_data rarity ON rarity.card_id=card.id AND rarity.rarity=card.default_rarity " +
            "WHERE " + (traineeCard > 0 && entry.EventTitleCharaId == 0 ? "card.id=" + traineeCard : "card.chara_id=" + character) +
            " ORDER BY card.id LIMIT 1").FirstOrDefault();
        if (card == null) return null;
        character = Convert.ToInt32(card["chara_id"]);
        dress = Convert.ToInt32(card["race_dress_id"]);
        int border = Convert.ToInt32(card["default_rarity"]) >= 3 ? 2 : 1;
        return $"chara/chr{character}/chr_icon_{character}_{dress:D6}_{border:D2}";
    }

    internal (int Id, int Head) StoryCastDress(int character, int dress, int head)
    {
        // JP takes the first dress of the same body type, in ID order, when
        // swapping the owner of a character-specific costume.
        using var command = new SqliteCommand(
            "SELECT COALESCE(target.id,source.id),COALESCE(target.head_sub_id,source.head_sub_id) " +
            "FROM dress_data source LEFT JOIN dress_data target ON source.chara_id BETWEEN 1000 AND 9999 " +
            "AND source.chara_id<>@chara AND target.chara_id=@chara AND target.body_type=source.body_type " +
            "WHERE source.id=@dress ORDER BY target.id LIMIT 1", masterDb);
        command.Parameters.AddWithValue("@chara", character);
        command.Parameters.AddWithValue("@dress", dress);
        using var row = command.ExecuteReader();
        return row.Read() ? (row.GetInt32(0), row.GetInt32(1)) : (dress, head);
    }

    internal (int Id, int Head, bool Swimsuit) StoryGalleryDress(int character, int card)
    {
        // WorkGalleryData.GetDressIdForHasCardData returns 101 for an empty
        // owned-card list. Offline gallery playback has no account inventory.
        if (card <= 0) return (101, 0, false);
        using var command = new SqliteCommand(
            "SELECT d.id,d.head_sub_id,d.body_type_sub,d.chara_id FROM card_data c " +
            "JOIN card_rarity_data r ON r.card_id=c.id AND r.rarity=c.default_rarity " +
            "JOIN dress_data d ON d.id=r.race_dress_id " +
            "WHERE c.id=@card AND c.chara_id=@chara AND d.chara_id IN (0,@chara)", masterDb);
        command.Parameters.AddWithValue("@card", card);
        command.Parameters.AddWithValue("@chara", character);
        using var row = command.ExecuteReader();
        if (!row.Read()) return default;
        return (row.GetInt32(0), row.GetInt32(1), row.GetInt32(3) == character && row.GetInt32(2) is >= 30 and <= 39);
    }

    internal bool IsSingleModeStory(int storyId) => ReadMaster(masterDb,
        "SELECT id FROM single_mode_story_data WHERE story_id=" + storyId +
        " OR short_story_id=" + storyId + " LIMIT 1").Any();

    internal (int Group, int Track, int Main, int Sub)[] ReadStoryRaceBackgrounds(int storyId) =>
        ReadMaster(masterDb, "SELECT bg_group_id,race_track_id,bg_id,bg_sub_id FROM story_race_track_bg_replace " +
            "WHERE story_id=" + storyId + " ORDER BY id")
        .Select(row => (Convert.ToInt32(row[0]), Convert.ToInt32(row[1]), Convert.ToInt32(row[2]), Convert.ToInt32(row[3])))
        .ToArray();

    internal string[] ReadCranePrizeFaces() => ReadMaster(masterDb,
        "SELECT face_type FROM crane_game_prize_face ORDER BY id")
        .Select(row => row["face_type"].ToString()).ToArray();

    private DataRow StoryEventProduction(int storyId) => ReadMaster(masterDb,
        "SELECT event_category_id,item_dir,item_name FROM single_mode_event_production WHERE story_id=" + storyId +
        " OR story_id IN (SELECT story_id FROM single_mode_story_data WHERE short_story_id=" + storyId +
        ") ORDER BY story_id=" + storyId + " DESC LIMIT 1").FirstOrDefault();

    internal Dictionary<int, (int Index, string Japanese)> StoryEventItems(int storyId)
    {
        var production = StoryEventProduction(storyId);
        if (production == null) return null;
        return ReadMaster(masterDb,
            "SELECT d.item_id,d.name_index,t.text FROM single_mode_event_item_detail d " +
            "LEFT JOIN text_data t ON t.category=180 AND t.[index]=d.name_index " +
            "WHERE d.event_category_id=" + Convert.ToInt32(production["event_category_id"]))
            .ToDictionary(r => Convert.ToInt32(r["item_id"]), r => (Convert.ToInt32(r["name_index"]), r["text"].ToString()));
    }

    internal string StoryChoiceItemFormat(int storyId)
    {
        var row = StoryEventProduction(storyId);
        return row == null ? null : $"uianimation/flash/singlemode/{row["item_dir"]}/{row["item_name"]}".ToLowerInvariant();
    }

    internal (string Sheet, string Cue)? ReadTrainingSound(Gallop.StoryTimelineTypes.SerializableContext context)
    {
        string result = context.ResultType switch { 1 => "Bad01", 2 => "Suc01", 3 => "Suc02", _ => null };
        if (result == null) return null;
        string sheetId = $"{result}_{context.CommandId:D5}_{context.SubId:D3}_{context.CharaNum:D2}_{context.CuttIndex:D3}";
        var row = ReadMaster(masterDb, "SELECT se_cuesheet_name,se_cue_name FROM single_mode_training_se WHERE sheet_id='" + sheetId.Replace("'", "''") + "'").FirstOrDefault();
        return row == null ? ((string, string)?)null : (row["se_cuesheet_name"].ToString(), row["se_cue_name"].ToString());
    }

    internal Dictionary<int, string> ReadStoryEnglishNames() => ReadMaster(masterDb,
        "SELECT [index],text FROM text_data WHERE category=372 AND text<>''")
        .ToDictionary(row => Convert.ToInt32(row["index"]), row => row["text"].ToString());

    internal Dictionary<int, string> ReadStoryPlayableCharacters() => ReadMaster(masterDb,
        "SELECT DISTINCT c.chara_id,t.text FROM card_data c LEFT JOIN text_data t ON t.category=376 AND t.[index]=c.chara_id")
        .ToDictionary(row => Convert.ToInt32(row["chara_id"]), row => row["text"].ToString());

    internal List<StoryMenuEntry> ReadStoryMenuEntries()
    {
        var entries = new List<StoryMenuEntry>();
        var identities = new Dictionary<string, StoryMenuEntry>(StringComparer.Ordinal);
        var titles = ReadMaster(masterDb, "SELECT category,\"index\",text FROM text_data WHERE category IN (5,75,92,93,94,96,112,119,181,189,195,221,308)")
            .ToDictionary(row => (Convert.ToInt32(row["category"]), Convert.ToInt32(row["index"])), row => row["text"].ToString());

        StoryMenuEntry Add(string category, int characterId, string key, int titleCategory = 0, int titleId = 0, int order = 0,
            string iconPath = null, long sortOrder = 0, int groupId = 0, string groupTitle = null,
            int supportCardId = 0, int triggerId = 0)
        {
            string identity = category + ":" + characterId + ":" + key + ":" + supportCardId + ":" + triggerId;
            if (!identities.TryGetValue(identity, out var entry))
            {
                titles.TryGetValue((titleCategory, titleId), out string title);
                entry = new StoryMenuEntry { Category = category, CharacterId = characterId, Key = key,
                    JapaneseTitle = title, DisplayOrder = order, IconPath = iconPath, SortOrder = sortOrder,
                    GroupId = groupId, GroupJapaneseTitle = groupTitle, SupportCardId = supportCardId, HomeTriggerId = triggerId };
                entries.Add(entry);
                identities.Add(identity, entry);
            }
            return entry;
        }

        StoryMenuEntry AddStory(string category, int characterId, int storyId, int titleCategory = 181, int titleId = 0,
            string iconPath = null, long sortOrder = 0, int groupId = 0, string groupTitle = null, int supportCardId = 0)
        {
            return storyId > 0 ? Add(category, characterId, "storytimeline_" + storyId.ToString("D9"),
                titleCategory, titleId > 0 ? titleId : storyId, iconPath: iconPath, sortOrder: sortOrder,
                groupId: groupId, groupTitle: groupTitle, supportCardId: supportCardId) : null;
        }

        // Keep the native episode graph even when a playable list omits NPC races.
        var mainNext = new Dictionary<(int part, int episode), int>();
        var optional = new Dictionary<(int part, int prev), int>();
        var customLoad = ReadMaster(masterDb, "SELECT * FROM main_story_custom_load")
            .ToLookup(row => (Convert.ToInt32(row["main_story_data_id"]), Convert.ToInt32(row["story_type_order"])));
        var forceNext = new Dictionary<(int, int), int>();
        foreach (var source in new[] {
            (Table: "main_story_data", Category: "Main Story"),
            (Table: "story_extra_story_data", Category: "Extra Story"),
            (Table: "story_event_story_data", Category: "Story Events") })
        {
            string query = source.Table == "main_story_data"
                ? "SELECT story.*,part.section_id,part.part_index FROM main_story_data story " +
                    "JOIN main_story_part part ON part.id=story.part_id ORDER BY part.section_id,part.part_index,story.episode_index,story.id"
                : source.Table == "story_extra_story_data"
                    ? "SELECT story.*,extra.story_extra_type FROM story_extra_story_data story " +
                        "JOIN story_extra_data extra USING(story_extra_id) ORDER BY story_extra_id,episode_index_id,story.id"
                    : "SELECT * FROM story_event_story_data ORDER BY story_event_id,episode_index_id,id";
            foreach (var row in ReadMaster(masterDb, query))
            {
                int group, episode, groupId;
                string iconPath, groupIconPath, groupTitle;
                if (source.Table == "main_story_data")
                {
                    group = Convert.ToInt32(row["section_id"]) * 100 + Convert.ToInt32(row["part_index"]);
                    groupId = Convert.ToInt32(row["part_id"]);
                    titles.TryGetValue((93, groupId), out string chapter);
                    titles.TryGetValue((112, groupId), out string title);
                    groupTitle = (chapter + " " + title).Trim();
                    episode = Convert.ToInt32(row["episode_index"]);
                    mainNext.Add((groupId, episode), Convert.ToInt32(row["next_episode_index"]));
                    if (Convert.ToInt32(row["display_type"]) == 1)
                        optional[(groupId, Convert.ToInt32(row["prev_episode_index"]))] = episode;
                    int storyNumber = Convert.ToInt32(row["story_number"]);
                    iconPath = $"story/mainstorythumb/{group:D4}/main_story_list_thumb_{group:D4}_{storyNumber:D3}";
                    groupIconPath = $"story/mainstorythumb/main_story_list_thumb_{group:D4}";
                }
                else
                {
                    bool extra = source.Table == "story_extra_story_data";
                    group = Convert.ToInt32(row[extra ? "story_extra_id" : "story_event_id"]);
                    groupId = group;
                    titles.TryGetValue((extra ? 221 : 189, groupId), out groupTitle);
                    episode = Convert.ToInt32(row["episode_index_id"]);
                    string kind = extra ? "extra" : "event";
                    iconPath = $"story/extrastorythumb/story{kind}/{group:D4}/story_{kind}_story_list_thumb_{group:D4}_{episode:D3}";
                    groupIconPath = $"story/extrastorythumb/story{kind}/{group:D4}/story_{kind}_story_list_thumb_title_{group:D4}";
                }
                int rowId = Convert.ToInt32(row["id"]);
                int titleStory = Enumerable.Range(1, 5).Where(slot => Convert.ToInt32(row["story_type_" + slot]) == 1)
                    .Select(slot => Convert.ToInt32(row["story_id_" + slot])).FirstOrDefault();
                for (int slot = 1; slot <= 5; slot++)
                {
                    int type = Convert.ToInt32(row["story_type_" + slot]);
                    int id = Convert.ToInt32(row["story_id_" + slot]);
                    if (type == 0 || type == 4 || id <= 0) continue;
                    if (type < 1 || type > 6) throw new InvalidOperationException("Unknown story type: " + type);
                    long order = group * 100000L + episode * 10L + slot;
                    var entry = type == 1
                        ? AddStory(source.Category, 0, id, source.Table == "main_story_data" ? 94 : 181,
                            source.Table == "main_story_data" ? rowId : id, iconPath, order, groupId, groupTitle)
                        : Add(source.Category, 0, $"{source.Table}:{rowId}:{slot}", source.Table == "main_story_data" ? 94 : 181,
                            source.Table == "main_story_data" ? rowId : titleStory, iconPath: iconPath,
                            sortOrder: order, groupId: groupId, groupTitle: groupTitle);
                    entry.GroupIconPath = groupIconPath;
                    entry.StoryType = type;
                    if (source.Table == "story_extra_story_data") entry.ExtraType = Convert.ToInt32(row["story_extra_type"]);
                    entry.ResourceId = id;
                    if (type == 2)
                    {
                        var liveRow = ReadStoryLiveSet(id).FirstOrDefault();
                        entry.ResourceMusicId = liveRow == null ? 0 : Convert.ToInt32(liveRow["music_id"]);
                    }
                    else if (type == 6) entry.ResourceMusicId = id;
                    if (entry.ResourceMusicId > 0)
                    {
                        entry.LiveJapaneseTitle = ReadLiveTitle(entry.ResourceMusicId);
                    }
                    entry.ResourcePath = type == 3 ? $"race/storyrace/performance/ast_storyrace_performance_{id:D9}" :
                        type == 5 ? $"movie/m/mainstory/contents/mainstory_contents_{id:D4}.usm" : null;
                    entry.SourceRow = rowId;
                    entry.SourceSlot = slot;
                    entry.TitleKey = type == 1 ? entry.Key : titleStory > 0 ? "storytimeline_" + titleStory.ToString("D9") : null;
                    entry.EpisodeIndex = episode;
                    if (source.Table == "main_story_data")
                    {
                        entry.EpisodeJapaneseTitle = titles.TryGetValue((96, rowId), out var episodeTitle) ? episodeTitle : null;
                        if (Convert.ToInt32(row["is_custom_load"]) == 0) continue;
                        foreach (var load in customLoad[(rowId, slot)])
                        {
                            int kind = Convert.ToInt32(load["custom_load_type"]);
                            switch (kind)
                            {
                                case 0:
                                    entry.KeepSound = load["keep_cue_name"].ToString();
                                    break;
                                case 1:
                                case 2:
                                    entry.WaitForTap = kind == 2;
                                    entry.CustomLoadEffect = Convert.ToInt32(load["custom_load_effect_pattern"]);
                                    entry.CustomLoadImage = load["image_effect_asset_name"].ToString();
                                    entry.UseActionCue = Convert.ToInt32(load["use_action_cue"]) != 0;
                                    entry.CustomLoadWaitMs = Convert.ToInt32(load["wait_time"]);
                                    break;
                                case 3:
                                    int target = Convert.ToInt32(load["target_story_id"]);
                                    if (target > 0) forceNext.Add((rowId, slot), target);
                                    break;
                                default:
                                    UnityEngine.Debug.LogWarning($"[Story] 专用加载类型 {kind} 未实现，已跳过");
                                    break;
                            }
                        }
                    }
                }
            }
        }

        // All slots of one row form one episode. An explicit IF selection has its
        // own onward edge; a preceding NPC race follows its ordinary successor.
        foreach (var chapter in entries.GroupBy(e => (e.Category, e.GroupId)))
        {
            var episodes = chapter.GroupBy(e => e.EpisodeIndex).OrderBy(e => e.Key)
                .Select(e => e.OrderBy(item => item.SourceSlot).ToArray()).ToArray();
            var byIndex = episodes.ToDictionary(e => e[0].EpisodeIndex, e => e[0]);
            for (int i = 0; i < episodes.Length; ++i)
            {
                var parts = episodes[i];
                for (int j = 1; j < parts.Length; ++j) parts[j - 1].NextPart = parts[j];
                var last = parts[parts.Length - 1];
                if (last.Category != "Main Story")
                {
                    if (i + 1 < episodes.Length) last.NextPart = episodes[i + 1][0];
                    continue;
                }
                if (forceNext.TryGetValue((last.SourceRow, last.SourceSlot), out int target))
                {
                    last.NextPart = entries.First(e => e.Category == last.Category && e.SourceRow == target);
                    last.ForceNextEpisode = true;
                    continue;
                }
                int next = mainNext[(last.GroupId, last.EpisodeIndex)];
                for (int left = mainNext.Count; next > 0 && left > 0; --left)
                {
                    if (optional.TryGetValue((last.GroupId, next), out int branch))
                        byIndex.TryGetValue(branch, out last.OptionalEpisode);
                    if (byIndex.TryGetValue(next, out last.NextPart)) break;
                    if (!mainNext.TryGetValue((last.GroupId, next), out next)) break;
                }
            }
        }

        foreach (var row in ReadMaster(masterDb, "SELECT * FROM story_extra_movie_data WHERE movie_type=0 AND movie_path<>'' ORDER BY sort,id"))
        {
            int id = Convert.ToInt32(row["id"]);
            var entry = Add("Story Movies", 0, "story_movie:" + id, 308, id,
                iconPath: $"story/extrastorythumb/storymovie/story_extra_movie_list_thumb_0000_{id:D3}",
                sortOrder: Convert.ToInt64(row["sort"]), groupTitle: "ムービー");
            entry.StoryType = 5;
            entry.GroupIconPath = entry.IconPath;
            entry.ResourceId = id;
            entry.ResourcePath = "movie/m/" + row["movie_path"].ToString().ToLowerInvariant() + ".usm";
        }

        // The movie gallery links directly to the Live, without the surrounding episode.
        foreach (var row in ReadMaster(masterDb, "SELECT id,story_data_id FROM story_extra_event_movie ORDER BY id"))
        {
            int sourceId = Convert.ToInt32(row["story_data_id"]);
            var live = entries.FirstOrDefault(item => item.Category == "Story Events" && item.SourceRow == sourceId &&
                (item.StoryType == 2 || item.StoryType == 6));
            if (live == null) continue;
            var movie = Add("Event Live", 0, "event_live:" + sourceId, sortOrder: Convert.ToInt32(row["id"]));
            movie.GroupIconPath = "story/extrastorythumb/storymovie/story_extra_event_movie_thumb";
            movie.StoryType = live.StoryType;
            movie.ResourceId = live.ResourceId;
            movie.ResourceMusicId = live.ResourceMusicId;
            movie.LiveJapaneseTitle = live.LiveJapaneseTitle;
        }

        foreach (var row in ReadMaster(masterDb, "SELECT chara_id,story_id,episode_index FROM chara_story_data ORDER BY chara_id,episode_index"))
        {
            var entry = AddStory("Character Story", Convert.ToInt32(row["chara_id"]), Convert.ToInt32(row["story_id"]), 92);
            if (entry != null) entry.EpisodeIndex = Convert.ToInt32(row["episode_index"]);
        }

        var cards = ReadMaster(masterDb, "SELECT id,chara_id FROM card_data")
            .ToDictionary(row => Convert.ToInt32(row["id"]), row => Convert.ToInt32(row["chara_id"]));
        // The character note replays the 2 -> 3 cut, even for a card that starts at one star.
        foreach (var row in ReadMaster(masterDb, @"SELECT c.id,c.chara_id,r.race_dress_id AS before_dress,
                s.race_dress_id AS after_dress,t.voice_id,t.cue_sheet,t.cue_id,t.text
            FROM card_data c JOIN card_rarity_data s ON s.card_id=c.id AND s.rarity=3
            JOIN card_rarity_data r ON r.card_id=c.id AND r.rarity=2
            JOIN character_system_lottery l ON l.card_id=c.id AND l.[trigger]=5001
            JOIN character_system_text t ON t.character_id=c.chara_id AND t.voice_id=l.sys_text_id
            WHERE c.default_rarity<3 ORDER BY c.id"))
        {
            var bloom = new TalentBloom(row);
            var entry = Add("Talent Bloom", bloom.Owner, $"limitbreak:{bloom.Card}", 5, bloom.Card,
                iconPath: $"outgame/note/limitbreak_thumb/limitbreak_thumb_{bloom.Card:D6}");
            entry.StoryType = 0; // Gallery CutIn, no storytimeline or chapter graph.
            entry.CardId = bloom.Card;
            entry.Bloom = bloom;
        }

        // The note gallery selects one card. Its campaign CutIn and 11-series
        // timeline are two starts in the same episode, never two list rows.
        foreach (var row in ReadMaster(masterDb, @"SELECT p.*,c.chara_id,l.cut_id,l.cut_sub_id,b.bg_id,b.bg_sub,d.dress,
                v.cue_sheet,v.cue_id,m.text AS male,f.text AS female,n.text AS present
            FROM campaign_sp_present_bonus_data p JOIN card_data c ON c.id=p.card_id
            JOIN campaign_walking_location l ON l.id=p.location_id
            JOIN background_data b ON b.id=l.background_data_id
            JOIN (SELECT chara_id,MIN(id) AS dress FROM dress_data WHERE body_type BETWEEN 230 AND 239 GROUP BY chara_id) d
                ON d.chara_id=c.chara_id
            JOIN character_system_text v ON v.character_id=c.chara_id AND v.voice_id=90020
            LEFT JOIN text_data m ON m.category=271 AND m.[index]=p.card_id
            LEFT JOIN text_data f ON f.category=272 AND f.[index]=p.card_id
            LEFT JOIN text_data n ON n.category=273 AND n.[index]=p.card_id
            WHERE p.target_type=8 ORDER BY p.card_id"))
        {
            int card = Convert.ToInt32(row["card_id"]), owner = cards[card];
            var gift = new ValentineGift(row);
            var entry = Add("Valentine’s Day", owner, $"storytimeline_11{owner:D4}{card % 100:D3}", 5, card,
                iconPath: $"outgame/note/valentine_thumb/valentine_thumb_{gift.Item}");
            entry.Gift = gift;
            entry.SourceRow = entry.CardId = card;
            entry.SourceSlot = 1;
            entry.NextPart = new StoryMenuEntry {
                Category = entry.Category, Key = entry.Key, CharacterId = owner, JapaneseTitle = entry.JapaneseTitle,
                CardId = card, SourceRow = card, SourceSlot = 2
            };
        }

        var supportCards = ReadMaster(masterDb, "SELECT id,chara_id,rarity,support_card_type FROM support_card_data")
            .Select(row => new StorySupportCard {
                Id = Convert.ToInt32(row["id"]), Character = Convert.ToInt32(row["chara_id"]),
                Rarity = Convert.ToInt32(row["rarity"]), Group = Convert.ToInt32(row["support_card_type"]) == 3,
                JapaneseTitle = titles.TryGetValue((75, Convert.ToInt32(row["id"])), out var title) ? title : null
            }).ToDictionary(card => card.Id);
        // The gallery only exposes one representative row for shared scenario events.
        var variants = ReadMaster(masterDb, @"SELECT DISTINCT story_id,card_id,support_chara_id,support_card_id
            FROM single_mode_story_data WHERE story_id IN
            (SELECT story_id FROM single_mode_story_data WHERE gallery_flag IN (5,6)
             OR (gallery_flag=3 AND event_title_style=2))")
            .ToLookup(row => Convert.ToInt32(row["story_id"]));
        var supportGroups = ReadMaster(masterDb, "SELECT support_card_id,chara_id FROM support_card_group")
            .ToLookup(row => Convert.ToInt32(row["support_card_id"]), row => Convert.ToInt32(row["chara_id"]));
        var hidden = new HashSet<(int Card, int Story)>(ReadMaster(masterDb,
            "SELECT support_card_id,story_id FROM single_mode_hide_story_control")
            .Select(row => (Convert.ToInt32(row["support_card_id"]), Convert.ToInt32(row["story_id"]))));
        var hints = new HashSet<int>(ReadMaster(masterDb,
            "SELECT conclusion.story_id FROM single_mode_conclusion_set conclusion " +
            "WHERE conclusion.conclusion_id=2 AND conclusion.root_id=(SELECT MIN(first.root_id) " +
            "FROM single_mode_conclusion_set first WHERE first.story_id=conclusion.story_id)")
            .Select(row => Convert.ToInt32(row["story_id"])));
        var singleMode = ReadMaster(masterDb,
            "SELECT * FROM single_mode_story_data WHERE gallery_flag>0 ORDER BY gallery_list_id,gallery_sort,id");
        var guides = ReadMaster(masterDb, "SELECT story_id FROM single_mode_story_guide")
            .Select(row => Convert.ToInt32(row["story_id"])).ToHashSet();
        guides.Add(400000001); // Tazuna's original URA instructions predate the guide table.
        var scenarios = ReadMaster(masterDb, "SELECT id,sort_id,scenario_image_id FROM single_mode_scenario")
            .ToDictionary(row => Convert.ToInt32(row["id"]));
        var singleByStory = singleMode.GroupBy(row => Convert.ToInt32(row["story_id"]))
            .ToDictionary(group => group.Key, group => group.First());

        // A gallery day alone is ambiguous (e.g. Oaks / Derby). Only attach
        // a rank goal to an exact race-name match on the regular training route.
        var raceGoals = ReadMaster(masterDb, @"
            SELECT s.story_id, MIN(r.condition_value_1) AS goal
            FROM single_mode_story_data s
            JOIN single_mode_route m ON m.chara_id=s.card_chara_id AND m.scenario_id=0
            JOIN single_mode_route_race r ON r.race_set_id=m.race_set_id AND r.turn=s.gallery_list_id/1000
            JOIN single_mode_program p ON p.id=r.condition_id
            JOIN race_instance i ON i.id=p.race_instance_id
            JOIN text_data n ON n.category=36 AND n.""index""=i.race_id
            JOIN text_data t ON t.category=181 AND t.""index""=s.story_id
            WHERE s.gallery_flag=1 AND s.race_event_flag=1 AND s.gallery_gruop_id>0
              AND r.scenario_group_id=100 AND r.condition_type=1 AND r.target_type=1
              AND (instr(t.text,n.text || 'の後に')=1 OR
                   (n.text='ジャパンカップ' AND instr(t.text,'ジャパンCの後に')=1))
            GROUP BY s.story_id HAVING MIN(r.condition_value_1)=MAX(r.condition_value_1)")
            .ToDictionary(row => Convert.ToInt32(row["story_id"]), row => Convert.ToInt32(row["goal"]));

        void AddSingleStory(string category, int characterId, DataRow row, int supportCardId = 0, int[] members = null)
        {
            var entry = AddStory(category, characterId, Convert.ToInt32(row["story_id"]), supportCardId: supportCardId);
            if (entry == null) return;
            int shortId = Convert.ToInt32(row["short_story_id"]);
            entry.ShortKey = shortId > 0 ? "storytimeline_" + shortId.ToString("D9") : null;
            entry.GalleryFlag = Convert.ToInt32(row["gallery_flag"]);
            entry.VariantGroup = Convert.ToInt32(row["gallery_gruop_id"]);
            entry.RaceEvent = Convert.ToInt32(row["race_event_flag"]) == 1;
            raceGoals.TryGetValue(entry.StoryId, out entry.RaceGoal);
            entry.EventTitleStyle = Convert.ToInt32(row["event_title_style"]);
            entry.EventTitleCharaId = Convert.ToInt32(row["event_title_chara_icon"]);
            entry.SupportMembers = members;
            if (supportCardId == 0) entry.SupportCardId = Convert.ToInt32(row["support_card_id"]);
            entry.CardId = Convert.ToInt32(row["card_id"]);
            if (entry.EventTitleStyle == 2)
            {
                if (supportCardId > 0)
                    entry.SupportOptions = new[] { supportCards[supportCardId] };
                else
                {
                    var rows = variants[entry.StoryId].ToList();
                    entry.SupportOptions = supportCards.Values.Where(card => rows.Any(v =>
                        Convert.ToInt32(v["support_card_id"]) == card.Id ||
                        !card.Group && Convert.ToInt32(v["support_chara_id"]) == card.Character))
                        .OrderByDescending(card => card.Id == entry.SupportCardId)
                        .ThenByDescending(card => card.Character == entry.CharacterId)
                        .ThenByDescending(card => card.Rarity).ThenBy(card => card.Id).ToArray();
                }
            }
            if (category == "Training Scenario" && entry.CardId > 0)
                entry.TraineeCards = variants[entry.StoryId].Select(v => Convert.ToInt32(v["card_id"]))
                    .Where(cards.ContainsKey).Distinct().OrderByDescending(id => id == entry.CardId)
                    .ToDictionary(id => id, id => cards[id]);
            entry.EventCategory = Convert.ToInt32(row["event_category"]);
            entry.ScenarioGuide = category == "Training Scenario" && guides.Contains(entry.StoryId);
            if (entry.StoryId is >= 400002031 and <= 400002035)
                titles.TryGetValue((195, entry.StoryId - 400002030), out entry.AwardTeam);
            entry.ShowClear = Convert.ToInt32(row["show_clear"]);
            titles.TryGetValue(supportCardId > 0 ? (75, supportCardId) : (5, entry.CardId), out entry.CardJapaneseTitle);
            entry.ScenarioId = Convert.ToInt32(row["gallery_main_scenario"]);
            if (scenarios.TryGetValue(entry.ScenarioId, out var scenario))
            {
                entry.ScenarioOrder = Convert.ToInt32(scenario["sort_id"]);
                entry.ScenarioImageId = Convert.ToInt32(scenario["scenario_image_id"]);
            }
            titles.TryGetValue((119, entry.ScenarioId), out entry.ScenarioJapaneseTitle);
            var orderingRow = entry.GalleryFlag == 5 && singleByStory.TryGetValue(Convert.ToInt32(row["gallery_list_id"]), out var basis)
                ? basis : row;
            entry.SortOrder = Convert.ToInt64(orderingRow["gallery_list_id"]) * 100000L + Convert.ToInt32(orderingRow["gallery_sort"]);
            entry.ChapterGroup = Convert.ToInt32(orderingRow["story_id"]);
        }
        var supportByCard = singleMode.Where(row => Convert.ToInt32(row["gallery_flag"]) == 2)
            .ToLookup(row => Convert.ToInt32(row["support_card_id"]));
        var supportByCharacter = supportByCard[0].ToLookup(row => Convert.ToInt32(row["support_chara_id"]));

        foreach (var card in supportCards.Values)
        {
            int cardId = card.Id;
            int characterId = card.Character;
            var members = supportGroups[cardId].DefaultIfEmpty(characterId).Distinct().ToArray();
            var stories = supportByCard[cardId].Concat(members.Append(characterId).Distinct()
                .SelectMany(member => supportByCharacter[member]));
            foreach (var row in stories)
            {
                int storyId = Convert.ToInt32(row["story_id"]);
                if (hints.Contains(storyId) || hidden.Contains((cardId, storyId))) continue;
                AddSingleStory("Support Card", characterId, row, cardId, members);
            }
        }

        foreach (var row in singleMode)
        {
            int flag = Convert.ToInt32(row["gallery_flag"]);
            if (flag == 2) continue;
            int characterId = Convert.ToInt32(row["card_chara_id"]);
            int cardId = Convert.ToInt32(row["card_id"]);
            if (characterId == 0 && cards.TryGetValue(cardId, out int cardCharacter)) characterId = cardCharacter;
            if (characterId == 0) characterId = Convert.ToInt32(row["support_chara_id"]);
            if (characterId == 0 && supportCards.TryGetValue(Convert.ToInt32(row["support_card_id"]), out var support))
                characterId = support.Character;
            string category = flag == 1 ? "Character Card" : "Training Scenario";
            AddSingleStory(category, characterId, row);
        }

        foreach (var row in ReadMaster(masterDb, "SELECT * FROM home_story_trigger ORDER BY gallery_chara_id,disp_order,id"))
        {
            int eventType = Convert.ToInt32(row["home_event_type"]);
            int characterId = Convert.ToInt32(row["gallery_chara_id"]);
            string key = $"hometimeline_{eventType:D5}_{Convert.ToInt32(row["num"]):D2}_{Convert.ToInt32(row["story_id"]):D7}";
            var talk = Add(eventType == 1 ? "Home Birthday Talk" : "Home Talk", characterId, key,
                order: Convert.ToInt32(row["disp_order"]), triggerId: Convert.ToInt32(row["id"]));
            talk.HomeCameraPosition = Convert.ToInt32(row["pos_id"]);
            talk.TalkParticipants = Enumerable.Range(1, 3).Select(i => Convert.ToInt32(row["chara_id_" + i]))
                .Where(id => id > 0).ToArray();
        }
        BindScenarioRaces(entries);
        return entries;
    }


    internal Dictionary<string, (string Sheet, string Cue, bool Loop)> ReadStoryObjectSounds()
    {
        var sounds = new Dictionary<string, (string, string, bool)>(StringComparer.OrdinalIgnoreCase);
        using var command = new SqliteCommand(
            "SELECT effect_name, cue_sheet, cue_name, loop_set FROM audio_story_effect WHERE cue_name <> ''", masterDb);
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            string cue = rows.GetString(2);
            string sheet = rows.IsDBNull(1) ? null : rows.GetString(1);
            sounds[rows.GetString(0)] = (string.IsNullOrEmpty(sheet) ? cue : sheet, cue, rows.GetInt32(3) != 0);
        }
        return sounds;
    }

    internal List<string> ReadStoryStillPaths(int groupId)
    {
        var paths = new List<string>();
        if (groupId <= 0) return paths;
        int stillId = groupId / 10;
        using var command = new SqliteCommand(
            "SELECT order_id FROM story_still WHERE still_id=@still AND page_id=@page ORDER BY order_id", masterDb);
        command.Parameters.AddWithValue("@still", stillId);
        command.Parameters.AddWithValue("@page", groupId % 10);
        using var rows = command.ExecuteReader();
        string number = stillId.ToString("D9");
        while (rows.Read())
            paths.Add($"story/still/{number.Substring(0, 2)}/{number.Substring(2, 4)}/{number}/still_{number}_{groupId % 10}{rows.GetInt32(0)}");
        return paths;
    }

    internal string[] ReadStoryRandomMotionNames(int part, int earType = 0)
    {
        return ReadMaster(masterDb, "SELECT motion_name FROM random_ear_tail_motion WHERE use_story<>0 AND parts_type=" + part +
            (part == 1 ? " AND ear_type=" + earType : "") + " ORDER BY id")
            .ConvertAll(row => Convert.ToString(row["motion_name"])).ToArray();
    }

    internal (float X, float Y, float Width, float Height) ReadStoryBackgroundOffset(int id, int sub, int offset)
    {
        string query = offset == 0
            ? "SELECT pos_x,pos_y,width,height FROM background_data WHERE bg_id=@id AND bg_sub=@sub"
            : "SELECT pos_x,pos_y,width,height FROM background_offset_data WHERE bg_id=@id AND bg_sub=@sub AND offset_id=@offset";
        using var command = new SqliteCommand(query, masterDb);
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@sub", sub);
        if (offset != 0) command.Parameters.AddWithValue("@offset", offset);
        using var row = command.ExecuteReader();
        if (!row.Read()) return (0f, 0f, 1f, 1f);
        return (row.GetInt32(0) * .0001f * -.002314f, row.GetInt32(1) * .0001f * .002314f,
            row.GetInt32(2) * .0001f, row.GetInt32(3) * .0001f);
    }

    internal (string Sheet, string Cue) ReadStoryBackgroundSound(int backgroundId, int subId)
    {
        using var command = new SqliteCommand("SELECT sheet_name,cue_name FROM background_data WHERE bg_id=@id AND bg_sub=@sub", masterDb);
        command.Parameters.AddWithValue("@id", backgroundId);
        command.Parameters.AddWithValue("@sub", subId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? (reader.GetString(0), reader.GetString(1)) : (string.Empty, string.Empty);
    }

    public int ReadEventStoryFollowingLive(int storyId) => ReadEventStoryContinuation(storyId).LiveSetId;

    public (int LiveSetId, int StoryId) ReadEventStoryContinuation(int storyId)
    {
        int setId = 0;
        int afterStory = 0;
        foreach (string table in new[] { "story_event_story_data", "story_extra_story_data" })
        {
            using var command = new SqliteCommand("SELECT * FROM " + table + " WHERE " +
                "story_id_1=@id OR story_id_2=@id OR story_id_3=@id OR story_id_4=@id", masterDb);
            command.Parameters.AddWithValue("@id", storyId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                for (int slot = 1; slot < 5; slot++)
                    if (Convert.ToInt32(reader["story_type_" + slot]) == 1 &&
                        Convert.ToInt32(reader["story_id_" + slot]) == storyId &&
                        Convert.ToInt32(reader["story_type_" + (slot + 1)]) == 2)
                    {
                        int next = Convert.ToInt32(reader["story_id_" + (slot + 1)]);
                        int after = slot < 4 && Convert.ToInt32(reader["story_type_" + (slot + 2)]) == 1
                            ? Convert.ToInt32(reader["story_id_" + (slot + 2)]) : 0;
                        if (setId != 0 && (setId != next || afterStory != after))
                            throw new InvalidOperationException("Story has multiple following Live sets: " + storyId);
                        setId = next;
                        afterStory = after;
                    }
        }
        return (setId, afterStory);
    }

    public List<DataRow> ReadStoryLiveSet(int setId) =>
        ReadMaster(masterDb, "SELECT * FROM story_live_position WHERE set_id=" + setId + " ORDER BY position_id");

    internal DataRow ReadStoryMotionCommand(string name, bool additive)
    {
        string table = additive ? "event_motion_plus_data" : "event_motion_data";
        using var command = new SqliteCommand("SELECT * FROM " + table + " WHERE command_name=@name", masterDb);
        command.Parameters.AddWithValue("@name", name);
        using var reader = command.ExecuteReader();
        var data = new DataTable();
        data.Load(reader);
        return data.Rows.Count == 0 ? null : data.Rows[0];
    }
}
