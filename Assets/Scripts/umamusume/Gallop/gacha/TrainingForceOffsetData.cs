using System;
using UnityEngine;

namespace Gallop
{
    public sealed class TrainingForceOffsetData : ScriptableObject
    {
        [Serializable]
        public class OffsetData
        {
            public int DressId;
            public float root_offset_ty_value;
        }

        public OffsetData[] OffsetDataArray;
    }
}
