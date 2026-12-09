using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Grid of exclusive choices, matching the game's own selection screens (venue
/// picker, weather/ground picker) instead of a dropdown. The game shows every
/// option at once so the player can compare them; a dropdown hides the list and
/// makes the choice feel like tuning rather than picking a scenario.
/// </summary>
internal sealed class RaceChoiceGrid : MonoBehaviour
{
    private readonly List<Button> buttons = new List<Button>();
    private readonly List<Image> backgrounds = new List<Image>();
    private readonly List<Text> labels = new List<Text>();
    private Func<string, string> decorate;

    internal int Value { get; private set; }
    internal event Action<int> Changed;

    private static readonly Color Idle = new Color(1f, 1f, 1f, 0.92f);
    private static readonly Color Selected = new Color(0.42f, 0.78f, 0.45f, 1f);
    private static readonly Color Ink = new Color(0.16f, 0.16f, 0.16f, 1f);

    private int columns = 4;
    private float rowHeight = 40f;
    private Font font;
    private int fontSize = 18;

    /// <summary>
    /// Builds the grid under this object. Columns fixes the row width so long
    /// option lists (17 venues) wrap instead of growing sideways.
    /// </summary>
    internal void Configure(int columnCount, float height, Font uiFont, int size)
    {
        columns = Mathf.Max(1, columnCount);
        rowHeight = height;
        font = uiFont;
        fontSize = size;

        var layout = gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(160f, rowHeight);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = columns;
        layout.spacing = new Vector2(8f, 8f);
        layout.padding = new RectOffset(4, 4, 4, 4);
        layout.childAlignment = TextAnchor.UpperLeft;
        FitCells();
    }

    /// <summary>
    /// GridLayoutGroup cannot stretch cells to the container, so the cell width is
    /// derived from this rect's width whenever it changes. A zero width here is
    /// what made the whole grid render as nothing.
    /// </summary>
    private void FitCells()
    {
        var layout = GetComponent<GridLayoutGroup>();
        var rect = (RectTransform)transform;
        if (!layout || rect == null) return;

        float available = rect.rect.width - layout.padding.left - layout.padding.right
            - layout.spacing.x * (columns - 1);
        if (available <= 0f) return;

        layout.cellSize = new Vector2(available / columns, layout.cellSize.y);
    }

    private void OnRectTransformDimensionsChange() => FitCells();

    internal void SetOptions(IList<string> options, int selected = 0, Func<string, string> labelOverride = null)
    {
        foreach (var button in buttons)
            if (button) Destroy(button.gameObject);
        buttons.Clear();
        backgrounds.Clear();
        labels.Clear();
        decorate = labelOverride;

        if (options == null) return;

        for (int i = 0; i < options.Count; i++)
        {
            int index = i;
            var cell = new GameObject($"Option{i}", typeof(RectTransform), typeof(Image), typeof(Button));
            cell.transform.SetParent(transform, false);

            var rect = (RectTransform)cell.transform;
            var image = cell.GetComponent<Image>();
            image.color = Idle;

            var button = cell.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => SetValue(index, true));

            var text = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(cell.transform, false);
            text.font = font;
            text.fontSize = fontSize;
            text.color = Ink;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            var textRect = (RectTransform)text.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(6f, 2f);
            textRect.offsetMax = new Vector2(-6f, -2f);
            text.text = decorate != null ? decorate(options[i]) : options[i];

            buttons.Add(button);
            backgrounds.Add(image);
            labels.Add(text);
        }

        Value = Mathf.Clamp(selected, 0, Mathf.Max(0, options.Count - 1));
        Repaint();
    }

    internal void SetValue(int index, bool notify)
    {
        if (index < 0 || index >= buttons.Count) return;
        if (index == Value) return;
        Value = index;
        Repaint();
        if (notify) Changed?.Invoke(Value);
    }

    private void Repaint()
    {
        for (int i = 0; i < backgrounds.Count; i++)
        {
            if (!backgrounds[i]) continue;
            backgrounds[i].color = i == Value ? Selected : Idle;
            if (labels[i]) labels[i].fontStyle = i == Value ? FontStyle.Bold : FontStyle.Normal;
        }
    }
}