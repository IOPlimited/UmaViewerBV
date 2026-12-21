using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    internal sealed class StoryHomeHall
    {
        internal const string ShadowPath = "home/shadow/pfb_home_shadow";
        internal HomeEnvParam Environment;
        internal HomeImageEffectParameter Effects;
        internal int CameraPosition;
        internal bool Shadows;
        internal HomeCharaShadowSizeSetting ShadowSizes;
        internal int Area => CameraPosition / 100 + 3;
        internal readonly Dictionary<int, (string Path, int X, int Y, int Width, int Height)> Posters = new();
        internal (string CueSheetName, string CueName)? Music;

        internal IEnumerator Prepare(StoryTimelineResources resources, int position, int theme, int resource,
            bool download, Action<int, int, string> progress)
        {
            var db = UmaDatabaseController.Instance;
            var now = DateTimeOffset.UtcNow;
            var setting = db.CurrentHomeSetting(now, out int clothSeason);
            if (resource > 0)
            {
                var custom = db.HomeSettings().FirstOrDefault(x => x.Event == theme && x.Resource == resource);
                if (custom != null)
                {
                    setting = custom;
                    clothSeason = custom.Season;
                }
            }
            if (setting == null) yield break;
            CameraPosition = position;
            var dresses = new Dictionary<int, int>();
            foreach (var track in resources.Timeline.BlockList.SelectMany(block => block.RuntimeCharacterTracks)
                .Where(t => t.Enable && t.IsSeasonDressOverride && t.DressId > 0))
            {
                if (!dresses.TryGetValue(track.DressId, out int dress))
                    dresses.Add(track.DressId, dress = db.HomeSeasonDress(track.DressId, clothSeason));
                track.DressId = dress;
            }

            var main = UmaViewerMain.Instance;
            bool Available(string path) => main.AbList.TryGetValue(path, out var entry) &&
                UmaAssetManager.SearchAB(main, entry).All(UmaViewerDownload.IsAssetCached);
            // HomeViewController registers the default BGM. The legacy env_cue_name
            // values do not name playable JP cue sheets. Story audio owns authored SE.
            string bank = "sound/b/" + setting.BgmSheet.ToLowerInvariant();
            var music = new List<string> { bank + ".acb" };
            if (main.AbList.ContainsKey(bank + ".awb")) music.Add(bank + ".awb");
            var posters = db.HomePosters(now.ToUnixTimeSeconds()).ToArray();
            const string env = "home/env/home10001/ast_prm_home10001_";
            const string fx = "home/imageeffect/home10001/image_effect_home10001_";
            string variant = $"{setting.Event:D5}_{setting.Resource:D3}";
            string standard = $"00000_{setting.Resource:D3}";
            if (download)
                yield return StoryTimelineResources.FetchOptional(music.Concat(posters.Select(p => p.Path))
                    .Append(ShadowPath).Append(HomeCharaShadowSizeSetting.Path), progress);
            if (music.All(Available)) Music = (setting.BgmSheet, setting.BgmCue);
            Shadows = Available(ShadowPath);
            if (Shadows && Available(HomeCharaShadowSizeSetting.Path))
                ShadowSizes = resources.Load<HomeCharaShadowSizeSetting>(HomeCharaShadowSizeSetting.Path);
            foreach (var poster in posters)
                if (Available(poster.Path)) Posters[poster.Slot] = (poster.Path, poster.X, poster.Y, poster.Width, poster.Height);
            foreach (string key in new[] { variant, standard }.Distinct())
            {
                if (download) yield return StoryTimelineResources.FetchOptional(new[] { env + key, fx + key }, progress);
                if (!Effects && Available(fx + key)) Effects = resources.Load<HomeImageEffectParameter>(fx + key);
                if (!Environment && Available(env + key))
                {
                    var param = resources.Load<HomeEnvParam>(env + key);
                    var paths = param.Parts().Concat(param._swapTextures.Select(HomeEnvParam.TexturePath)).Distinct().ToArray();
                    if (download) yield return StoryTimelineResources.FetchOptional(paths, progress);
                    if (paths.All(Available)) Environment = param;
                }
                if (Environment && Effects) break;
            }
        }
    }
}
