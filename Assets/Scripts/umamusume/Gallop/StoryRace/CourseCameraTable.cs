using System;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed class CourseCameraTable : MonoBehaviour
    {
        [Serializable] public class Key
        {
            public float _startDistance;
            public int _runningDirection;
            public bool _rachiHide;
            public int[] _rachiHideNo;
        }
        [Serializable] public class Flip
        {
            public float _startDistance;
            public bool _isRunningDirectionFlip;
        }
        [Serializable] public class Special
        {
            public int[] RaceInstanceIdArray;
            public Key[] CameraParamsOriginal, CameraParamsHalfGateOriginal;
        }
        public Key[] cameraParams;
        public Flip[] flipParams;
        public Special CameraParamsByRaceInstanceId1, CameraParamsByRaceInstanceId2,
            CameraParamsByRaceInstanceId3, CameraParamsByRaceInstanceId4;

        // RaceCourseCameraEvent.CameraParam reads cameraParamsMerged. Its GI and
        // half-gate getters are separate. MergeCameraParam selects the half-gate
        // variant of the matching race-instance override only.
        internal Key[] Merge(int instance, bool half)
        {
            var special = new[] { CameraParamsByRaceInstanceId1, CameraParamsByRaceInstanceId2,
                CameraParamsByRaceInstanceId3, CameraParamsByRaceInstanceId4 }
                .FirstOrDefault(s => s?.RaceInstanceIdArray?.Contains(instance) == true);
            var replace = half ? special?.CameraParamsHalfGateOriginal : special?.CameraParamsOriginal;
            return cameraParams.Concat(replace ?? Array.Empty<Key>()).GroupBy(k => k._startDistance)
                .Select(g => g.Last()).OrderByDescending(k => k._startDistance).ToArray();
        }

        // UpdateIndex clamps to index zero before the first distance key.
        internal bool FlipAt(float remaining) => flipParams?.Length > 0 &&
            (flipParams.LastOrDefault(k => k._startDistance >= remaining) ?? flipParams[0])._isRunningDirectionFlip;
    }
}
