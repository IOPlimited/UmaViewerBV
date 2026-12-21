using System;
using UnityEngine;

namespace Gallop
{
    // Serialized contract from the 34 indexed JP StoryRace bundles.
    public sealed class StoryRaceTextAsset : ScriptableObject
    {
        public StoryRaceTypes.Key[] textData;
    }
}
