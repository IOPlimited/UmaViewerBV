using System;
using System.IO;
using CriWareFormats;
using CriWareFormats.Common;
using UnityEngine;

namespace Gallop
{
    internal static class StoryBgmSequence
    {
        internal static UtfTable Table(Stream stream, UtfTable header, string name) =>
            header.Query(0, name, out VLData data) && data.Size > 0 ? new UtfTable(stream, data.Offset) : null;

        internal static int Find(Stream stream, UtfTable header, string cue)
        {
            var names = Table(stream, header, "CueNameTable");
            var cues = Table(stream, header, "CueTable");
            if (names == null || cues == null) return -1;
            for (int row = 0; row < names.Rows; row++)
                if (names.Query(row, "CueName", out string name) && name == cue &&
                    names.Query(row, "CueIndex", out ushort index) &&
                    cues.Query(index, "ReferenceType", out byte type) && type == 3 &&
                    cues.Query(index, "ReferenceIndex", out ushort sequence))
                    return sequence;
            return -1;
        }

        internal static bool IsSelector(string sheet, string cue)
        {
            var entry = UmaViewerMain.Instance.AbList["sound/b/" + sheet.ToLowerInvariant() + ".acb"];
            using var stream = File.OpenRead(entry.FilePath);
            var header = new UtfTable(stream, 0);
            int index = Find(stream, header, cue);
            var sequences = Table(stream, header, "SequenceTable");
            return index >= 0 && sequences != null && sequences.Query(index, "Type", out byte type) && type == 8;
        }
    }

    internal static class StoryBgmPitch
    {
        internal static AnimationCurve Load(string sheet, string cue, uint control)
        {
            string path = "sound/b/" + sheet.ToLowerInvariant() + ".acb";
            if (!UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry)) return null;
            using var stream = File.OpenRead(entry.FilePath);
            var header = new UtfTable(stream, 0);
            UtfTable Table(string name) => StoryBgmSequence.Table(stream, header, name);
            var aisacs = Table("AisacTable");
            if (aisacs == null) return null;
            var sequences = Table("SequenceTable");
            int sequence = StoryBgmSequence.Find(stream, header, cue);
            if (sequence < 0 || sequences == null || !sequences.Query(sequence, "LocalAisacs", out VLData local)) return null;
            int Integer(UtfTable table, int row, string field) =>
                table.Query(row, table.GetColumn(field), out Result result) ? Convert.ToInt32(result.Value) : -1;
            var graphs = Table("GraphTable");
            if (graphs == null) return null;
            using var reader = new BinaryReaderEndian(stream);
            for (uint offset = 0; offset + 2 <= local.Size; offset += 2)
            {
                stream.Position = local.Offset + offset;
                int aisac = reader.ReadUInt16BE();
                if (Integer(aisacs, aisac, "ControlId") != control || !aisacs.Query(aisac, "GraphIndexes", out VLData indexes)) continue;
                for (uint index = 0; index + 2 <= indexes.Size; index += 2)
                {
                    stream.Position = indexes.Offset + index;
                    int graph = reader.ReadUInt16BE();
                    if (Integer(graphs, graph, "Type") != 2 || !graphs.Query(graph, "Controls", out VLData controls) ||
                        !graphs.Query(graph, "Destinations", out VLData dest) || controls.Size != 8 || dest.Size != 8 ||
                        !graphs.Query(graph, "Curve", out VLData shape) || shape.Size != 4) continue;
                    stream.Position = shape.Offset;
                    if (reader.ReadUInt16BE() != 100 || reader.ReadUInt16BE() != 100) continue;
                    stream.Position = controls.Offset;
                    float low = reader.ReadSingleBE(), high = reader.ReadSingleBE();
                    stream.Position = dest.Offset;
                    return AnimationCurve.Linear(low, reader.ReadSingleBE(), high, reader.ReadSingleBE());
                }
            }
            return null;
        }
    }
}
