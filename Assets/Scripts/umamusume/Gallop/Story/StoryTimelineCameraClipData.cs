using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCameraClipData : StoryTimelineClipData
    {
        public int PresetType;
        public StoryTimelineTypes.SimpleCameraAnimation SelectCameraAnimation;
        public StoryTimelineTypes.AnimationClipCameraAnimation CustomCameraAnimation;
        public StoryTimelineTypes.ManualCameraControl ManualCameraParameter;
        public StoryTimelineTypes.MotionCameraControl MotionCameraParameter;
        public StoryTimelineTypes.PresetCameraControl PresetCameraParameter;
        public bool IsCustumNearFar;
        public float NearPlane;
        public float FarPlane;
        public int AspectCorrectionType;
        public Vector3 VerticalBgAspectOffset;
        public Vector3 VerticalOffsetPosition;
        public Vector3 VerticalOffsetRotation;
        public Vector3 HorizontalBgAspectOffset;
        public Vector3 HorizontalOffsetPosition;
        public Vector3 HorizontalOffsetRotation;
        public bool CharaScaleEnabled;
        public bool CharaPosYEnabled;
        public string BasePosition;
        public bool IsUseNewEvaluate;
        public bool IsAddWaitingTime;
    }
}
