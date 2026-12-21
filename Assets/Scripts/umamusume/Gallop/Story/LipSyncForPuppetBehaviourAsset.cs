using UnityEngine;

namespace Gallop.Model.Component
{
    public sealed class LipSyncForPuppetBehaviourAsset : ScriptableObject
    {
        public int _easingType;
        public float[] _maxVowelWeightArray;
        public Vector2Int _closeWaitFrameBeginEnd, _openingWaitFrameBeginEnd, _openWaitFrameBeginEnd, _closingWaitFrameBeginEnd;
    }
}
