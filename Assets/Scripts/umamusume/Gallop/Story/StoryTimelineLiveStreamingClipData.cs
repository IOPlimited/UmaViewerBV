using System.Collections.Generic;

namespace Gallop
{
    public sealed class StoryTimelineLiveStreamingClipData : StoryTimelineClipData
    {
        public bool ShowFilter, UseExternalValueAsViewerCount, UseViewerCountAnimation, UseStartValueForViewerCountAnimation;
        public int ViewerCount, StartValueForViewerCountAnimation, SubscriberCountAnimationIndex, ModuleSettingId, AccountId;
        public int CommentPatern, StreamingExcitementLevel, SeedOffset;
        public bool IsClearComment, IsRefreshComment, IsStopComment, UseRandomOrderComment, UseFrameCountAsRandomSeed, UsePriorityCommentIcon;
        public List<string> PriorityCommentList;
        public List<int> PriorityCommentIconIDList;
    }
}
