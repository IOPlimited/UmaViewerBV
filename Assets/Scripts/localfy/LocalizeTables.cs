using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace Gallop
{
    /// <summary>
    /// 从 Resources/Localize/zh-CN-names.json 读取角色、赛事、赛场、支援卡、剧情道具和情人节贺卡的中文文本。
    /// 用于补齐 Localize.CN 未收录的 ID。
    /// </summary>
    public static class LocalizeTables
    {
        private const string ResourcePath = "Localize/zh-CN-names";

        private static Dictionary<int, string> _chara;
        private static Dictionary<int, string> _mob;
        private static Dictionary<int, string> _supportCards;
        private static Dictionary<int, string> _tracks, _raceThumbnails;
        private static Dictionary<int, string> _storyItems, _races, _saddles;
        private static Dictionary<int, string> _valentineMale, _valentineFemale, _valentinePresents;
        private static bool _loaded;
        private static readonly HashSet<int> _missing = new HashSet<int>();

        public static string GetCharaName(int id)
        {
            Ensure();

            // 只查角色表：跨表兜底会把 mob 的名字当成角色名（9052 就因此显示成「纳杰瓦尔」）
            if (_chara != null && _chara.TryGetValue(id, out string value))
                return value;

            LogMissing(id);
            return null;
        }

        public static string GetSupportCardName(int id)
        {
            Ensure();
            return _supportCards != null && _supportCards.TryGetValue(id, out string value) ? value : null;
        }

        public static string GetTrackName(int id)
        {
            Ensure();
            return _tracks != null && _tracks.TryGetValue(id, out var name) ? name : null;
        }

        // The stadium uses race.thumbnail_id. Commercials use race instance or saddle IDs.
        public static string GetRaceTitle(int id)
        {
            Ensure();
            return _raceThumbnails != null && _raceThumbnails.TryGetValue(id, out var title) ? title : null;
        }

        internal static string GetRaceTitle(int id, bool saddle)
        {
            Ensure();
            var table = saddle ? _saddles : _races;
            return table != null && table.TryGetValue(id, out var title) ? title : null;
        }

        internal static string GetStoryItemName(int id)
        {
            Ensure();
            return _storyItems != null && _storyItems.TryGetValue(id, out string value) ? value : null;
        }

        internal static (string Message, string Present) GetValentineText(int cardId, bool female)
        {
            Ensure();
            string Read(Dictionary<int, string> table) =>
                table != null && table.TryGetValue(cardId, out var text) && !string.IsNullOrWhiteSpace(text)
                    ? text.Replace("\\n", "\n") : null;

            return (Read(female ? _valentineFemale : _valentineMale), Read(_valentinePresents));
        }

        public static string GetMobName(int id)
        {
            Ensure();

            if (_mob != null && _mob.TryGetValue(id, out string value))
                return value;

            LogMissing(id);
            return null;
        }

        /// <summary>表里没有这个名字时记一次，便于后续补表（同一 ID 只记一次）。</summary>
        private static void LogMissing(int id)
        {
            if (_missing.Add(id))
                Debug.Log($"[LocalizeTables] 表里没有 {id}，回落到数据库原文");
        }

        private static void Ensure()
        {
            if (_loaded)
                return;

            _loaded = true;

            try
            {
                TextAsset asset = Resources.Load<TextAsset>(ResourcePath);

                if (asset == null)
                {
                    Debug.LogWarning("[LocalizeTables] 找不到 " + ResourcePath);
                    return;
                }

                var root = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, string>>>(asset.text);

                if (root == null)
                    return;

                _chara = ToMap(root, "6");
                _mob = ToMap(root, "59");
                _supportCards = ToMap(root, "75");
                _tracks = ToMap(root, "35");
                _raceThumbnails = ToMap(root, "33");
                _races = ToMap(root, "28");
                _saddles = ToMap(root, "111");
                _storyItems = ToMap(root, "180");
                _valentineMale = ToMap(root, "271");
                _valentineFemale = ToMap(root, "272");
                _valentinePresents = ToMap(root, "273");

                Debug.Log($"[LocalizeTables] chara={_chara.Count} mob={_mob.Count}");
            }
            catch (System.Exception error)
            {
                Debug.LogWarning("[LocalizeTables] 解析失败: " + error.Message);
            }
        }

        private static Dictionary<int, string> ToMap(
            Dictionary<string, Dictionary<string, string>> root, string key)
        {
            var map = new Dictionary<int, string>();

            if (!root.TryGetValue(key, out Dictionary<string, string> table) || table == null)
                return map;

            foreach (var pair in table)
            {
                if (int.TryParse(pair.Key, out int id) && !string.IsNullOrEmpty(pair.Value))
                    map[id] = pair.Value;
            }

            return map;
        }
    }
}
