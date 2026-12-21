using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class SliderControl : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public bool is_Touched;
    public bool is_Outed;
    public Button PauseButton;
    public bool IsUserPaused { get; private set; }
    public bool IsDragging { get; private set; }
    public System.Action PauseRequested { get; set; }

    internal static Canvas CreateBar(string title, int order, out RectTransform bar)
    {
        var controls = new GameObject(title + " controls", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = controls.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = controls.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(800f, 600f);
        scaler.matchWidthOrHeight = .5f;
        bar = new GameObject(title + " playback controls", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        bar.SetParent(controls.transform, false);
        bar.anchorMin = Vector2.zero;
        bar.anchorMax = new Vector2(1f, 0f);
        bar.pivot = new Vector2(.5f, 0f);
        bar.sizeDelta = new Vector2(0f, 25f);
        bar.GetComponent<Image>().color = Color.clear;
        return canvas;
    }

    public static Slider CreateProgressBar(Transform parent)
    {
        return Instantiate(Resources.Load<GameObject>("Prefabs/PlaybackProgress"), parent, false).GetComponent<Slider>();
    }

    public void SetPaused(bool paused)
    {
        IsUserPaused = paused;
    }

    private void Awake()
    {
        // Space owns playback state; pointer events only seek.
        if(PauseButton!=null)PauseButton.gameObject.SetActive(false);
    }

    public void TogglePause()
    {
        if (PauseRequested != null)
        {
            PauseRequested();
            return;
        }
        var director=Gallop.Live.Director.instance;
        if(director==null||!director._isLiveSetup||director.IsOfflineRendering)return;
        if(director.IsPlaybackPaused)
        {
            director.SetPlaybackPaused(false);
            IsUserPaused=false;
        }
        else IsUserPaused=!IsUserPaused;
        is_Touched=IsUserPaused;
        is_Outed=!IsUserPaused;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        IsDragging = true;
        is_Outed=false;
        is_Touched=true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        IsDragging = false;
        if(!is_Touched)return;
        is_Touched=IsUserPaused;
        is_Outed=true;
    }
}

// Shared by the CutIn preview and Story players. Each player owns its clock.
internal sealed class CutInPlaybackBar
{
    private readonly Canvas canvas;
    internal readonly RectTransform Bar;
    internal readonly Slider Progress;
    internal readonly SliderControl Control;
    private readonly Text seconds;
    internal bool Held => Control.IsUserPaused || Control.IsDragging;

    internal CutInPlaybackBar(string title, int order, UnityEngine.Events.UnityAction<float> seek,
        System.Action<bool> pause = null)
    {
        canvas = SliderControl.CreateBar(title, order, out Bar);
        Progress = SliderControl.CreateProgressBar(Bar);
        Control = Progress.GetComponent<SliderControl>();
        Control.PauseRequested = () =>
        {
            Control.SetPaused(!Control.IsUserPaused);
            pause?.Invoke(Held);
        };
        var button = Control.PauseButton;
#if UNITY_ANDROID && !UNITY_EDITOR
        button.gameObject.SetActive(true);
#else
        Bar.anchoredPosition = Vector2.down * Bar.rect.height;
#endif
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(Control.TogglePause);
        seconds = LiveViewerUI.CreateProgressSeconds(Bar);
        Progress.onValueChanged.AddListener(seek);
    }

    internal void HideTimeline()
    {
        var button = Control.PauseButton.transform;
        button.SetParent(Bar, false);
        ((RectTransform)button).anchoredPosition = new Vector2(90f, 0f);
        Progress.gameObject.SetActive(false);
        seconds.text = "";
    }

    internal void SetTime(float current, float total)
    {
        seconds.text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0:F1}s / {1:F1}s", Mathf.Floor(current * 10f) / 10f, Mathf.Floor(total * 10f) / 10f);
    }

    internal void Refresh(float current, float total, PlaybackSettings settings, bool pending = false)
    {
        if (total > 0f && Progress.gameObject.activeSelf)
        {
            if (!Control.IsDragging && !pending) Progress.SetValueWithoutNotify(current / total);
            else current = Progress.value * total;
            SetTime(current, total);
        }
#if !UNITY_ANDROID || UNITY_EDITOR
        if (!Held) settings?.Collapse();
        Bar.anchoredPosition = new Vector2(0f, Held ? 0f : -Bar.rect.height);
#endif
    }

    internal void Close()
    {
        canvas.gameObject.SetActive(false);
        Object.Destroy(canvas.gameObject);
    }
}

// PlaybackSettings.prefab contains LiveScene's Setting_Btns and its sibling
// Panel under one root. Live itself keeps the scene instances and bindings.
internal sealed class PlaybackSettings
{
    private readonly GameObject panel;
    private readonly Button close;
    private readonly Toggle camera;
    private readonly Toggle subtitles;
    private readonly GameObject reset;

    internal PlaybackSettings(RectTransform bar, UnityEngine.Events.UnityAction<bool> setSubtitles,
        UnityEngine.Events.UnityAction<bool> setCamera, UnityEngine.Events.UnityAction resetCamera,
        bool subtitlesEnabled = true)
    {
        var buttons = bar.Find("Setting_Btns");
        if (buttons)
            panel = bar.root.Find("Panel").gameObject;
        else
        {
            buttons = Object.Instantiate(Resources.Load<GameObject>("Prefabs/PlaybackSettings"), bar, false).transform;
            panel = buttons.Find("Panel").gameObject;
        }
        close = buttons.Find("Close").GetComponent<Button>();
        var group = (RectTransform)panel.transform.Find("Setting");
        camera = BindToggle("FreeCamera", "Free Camera", false, setCamera);
        if (setSubtitles != null)
            subtitles = BindToggle("Lyrics", "Subtitles", subtitlesEnabled, setSubtitles);
        else
            group.Find("Lyrics").gameObject.SetActive(false);
        reset = new GameObject("Reset", typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)reset.transform;
        rect.SetParent(group, false);
        rect.sizeDelta = new Vector2(64f, 22f);
        reset.GetComponent<Image>().color = new Color(.15f, .15f, .15f, .9f);
        reset.GetComponent<Button>().onClick.AddListener(resetCamera);
        var text = LiveViewerUI.CreateProgressText("Label", rect, camera.GetComponentInChildren<Text>(true).font);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        text.text = UiLocalization.T("Reset");
        reset.SetActive(false);
        // Arrow keys move the observer even after a click on the settings menu.
        foreach (var control in buttons.GetComponentsInChildren<Selectable>(true))
            control.navigation = new Navigation { mode = Navigation.Mode.None };
        if (!panel.transform.IsChildOf(buttons))
            foreach (var control in panel.GetComponentsInChildren<Selectable>(true))
                control.navigation = new Navigation { mode = Navigation.Mode.None };

        Toggle BindToggle(string name, string label, bool value, UnityEngine.Events.UnityAction<bool> onChanged)
        {
            var toggle = group.Find(name).GetComponent<Toggle>();
            // Replace the old scene callbacks to the unused camera and lyrics object.
            toggle.onValueChanged = new Toggle.ToggleEvent();
            toggle.SetIsOnWithoutNotify(value);
            toggle.onValueChanged.AddListener(onChanged);
            var caption = toggle.GetComponentInChildren<Text>(true);
            if (Config.Instance.Language == Language.Cn) caption.font = HachimiGachaResources.Font;
            caption.text = UiLocalization.T(label);
            return toggle;
        }
    }

    internal bool ContainsPointer => panel.activeInHierarchy &&
        RectTransformUtility.RectangleContainsScreenPoint((RectTransform)panel.transform, Input.mousePosition);

    internal void SetSubtitles(bool enabled) => subtitles?.SetIsOnWithoutNotify(enabled);

    internal void SetCamera(bool enabled)
    {
        camera.SetIsOnWithoutNotify(enabled);
        reset.SetActive(enabled);
    }

    internal void Collapse()
    {
        if (panel.activeSelf) close.onClick.Invoke();
    }
}
