using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Gallop
{
    // RaceSimulateImporterBase64 -> RaceSimulateData -> frame/result records.
    // Record sizes belong to the stream; the old 13-byte and newer 12-byte horse
    // layouts must never be interchanged or inferred from race_horse_num.
    public sealed class StoryRaceReplayData
    {
        public readonly struct Horse
        {
            public readonly float Distance, Lane, Speed, Hp;
            public readonly sbyte Temptation, BlockingHorse;
            public Horse(float distance, float lane, float speed, float hp, sbyte temptation, sbyte blockingHorse)
            { Distance = distance; Lane = lane; Speed = speed; Hp = hp; Temptation = temptation; BlockingHorse = blockingHorse; }
        }

        public readonly struct Result
        {
            public readonly int Order;
            public readonly float Time, RawTime, LastSpurtStartDistance;
            internal Result(int order, float time, float rawTime, float lastSpurtStartDistance)
            {
                Order = order;
                Time = time;
                RawTime = rawTime;
                LastSpurtStartDistance = lastSpurtStartDistance;
            }
        }

        public int Version { get; private set; }
        public int HorseCount { get; private set; }
        public int FrameCount => times.Length;
        public float FirstTime => times[0];
        public float LastTime => times[times.Length - 1];
        public float DistanceDiffMax { get; private set; }
        private float[] times;
        private Horse[] horses;
        private Result[] results;

        // Events are versioned by a separate native event decoder. Preserve the
        // remaining payload until that consumer is implemented, rather than
        // inventing a record shape or silently treating it as padding.
        public byte[] EventPayload { get; private set; }

        public static StoryRaceReplayData Decode(string base64)
        {
            if (string.IsNullOrWhiteSpace(base64)) throw new InvalidDataException("StoryRace replay is empty.");
            using var compressed = new MemoryStream(Convert.FromBase64String(base64), false);
            using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzip.CopyTo(output);
            return Read(output.ToArray());
        }

        public static StoryRaceReplayData Read(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            using var stream = new MemoryStream(bytes, false);
            using var reader = new BinaryReader(stream);
            var data = new StoryRaceReplayData();
            int headerSize = reader.ReadInt32();
            if (headerSize < 4 || headerSize > bytes.Length - 4) throw Invalid("header size");
            data.Version = reader.ReadInt32();
            if (data.Version < 20200406 || data.Version > 100000005) throw Invalid("unsupported version " + data.Version);
            stream.Position = 4L + headerSize;
            data.DistanceDiffMax = ReadFinite(reader);
            data.HorseCount = reader.ReadInt32();
            int horseSize = reader.ReadInt32();
            int minimumHorseSize = data.Version >= 20201027 ? 12 : 13;
            if (data.HorseCount <= 0 || horseSize < minimumHorseSize) throw Invalid("horse record size/count");
            int resultSize = data.Version < 100000004 ? reader.ReadInt32() : 0;
            SkipBlock(reader);
            int count = reader.ReadInt32(), stride = reader.ReadInt32();
            long requiredStride = 4L + (long)data.HorseCount * horseSize;
            if (count <= 0 || stride < requiredStride || (long)count * stride > stream.Length - stream.Position)
                throw Invalid("frame layout");
            data.times = new float[count];
            data.horses = new Horse[checked(count * data.HorseCount)];
            for (int frame = 0; frame < count; ++frame)
            {
                long frameEnd = stream.Position + stride;
                data.times[frame] = ReadFinite(reader);
                if (frame > 0 && data.times[frame] < data.times[frame - 1]) throw Invalid("frame time order");
                for (int horse = 0; horse < data.HorseCount; ++horse)
                {
                    long horseEnd = stream.Position + horseSize;
                    float distance = ReadFinite(reader), lane = reader.ReadUInt16() / 10000f;
                    float speed = reader.ReadUInt16() / 100f, hp = reader.ReadUInt16();
                    sbyte temptation = reader.ReadSByte();
                    if (data.Version < 20201027) reader.ReadByte();
                    sbyte block = reader.ReadSByte();
                    data.horses[frame * data.HorseCount + horse] = new Horse(distance, lane, speed, hp, temptation, block);
                    stream.Position = horseEnd;
                }
                stream.Position = frameEnd;
            }
            SkipBlock(reader);
            var sizes = new int[data.HorseCount];
            for (int horse = 0; horse < sizes.Length; ++horse)
                sizes[horse] = data.Version >= 100000004 ? reader.ReadInt32() : resultSize;
            data.results = new Result[data.HorseCount];
            for (int horse = 0; horse < sizes.Length; ++horse)
            {
                int size = sizes[horse];
                if (size < 31 || size > stream.Length - stream.Position) throw Invalid("result layout");
                long start = stream.Position;
                int order = reader.ReadInt32();
                float time = ReadFinite(reader);
                stream.Position = start + 18;
                float spurt = ReadFinite(reader);
                stream.Position = start + 27;
                float rawTime = ReadFinite(reader);
                data.results[horse] = new Result(order, time, rawTime, spurt);
                stream.Position = start + size;
            }
            data.EventPayload = reader.ReadBytes(checked((int)(stream.Length - stream.Position)));
            return data;
        }

        public float FrameTime(int frame) => times[frame];
        public Result HorseResult(int horse) => results[horse];
        public Horse FrameHorse(int frame, int horse)
        {
            if (frame < 0 || frame >= FrameCount) throw new ArgumentOutOfRangeException(nameof(frame));
            if (horse < 0 || horse >= HorseCount) throw new ArgumentOutOfRangeException(nameof(horse));
            return horses[frame * HorseCount + horse];
        }

        public Horse Sample(float time, int horse) => Sample(time, horse, out _);

        internal Horse Sample(float time, int horse, out Horse recorded)
        {
            if (float.IsNaN(time) || float.IsInfinity(time)) throw new ArgumentOutOfRangeException(nameof(time));
            int first = 0, last = times.Length;
            while (first < last)
            {
                int middle = first + (last - first) / 2;
                if (times[middle] <= time) first = middle + 1; else last = middle;
            }
            int index = Mathf.Clamp(first - 1, 0, FrameCount - 1);
            var a = recorded = FrameHorse(index, horse);
            if (index == FrameCount - 1 || time <= FirstTime) return a;
            var b = FrameHorse(index + 1, horse);
            float elapsed = time - times[index], duration = times[index + 1] - times[index];
            float blend = elapsed / duration;
            // The native cache multiplies before dividing for distance and lane.
            return new Horse(a.Distance + elapsed * (b.Distance - a.Distance) / duration,
                a.Lane + elapsed * (b.Lane - a.Lane) / duration,
                Mathf.Lerp(a.Speed, b.Speed, blend), Mathf.Lerp(a.Hp, b.Hp, blend), a.Temptation, a.BlockingHorse);
        }

        // JP 2.33.0 RaceSimulateData.GetTimeByDistance (0x2BE6BE0)
        // returns zero when no half-open distance interval contains the request.
        public float TimeByDistance(int horse, float distance)
        {
            if (horse < 0 || horse >= HorseCount) throw new ArgumentOutOfRangeException(nameof(horse));
            if (float.IsNaN(distance) || float.IsInfinity(distance)) throw new ArgumentOutOfRangeException(nameof(distance));
            for (int next = 1; next < FrameCount; ++next)
            {
                float start = FrameHorse(next - 1, horse).Distance;
                float end = FrameHorse(next, horse).Distance;
                if (start <= distance && distance < end)
                    return (times[next] - times[next - 1]) * (distance - start) / (end - start) + times[next - 1];
            }
            return 0f;
        }

        private static void SkipBlock(BinaryReader reader)
        {
            int size = reader.ReadInt32();
            if (size < 0 || size > reader.BaseStream.Length - reader.BaseStream.Position) throw Invalid("extension block");
            reader.BaseStream.Position += size;
        }

        private static float ReadFinite(BinaryReader reader)
        {
            float value = reader.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value)) throw Invalid("non-finite value");
            return value;
        }
        private static InvalidDataException Invalid(string detail) => new InvalidDataException("Invalid StoryRace replay: " + detail);
    }
}
