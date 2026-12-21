using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineData : ScriptableObject
    {
        public string StoryId;
        public string Title;
        public int Length;
        public int TypewriteCountPerSecond;
        public List<StoryTimelineTypes.StoryTimelineBlockData> BlockList;
        public int CharacterCount;
        public StoryTimelineTypes.StoryStillTimelineSettings StillSettings;
        public int SceneType;
        public bool IsEnableAABBCull;
        public Vector3 AABBCenterPos;
        public Vector3 AABBSize;
        public bool IsLegacyFittingMode;
        public bool Use3DBg;
        public bool UseMayaCamera;
        public bool IsAutoCorrectNearFar;
        public int Revision;
        public int ModuleSettingId;
        public int AccountId;
        public int ExcitementLevel;
        [SerializeField] public UnityEngine.Object _timelineController;
        public int MultiCameraCount;
    }
}
