using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CriWareFormats;

namespace Gallop
{
    internal static class StoryEnvironmentCue
    {
        internal readonly struct Layer
        {
            public readonly string Sheet;
            public readonly int Wave;
            public readonly bool Streaming;
            public readonly float Volume;
            public readonly LoopGainCurve ControlGain;
            public readonly Repeat Timing;
            public Layer(string sheet, int wave, bool streaming, float volume, LoopGainCurve controlGain = null, Repeat timing = default)
            {
                Sheet = sheet; Wave = wave; Streaming = streaming; Volume = volume; ControlGain = controlGain; Timing = timing;
            }
        }

        internal readonly struct Repeat
        {
            internal readonly long StartUs;
            internal readonly int IntervalMs, RandomMs;
            internal Repeat(long startUs, int intervalMs, int randomMs)
            {
                StartUs = startUs; IntervalMs = intervalMs; RandomMs = randomMs;
            }
        }

        // CRI track commands at 0x920A0 / 0x92523, 0x921F2, 0x92103 and 0x91EE1.
        // A 2003 note binds to a pending timer by id. Never emit it as a plain 2000.
        private static bool TryRepeat(Stream stream, (int Code, int Size, uint Offset)[] events, out Repeat repeat)
        {
            repeat = default;
            int index = 0;
            bool Take(int code, int size)
            {
                if (index >= events.Length || events[index].Code != code || events[index].Size != size) return false;
                index++;
                return true;
            }
            int Word(int offset) => Read16(stream, events[index - 1].Offset + (uint)offset);
            int Milliseconds() => Word(0) << 16 | Word(2);
            if (!Take(2001, 4)) return false;
            long start = Milliseconds() * 1000L;
            if (Take(2005, 2)) start += unchecked((short)Word(0));
            if (start < 0 || !Take(1990, 6)) return false;
            int interval = Milliseconds(), id = Word(4);
            if (interval <= 0) return false;
            int random = 0;
            if (Take(1991, 6))
            {
                random = Milliseconds();
                if (Word(4) != id || random < 0 || random >= interval) return false;
            }
            if (!Take(2003, 6) || Word(4) != id || Word(0) != 2) return false;
            if (index < events.Length && !Take(0, 0)) return false;
            if (index != events.Length) return false;
            repeat = new Repeat(start, interval, random);
            return true;
        }

        private static Stream Open(string sheet)
        {
            string path = "sound/s/" + sheet.ToLowerInvariant() + ".acb";
            if (!UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry))
                throw new FileNotFoundException("Environment ACB is not indexed: " + path);
            return File.OpenRead(entry.FilePath);
        }

        internal static IEnumerable<string> Dependencies(string sheet)
        {
            using var stream = Open(sheet);
            var header = new UtfTable(stream, 0);
            if (!header.Query(0, "OutsideLinkTable", out VLData data) || data.Size == 0)
                yield break;
            var table = new UtfTable(stream, data.Offset, out int rows, out _);
            var strings = Table(stream, header, "StringValueTable");
            for (int row = 0; row < rows; row++)
            {
                int index = Integer(table, row, "AcbNameStringIndex");
                if (index != 65535)
                {
                    if (!strings.Query(index, "StringValue", out string name))
                        throw new InvalidDataException("Missing external ACB name: " + sheet);
                    yield return name;
                }
            }
        }

        internal static List<Layer> Resolve(string sheet, string cue, int? controlId = null)
        {
            var result = new List<Layer>();
            VisitCue(sheet, cue, -1, 1f, result, new HashSet<string>(), controlId, null);
            return result;
        }

        private static int CueIndex(UtfTable cues, int rows, int id)
        {
            for (int index = 0; index < rows; index++)
                if (Integer(cues, index, "CueId") == id) return index;
            return -1;
        }

        // The ACB duration covers all selector labels, including the longer
        // take when the selected waveform is shorter.
        internal static int VoiceLengthMs(Stream acb, int id)
        {
            var cues = Table(acb, new UtfTable(acb, 0), "CueTable", out int rows);
            int row = CueIndex(cues, rows, id);
            if (row < 0) throw new InvalidDataException("Missing voice cue: " + id);
            return Integer(cues, row, "Length");
        }

        internal static List<Layer> ResolveVoice(Stream acb, string sheet, int id, (string Name, string Label) selector)
        {
            var result = new List<Layer>();
            VisitCue(sheet, null, id, 1f, result, new HashSet<string>(), null, null, acb, selector);
            if (result.Count == 0) throw new InvalidDataException($"Missing voice track: {sheet}/{id} {selector}");
            return result;
        }

        private static void VisitCue(string sheet, string name, int id, float volume, List<Layer> output,
            HashSet<string> active, int? controlId, LoopGainCurve inherited, Stream voice = null,
            (string Name, string Label) selector = default)
        {
            bool loopControl = controlId.HasValue;
            string identity = sheet + "/" + name + "/" + id;
            if (!active.Add(identity))
                throw new InvalidDataException("Cyclic environment cue: " + identity);
            try
            {
                using var owned = voice == null ? Open(sheet) : null;
                var stream = voice ?? owned;
                var header = new UtfTable(stream, 0);
                if (loopControl && active.Count == 1 && (!header.Query(0, "AisacTable", out VLData controls) || controls.Size == 0)) return;
                var cues = Table(stream, header, "CueTable", out int rows);
                int row = -1;
                if (name != null)
                {
                    var names = Table(stream, header, "CueNameTable", out int count);
                    for (int index = 0; index < count; index++)
                        if (names.Query(index, "CueName", out string value) && value == name)
                        { row = Integer(names, index, "CueIndex"); break; }
                }
                else
                    row = CueIndex(cues, rows, id);
                if (row < 0)
                    throw new InvalidDataException("Missing environment cue: " + identity);
                Visit(Integer(cues, row, "ReferenceType"), Integer(cues, row, "ReferenceIndex"), volume, 0);

                void Visit(int type, int index, float gain, int depth, LoopGainCurve curve = null, Repeat timing = default)
                {
                    if (depth > 32) throw new InvalidDataException("Environment cue recursion: " + identity);
                    if (type == 1)
                    {
                        var waves = Table(stream, header, "WaveformTable");
                        bool streaming = Integer(waves, index, "Streaming") != 0;
                        int wave = Integer(waves, index, streaming ? "StreamAwbId" : waves.GetColumn("Id") >= 0 ? "Id" : "MemoryAwbId");
                        if (timing.IntervalMs != 0 && Integer(waves, index, "LoopFlag") != 1)
                            throw new NotSupportedException("Looped timed environment waveform: " + identity);
                        output.Add(new Layer(sheet, wave, streaming, gain, curve ?? inherited, timing));
                    }
                    else if (type == 5)
                    {
                        var links = Table(stream, header, "OutsideLinkTable");
                        var strings = Table(stream, header, "StringValueTable");
                        int sheetIndex = Integer(links, index, "AcbNameStringIndex");
                        int nameIndex = Integer(links, index, "StringIndex");
                        string linked = sheet, linkedName = null;
                        if (sheetIndex != 65535) strings.Query(sheetIndex, "StringValue", out linked);
                        if (nameIndex != 65535) strings.Query(nameIndex, "StringValue", out linkedName);
                        VisitCue(linked, linkedName, Integer(links, index, "Id"), gain, output, active, controlId, curve ?? inherited);
                    }
                    else if (type == 7)
                        Visit(Integer(cues, index, "ReferenceType"), Integer(cues, index, "ReferenceIndex"), gain, depth + 1, curve);
                    else if (type == 2 || type == 3)
                    {
                        var table = Table(stream, header, type == 2 ? "SynthTable" : "SequenceTable");
                        int mode = Integer(table, index, "Type");
                        if (mode != 0 && !(voice != null && type == 3 && mode == 1 && Integer(table, index, "NumTracks") == 1))
                            throw new NotSupportedException("Environment sequence selection requires CRI policy: " + identity);
                        var scale = CommandVolume(table, index, type == 2 ? "SynthCommandTable" : "SeqCommandTable");
                        if (!scale.HasValue) return;
                        gain *= scale.Value;
                        if (type == 2)
                        {
                            if (!table.Query(index, "ReferenceItems", out VLData items)) throw new InvalidDataException(identity);
                            if (timing.IntervalMs != 0 && (items.Size != 4 || Read16(stream, items.Offset) != 1))
                                throw new NotSupportedException("Compound timed environment synth: " + identity);
                            for (uint offset = 0; offset + 4 <= items.Size; offset += 4)
                                Visit(Read16(stream, items.Offset + offset), Read16(stream, items.Offset + offset + 2), gain, depth + 1, curve, timing);
                        }
                        else
                        {
                            if (Integer(table, index, "NumTracks") == 0) return;
                            if (!table.Query(index, "TrackIndex", out VLData items)) throw new InvalidDataException(identity);
                            var tracks = Table(stream, header, "TrackTable");
                            var events = Table(stream, header, "TrackEventTable");
                            for (uint offset = 0; offset + 2 <= items.Size; offset += 2)
                            {
                                int track = Read16(stream, items.Offset + offset);
                                int eventIndex = Integer(tracks, track, "EventIndex");
                                if (eventIndex == 65535) continue;
                                var trackVolume = CommandVolume(tracks, track, "TrackCommandTable");
                                if (!trackVolume.HasValue) continue;
                                float trackGain = gain * trackVolume.Value;
                                var trackCurve = loopControl ? ReadLoopGain(stream, header, tracks, track, controlId.Value) ?? curve : null;
                                if (!events.Query(eventIndex, "Command", out VLData commands)) throw new InvalidDataException(identity);
                                // Type 0 is parallel. Validate a whole track before emitting any
                                // layers so unsupported timing cannot turn a later note into an immediate one.
                                var eventsOnTrack = Commands(stream, commands).ToArray();
                                if (eventsOnTrack.Any(item => (item.Code == 2000 || item.Code == 2003) && item.Size < 4))
                                    throw new InvalidDataException("Truncated environment note: " + identity);
                                if (!loopControl && TryRepeat(stream, eventsOnTrack, out var timingOnTrack))
                                {
                                    var note = eventsOnTrack.Single(item => item.Code == 2003);
                                    try
                                    {
                                        Visit(2, Read16(stream, note.Offset + 2), trackGain, depth + 1, trackCurve, timingOnTrack);
                                    }
                                    catch (NotSupportedException error)
                                    {
                                        UnityEngine.Debug.LogWarning("[Story] 环境音重复轨未实现，已跳过 " + error.Message);
                                    }
                                    continue;
                                }
                                var unsupported = eventsOnTrack.Where(item => item.Code != 0 && item.Code != 2000)
                                    .Select(item => item.Code).Distinct().ToArray();
                                if (unsupported.Length > 0)
                                {
                                    string reason = $"{identity} track={track} events={string.Join(",", unsupported)}";
                                    if (loopControl) throw new NotSupportedException(reason);
                                    UnityEngine.Debug.LogWarning("[Story] 环境音轨未实现，已跳过 " + reason);
                                    continue;
                                }
                                foreach (var command in eventsOnTrack)
                                    if (command.Code == 2000)
                                        Visit(Read16(stream, command.Offset), Read16(stream, command.Offset + 2), trackGain, depth + 1, trackCurve);
                            }
                        }
                    }
                    else throw new NotSupportedException("Environment reference type: " + type + " " + identity);
                }

                float? CommandVolume(UtfTable table, int index, string commandTable)
                {
                    int command = Integer(table, index, "CommandIndex");
                    if (command == 65535) return 1f;
                    var commands = Table(stream, header, commandTable);
                    if (!commands.Query(command, "Command", out VLData data)) throw new InvalidDataException(identity);
                    float gain = 1f;
                    foreach (var entry in Commands(stream, data))
                    {
                        if (entry.Code == 0x57 && entry.Size == 2) gain *= Read16(stream, entry.Offset) / 100f;
                        if (voice == null || entry.Size != 4) continue;
                        if (entry.Code == 0x92)
                            gain *= BitConverter.Int32BitsToSingle(Read16(stream, entry.Offset) << 16 | Read16(stream, entry.Offset + 2));
                        if (entry.Code == 0x64)
                        {
                            var strings = Table(stream, header, "StringValueTable");
                            if (!strings.Query(Read16(stream, entry.Offset), "StringValue", out string group) ||
                                !strings.Query(Read16(stream, entry.Offset + 2), "StringValue", out string label))
                                throw new InvalidDataException("Invalid voice selector: " + identity);
                            // ACF defaults are independent of the order of tracks in the ACB.
                            string expected = group == selector.Name ? selector.Label :
                                group == "Trainer_Selector" ? "man" : group == "Second_Voice" ? "default" : null;
                            if (label != expected) return null;
                        }
                    }
                    return gain;
                }
            }
            finally { active.Remove(identity); }
        }

        internal sealed class LoopGainCurve
        {
            internal readonly float[] Controls, Gains;
            internal LoopGainCurve(int points) { Controls = new float[points]; Gains = new float[points]; }
            internal float At(float value)
            {
                if (value <= Controls[0]) return Gains[0];
                for (int point = 1; point < Controls.Length; point++)
                    if (value <= Controls[point])
                        return UnityEngine.Mathf.Lerp(Gains[point - 1], Gains[point],
                            UnityEngine.Mathf.InverseLerp(Controls[point - 1], Controls[point], value));
                return Gains[Gains.Length - 1];
            }
        }

        private static LoopGainCurve ReadLoopGain(Stream stream, UtfTable header, UtfTable tracks, int track, int controlId)
        {
            if (!tracks.Query(track, "LocalAisacs", out VLData local) || local.Size == 0) return null;
            var aisacs = Table(stream, header, "AisacTable");
            var graphs = Table(stream, header, "GraphTable");
            for (uint offset = 0; offset + 2 <= local.Size; offset += 2)
            {
                int control = Read16(stream, local.Offset + offset);
                if (Integer(aisacs, control, "ControlId") != controlId || !aisacs.Query(control, "GraphIndexes", out VLData indices)) continue;
                for (uint index = 0; index + 2 <= indices.Size; index += 2)
                {
                    int graph = Read16(stream, indices.Offset + index);
                    if (Integer(graphs, graph, "Type") != 1) continue;
                    if (!graphs.Query(graph, "Controls", out VLData points) || points.Size == 0 || points.Size % 4 != 0 ||
                        !graphs.Query(graph, "Destinations", out VLData gains) || gains.Size != points.Size / 2 && gains.Size != points.Size ||
                        !graphs.Query(graph, "Curve", out VLData shape) || shape.Size != points.Size / 2)
                        throw new NotSupportedException("Unsupported Story_Loop_SE gain graph: " + graph);
                    var result = new LoopGainCurve((int)(points.Size / 4));
                    var reader = new CriWareFormats.Common.BinaryReaderEndian(stream);
                    stream.Position = points.Offset;
                    for (int point = 0; point < result.Controls.Length; point++) result.Controls[point] = reader.ReadSingleBE();
                    stream.Position = gains.Offset;
                    for (int point = 0; point < result.Gains.Length; point++)
                        result.Gains[point] = gains.Size == points.Size ? reader.ReadSingleBE() : reader.ReadInt16BE() / 10000f;
                    return result;
                }
            }
            return null;
        }

        private static IEnumerable<(int Code, int Size, uint Offset)> Commands(Stream stream, VLData data)
        {
            uint offset = 0;
            while (offset + 3 <= data.Size)
            {
                int code = Read16(stream, data.Offset + offset);
                stream.Position = data.Offset + offset + 2;
                int size = stream.ReadByte();
                offset += 3;
                if (offset + size > data.Size) throw new InvalidDataException("Truncated environment command");
                yield return (code, size, data.Offset + offset);
                offset += (uint)size;
            }
        }

        private static int Read16(Stream stream, uint offset)
        {
            stream.Position = offset;
            int high = stream.ReadByte(), low = stream.ReadByte();
            if (low < 0) throw new EndOfStreamException();
            return high * 256 + low;
        }

        private static int Integer(UtfTable table, int row, string field)
        {
            if (!table.Query(row, table.GetColumn(field), out Result value)) throw new InvalidDataException("Missing ACB field " + field);
            return Convert.ToInt32(value.Value);
        }

        private static UtfTable Table(Stream stream, UtfTable header, string name) => Table(stream, header, name, out _);
        private static UtfTable Table(Stream stream, UtfTable header, string name, out int rows)
        {
            if (!header.Query(0, name, out VLData data) || data.Size == 0) throw new InvalidDataException("Missing ACB table " + name);
            return new UtfTable(stream, data.Offset, out rows, out _);
        }
    }
}
