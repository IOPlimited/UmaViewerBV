using System;
using UnityEngine;

namespace Gallop
{
    public sealed class SingleModeScenarioLegendReputationPosterCaptureParam : ScriptableObject
    {
        [Serializable] public class GoalCaptureCameraInfo
        {
            public int CameraId, PersonalityType, OffsetFrame;
        }

        [Serializable] public class FixedRunMotionTimeInfo
        {
            public int CameraId, PersonalityType, RunningType;
            public float AnimationTime;
        }

        public GoalCaptureCameraInfo[] GoalCaptureCameraInfoArray;
        public FixedRunMotionTimeInfo[] FixedRunMotionTimeInfoArray;
    }
}
