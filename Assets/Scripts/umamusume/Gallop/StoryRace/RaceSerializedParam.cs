using System;
using UnityEngine;

namespace Gallop
{
    // Serialized contract from the 34 indexed JP StoryRace bundles.
    public sealed class RaceSerializedParam : ScriptableObject
    {
        public int race_instance_id;
        public int random_seed;
        public int race_track_variation_id;
        public int season;
        public int weather;
        public int ground_condition;
        public int race_horse_num;
        public string race_scenario;
        public StoryRaceTypes.RaceSerializedHorseParam[] race_horse_data;
        public int[] ignore_horse_number_array;
    }
}
