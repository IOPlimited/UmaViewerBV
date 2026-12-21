using System;
using UnityEngine;

namespace Gallop
{
    public sealed class CutInCySpringControlTargetData : ScriptableObject
    {
        [Serializable]
        public class TargetData
        {
            public int CharaId;
        }

        public TargetData[] TargetDataArray;
    }
}
