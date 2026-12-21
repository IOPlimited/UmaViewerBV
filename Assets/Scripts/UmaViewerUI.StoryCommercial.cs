using System;
using System.Collections.Generic;
using System.Linq;
using Gallop;
using UnityEngine;
using UnityEngine.UI;

public partial class UmaViewerUI
{
    private (int Route, int Voice, int Type, int Value, int TextId, string Name)[] cmDetails;
    private string[] cmReplays;
    private sealed class CommercialChoice
    {
        internal int Route = 1, Voice = 2, Replay = 1;
    }

    private readonly CommercialChoice cmManual = new();

    private readonly Dictionary<string, int> cmInstances = new();

    private string CommercialReplayLabel(string path)
    {
        string code = path.Substring(path.LastIndexOf('_') + 1);
        var entry = Main.AbList[path];
        // The preset number is not a race ID. Keep uncached choices playable
        // without downloading every replay just to populate a dropdown.
        if (!cmInstances.TryGetValue(entry.Url, out int instance))
        {
            if (!UmaAssetManager.SearchAB(Main, entry).All(UmaViewerDownload.IsAssetCached)) return code;
            using var assets = new StoryTimelineResources();
            try { instance = assets.Load<RaceSerializedParam>(path).race_instance_id; }
            catch (System.IO.InvalidDataException error)
            {
                Debug.LogWarning($"CM {code}: {error.Message}");
                return code;
            }
            cmInstances.Add(entry.Url, instance);
        }
        string title = CommercialTitle(instance, false, UmaDatabaseController.Instance.CommercialRaceTitle(instance));
        return string.IsNullOrWhiteSpace(title) ? code : code + " · " + title;
    }

    private string CommercialTitle(int id, bool saddle, string original)
    {
        string translated = Config.Instance.Language == Language.Cn ? LocalizeTables.GetRaceTitle(id, saddle) : null;
        return translated ?? StoryLocalizedTitle((saddle ? "Saddle:" : "Race:") + id, original);
    }

    private bool CommercialAvailable()
    {
        var choice = cmManual;
        return cmReplays?.Length > choice.Replay && storyModelOverride != null &&
            cmDetails.Any(d => d.Route == choice.Route && d.Voice == choice.Voice) && Main.AbList.ContainsKey(StoryCommercial.CutPath(choice.Route));
    }

    private StoryCommercial CreateCommercial(StoryTimelineResources assets)
    {
        var choice = cmManual;
        return new StoryCommercial(assets, storyRetainedReferences, scenarioCards[storyScenarioCard], storyModelOverride,
            choice.Route, choice.Voice, cmReplays[choice.Replay]);
    }

    private Dropdown StoryOption(RectTransform parent, List<GameObject> controls, string name, string label,
        float x, float y, float width, string[] options, int index)
    {
        var caption = GachaSetText(label, parent, 18);
        caption.alignment = TextAnchor.MiddleLeft;
        PlaceGachaSetItem(caption.rectTransform, x, y, width, 38);
        var choice = CreateGachaSetChoice(parent, options);
        choice.name = name;
        PlaceGachaSetItem((RectTransform)choice.transform, x, y + 40, width, 46);
        choice.SetValueWithoutNotify(index);
        controls?.Add(caption.gameObject);
        controls?.Add(choice.gameObject);
        return choice;
    }

    private void AddCommercialOptions(RectTransform parent, float y, List<GameObject> controls)
    {
        cmDetails ??= UmaDatabaseController.Instance.CommercialDetails().ToArray();
        cmReplays ??= StoryRaceCutIn.ReplayPaths(Main).ToArray();
        var replayLabels = cmReplays.Select(CommercialReplayLabel).ToArray();
        var selectedCM = cmManual;
        selectedCM.Replay = Mathf.Clamp(selectedCM.Replay, 0, Mathf.Max(0, cmReplays.Length - 1));
        float width = (parent.rect.width - 16) / 2;
        Dropdown Choice(int cell, string key, string label, string[] options, int index)
        {
            float x = cell % 2 * (width + 16), top = y + cell / 2 * 98;
            float cellWidth = cell == 2 ? width * 2 + 16 : width;
            return StoryOption(parent, controls, "CM " + key, label, x, top, cellWidth, options, index);
        }

        var replay = Choice(2, "Replay", UiLocalization.T("Studio race"),
            replayLabels, selectedCM.Replay);
        replay.onValueChanged.AddListener(i => {
            selectedCM.Replay = i;
            if (cmInstances.TryGetValue(Main.AbList[cmReplays[i]].Url, out int instance))
            {
                var match = cmDetails.FirstOrDefault(d => d.Type == 2 && d.TextId == instance);
                if (match.Route > 0) { selectedCM.Route = match.Route; selectedCM.Voice = match.Voice; }
            }
            RefreshStoryEntryAvailability();
        });
        var route = Choice(0, "Route", UiLocalization.T("Route"), new[] {
            UiLocalization.T("Classic"), UiLocalization.T("Tiara"),
            UiLocalization.T("Dirt"), UiLocalization.T("Sprint / Mile"),
            UiLocalization.T("Senior") }, selectedCM.Route - 1);
        var detail = Choice(1, "Detail", UiLocalization.T("Caption and voice"), Array.Empty<string>(), 0);
        void Details()
        {
            var rows = cmDetails.Where(d => d.Route == selectedCM.Route).ToArray();
            detail.onValueChanged.RemoveAllListeners();
            detail.ClearOptions();
            string Label(int type, int value, int textId, string text) => type switch {
                3 => UiLocalization.T("Crowd support"),
                4 => new[] { "", UiLocalization.T("Front runner"), UiLocalization.T("Pace chaser"),
                    UiLocalization.T("Late surger"), UiLocalization.T("End closer") }[value],
                5 => UiLocalization.T("Dirt highlights"), _ => CommercialTitle(textId, type == 1, text)
            };
            detail.AddOptions(rows.Select(d => $"{d.Voice:D2} · {Label(d.Type, d.Value, d.TextId, d.Name)}").ToList());
            if (rows.Length == 0) return;
            int selected = System.Math.Max(0, Array.FindIndex(rows, d => d.Voice == selectedCM.Voice));
            selectedCM.Voice = rows[selected].Voice;
            detail.SetValueWithoutNotify(selected);
            detail.onValueChanged.AddListener(i => selectedCM.Voice = rows[i].Voice);
        }
        Details();
        replay.onValueChanged.AddListener(_ => {
            route.SetValueWithoutNotify(selectedCM.Route - 1);
            Details();
        });
        route.onValueChanged.AddListener(i => {
            selectedCM.Route = i + 1;
            Details();
            RefreshStoryEntryAvailability();
        });
    }
}
