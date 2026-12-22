using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class LiveViewerUI : MonoBehaviour
{
    public static LiveViewerUI Instance;

    public UnityEngine.UI.Slider ProgressBar;

    public RectTransform BottonUITransform;

    public Dropdown FrameRateDropDown;

    public GameObject RecordingUI;

    public Text RecordingText;

    public Text LyricsText;

    public List<UmaLyricsData> CurrentLyrics = new List<UmaLyricsData>();

    private UnityEngine.UI.Text progressSeconds;
    private int displayedCurrentTenth = -1;
    private int displayedTotalTenth = -1;

    float targetHeight = 0;
    float height;
    bool playbackPaused;
    bool cursorHidden;
    private PlaybackSettings settings;
    private FreeCam observer;
    private void Awake()
    {
        if (Config.Instance == null)
        {
            new Config();
        }
        UiFont.ApplyToChildren(BottonUITransform.root);
        // Graphics controls live in the main settings panel.
        if(FrameRateDropDown!=null)FrameRateDropDown.transform.parent.gameObject.SetActive(false);
        RuntimeGraphicsSettings.Apply();
        UmaViewerMain.ApplyFrameRateLimit();

        height = BottonUITransform.rect.height;
        targetHeight = 0;
        Invoke(nameof(HideSlider), 1.5f);
        Instance = this;
        var previousProgress = ProgressBar;
        ProgressBar = SliderControl.CreateProgressBar(previousProgress.transform.parent);
        ProgressBar.transform.SetSiblingIndex(previousProgress.transform.GetSiblingIndex());
        previousProgress.gameObject.SetActive(false);
        Destroy(previousProgress.gameObject);
        CreatePlaybackProgress();
        settings = new PlaybackSettings(BottonUITransform, value => LiveSubtitleSettings.SetEnabled(value),
            SetFreeCamera, ResetCamera, LiveSubtitleSettings.Enabled);
        LiveSubtitleSettings.Changed+=RefreshSubtitleToggle;
    }

    private void ResetCamera() => observer?.ResetTo(Gallop.Live.Director.instance.MainRenderCamera);

    private void SetFreeCamera(bool active)
    {
        var director = Gallop.Live.Director.instance;
        active = active && director && director.UI == this && director._isLiveSetup && !director.IsOfflineRendering;
        if (active && !observer)
        {
            observer = FreeCam.CreateObserver(transform,
                () => Application.isFocused && !director.sliderControl.IsDragging &&
                    (!playbackPaused || !RectTransformUtility.RectangleContainsScreenPoint(BottonUITransform, Input.mousePosition)),
                cam => director && director._isLiveSetup && !director.IsOfflineRendering &&
                    (director.IsPresentationCamera(cam) || cam == director.MainRenderCamera));
            ResetCamera();
        }
        else if (!active && observer)
        {
            observer.enabled = false;
            Destroy(observer.gameObject);
            observer = null;
        }
        settings.SetCamera(active);
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
    }

    private void Update()
    {
        var director = Gallop.Live.Director.instance;
        if (director == null || director.UI != this || !director._isLiveSetup)
        {
            if (observer) SetFreeCamera(false);
            RestoreCursor();
            playbackPaused = false;
            return;
        }

        // Space owns the persistent playback state. Pointer events only seek.
        if (!director.IsOfflineRendering && Input.GetKeyDown(KeyCode.Space))
        {
            director.sliderControl?.TogglePause();
        }
        if (!director.IsOfflineRendering && Input.GetKeyDown(KeyCode.C)) SetFreeCamera(!observer);
        if (observer && Input.GetKeyDown(KeyCode.Home)) ResetCamera();
        if (observer && director.sliderControl.is_Outed && EventSystem.current)
            EventSystem.current.SetSelectedGameObject(null);

        bool paused = director.IsPlaybackPaused ||
            (director.sliderControl != null && director.sliderControl.is_Touched);
        if (paused == playbackPaused && (paused || !observer || !Cursor.visible)) return;
        if (!paused) settings.Collapse();
        playbackPaused = paused;
        ApplyPlaybackVisibility(paused);
    }

    private void ApplyPlaybackVisibility(bool paused)
    {
        CancelInvoke();
        targetHeight = paused ? 0f : -height;
        UnityEngine.Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
        UnityEngine.Cursor.visible = paused;
        cursorHidden = !paused;
    }

    private void RestoreCursor()
    {
        if (!cursorHidden && UnityEngine.Cursor.visible) return;
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;
        cursorHidden = false;
    }

    private void OnDisable()
    {
        if (observer) SetFreeCamera(false);
        RestoreCursor();
    }

    private void OnDestroy()
    {
        LiveSubtitleSettings.Changed-=RefreshSubtitleToggle;
        RestoreCursor();
        if (Instance == this) Instance = null;
    }

    // The scene reserves 200 canvas units on each side of the progress slider.
    private void CreatePlaybackProgress()
    {
        if (ProgressBar == null || BottonUITransform == null) return;
        progressSeconds = CreateProgressSeconds(BottonUITransform,
            FrameRateDropDown != null && FrameRateDropDown.captionText != null ? FrameRateDropDown.captionText.font
                : LyricsText != null ? LyricsText.font : null);
    }

    internal static Text CreateProgressSeconds(RectTransform parent, Font font = null)
    {
        var text = CreateProgressText("ProgressSeconds", parent, font);
        var rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(1, 0.5f);
        rect.pivot = new Vector2(1, 0.5f);
        rect.anchoredPosition = new Vector2(-8, 0);
        rect.sizeDelta = new Vector2(184, 24);
        text.alignment = TextAnchor.MiddleRight;
        text.text = "0.0s / 0.0s";
        return text;
    }

    internal static UnityEngine.UI.Text CreateProgressText(string name, RectTransform parent, Font font = null)
    {
        var textObject = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Text));
        textObject.layer = parent.gameObject.layer;
        textObject.transform.SetParent(parent, false);
        var text = textObject.GetComponent<UnityEngine.UI.Text>();
        text.font = Config.Instance?.Language == Language.Cn ? UiFont.Chinese : font;
        if (text.font == null) text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 16;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }


    private void LateUpdate()
    {
        if (progressSeconds == null) return;
        var director = Gallop.Live.Director.instance;
        float total = director != null ? director.totalTime : 0f;
        if (float.IsNaN(total) || float.IsInfinity(total) || total < 0) total = 0;
        bool seeking = director != null && director.sliderControl != null &&
            (director.sliderControl.is_Touched || director.sliderControl.is_Outed);
        float current = director == null ? 0f : seeking
            ? ProgressBar.normalizedValue * total : director._liveCurrentTime;
        if (float.IsNaN(current) || float.IsInfinity(current)) current = 0;
        int currentTenth = Mathf.FloorToInt(Mathf.Clamp(current, 0, total) * 10f);
        int totalTenth = Mathf.FloorToInt(total * 10f);
        if (currentTenth == displayedCurrentTenth && totalTenth == displayedTotalTenth) return;
        displayedCurrentTenth = currentTenth;
        displayedTotalTenth = totalTenth;
        progressSeconds.text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0:F1}s / {1:F1}s", currentTenth / 10f, totalTenth / 10f);

        // Enforce the playback cursor state after other scene components update;
        // a transition-only assignment can be overwritten by another cursor user.
        var live = Gallop.Live.Director.instance;
        if (live == null || !live._isLiveSetup)
        {
            RestoreCursor();
            return;
        }
        if(live.IsOfflineRendering)
        {
            UnityEngine.Cursor.visible=true;UnityEngine.Cursor.lockState=CursorLockMode.None;
            targetHeight=-height;
            return;
        }
        bool paused = live.IsPlaybackPaused ||
            (live.sliderControl != null && live.sliderControl.is_Touched);
        bool showCursor = paused && !(observer && observer.IsLooking);
        UnityEngine.Cursor.visible = showCursor;
        UnityEngine.Cursor.lockState = showCursor ? CursorLockMode.None : CursorLockMode.Locked;
        targetHeight = paused ? 0f : -height;
    }

    public void OnMouse(bool isEnter)
    {
        // Moving the mouse during playback must never reveal the timeline bar.
        // While paused the bar remains visible; there is no auto-hide timer.
        var director = Gallop.Live.Director.instance;
        bool paused = director != null && director._isLiveSetup &&
            (director.IsPlaybackPaused ||
             (director.sliderControl != null && director.sliderControl.is_Touched));
        CancelInvoke();
        targetHeight = paused ? 0f : -height;
    }

    private void FixedUpdate()
    {
        BottonUITransform.anchoredPosition = Vector2.Lerp(BottonUITransform.anchoredPosition, new Vector2(0, targetHeight), Time.fixedDeltaTime * 5);
    }

    private void HideSlider()
    {
        targetHeight = -height;
    }

    public void SetFrameRate(int fps)
    {
        Config.Instance.TargetFrameRate = UISettingsGraphics.FrameRateAt(fps);
        Config.Instance.UpdateConfig(false);
        UmaViewerMain.ApplyFrameRateLimit();
    }

    private void ApplyFrameRateOptions()
    {
        if (FrameRateDropDown == null) return;

        FrameRateDropDown.ClearOptions();
        FrameRateDropDown.AddOptions(UISettingsGraphics.FrameRateLabels());
        FrameRateDropDown.SetValueWithoutNotify(UISettingsGraphics.FrameRateIndex());
        FrameRateDropDown.RefreshShownValue();
    }

    public void UpdateLyrics(float time, int sheetVariationId)
    {
        var text = UmaUtility.GetCurrentLyrics(time, CurrentLyrics, sheetVariationId);
        if(LyricsText.text!=text)LyricsText.text = text;
        var director=Gallop.Live.Director.instance;
        if(director!=null)director.SetLiveSubtitleText(text,LyricsText);
    }
    private void RefreshSubtitleToggle(bool enabled)
    {
        settings.SetSubtitles(enabled);
    }
}
