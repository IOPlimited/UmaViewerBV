using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private readonly int trainingCharacterId;
        private RawImage dialogueCursor;
        private Texture defaultDialogueCursor, traineeDialogueCursor;
        internal static string DialogueCursorPath(int character) =>
            "story/messagewindow/utx_ico_messagewindow_arrow_" + character.ToString("D2");
        private readonly Dictionary<Image, (string Column, Color Default)> dialogueColors =
            new Dictionary<Image, (string, Color)>();
        private readonly Dictionary<string, GameObject> dialogueMouths = new Dictionary<string, GameObject>();

        internal static bool HasDialogueCursor(string path) =>
            UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry) && UmaViewerDownload.IsAssetCached(entry);

        private void PrepareDialogueStyle()
        {
            // JP SingleMode selects TextFrame.CursorType.Big and switches the original texture.
            if (!landscape && trainingCharacterId > 0)
            {
                defaultDialogueCursor = resources.Load<Texture2D>(DialogueCursorPath(1));
                string traineePath = DialogueCursorPath(trainingCharacterId);
                traineeDialogueCursor = HasDialogueCursor(traineePath)
                    ? resources.Load<Texture2D>(traineePath) : defaultDialogueCursor;
                nextCursor.SetActive(false);
                nextCursor = dialogueFrame.GetComponentsInChildren<RectTransform>(true)
                    .Single(rect => rect.name == "BigCursor").gameObject;
                dialogueCursor = nextCursor.GetComponentInChildren<RawImage>(true);
                dialogueCursor.enabled = true;
                dialogueCursor.texture = defaultDialogueCursor;
            }
            // JP TextFrame's serialized PartsSingleModeCharaColorImage bindings.
            foreach (var image in dialogueFrame.GetComponentsInChildren<Image>(true))
            {
                string column = image.name == "WindowBaseLine" ? "ui_speech_color_1" :
                    image.name == "NameBaseFront" ? "ui_nameplate_color_1" :
                    image.name == "NameBaseBack" ? "ui_nameplate_color_2" :
                    image.name == "CharaPositionCLine" || image.name == "CharaPositionRLine" ||
                    image.name == "CharaPositionLineL" ? "ui_speech_color_2" : null;
                if (column != null) dialogueColors.Add(image, (column, image.color));
                if (image.name == "CharaPositionC" || image.name == "CharaPositionL" || image.name == "CharaPositionR")
                    dialogueMouths.Add(image.name.Substring("CharaPosition".Length), image.gameObject);
            }
        }

        private void ApplyDialogueStyle(StoryTimelineTextClipData clip)
        {
            // JP InitTextController only uses the trainee's palette for that trainee's lines.
            var data = trainingCharacterId > 0 && clip.CharaId == trainingCharacterId
                ? UmaDatabaseController.Instance.CharaData.FirstOrDefault(row => Convert.ToInt32(row["id"]) == trainingCharacterId)
                : null;
            foreach (var pair in dialogueColors)
            {
                Color color = pair.Value.Default;
                if (data != null && ColorUtility.TryParseHtmlString("#" + data[pair.Value.Column], out var theme))
                    color = theme;
                pair.Key.color = color;
            }
            if (dialogueCursor)
                dialogueCursor.texture = data != null ? traineeDialogueCursor : defaultDialogueCursor;
            string position = null;
            if (!landscape && (clip.FeaturesFlag & (1 << 1)) == 0)
            {
                if (session.IsHomeTalk)
                {
                    var speaker = session.Actors.FirstOrDefault(actor => actor.GroupIndex == clip.CharaId);
                    if (speaker != null)
                    {
                        // Use the assigned station, independent of the current animation offset.
                        float x = session.Scene.Camera.transform.InverseTransformPoint(speaker.TimelineParent.parent.position).x;
                        position = Mathf.Abs(x) < .1f ? "C" : x < 0 ? "L" : "R";
                    }
                }
                else if ((clip.FeaturesFlag & (1 << 4)) != 0) position = "LC";
                else if ((clip.FeaturesFlag & (1 << 5)) != 0) position = "RC";
                else
                {
                    var actor = session.Actors.FirstOrDefault(value => value.CharacterId == clip.CharaId &&
                        value.Model.gameObject.activeInHierarchy);
                    if (actor != null) position = actor.TimelineParent.parent.name.Substring("Chara".Length);
                }
            }
            string mouth = position == "C" ? "C" :
                position == "L" || position == "LC" || position == "EL1" || position == "EL2" ? "L" :
                position == "R" || position == "RC" || position == "ER1" || position == "ER2" || position == "ER3" ? "R" : null;
            foreach (var pair in dialogueMouths) pair.Value.SetActive(pair.Key == mouth);
        }
    }
}
