using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineWipeClipData : StoryTimelineClipData
    {
        public int Type;
        public bool IsVertical;
        public int WipeId;
        public int SubId;
        public int OffsetLength;
        public int verticalExtendWipeFrame;
        public string MotionName;
        public string SeName;
        public string SheetName;
        public bool PlaySe;
        public bool UseSpine;
        public int SpineCharaId;
        public string MiniModelMotionName;
        public int MiniModelMotionStart;
        public int MiniModelMotionEnd;
        public bool IsTrainingOverride;
        public bool UseEmotion;
        public string EmotionLabel;
        public string EmotionLabelStart;
        public string EmotionLabelEnd;
        public string EmotionIcon;
        public string EmotionIconStart;
        public string EmotionIconEnd;
        public int HeadId;
        public int DressId;
        public bool IsPlayMotionSe;
        public string Position;
        public float OffsetX;
        public float OffsetY;
        public float EdgeWidth;
        public float Radius;
        public float StopTime;
        public float RestartTime;
        public bool IsAdjustForHighAspectRatio;
        public bool AutoStopSe;
        public bool IsOverrideSortingOrder;
        public int SortingOrder;
    }
}
