using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private GameObject streamingFilter;
        private LiveStreamingFilterSettingScriptableObject streamingSettings;
        private Text streamingCount, streamingName;
        private RawImage streamingIcon;
        private Transform connectionCounter;
        private Transform streamingCommentRoot;
        private LiveStreamingSubscriberCounterModel subscriberCounter;
        private StoryTimelineLiveStreamingClipData streamingKey;

        private void SampleStreamingKey(float elapsed) =>
            ApplyStreamingKey(session.Playback.Block, session.Playback.BlockFrame);

        private void UpdateStreaming()
        {
            if (commentRows.Count != 0) UpdateStreamingComments(session.Playback.FrameCount);
        }

        private void ApplyStreamingKey(StoryTimelineTypes.StoryTimelineBlockData block, int frame)
        {
            var track = block.LiveStreamingTrack;
            if (track?.Enable != true || session.Timeline.BlockList[0].LiveStreamingTrack?.EnableLiveStreaming != true) return;
            var key = StoryTimelineActor.Latest<StoryTimelineLiveStreamingClipData>(track.ClipList, frame);
            if (!key || key == streamingKey) return;
            streamingKey = key;
            if (!streamingFilter)
            {
                var paths = resources.ResourceList.ResourcePathList.Select(item => item.Path).Where(path => path != null).ToList();
                var prefabPath = paths.FirstOrDefault(path => path.StartsWith("story/filtercommon/livestreaming/livestreamingfilter_", StringComparison.OrdinalIgnoreCase));
                if (prefabPath == null) return;
                var setting = paths.FirstOrDefault(path => path.IndexOf("/ast_filter_setting_", StringComparison.OrdinalIgnoreCase) >= 0);
                if (setting != null) streamingSettings = resources.Load<LiveStreamingFilterSettingScriptableObject>(setting);
                streamingFilter = UnityEngine.Object.Instantiate(resources.Load<GameObject>(prefabPath), root.transform, false);
                UiFont.ApplyToChildren(streamingFilter.transform);
                var canvas = streamingFilter.GetComponent<Canvas>();
                if (canvas) { canvas.overrideSorting = true; canvas.sortingOrder = 20; }
                var children = streamingFilter.GetComponentsInChildren<Transform>(true);
                foreach (var child in children) child.gameObject.layer = root.layer;
                connectionCounter = children.FirstOrDefault(node => node.name == "PartsLiveStreamingConnectionCounter");
                subscriberCounter = streamingFilter.GetComponentInChildren<LiveStreamingSubscriberCounterModel>(true);
                streamingCount = connectionCounter ? connectionCounter.GetComponentInChildren<Text>(true) : null;
                streamingName = children.FirstOrDefault(node => node.name == "AccountNameText")?.GetComponent<Text>();
                streamingIcon = children.FirstOrDefault(node => node.name == "AccountIconRawImage")?.GetComponent<RawImage>();
                simpleStreaming = prefabPath.EndsWith("_002", StringComparison.Ordinal);
                if (!landscape && !simpleStreaming)
                    streamingFilter.GetComponent<TimelineLiveStreamingController>().ApplyPortraitLayout();
                streamingCommentRoot = children.First(node => node.name == "CommentRoot");
                foreach (var graphic in streamingFilter.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            }
            if (commentRows.Count == 0 && streamingCommentRoot)
                InitializeStreamingComments(streamingCommentRoot);
            streamingFilter.SetActive(key.ShowFilter);
            if (!stampCamera && key.ShowFilter) InitializeStreamingStamps();
            if (stampCamera) SelectStreamingStamps(key.ShowFilter, CommentExcitement);
            if (commentRows.Count != 0) ApplyStreamingComments(key, session.Playback.FrameCount - frame + key.StartFrame);
            int moduleId = simpleStreaming ? session.Timeline.ModuleSettingId : key.ModuleSettingId;
            int accountId = simpleStreaming ? session.Timeline.AccountId : key.AccountId;
            var module = streamingSettings?._moduleSettingDataList?.FirstOrDefault(item => item.Id == moduleId);
            var account = streamingSettings?._accountSettingDataList?.FirstOrDefault(item => item.Id == accountId);
            if (connectionCounter) connectionCounter.gameObject.SetActive(module?.ViewerCountType == 1);
            int count = key.UseExternalValueAsViewerCount ? session.ExternalIntValue : key.ViewerCount;
            if (subscriberCounter)
            {
                subscriberCounter.SetVisible(module?.ViewerCountType == 2);
                if (module?.ViewerCountType == 2)
                    subscriberCounter.Apply(key, count, (block.BlockLength - key.StartFrame) * (float)StoryTimelinePlayback.FrameDuration);
            }
            if (streamingName)
            {
                streamingName.gameObject.SetActive(module?.AccountType == 1 && account != null);
                streamingName.font = nativeFont;
                streamingName.text = account?.Name ?? string.Empty;
            }
            if (streamingIcon)
            {
                streamingIcon.gameObject.SetActive(module?.AccountType == 1 && account?.Icon);
                streamingIcon.texture = account?.Icon;
            }
            if (streamingCount && module?.ViewerCountType == 1)
            {
                streamingCount.font = nativeFont;
                streamingCount.text = count < 10000 ? count.ToString("N0", CultureInfo.InvariantCulture)
                    : (count / 10000f).ToString("0.#", CultureInfo.InvariantCulture) + "万";
            }
        }
    }
}
