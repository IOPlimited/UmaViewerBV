using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public partial class UmaDatabaseController
{
    internal sealed class HomeSetting
    {
        internal int Event, Season, Resource, Zone;
        internal string BgmSheet, BgmCue;
        internal bool Night => Zone >= 3;
    }

    internal IEnumerable<HomeSetting> HomeSettings() => ReadMaster(masterDb,
        "SELECT * FROM home_env_setting WHERE home_set_id=10001 AND weather=1 ORDER BY home_event_type,season,timezone")
        .Select(row => new HomeSetting
        {
            Event = Convert.ToInt32(row["home_event_type"]), Season = Convert.ToInt32(row["season"]),
            Resource = Convert.ToInt32(row["resource"]), Zone = Convert.ToInt32(row["timezone"]),
            BgmSheet = row["bgm_cuesheet_name"].ToString(), BgmCue = row["bgm_cue_name"].ToString()
        });

    internal HomeSetting CurrentHomeSetting(DateTimeOffset now, out int clothSeason)
    {
        var japan = now.ToOffset(TimeSpan.FromHours(9));
        long timestamp = japan.ToUnixTimeSeconds();
        var scheduled = ReadMaster(masterDb, $"SELECT event_id FROM home_event_schedule WHERE start_date<={timestamp} AND end_date>={timestamp} ORDER BY start_date DESC")
            .Select(row => Convert.ToInt32(row["event_id"])).FirstOrDefault();
        var day = japan.ToString("MM-dd", CultureInfo.InvariantCulture);
        if (day == "02-29") day = "02-28";
        int Season(int type) => ReadMaster(masterDb, $"SELECT * FROM season_data WHERE type={type} ORDER BY priority DESC")
            .Where(row =>
            {
                string from = row["start_date"].ToString().Substring(0, 5), to = row["end_date"].ToString().Substring(0, 5);
                bool after = string.CompareOrdinal(day, from) >= 0, before = string.CompareOrdinal(day, to) <= 0;
                return string.CompareOrdinal(from, to) > 0 ? after || before : after && before;
            }).Select(row => Convert.ToInt32(row["season"])).FirstOrDefault();
        clothSeason = Season(5);
        int season = Season(3); // TimeUtil.SeasonType.Home, separate from Cloth (5).
        int zone = ReadMaster(masterDb, "SELECT * FROM timezone_data ORDER BY priority DESC")
            .Where(row =>
            {
                var from = TimeSpan.Parse(row["start_hour"].ToString(), CultureInfo.InvariantCulture);
                var to = TimeSpan.Parse(row["end_hour"].ToString(), CultureInfo.InvariantCulture).Add(TimeSpan.FromSeconds(1));
                var time = japan.TimeOfDay;
                return from > to ? time >= from || time < to : time >= from && time < to;
            }).Select(row => Convert.ToInt32(row["timezone"])).FirstOrDefault();
        return HomeSettings().Where(x => x.Season == season && x.Zone == zone && (x.Event == 0 || x.Event == scheduled))
            .OrderByDescending(x => x.Event).FirstOrDefault();
    }

    internal float? HomeHipOffset(string timeline, int character)
    {
        var key = timeline.Split('_');
        if (key.Length != 4 || !int.TryParse(key[1], out int type) || !int.TryParse(key[2], out int num) ||
            !int.TryParse(key[3], out int story)) return null;
        var row = ReadMaster(masterDb, $"SELECT offset FROM homestory_hip_offset WHERE story_id={story} AND chara_id={character} " +
            $"AND home_event_type={type} AND num={num} LIMIT 1").FirstOrDefault();
        return row == null ? (float?)null : Gallop.Math.MasterInt2Float(-Convert.ToInt32(row["offset"]));
    }

    internal int HomeSeasonDress(int dress, int season) => ReadMaster(masterDb,
        "SELECT b.id FROM dress_data a JOIN dress_data b ON b.body_type=a.body_type AND b.body_shape=a.body_shape " +
        $"WHERE a.id={dress} AND b.use_season<>0 AND b.body_type_sub={(season == 2 ? 0 : 1)} ORDER BY b.id LIMIT 1")
        .Select(row => Convert.ToInt32(row["id"])).DefaultIfEmpty(dress).First();

    internal IEnumerable<(int Slot, string Path, int X, int Y, int Width, int Height)> HomePosters(long now) =>
        ReadMaster(masterDb, $"SELECT * FROM home_poster_data WHERE start_date<={now} AND end_date>={now} ORDER BY pos_index,priority DESC,start_date DESC")
            .GroupBy(row => Convert.ToInt32(row["pos_index"])).Select(group => group.First())
            .Select(row => (Convert.ToInt32(row["pos_index"]), "3d/env/home/poster/tex_env_home_poster_" + row["id"],
                Convert.ToInt32(row["posi_horizontal"]), Convert.ToInt32(row["posi_vertical"]),
                Convert.ToInt32(row["width"]), Convert.ToInt32(row["height"])));
}
