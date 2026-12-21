using System;
using System.Collections.Generic;
using System.Linq;
using Cute.UI;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView : IDisposable
    {
        private readonly StoryTimelineSession session;
        private readonly StoryTimelineResources resources;
        private readonly GameObject root;
        private readonly Font chineseFont;
        private readonly Font nativeFont;
        private GameObject nameBase;
        private GameObject nextCursor;
        private readonly bool landscape;
        private readonly Dictionary<string, AtlasReference> atlases = new Dictionary<string, AtlasReference>();
        private int nativeTextSize;
        private StoryTimelineTextOutline dialogueOutline;
        private Text label;
        private Text name;
        private string fullText = "";
        private float textAge;
        private float typewriteSpeed;
        private bool typewrite;
        private bool disposed;
        private StoryAdvanceRaycastFilter dialogueInput;

        public Canvas Canvas { get; }
        public string VisibleText => label ? label.text : "";
        public Button FollowingLiveButton { get; private set; }
        private bool followingLiveStarted;
        private readonly Action releaseForFollowingLive;
        public Action PlayPreparedFollowingLive { get; set; }
        public int FollowingLiveSetId { get; private set; }

        public StoryTimelineView(StoryTimelineSession owner, StoryTimelineResources resourceOwner, Transform parent, bool isLandscape,
            bool followEventSequence = true, int trainingCharacterId = 0, Action releaseForFollowingLive = null)
        {
            session = owner;
            this.releaseForFollowingLive = releaseForFollowingLive;
            resources = resourceOwner;
            landscape = isLandscape;
            this.trainingCharacterId = trainingCharacterId;
            nativeFont = Resources.Load<Font>("Fonts/LiveTitle-Dynamic01");
            chineseFont = Resources.Load<Font>("Fonts/NotoSansCJKsc-Bold");
            if (!chineseFont)
                throw new InvalidOperationException("Embedded Chinese UI font is unavailable.");
            root = new GameObject("Story UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.layer = 5;
            root.transform.SetParent(parent, false);
            Canvas = root.GetComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 500;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = landscape ? new Vector2(1920, 1080) : new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = landscape ? 1f : 0f;
            BuildTextFrame();
            PrepareWipes();
            session.PresentationUpdated += UpdateScreenTracks;
            session.Playback.Sample += SampleStreamingKey;
            if (session.Playback.State != StoryPlaybackState.Stopped && session.Playback.State != StoryPlaybackState.Finished)
                SampleStreamingKey(0f);
            session.TextStarted += ShowText;
            session.Playback.CompleteTextRequested += Complete;
            session.Playback.ChoicesAvailable += ShowChoices;
            session.Playback.StreamingChoiceSelected += OnStreamingChoiceSelected;
            session.Playback.BlockEntered += OnBlockEntered;
            session.Playback.Finished += ClearChoices;
            if (followEventSequence && session.Timeline.name.StartsWith("storytimeline_", StringComparison.Ordinal) &&
                int.TryParse(session.Timeline.name.Substring("storytimeline_".Length), out int storyId))
                FollowingLiveSetId = UmaDatabaseController.Instance.ReadEventStoryFollowingLive(storyId);
            if (FollowingLiveSetId > 0)
                session.Playback.Finished += OfferFollowingLive;
        }

        private void OfferFollowingLive()
        {
            if (followingLiveStarted || FollowingLiveButton)
                return;
            if (!session.Playback.TextClip || (session.Playback.TextClip.FeaturesFlag & (1 << 9)) == 0)
            {
                PlayFollowingLive();
                return;
            }
            FollowingLiveButton = CreateButton("Watch Live", UiLocalization.T("Watch Live"), 0f, 105f);
            FollowingLiveButton.onClick.AddListener(PlayFollowingLive);
        }

        private Button CreateButton(string objectName, string labelText, float offset, float height)
        {
            var panel = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
            panel.layer = 5;
            var rect = (RectTransform)panel.transform;
            rect.SetParent(root.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, landscape ? .42f : .37f);
            rect.sizeDelta = new Vector2(820, height);
            rect.anchoredPosition = new Vector2(0, offset);
            panel.GetComponent<Image>().color = new Color(.97f, .97f, .91f, 1f);
            var button = panel.GetComponent<Button>();
            button.targetGraphic = panel.GetComponent<Image>();
            var caption = new GameObject("Label", typeof(RectTransform), typeof(Text));
            caption.layer = 5;
            caption.transform.SetParent(rect, false);
            var text = caption.GetComponent<Text>();
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.sizeDelta = Vector2.zero;
            text.font = chineseFont;
            text.fontSize = 38;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 20;
            text.resizeTextMaxSize = 38;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(.28f, .2f, .1f);
            text.text = labelText;
            text.raycastTarget = false;
            return button;
        }

        private void PlayFollowingLive()
        {
            if (disposed || followingLiveStarted)
                return;
            followingLiveStarted = true;
            if (FollowingLiveButton) FollowingLiveButton.interactable = false;
            try
            {
                if (PlayPreparedFollowingLive != null)
                {
                    PlayPreparedFollowingLive();
                    return;
                }
                UmaViewerBuilder.Instance.LoadStoryLive(FollowingLiveSetId, () => {
                    if (releaseForFollowingLive != null) releaseForFollowingLive();
                    else
                    {
                        Dispose();
                        session.Dispose();
                    }
                });
            }
            catch (Exception error)
            {
                followingLiveStarted = false;
                if (FollowingLiveButton) FollowingLiveButton.interactable = true;
                UmaViewerUI.Instance.ShowMessage(error.Message, UIMessageType.Error);
                Debug.LogException(error);
            }
        }

        public void Advance(float deltaTime)
        {
            if (disposed) return;
            var clock = session.Playback;
            activeMovie?.Advance(clock.Paused);
            if (clock.Paused || clock.State == StoryPlaybackState.Stopped ||
                clock.State == StoryPlaybackState.Finished || clock.State == StoryPlaybackState.WaitingForChoice)
                dialogueInput.CancelPress();
            else if (dialogueInput.RepeatDue(Time.unscaledTimeAsDouble))
                OnDialogueTap();
            if (clock.Paused) return;
            if (session.Playback.State == StoryPlaybackState.Stopped)
            {
                ClearChoices();
                return;
            }
            AdvanceEventTitle(deltaTime);
            AdvanceChoices(deltaTime);
            if (subscriberCounter && subscriberCounter.isActiveAndEnabled)
                subscriberCounter.Advance(deltaTime);
            AdvanceStreamingCommentAnimations(deltaTime);
            AdvanceStreamingStamps(deltaTime);
            foreach (var slot in uiAnimations.Values)
                slot.Action.FlashPlayer.Root.Evaluate(deltaTime);
            if (!label) return;
            // These clips do not start a new line. The previous label must
            // not change their completion state or show an advance cursor.
            if (!clock.TextClip || clock.TextClip.IgnoreTypewrite || clock.TextClip.VoiceOnly)
            {
                nextCursor.SetActive(false);
                return;
            }
            textAge += deltaTime;
            int count = typewrite ? Mathf.FloorToInt(textAge * typewriteSpeed) : fullText.Length;
            if (!session.Playback.TextComplete)
                label.text = VisiblePrefix(fullText, count);
            session.Playback.TextComplete = label.text == fullText;
            UpdateNextCursor();
        }

        private void UpdateNextCursor()
        {
            var clock = session.Playback;
            nextCursor.SetActive(clock.TextComplete && !string.IsNullOrEmpty(fullText) &&
                !clock.AutoPlay && !clock.Block.IsForceAuto && clock.HighSpeedType == StoryHighSpeedType.None &&
                clock.State != StoryPlaybackState.WaitingForChoice);
        }

        private void ShowText(StoryTimelineTextClipData clip)
        {
            if (label)
                label.text = fullText;
            fullText = session.Translation.Text(clip).Replace("\\n", "\n");
            textAge = 0f;
            typewriteSpeed = clip.IsOverrideTypewriteSecond && clip.OverrideTypewriteSecond > 0f
                ? PlainLength(fullText) / clip.OverrideTypewriteSecond : session.Timeline.TypewriteCountPerSecond;
            typewrite = clip.IsTypewriteAnimation && typewriteSpeed > 0f;
            name.text = session.Translation.Name(clip);
            label.font = DialogueFont(fullText);
            fullText = session.Translation.ColorDialogue(clip, fullText);
            name.font = DialogueFont(name.text);
            nameBase.SetActive(!string.IsNullOrWhiteSpace(name.text));
            ApplyDialogueStyle(clip);
            label.horizontalOverflow = session.Translation.NoWrap ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap;
            if (landscape)
            {
                dialogueOutline.SetStyle(clip, fullText, session.Translation);
                nativeTextSize = clip.Size == 1 ? 84 : clip.Size == 2 ? 32 : clip.Size == 3 ? 64 : 40;
                label.lineSpacing = clip.Size == 3 ? .65f : .79992f;
            }
            FitDialogueText();
            label.text = typewrite ? "" : fullText;
            session.Playback.TextComplete = !typewrite || string.IsNullOrEmpty(fullText);
            UpdateNextCursor();
        }

        private void Complete()
        {
            label.text = fullText;
            textAge = typewriteSpeed > 0f ? PlainLength(fullText) / typewriteSpeed : 0f;
            session.Playback.TextComplete = true;
        }

        private void BuildTextFrame()
        {
            string path = landscape ? "textframelandscape" : "textframe";
            var layout = JObject.Parse(Resources.Load<TextAsset>("Story/" + path).text);
            var frame = Build(layout, root.transform);
            dialogueFrame = frame;
            if (landscape)
            {
                var host = Build(JObject.Parse(Resources.Load<TextAsset>("Story/textframelandscapehost").text), root.transform);
                dialogueHost = host;
                host.SetAsFirstSibling();
                frame.anchorMin = Vector2.zero;
                frame.anchorMax = new Vector2(1, 0);
                frame.pivot = new Vector2(.5f, 0);
                frame.anchoredPosition = Vector2.zero;
                frame.sizeDelta = new Vector2(0, 256);
            }
            label = frame.GetComponentsInChildren<Text>(true).Single(text => text.name == "StroryTextLabel");
            label.supportRichText = true;
            nativeTextSize = label.fontSize;
            name = frame.GetComponentsInChildren<Text>(true).Single(text => text.name == "NameLabel");
            if (landscape)
            {
                foreach (var text in new[] { label, name })
                {
                    var outline = text.gameObject.AddComponent<StoryTimelineTextOutline>();
                    outline.effectColor = new Color(.2f, .2f, .2f, 1f);
                    outline.effectDistance = Vector2.one;
                    if (text == label) dialogueOutline = outline;
                }
            }
            nameBase = name.transform.parent.gameObject;
            nextCursor = frame.GetComponentsInChildren<RectTransform>(true)
                .First(rect => rect.name == "NextCursor" && rect.gameObject.activeInHierarchy).gameObject;
            nextCursor.SetActive(false);
            PrepareDialogueStyle();
            var tap = new GameObject("Advance dialogue", typeof(RectTransform), typeof(Image), typeof(Button), typeof(StoryAdvanceRaycastFilter));
            tap.layer = 5;
            var area = (RectTransform)tap.transform;
            area.SetParent(root.transform, false);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            tap.GetComponent<Image>().color = Color.clear;
            dialogueInput = tap.GetComponent<StoryAdvanceRaycastFilter>();
            var tapButton = tap.GetComponent<Button>();
            tapButton.transition = Selectable.Transition.None;
            tapButton.onClick.AddListener(OnDialogueTap);
            foreach (var text in frame.GetComponentsInChildren<Text>(true).Where(text => text.name == "CalcTextWidth"))
                text.gameObject.SetActive(false);
        }

        private void FitDialogueText()
        {
            // Measure the completed line once so glyph size stays fixed during the reveal.
            label.fontSize = nativeTextSize;
            label.text = fullText;
            if (landscape)
            {
                float availableWidth = ((RectTransform)label.transform.parent).rect.width;
                float width = Mathf.Min(label.preferredWidth, availableWidth);
                label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                if (label.preferredWidth > availableWidth)
                    label.horizontalOverflow = HorizontalWrapMode.Wrap;
                label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, label.preferredHeight);
                return;
            }
            var bounds = label.rectTransform.rect.size;
            int minimum = Mathf.RoundToInt(nativeTextSize * .75f);
            while (label.fontSize > minimum && (label.preferredHeight > bounds.y ||
                label.horizontalOverflow == HorizontalWrapMode.Overflow && label.preferredWidth > bounds.x))
                label.fontSize--;
            if (label.horizontalOverflow == HorizontalWrapMode.Overflow && label.preferredWidth > bounds.x)
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private Font DialogueFont(string value)
        {
            if (session.Translation.HasTranslation || !nativeFont || string.IsNullOrEmpty(value))
                return chineseFont;
            return value.All(character => char.IsWhiteSpace(character) || nativeFont.HasCharacter(character))
                ? nativeFont : chineseFont;
        }

        private RectTransform Build(JObject node, Transform parent) =>
            StoryUIBuilder.Build(node, parent, chineseFont, Sprite);

        private Sprite Sprite(string atlas, string sprite)
        {
            if (!atlases.TryGetValue(atlas, out var reference))
            {
                string lower = atlas.ToLowerInvariant();
                reference = resources.Load<AtlasReference>("atlas/" + lower + "/" + lower);
                atlases.Add(atlas, reference);
            }
            return reference.GetSprite(sprite) ?? throw new InvalidOperationException("Native Story sprite is unavailable: " + atlas + "/" + sprite);
        }

        private static Vector2 Vector2Value(JToken value) => new Vector2((float)value["x"], (float)value["y"]);

        private static int PlainLength(string text)
        {
            int length = 0;
            bool tag = false;
            foreach (char character in text)
            {
                if (character == '<') tag = true;
                else if (character == '>') tag = false;
                else if (!tag) length++;
            }
            return length;
        }

        private static string VisiblePrefix(string text, int count)
        {
            int visible = 0;
            var tags = new Stack<string>();
            for (int index = 0; index < text.Length; index++)
            {
                if (text[index] == '<')
                {
                    int end = text.IndexOf('>', index);
                    if (end >= 0)
                    {
                        string tag = text.Substring(index + 1, end - index - 1);
                        if (tag.StartsWith("/", StringComparison.Ordinal))
                        {
                            if (tags.Count > 0 && tags.Peek() == tag.Substring(1))
                                tags.Pop();
                        }
                        else
                        {
                            string name = tag.Split('=')[0];
                            if (name == "b" || name == "i" || name == "color" || name == "size")
                                tags.Push(name);
                        }
                        index = end;
                        continue;
                    }
                }
                if (visible++ >= count)
                    return text.Substring(0, index) + string.Concat(tags.Select(tag => "</" + tag + ">"));
            }
            return text;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            session.TextStarted -= ShowText;
            session.Playback.CompleteTextRequested -= Complete;
            session.Playback.ChoicesAvailable -= ShowChoices;
            session.Playback.StreamingChoiceSelected -= OnStreamingChoiceSelected;
            session.Playback.BlockEntered -= OnBlockEntered;
            session.Playback.Finished -= ClearChoices;
            session.Playback.Finished -= OfferFollowingLive;
            session.PresentationUpdated -= UpdateScreenTracks;
            session.Playback.Sample -= SampleStreamingKey;
            ClearChoices();
            ReleaseEventTitle();
            DisposeScreenTracks();
            UnityEngine.Object.Destroy(root);
        }
    }
}
