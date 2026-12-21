using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineResourceList : ScriptableObject
    {
        public List<StoryTimelineTypes.ResourcePathItem> ResourcePathList;
        public List<StoryTimelineTypes.ResourcePathItem> CueSheetSeNameList;
        public List<StoryTimelineTypes.ResourcePathItem> CueSheetBgmNameList;
        public List<StoryTimelineTypes.ResourcePathItem> CueSheetVoiceNameList;
        public List<StoryTimelineTypes.ResourcePathItem> VoiceCueSheetIdList;
        public bool IsUseHomeMyPageCharaPartVoice;
    }
}
