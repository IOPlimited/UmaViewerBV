using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Character roster dialog for the race explorer, built from the same prefab and
/// click flow the Live screen uses (LiveCharacterSelect: number, name, portrait,
/// and SelectChara handing the pick back to the owner). Reusing that widget keeps
/// the behaviour identical to the existing character picker instead of inventing
/// a new one.
/// </summary>
internal sealed class RaceCharacterPicker : MonoBehaviour
{
    private ScrollRect list;
    private GameObject panel;
    private List<LiveCharacterSelect> rows = new List<LiveCharacterSelect>();
    private System.Action<CharaEntry> onPick;

    internal void Build(RectTransform parent, GameObject rowPrefab, System.Action<CharaEntry> pick)
    {
        onPick = pick;

        panel = new GameObject("RaceCharacterPanel", typeof(RectTransform), typeof(Image));
        var panelRect = (RectTransform)panel.transform;
        panelRect.SetParent(parent, false);
        panelRect.anchorMin = new Vector2(0.02f, 0.12f);
        panelRect.anchorMax = new Vector2(0.40f, 0.86f);
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.97f);

        var title = MakeText(panelRect, "角色", 20, TextAnchor.MiddleLeft);
        var titleRect = (RectTransform)title.transform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.offsetMin = new Vector2(12f, -36f);
        titleRect.offsetMax = new Vector2(-12f, 0f);

        var close = new GameObject("Close", typeof(RectTransform), typeof(Image), typeof(Button));
        var closeRect = (RectTransform)close.transform;
        closeRect.SetParent(panelRect, false);
        closeRect.anchorMin = new Vector2(1f, 1f);
        closeRect.anchorMax = new Vector2(1f, 1f);
        closeRect.pivot = new Vector2(1f, 1f);
        closeRect.sizeDelta = new Vector2(32f, 32f);
        closeRect.anchoredPosition = new Vector2(-6f, -4f);
        close.GetComponent<Image>().color = new Color(0.85f, 0.32f, 0.30f, 1f);
        close.GetComponent<Button>().onClick.AddListener(Hide);

        // Scrolling list: the roster is longer than the dialog, and without this
        // the rows simply overflowed past the panel bottom.
        var scrollObject = new GameObject("List", typeof(RectTransform), typeof(ScrollRect));
        var scrollRect = (RectTransform)scrollObject.transform;
        scrollRect.SetParent(panelRect, false);
        scrollRect.anchorMin = Vector2.zero;
        scrollRect.anchorMax = Vector2.one;
        scrollRect.offsetMin = new Vector2(8f, 8f);
        scrollRect.offsetMax = new Vector2(-8f, -40f);

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        var viewportRect = (RectTransform)viewport.transform;
        viewportRect.SetParent(scrollRect, false);
        viewportRect.anchorMin = Vector2.zero;
        viewportRect.anchorMax = Vector2.one;
        viewportRect.offsetMin = Vector2.zero;
        viewportRect.offsetMax = new Vector2(-16f, 0f);
        viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);

        var contentObject = new GameObject("Content", typeof(RectTransform));
        var contentRect = (RectTransform)contentObject.transform;
        contentRect.SetParent(viewportRect, false);
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);

        var layout = contentObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.padding = new RectOffset(2, 2, 2, 2);
        layout.childControlHeight = false;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        var fitter = contentObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        list = scrollObject.GetComponent<ScrollRect>();
        list.viewport = viewportRect;
        list.content = contentRect;
        list.horizontal = false;
        list.vertical = true;
        list.scrollSensitivity = 28f;

        BuildRows(rowPrefab);
        panel.SetActive(false);
    }

    private void BuildRows(GameObject rowPrefab)
    {
        if (rowPrefab == null) return;

        var chars = UmaViewerMain.Instance.Characters
            .Where(x => x != null && !x.IsMob)
            .OrderBy(x => x.Id)
            .ToList();

        foreach (var chara in chars)
        {
            var entry = chara;
            var row = Instantiate(rowPrefab, list.content).GetComponent<LiveCharacterSelect>();
            if (row == null) continue;

            row.gameObject.SetActive(true);
            var rect = (RectTransform)row.transform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(0f, 48f);

            // Same fields the Live list shows: slot number, name, portrait.
            if (row.IndexText) row.IndexText.text = entry.Id.ToString();
            if (row.CharaImage)
            {
                row.CharaImage.sprite = entry.Icon;
                row.CharaImage.enabled = entry.Icon != null;
            }
            var label = row.GetComponentInChildren<Text>();
            if (label) label.text = $"{entry.Id} {entry.GetName()}";

            var button = row.GetComponent<Button>();
            if (button != null)
            {
                button.onClick = new Button.ButtonClickedEvent();
                button.onClick.AddListener(() =>
                {
                    onPick?.Invoke(entry);
                    Hide();
                });
            }
            rows.Add(row);
        }
    }

    internal void Toggle()
    {
        if (panel == null) return;
        list.verticalNormalizedPosition = 1f;
        panel.SetActive(!panel.activeSelf);
        if (panel.activeSelf) panel.transform.SetAsLastSibling();
    }

    internal void Hide()
    {
        if (panel) panel.SetActive(false);
    }

    private Text MakeText(RectTransform parent, string value, int size, TextAnchor anchor)
    {
        var text = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = UiFont.Get();
        text.fontSize = size;
        text.text = value;
        text.color = new Color(0.16f, 0.16f, 0.16f, 1f);
        text.alignment = anchor;
        return text;
    }
}