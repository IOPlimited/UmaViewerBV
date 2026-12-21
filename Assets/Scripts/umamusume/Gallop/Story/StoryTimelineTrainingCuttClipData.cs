using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineTrainingCuttClipData : StoryTimelineClipData
    {
        public List<StoryTimelineTypes.SerializableContext> CutInContextList;
        public int DelayFrame;
        public bool IsPrologueCutt;
        public bool IsStoryLandScapeCutt;
        public bool IsIgnoreAdjustFov;
        public int PlayCuttType;
        public bool IsSyncTimeOnNextBlock;

        internal string OrdinaryCutPath()
        {
            var context = CutInContextList?.FirstOrDefault();
            if (context == null || PlayCuttType != 0 || IsPrologueCutt || IsStoryLandScapeCutt ||
                context.IsPrologueCutt || context.IsStoryLandScapeCutt) return null;
            string suffix = context.ResultType == 2 ? "suc01" : context.ResultType == 1 ? "bad01" : null;
            if (suffix == null) return null;
            string name = $"training_{context.CommandId:D5}_{context.SubId:D3}_{context.CharaNum:D2}";
            return $"cutt/cutin/training/{name}/{name}_{suffix}_{context.CuttIndex:D3}";
        }

    }
}
