using System;
using UnityEngine;

namespace Gallop
{
    public sealed class EventMotionWindPowerRate : ScriptableObject
    {
        public CommandData[] DataArray;

        [Serializable]
        public sealed class CommandData
        {
            public string Name;
            public float Rate;
        }
    }
}
