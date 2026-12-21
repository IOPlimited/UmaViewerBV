using System;
using System.Collections.Generic;
using System.IO;

namespace Gallop
{
    // RaceInitializer.SetupRaceHorseData uses the serialized row ordinal as
    // HorseData.horseIndex. FrameOrder belongs to post/frame-number display.
    // RaceEpisodeCameraEvent reserves 18 race slots followed by six actors.
    public sealed class StoryRaceRoster
    {
        public const int RaceCapacity = 18;
        public const int OtherCapacity = 6;
        public const int Capacity = RaceCapacity + OtherCapacity;

        public sealed class Member
        {
            public int Slot { get; }
            public int ReplayIndex { get; }
            public StoryRaceTypes.RaceSerializedHorseParam Horse { get; }
            public StoryRaceTypes.OtherCharaParam Other { get; }
            public StoryRaceTypes.RuntimeCharaParam Runtime { get; }
            public bool IsOther => Slot >= RaceCapacity;
            public bool SkipModel => !IsOther && Runtime?.IsLoadSkip == true;

            internal Member(int slot, int replayIndex, StoryRaceTypes.RaceSerializedHorseParam horse,
                StoryRaceTypes.OtherCharaParam other, StoryRaceTypes.RuntimeCharaParam runtime)
            { Slot = slot; ReplayIndex = replayIndex; Horse = horse; Other = other; Runtime = runtime; }
        }

        private readonly Member[] slots = new Member[Capacity];
        public int HorseCount { get; }
        public IReadOnlyList<Member> Slots { get; }

        public StoryRaceRoster(RaceSerializedParam replay, StoryRaceReplayData data, EpisodeCourseEventTable table)
        {
            if (!replay) throw new ArgumentNullException(nameof(replay));
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (!table) throw new ArgumentNullException(nameof(table));
            var horses = replay.race_horse_data;
            if (horses == null || horses.Length == 0 || horses.Length > RaceCapacity || horses.Length > data.HorseCount)
                throw new InvalidDataException("StoryRace roster does not fit its recorded replay slots.");
            HorseCount = horses.Length;
            var runtime = table.runtimeSetting?.RuntimeCharaParamArray;
            for (int i = 0; i < horses.Length; ++i)
            {
                if (horses[i] == null) throw new InvalidDataException("StoryRace roster has an empty horse row: " + i);
                slots[i] = new Member(i, i, horses[i], null, runtime != null && i < runtime.Length ? runtime[i] : null);
            }
            var others = table.runtimeSetting?.OtherCharaParamArray;
            if (others != null && others.Length > OtherCapacity)
                throw new InvalidDataException("StoryRace has more than six additional actor slots.");
            for (int i = 0; i < (others?.Length ?? 0); ++i)
            {
                var other = others[i];
                if (other == null || !(other.CharaId > 0 && other.DressId > 0 || other.SrcCharaIndex >= 0)) continue;
                StoryRaceTypes.RaceSerializedHorseParam source = null;
                if (other.SrcCharaIndex >= 0)
                {
                    if (other.SrcCharaIndex >= HorseCount)
                        throw new InvalidDataException("StoryRace additional actor references an absent roster row: " + other.SrcCharaIndex);
                    source = horses[other.SrcCharaIndex];
                }
                int slot = RaceCapacity + i;
                slots[slot] = new Member(slot, -1, source, other,
                    runtime != null && slot < runtime.Length ? runtime[slot] : null);
            }
            Slots = Array.AsReadOnly(slots);
        }
    }
}
