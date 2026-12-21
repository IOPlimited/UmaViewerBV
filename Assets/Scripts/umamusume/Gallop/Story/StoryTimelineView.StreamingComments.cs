using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private sealed class CommentRow
        {
            public readonly FlashPlayer[] Variants = new FlashPlayer[3];
            public readonly Transform[] Instances = new Transform[3];
            public Transform Current;
            public FlashPlayer Player;
            public Image SimpleImage;
        }

        private const float CommentStep = 103.5f, CommentScrollSeconds = .133f;
        private const int CommentSurfaceSize = 1024;
        private readonly List<CommentRow> commentRows = new List<CommentRow>();
        private readonly Queue<(string text, string name)> userComments = new Queue<(string, string)>();
        private Queue<string> priorityComments = new Queue<string>();
        private Queue<int> priorityIcons = new Queue<int>();
        private LiveStreamingCommentScriptableObject commentTable;
        private List<string> commentList;
        private Camera commentCamera;
        private RawImage commentSurface;
        private RenderTexture commentTexture;
        private Material commentComposite;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest commentRequest;
        private System.Random commentRandom;
        private int commentSeed, commentPattern = 1, commentIndex, nextCommentInterval, lastOrdinaryFrame;
        private int commentUserSeed;
        private bool randomOrder;
        private bool simpleStreaming;
        private int CommentExcitement => simpleStreaming ? session.Timeline.ExcitementLevel : streamingKey.StreamingExcitementLevel;
        private float commentScrollAge = -1f;

        internal static string StreamingCommentPath(StoryTimelineData timeline)
        {
            if (timeline.BlockList[0].LiveStreamingTrack?.EnableLiveStreaming != true) return null;
            var id = timeline.StoryId;
            if (id == null || id.Length != 9) return null;
            var path = $"story/data/{id.Substring(0,2)}/{id.Substring(2,4)}/ast_comment_{id}";
            return UmaViewerMain.Instance.AbList.ContainsKey(path) ? path : null;
        }

        private void OnStreamingChoiceSelected(string text) =>
            EnqueueStreamingComment(text, Config.NormalizeTrainerName(Config.Instance?.TrainerName));

        public void EnqueueStreamingComment(string text, string userName)
        {
            if (!disposed && !string.IsNullOrEmpty(text)) userComments.Enqueue((text, userName));
        }

        private void InitializeStreamingComments(Transform parent)
        {
            var path = StreamingCommentPath(session.Timeline);
            if (path != null) commentTable = resources.Load<LiveStreamingCommentScriptableObject>(path);
            int.TryParse(session.Timeline.StoryId, out commentSeed);
            commentSeed %= 1000;
            commentUserSeed = Mathf.Clamp(Config.Instance?.StoryStreamingViewerIdSuffix ?? 0, 0, 999);
            commentRandom = new System.Random(commentSeed);
            if (simpleStreaming)
            {
                var prefab = resources.Load<GameObject>("story/filtercommon/livestreaming/simplelivestreamingcomment");
                for (int index = 0; index < 5; index++)
                {
                    var instance = UnityEngine.Object.Instantiate(prefab, parent, false);
                    instance.layer = root.layer;
                    var graphic = instance.GetComponent<Image>();
                    graphic.raycastTarget = false;
                    instance.SetActive(false);
                    commentRows.Add(new CommentRow { SimpleImage = graphic });
                }
                return;
            }
            CreateFlashSurface("Story Streaming Comments", 20, -3200f, out commentCamera, out commentSurface,
                out commentTexture, out commentRequest, out commentComposite, new Vector2Int(CommentSurfaceSize, CommentSurfaceSize));
            var rect = commentSurface.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = ((RectTransform)parent).pivot;
            rect.pivot = new Vector2(0f, .125f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(CommentSurfaceSize, CommentSurfaceSize);
            for (int index = 0; index < 5; index++) commentRows.Add(new CommentRow());
        }

        private void ApplyStreamingComments(StoryTimelineLiveStreamingClipData key, int start)
        {
            bool changed = commentPattern != key.CommentPatern;
            if (changed || (randomOrder && !key.UseRandomOrderComment)) commentIndex = 0;
            commentPattern = key.CommentPatern;
            randomOrder = key.UseRandomOrderComment;
            int seed = commentSeed + (randomOrder ? commentUserSeed : 0);
            if (changed || randomOrder) commentRandom = new System.Random(seed +
                (key.UseFrameCountAsRandomSeed ? start % 1000 : randomOrder ? key.SeedOffset : 0));
            commentList = commentTable?.CommentList?.FirstOrDefault(item => item.CommentPattern_ID == commentPattern)?.CommentList;
            nextCommentInterval = BaseCommentInterval(CommentExcitement);
            bool refresh = key.IsRefreshComment || (simpleStreaming && key.ShowFilter && !key.IsClearComment);
            if (key.IsClearComment || refresh)
            {
                for (int index = commentRows.Count - 1; index >= 0; index--)
                {
                    var row = commentRows[index];
                    HideComment(row);
                    if (refresh && index > 0)
                        FillComment(row, index == commentRows.Count - 1 ? "fade" : "loop");
                }
                if (refresh && randomOrder) commentRandom = new System.Random(seed + key.SeedOffset);
            }
            if (key.PriorityCommentList?.Count > 0)
            {
                priorityComments = new Queue<string>(key.PriorityCommentList);
                if (key.UsePriorityCommentIcon) priorityIcons = new Queue<int>(key.PriorityCommentIconIDList ?? Enumerable.Empty<int>());
                ScrollStreamingComment();
            }
        }

        private static int BaseCommentInterval(int excitement) => excitement == 3 ? 5 : excitement == 2 ? 15 : 30;

        private static void HideComment(CommentRow row)
        {
            if (row.SimpleImage) row.SimpleImage.gameObject.SetActive(false);
            if (row.Player == null) return;
            row.Current.gameObject.SetActive(false);
            row.Player = null;
        }

        private void FillComment(CommentRow row, string label)
        {
            if (row.SimpleImage)
            {
                row.SimpleImage.gameObject.SetActive(true);
                return;
            }
            bool user = userComments.Count != 0, priority = !user && priorityComments.Count != 0;
            string text, name = "";
            if (user) (text, name) = userComments.Dequeue();
            else if (priority) text = priorityComments.Dequeue();
            else if (commentList?.Count > 0 && (randomOrder || commentIndex < commentList.Count))
                text = commentList[randomOrder ? commentRandom.Next(commentList.Count) : commentIndex++];
            else return;
            text = text.Replace("\\n", "\n");
            int variant = user ? 2 : text.Contains("\n") ? 1 : 0;
            var player = row.Variants[variant];
            if (player == null)
            {
                var path = "uianimation/flash/filter/storyfilter/pf_fl_filter_stream_comment" + variant.ToString("00");
                var instance = UnityEngine.Object.Instantiate(resources.Load<GameObject>(path), commentCamera.transform, false);
                row.Instances[variant] = instance.transform;
                player = row.Variants[variant] = new FlashPlayer(instance);
                FitFlash(instance, player, commentCamera);
                instance.transform.localScale = Vector3.one * (10f / CommentSurfaceSize);
                player.Root.SetViewportSize(Vector2.zero);
                foreach (var node in player.Root.Objects)
                    if (node.Text != null)
                    {
                        node.Text.SetOutline(new Color32(23, 23, 63, 51), 2f);
                        if (variant == 2) node.Text.Main.color = new Color32(255, 234, 59, 255);
                    }
            }
            row.Player = player;
            row.Current = row.Instances[variant];
            row.Current.gameObject.SetActive(true);
            player.SetText(text, "TXT_txt_stream_comment" + (variant == 1 ? "01" : "00"), true, null);
            if (user) player.SetText(name, "TXT_txt_stream_user_name00", true, null);
            int icon = user ? 0 : priority && priorityIcons.Count != 0 ? priorityIcons.Dequeue() : commentRandom.Next(9);
            var sprite = Sprite("Story", $"utx_ico_account_{(user ? "user" : "npc")}_{icon:00}");
            player.Root.FindObject("PLN_dum_stream_comment_icon" + (user ? "01" : "00"))?.Plane?.SetSprite(sprite);
            player.Root.RootMotion.Play(label);
            player.Root.Evaluate(0f);
        }

        private void ScrollStreamingComment()
        {
            if (commentScrollAge >= 0f) return;
            var last = commentRows[commentRows.Count - 1];
            HideComment(last);
            commentRows.RemoveAt(commentRows.Count - 1);
            FillComment(commentRows[0], "in");
            commentRows[commentRows.Count - 1].Player?.Root.RootMotion.Play("fade");
            commentRows.Insert(0, last);
            commentScrollAge = 0f;
            int excitement = CommentExcitement;
            nextCommentInterval = BaseCommentInterval(excitement) * (1 + commentRandom.Next(-21, 21) / 100);
            if (excitement == 3 && commentRandom.Next(100) < 5) nextCommentInterval += 20;
        }

        private void UpdateStreamingComments(int frame)
        {
            if (session.Playback.Paused) return;
            if (priorityComments.Count != 0 || userComments.Count != 0) ScrollStreamingComment();
            bool ordinary = streamingKey.ShowFilter && !streamingKey.IsStopComment && CommentExcitement != 0 &&
                (simpleStreaming || randomOrder || (commentList != null && commentIndex < commentList.Count)) &&
                frame - lastOrdinaryFrame >= nextCommentInterval;
            if (ordinary)
            {
                ScrollStreamingComment();
                lastOrdinaryFrame = frame;
            }
            if (!streamingKey.ShowFilter) return;
            float progress = commentScrollAge < 0f ? 1f : Mathf.Clamp01(commentScrollAge / CommentScrollSeconds);
            float offset = (1f - progress) * (1f - progress);
            for (int index = 1; index < commentRows.Count; index++)
            {
                if (simpleStreaming)
                {
                    var graphic = commentRows[index].SimpleImage;
                    graphic.rectTransform.anchoredPosition = Vector2.up * ((index - offset) * 71.5f);
                    var color = graphic.color;
                    color.a = index == 1 ? 1f - offset : index == commentRows.Count - 1 ? .5f + .5f * offset : 1f;
                    graphic.color = color;
                    continue;
                }
                var player = commentRows[index].Player;
                if (player == null) continue;
                commentRows[index].Current.localPosition = Vector3.forward * 10f + new Vector3(196f - CommentSurfaceSize * .5f,
                    (index - offset) * CommentStep - CommentSurfaceSize * .375f, 0f) * (10f / CommentSurfaceSize);
                player.Root.Evaluate(0f);
            }
            if (commentCamera) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(commentCamera, commentRequest);
        }

        private void AdvanceStreamingCommentAnimations(float deltaTime)
        {
            if (commentRows.Count == 0) return;
            if (commentScrollAge >= 0f && (commentScrollAge += deltaTime) >= CommentScrollSeconds) commentScrollAge = -1f;
            if (simpleStreaming || !streamingFilter.activeInHierarchy) return;
            foreach (var row in commentRows)
                row.Player?.Root.Evaluate(deltaTime);
        }

        private void ReleaseStreamingComments()
        {
            foreach (var row in commentRows)
                if (row.SimpleImage) UnityEngine.Object.Destroy(row.SimpleImage.gameObject);
            if (commentCamera) UnityEngine.Object.Destroy(commentCamera.gameObject);
            if (commentSurface) UnityEngine.Object.Destroy(commentSurface.gameObject);
            if (commentTexture) { commentTexture.Release(); UnityEngine.Object.Destroy(commentTexture); }
            if (commentComposite) UnityEngine.Object.Destroy(commentComposite);
            commentCamera = null;
            commentSurface = null;
            commentTexture = null;
            commentComposite = null;
            commentScrollAge = -1f;
            streamingKey = null;
            commentTable = null;
            commentList = null;
            commentPattern = 1;
            commentIndex = lastOrdinaryFrame = 0;
            randomOrder = false;
            commentRows.Clear();
            priorityComments.Clear();
            priorityIcons.Clear();
            userComments.Clear();
        }
    }
}
