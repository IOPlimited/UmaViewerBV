using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed class CommercialCutInSettingParam : ScriptableObject
    {
        [Serializable] public class TimingData
        {
            public int SelectMode, Param;

            internal float Distance(float length) => SelectMode switch
            {
                0 => length * Param / 100f,
                1 => length - Param,
                _ => throw new NotSupportedException("CM distance mode " + SelectMode)
            };
        }
        public List<TimingData> TimingDataList;
    }
}
