using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dropdown popup sizing for the explorer panel. The template row is created
/// before the dropdown knows its size, so the list is measured a frame later;
/// sizing it immediately left an empty white block.
/// </summary>
internal sealed class RaceDropdownPopup : MonoBehaviour
{
    private Dropdown dropdown;

    private void Awake()
    {
        dropdown = GetComponent<Dropdown>();
        if (dropdown != null)
            dropdown.onValueChanged.AddListener(_ => Resize());
    }

    private void OnEnable() => StartCoroutine(ResizeNextFrame());

    private IEnumerator ResizeNextFrame()
    {
        yield return null;
        Resize();
    }

    private void Resize()
    {
        if (!dropdown || !dropdown.template) return;
        var template = dropdown.template;
        float rows = Mathf.Clamp(dropdown.options.Count, 3, 18);
        template.sizeDelta = new Vector2(template.sizeDelta.x, 40f * rows);
    }
}