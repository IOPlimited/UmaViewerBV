using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTranslationCatalog : IDisposable
    {
        private readonly MemoryStream stream;
        private readonly ZipArchive archive;

        public StoryTranslationCatalog()
        {
            var asset = Resources.Load<TextAsset>("Localize/story-zh-CN");
            if (!asset)
                return;
            stream = new MemoryStream(asset.bytes, false);
            archive = new ZipArchive(stream, ZipArchiveMode.Read);
        }

        public StoryTimelineTranslation Load(string timelinePath, StoryTimelineData timeline)
        {
            if (!timeline)
                throw new ArgumentNullException(nameof(timeline));
            string identity = Path.GetFileNameWithoutExtension(timelinePath.Replace('\\', '/'));
            var entry = archive?.GetEntry(identity + ".json");
            if (entry == null)
                return StoryTimelineTranslation.Untranslated(timeline);
            using var reader = new StreamReader(entry.Open());
            return new StoryTimelineTranslation(timeline, JObject.Parse(reader.ReadToEnd()));
        }

        internal string[] LoadRace(int raceId)
        {
            var entry = archive?.GetEntry($"storyrace_{raceId:D9}.json");
            if (entry == null) return null;
            using var reader = new StreamReader(entry.Open());
            return JArray.Parse(reader.ReadToEnd()).Values<string>().ToArray();
        }

        public string EntryText(string identity, int block, int? choice = null)
        {
            var entry = archive?.GetEntry(identity + ".json");
            if (entry == null || block <= 0) return null;
            using var reader = new StreamReader(entry.Open());
            var data = JObject.Parse(reader.ReadToEnd());
            var blocks = data["text_block_list"] as JArray ?? data["TextBlockList"] as JArray;
            if (blocks == null || block > blocks.Count) return null;
            if (!(blocks[block - 1] is JObject text)) return null;
            string value = choice.HasValue ? StoryTimelineTranslation.ChoiceText(text, choice.Value)
                : StoryTimelineTranslation.TextValue(text, "text", "Text");
            return value?.Replace("<username>", Config.NormalizeTrainerName(Config.Instance?.TrainerName));
        }

        public void Dispose()
        {
            archive?.Dispose();
            stream?.Dispose();
        }
    }

    public sealed class StoryTimelineTranslation
    {
        private readonly Dictionary<StoryTimelineTextClipData, JObject> texts = new Dictionary<StoryTimelineTextClipData, JObject>();
        private readonly string trainerName = Config.NormalizeTrainerName(Config.Instance?.TrainerName);

        public string Title { get; }
        public bool NoWrap { get; }
        public bool HasTranslation { get; }
        public int NativeBlockCount { get; }
        public int TranslatedBlockCount { get; }

        internal static StoryTimelineTranslation Untranslated(StoryTimelineData timeline) => new StoryTimelineTranslation(timeline, null);

        internal StoryTimelineTranslation(StoryTimelineData timeline, JObject translation)
        {
            Title = FormatText(TextValue(translation, "title", "Title") ?? timeline.Title);
            NoWrap = (bool?)translation?["no_wrap"] ?? false;
            HasTranslation = translation != null;
            NativeBlockCount = System.Math.Max(0, timeline.BlockList.Count - 1);
            var blocks = translation?["text_block_list"] as JArray ?? translation?["TextBlockList"] as JArray;
            TranslatedBlockCount = blocks?.Count ?? 0;
            if (blocks == null)
                return;
            for (int index = 0; index < System.Math.Min(NativeBlockCount, blocks.Count); index++)
            {
                var clip = timeline.BlockList[index + 1].TextTrack?.ClipList?.FirstOrDefault() as StoryTimelineTextClipData;
                if (clip != null && blocks[index] is JObject text)
                    texts[clip] = text;
            }
        }

        internal string CharacterName, Nickname, SupportName;

        private const string ItemTag = "<itemname>";
        private Dictionary<StoryTimelineTextClipData, string> itemNames;

        // The gallery response normally carries a reward per branch. In the
        // local scripts each award has its own text key, including short stories.
        internal void BindEventItems(StoryTimelineData timeline, UmaDatabaseController database)
        {
            var lines = timeline.BlockList.SelectMany(StoryTimelinePlayback.Texts);
            var awards = lines.Where(t => t.Text?.Contains(ItemTag) == true).ToList();
            if (awards.Count == 0 || !int.TryParse(timeline.StoryId, out int id)) return;
            var items = database.StoryEventItems(id);
            if (items == null || items.Count == 0) return;

            itemNames = new Dictionary<StoryTimelineTextClipData, string>();
            void Bind(StoryTimelineTextClipData clip, int item)
            {
                if (!items.TryGetValue(item, out var row)) return;
                string name = TextValue(Block(clip), "text", "Text") != null
                    ? LocalizeTables.GetStoryItemName(row.Index) ?? row.Japanese : row.Japanese;
                if (!string.IsNullOrEmpty(name)) itemNames[clip] = name;
            }

            if (items.Count == 1)
            {
                foreach (var clip in awards) Bind(clip, items.Keys.First());
                return;
            }

            // The award can be several lines after a result. Follow only the
            // forward path of that branch, stopping at another result or fork.
            void BindBranch(int block, int item)
            {
                while (block > 0 && block < timeline.BlockList.Count)
                {
                    var line = StoryTimelinePlayback.Texts(timeline.BlockList[block]).FirstOrDefault();
                    if (!line || (line.DifferenceFlag & 64) != 0) return;
                    if (awards.Contains(line))
                    {
                        Bind(line, item);
                        return;
                    }
                    if (line.NextBlock <= block || line.ChoiceDataList?.Any(c => c.NextBlock != line.NextBlock) == true) return;
                    block = line.NextBlock;
                }
            }

            // Lottery result announcements contain the exact Japanese master name.
            foreach (var line in lines)
            {
                if ((line.DifferenceFlag & 64) != 0)
                    foreach (var item in items)
                        if (!string.IsNullOrEmpty(item.Value.Japanese) &&
                            line.Text?.Contains(item.Value.Japanese) == true)
                            BindBranch(line.NextBlock, item.Key);

                // Equipment choices follow item order. Venus repeats each
                // option without its icon for the alternate path to the same gift.
                var replies = line.ChoiceDataList;
                if (replies?.Count != awards.Count || replies.Select(c => c.NextBlock).Distinct().Count() != awards.Count)
                    continue;
                for (int i = 0; i < replies.Count; i++)
                {
                    var reply = replies[i];
                    int item = reply.PropItemId;
                    if (item == 0 && i > 0 && reply.Text == replies[i - 1].Text) item = replies[i - 1].PropItemId;
                    if (item == 0 && replies.Count == items.Count) item = i + 1;
                    if (item > 0) BindBranch(reply.NextBlock, item);
                }
            }
        }

        private string FormatItem(StoryTimelineTextClipData clip, string text)
        {
            if (text == null || itemNames == null || !itemNames.TryGetValue(clip, out string name)) return text;
            return text == "itemname" ? name : text.Replace(ItemTag, name);
        }

        private string FormatText(string text)
        {
            if (text == null || !text.Contains("<")) return text;
            if (!string.IsNullOrWhiteSpace(CharacterName))
                text = text.Replace("<chrname>", CharacterName)
                    .Replace("<nickname>", string.IsNullOrWhiteSpace(Nickname) ? CharacterName : Nickname);
            if (!string.IsNullOrWhiteSpace(SupportName)) text = text.Replace("<support>", SupportName);
            return text.Replace("<username>", trainerName);
        }

        private JObject Block(StoryTimelineTextClipData clip) => texts.TryGetValue(clip, out var block) ? block : null;

        public string Text(StoryTimelineTextClipData clip) =>
            FormatItem(clip, FormatText(TextValue(Block(clip), "text", "Text") ?? clip.Text));
        public string Name(StoryTimelineTextClipData clip) => FormatText(TextValue(Block(clip), "name", "Name") ?? clip.Name);

        public string Choice(StoryTimelineTextClipData clip, int index) =>
            FormatText(ChoiceText(Block(clip), index) ?? clip.ChoiceDataList[index].Text);

        public string ColorText(StoryTimelineTextClipData clip, int index)
        {
            var block = Block(clip);
            string translated = TextValue(block, "text", "Text") == null ? null :
                ArrayValue(block, index, "color_text_info_list", "ColorTextInfoList");
            return FormatItem(clip, FormatText(translated ?? clip.ColorTextInfoList[index].Text));
        }

        // JP ColorPreset.FontColorDictionary, restricted to the Story annotations.
        private static string FontColorCode(int color) => color switch
        {
            2 => "794016", 3 => "FF9900", 8 => "FF911C",
            13 => "FF6D26", 14 => "2E85E6", 15 => "FF4400", 21 => "4AC84A",
            28 => "69C10C", 29 => "26C611", 30 => "FF5F8D",
            _ => null
        };

        internal string ColorDialogue(StoryTimelineTextClipData clip, string line)
        {
            if (clip.ColorTextInfoList == null || clip.ColorTextInfoList.Count == 0 || string.IsNullOrEmpty(line))
                return line;

            // Match across authored line breaks. Only search the original characters,
            // never tags inserted by an earlier annotation.
            var indices = new List<int>(line.Length);
            var plain = new System.Text.StringBuilder(line.Length);
            bool colored = false;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '\n' || line[i] == '\r') continue;
                if (line[i] == '<')
                {
                    int end = line.IndexOf('>', i);
                    if (end >= 0)
                    {
                        string tag = line.Substring(i + 1, end - i - 1);
                        if (tag.StartsWith("color=", StringComparison.Ordinal)) colored = true;
                        else if (tag == "/color") colored = false;
                        if (tag == "/color" || tag.StartsWith("color=", StringComparison.Ordinal) ||
                            tag is "b" or "/b" or "i" or "/i" or "/size" || tag.StartsWith("size=", StringComparison.Ordinal))
                        {
                            i = end;
                            continue;
                        }
                    }
                }
                indices.Add(colored ? -1 : i);
                plain.Append(line[i]);
            }
            string text = plain.ToString();
            var colors = new string[line.Length];
            for (int i = 0; i < clip.ColorTextInfoList.Count; i++)
            {
                string code = FontColorCode(clip.ColorTextInfoList[i].FontColor);
                if (code == null) continue;
                string word = WithoutBreaks(ColorText(clip, i));
                // A translated glossary can accompany a line still written in Japanese.
                if (!string.IsNullOrEmpty(word) && text.IndexOf(word, StringComparison.Ordinal) < 0)
                    word = WithoutBreaks(FormatItem(clip, FormatText(clip.ColorTextInfoList[i].Text)));
                if (string.IsNullOrEmpty(word)) continue;
                // Some scripts annotate the name without its brackets. Until an
                // event supplies the item, keep the placeholder indivisible.
                if (word == "itemname" && text.Contains("<itemname>")) word = "<itemname>";
                for (int at = text.IndexOf(word, StringComparison.Ordinal); at >= 0;
                    at = text.IndexOf(word, at + word.Length, StringComparison.Ordinal))
                    for (int j = at; j < at + word.Length; j++)
                        if (indices[j] >= 0) colors[indices[j]] = code;
            }

            var result = new System.Text.StringBuilder(line.Length);
            string active = null;
            for (int i = 0; i < line.Length; i++)
            {
                if (colors[i] != active)
                {
                    if (active != null) result.Append("</color>");
                    active = colors[i];
                    if (active != null) result.Append("<color=#").Append(active).Append('>');
                }
                result.Append(line[i]);
            }
            if (active != null) result.Append("</color>");
            return result.ToString();

            static string WithoutBreaks(string value) => value?.Replace("\\n", "").Replace("\n", "").Replace("\r", "");
        }

        internal string GradientText(StoryTimelineTextClipData clip, int index)
        {
            string source = clip.AdditionalGradientList[index].ColorText;
            var block = Block(clip);
            if (block == null) return source;
            string value = ArrayValue(block, index, "additional_gradient_list", "AdditionalGradientList");
            if (!string.IsNullOrEmpty(value)) return FormatText(value);
            // The bundled CN translation carries only the complete line for these two spans.
            return source switch
            {
                "ワクワク" => "充满激情",
                "アスリート系" => "运动型",
                _ => source
            };
        }

        public int? RequestedClipLength(StoryTimelineTextClipData clip)
        {
            return texts.TryGetValue(clip, out var text) ? (int?)text["new_clip_length"] : null;
        }

        private static string NonBlank(JToken token) =>
            token?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)token) ? (string)token : null;

        internal static string TextValue(JObject text, string field, string alias) =>
            NonBlank(text?[field]) ?? NonBlank(text?[alias]);

        internal static string ChoiceText(JObject text, int index) =>
            ArrayValue(text, index, "choice_data_list", "ChoiceDataList");

        private static string ArrayValue(JObject text, int index, string field, string alias)
        {
            var values = text?[field] as JArray ?? text?[alias] as JArray;
            if (values == null || index < 0 || index >= values.Count) return null;
            // Some scripts (e.g. 400012007) store a choice object instead of a string.
            return values[index] is JObject item ? TextValue(item, "text", "Text") : NonBlank(values[index]);
        }
    }
}
