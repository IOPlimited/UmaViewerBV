using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        internal const string ChoiceFlashPath = StoryChoiceButton.FlashPath;
        private readonly List<StoryChoiceButton> choiceAnimations = new List<StoryChoiceButton>();
        private GameObject choiceOverlay;
        private StoryChoicePresentation choicePresentation;
        private int selectedChoice = -1;
        private StoryChoiceButton plannedButton;
        private float choiceCloseRemaining, choiceWaitTime;

        // Use the same JP priority and asset paths for preloading and display.
        internal static (string Main, string Second, StoryChoiceButton.IconKind Kind) ChoiceIcons(
            StoryTimelineTypes.ChoiceData choice, string itemFormat)
        {
            string Indexed(string path) => UmaViewerMain.Instance.AbList.ContainsKey(path) ? path : null;
            string Petit(int id) => id >= 1000 && id <= 9999 ? Indexed($"chara/chr{id:D4}/petit/petit_chr_{id:D4}_{id * 100 + 1:D6}_0010") : null;
            var portrait = Petit(choice.CharaIconId);
            if (portrait != null) return (portrait, Petit(choice.CharaIconId2), StoryChoiceButton.IconKind.Character);
            if (choice.PropItemId > 0 && itemFormat != null)
            {
                var item = Indexed(string.Format(System.Globalization.CultureInfo.InvariantCulture, itemFormat, choice.PropItemId));
                if (item != null) return (item, null, StoryChoiceButton.IconKind.Item);
            }
            return (choice.DressIconId > 0 ? Indexed($"outgame/dressnoframe/dress_{choice.DressIconId:D6}_0_00_noframe") : null,
                null, StoryChoiceButton.IconKind.Dress);
        }

        private void ShowChoices()
        {
            ClearChoices();
            if (session.Playback.State != StoryPlaybackState.WaitingForChoice) return;
            nextCursor.SetActive(false);
            choiceOverlay = new GameObject("Story choice shade", typeof(RectTransform), typeof(Image));
            choiceOverlay.layer = root.layer;
            var shade = (RectTransform)choiceOverlay.transform;
            shade.SetParent(root.transform, false);
            shade.anchorMin = Vector2.zero; shade.anchorMax = Vector2.one;
            shade.offsetMin = shade.offsetMax = Vector2.zero;
            choiceOverlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, .5f);
            choicePresentation = new StoryChoicePresentation(root.transform, landscape);
            var choices = session.Playback.ActiveChoices;
            var options = session.Playback.TextClip.ChoiceDataList;
            bool paired = options.Any(option => option.CharaIconId2 > 0);
            float height = choices.Count == 6 ? 116f : 120f;
            float pitch = height + (choices.Count == 6 ? 22f : 48f);
            for (int row = 0; row < choices.Count; row++)
            {
                int index = choices[row], soundRow = row;
                StoryChoiceButton button = null;
                button = new StoryChoiceButton(root.transform, "Choice " + index, chineseFont,
                    resources.Load<GameObject>(ChoiceFlashPath), choicePresentation, Sprite, row, choices.Count,
                    () => !session.Playback.PlannedChoice.HasValue && selectedChoice < 0 && !session.Playback.Paused && session.Playback.State == StoryPlaybackState.WaitingForChoice,
                    () => SelectChoice(index, button), () => session.Audio.PlayChoiceSound(false, soundRow), choices.Count == 6);
                var rect = (RectTransform)button.Button.transform;
                rect.anchorMin = rect.anchorMax = landscape ? new Vector2(.5f, .5f) : new Vector2(.5f, 0f);
                button.Position = new Vector2(0f, (landscape ? 0f : 795f) + ((choices.Count - 1) * .5f - row) * pitch);
                var text = session.Playback.TextClip;
                var icons = ChoiceIcons(options[index], session.ChoiceItemFormat);
                Texture2D LoadIcon(string path) => path == null ? null : resources.Load<Texture2D>(path);
                button.Open(session.Translation.Choice(text, index), LoadIcon(icons.Main), LoadIcon(icons.Second), paired, icons.Kind);
                choiceAnimations.Add(button);
                if (session.Playback.PlannedChoice == index) plannedButton = button;
            }
        }

        private void SelectChoice(int index, StoryChoiceButton chosen)
        {
            if (!chosen.Ready || selectedChoice >= 0 || session.Playback.Paused ||
                session.Playback.State != StoryPlaybackState.WaitingForChoice) return;
            selectedChoice = index;
            session.Audio.PlayChoiceSound(true);
            foreach (var button in choiceAnimations) button.Close(button == chosen);
            choiceCloseRemaining = chosen.CloseDuration;
        }

        private void AdvanceChoices(float deltaTime)
        {
            if (choiceAnimations.Count == 0) return;
            if (session.Playback.State != StoryPlaybackState.WaitingForChoice) { ClearChoices(); return; }
            var clock = session.Playback;
            // The native choice clock uses the saved speed, even while the
            // story timeline is holding the last frame for a decision.
            deltaTime *= clock.HighSpeedType == StoryHighSpeedType.HighSpeedX4 ? 8f :
                clock.HighSpeedType == StoryHighSpeedType.Max ? 16f : 1f;
            foreach (var button in choiceAnimations) button.Advance(deltaTime);
            choicePresentation.Render();
            if (selectedChoice < 0)
            {
                if (clock.PlannedChoice is int planned)
                    SelectChoice(planned, plannedButton);
                else if (choiceAnimations.Count == 1 && (clock.AutoPlay || clock.HighSpeedType != StoryHighSpeedType.None))
                {
                    choiceWaitTime += deltaTime;
                    if (choiceWaitTime >= clock.TextClip.SingleChoiceAutoSelectDuration)
                        SelectChoice(clock.ActiveChoices[0], choiceAnimations[0]);
                }
            }
            if (selectedChoice >= 0 && (choiceCloseRemaining -= deltaTime) <= 0f)
            {
                int index = selectedChoice; ClearChoices(); session.Playback.SelectChoice(index);
            }
        }

        private void OnBlockEntered(StoryTimelineTypes.StoryTimelineBlockData block) => ClearChoices();

        private void ClearChoices()
        {
            foreach (var button in choiceAnimations) button.Dispose();
            choicePresentation?.Dispose(); choicePresentation = null;
            choiceAnimations.Clear(); selectedChoice = -1; plannedButton = null; choiceCloseRemaining = choiceWaitTime = 0f;
            if (choiceOverlay)
            {
                choiceOverlay.SetActive(false); Object.Destroy(choiceOverlay); choiceOverlay = null;
            }
        }
    }
}
