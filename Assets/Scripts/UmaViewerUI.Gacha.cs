using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

public partial class UmaViewerUI
{
    public ScrollRect GachaCharactersList;
    public ScrollRect GachaCostumeList;

    private const int GachaWidth = 1080;
    private const int GachaHeight = 1920;
    private const float GachaStep = GachaCutInPlayer.PlaybackStep;
    private Canvas gachaCanvas;
    private RenderTexture gachaTexture;
    private RenderTexture gachaFreeTexture;
    private RawImage gachaViewport;
    private Image gachaFade;
    private Material gachaPresentation;
    private Scene gachaScene;
    private string gachaReturnScene;
    private bool gachaActive;
    private bool gachaReturning;
    private Canvas gachaProgressCanvas;
    private int gachaProgressOrder;
    private Coroutine gachaLoad;
    private GachaCutInPlayer gachaPlayer;
    private readonly Stack<IEnumerator> gachaSteps = new Stack<IEnumerator>();
    private bool gachaReady;
    private GachaCutInPlayer.ReplayResources gachaReplayResources;
    private CutInPlaybackBar gachaControls;
    private FreeCam gachaFreeCamera;
    private PlaybackSettings gachaSettings;
    private Text gachaFallbackName;
    private bool gachaSeeking;
    private int gachaPlaybackTick;
    private int gachaDurationTicks;
    private int gachaRequestedTick = -1;
    private readonly List<GachaCutInPlayer.PlaybackState> gachaPlaybackStates = new List<GachaCutInPlayer.PlaybackState>();
#if UNITY_ANDROID && !UNITY_EDITOR
    private ScreenOrientation? cutInReturnOrientation;

    private IEnumerator RotateForCutIn(bool landscape)
    {
        // Consecutive cuts share the orientation that was active before playback.
        cutInReturnOrientation ??= Screen.orientation;
        var horizontal = Screen.orientation == ScreenOrientation.LandscapeRight
            ? ScreenOrientation.LandscapeRight : ScreenOrientation.LandscapeLeft;
        Screen.orientation = landscape ? horizontal : ScreenOrientation.Portrait;
        float deadline = Time.realtimeSinceStartup + 5f;
        do
        {
            yield return null;
            if (Screen.width > 0 && Screen.height > 0 &&
                (landscape ? Screen.width >= Screen.height : Screen.height >= Screen.width))
                yield break;
        } while (Time.realtimeSinceStartup < deadline);
        throw new TimeoutException($"Android did not switch to {(landscape ? "landscape" : "portrait")} for CutIn playback.");
    }

    private void RestoreCutInOrientation()
    {
        if (!cutInReturnOrientation.HasValue) return;
        Screen.orientation = cutInReturnOrientation.Value;
        cutInReturnOrientation = null;
    }
#endif
    internal bool IsGachaPlaybackActive => gachaActive;
    private RenderTexture GachaPlaybackTexture => gachaFreeCamera ? gachaFreeTexture : gachaTexture;

    internal void LoadGachaMenu()
    {
        if (!GachaCharactersList || GachaCharactersList.content.childCount != 0)
            return;

        var cards = UmaDatabaseController.Instance.ReadGachaCaptureCards()
            .Select(row => (Card: Convert.ToInt32(row["id"]), Character: Convert.ToInt32(row["chara_id"])))
            .Where(row => GachaCutInLoader.HasUniqueCut(row.Card))
            .GroupBy(row => row.Character).OrderBy(group => group.Key);
        foreach (var group in cards)
        {
            var character = Main.Characters.FirstOrDefault(c => c.Id == group.Key && !c.IsMob);
            if (character == null)
                continue;
            var costumes = group.Select(row => row.Card).OrderBy(card => card).ToArray();
            var item = Instantiate(UmaContainerPrefab, GachaCharactersList.content).GetComponent<UmaUIContainer>();
            UIPressScaleFeedback.AddTo(item.gameObject);
            item.UseLocalizedText();
            item.Id = character.Id.ToString();
            item.Name = item.name = character.Id + " " + character.GetName();
            item.Image.sprite = character.Icon ? character.Icon : CharaIconDefault;
            item.Image.enabled = true;
            item.Button.onClick.AddListener(() =>
            {
                HighlightChildImage(GachaCharactersList.content, item);
                ListGachaCostumes(costumes);
            });
        }
    }

    private void ListGachaCostumes(IEnumerable<int> cards)
    {
        foreach (Transform child in GachaCostumeList.content)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        var database = UmaDatabaseController.Instance;
        foreach (int card in cards)
        {
            var data = database.ReadGachaCard(card);
            int dressId = Convert.ToInt32(data["race_dress_id"]);
            var costume = Main.Costumes.FirstOrDefault(c => c.MasterDressId == dressId);
            var item = Instantiate(UmaContainerCostumePrefab, GachaCostumeList.content).GetComponent<UmaUIContainer>();
            UIPressScaleFeedback.AddTo(item.gameObject);
            item.UseLocalizedText();
            item.Id = card.ToString();
            item.name = "Gacha card " + card;
            item.Name = $"{card} {database.ReadGachaCardTitle(card)}";
            item.Image.sprite = costume?.Icon ? costume.Icon : CostumeIconDefault;
            item.Image.enabled = true;
            item.Button.onClick.AddListener(() =>
            {
                HighlightChildImage(GachaCostumeList.content, item);
                OpenGachaPlayback(card);
            });
        }
        GachaCostumeList.verticalNormalizedPosition = 1f;
    }

    private void OpenGachaPlayback(int card)
    {
        OpenGachaPlayback(new[] { card }, 9001, null);
    }

    private void OpenGachaPlayback(IReadOnlyList<int> cards, int opening,
        IReadOnlyList<GachaCutInLoader.Selection> selections, LiveCharacterLoadData openingActor = null)
    {
        if (gachaActive || storyPlaying || UmaAssetManager.LoadCoroutine != null)
            return;
        gachaActive = true;
        gachaSetPlayback = selections != null;
        gachaSteps.Push(PlayGachaCutIn(cards, opening, selections, openingActor));
        gachaLoad = StartCoroutine(RunGachaPlayback());
    }

    private IEnumerator RunGachaPlayback()
    {
        yield return null;
        while (gachaSteps.Count != 0)
        {
            object next = null;
            bool moved = false;
            Exception failure = null;
            try
            {
                var step = gachaSteps.Peek();
                moved = step.MoveNext();
                if (moved)
                    next = step.Current;
                else
                    (gachaSteps.Pop() as IDisposable)?.Dispose();
            }
            catch (Exception error) { failure = error; }
            if (failure != null)
            {
                gachaLoad = null;
                FailGachaPlayback(failure);
                yield break;
            }
            if (!moved)
                continue;
            if (next is IEnumerator nested)
                gachaSteps.Push(nested);
            else
                yield return next;
        }
        gachaLoad = null;
        CloseGachaPlayback();
    }

    private IEnumerator PlayGachaCutIn(IReadOnlyList<int> cards, int opening,
        IReadOnlyList<GachaCutInLoader.Selection> selections, LiveCharacterLoadData openingActor)
    {
        var loading = UmaSceneController.instance;
        yield return loading.ShowLoadingScreen();
#if UNITY_ANDROID && !UNITY_EDITOR
        yield return RotateForCutIn(false);
#endif
        var renderSize = CutInRenderSize();
        loading.CavansInstance.GetComponent<Canvas>().sortingOrder = 600;
        gachaProgressCanvas = loading.LoadingProgressPanel.GetComponentInParent<Canvas>();
        gachaProgressOrder = gachaProgressCanvas.sortingOrder;
        gachaProgressCanvas.sortingOrder = 601;
        var previousScene = SceneManager.GetActiveScene();
        var sun = RenderSettings.sun;
        var skybox = RenderSettings.skybox;
        var ambientMode = RenderSettings.ambientMode;
        var ambientLight = RenderSettings.ambientLight;
        var ambientProbe = RenderSettings.ambientProbe;
        float reflectionIntensity = RenderSettings.reflectionIntensity;
        gachaReturnScene = previousScene.name;
        gachaScene = SceneManager.CreateScene("GachaPlayback");
        var template = Builder.AnimationCamera;
        var roots = new HashSet<GameObject>
        {
            gameObject.transform.root.gameObject,
            Main.transform.root.gameObject,
            canvasScaler.transform.root.gameObject,
            template.transform.root.gameObject
        };
        var globals = FindObjectOfType<UmaViewerGlobalShader>();
        if (globals)
            roots.Add(globals.transform.root.gameObject);
        if (RenderSettings.sun)
            roots.Add(RenderSettings.sun.transform.root.gameObject);
        foreach (var listener in FindObjectsOfType<AudioListener>())
            roots.Add(listener.transform.root.gameObject);
        foreach (var root in roots)
            if (root.scene == previousScene)
                SceneManager.MoveGameObjectToScene(root, gachaScene);
        Builder.UnloadUma();
        Builder.UnloadProp();
        Builder.ClearLiveSounds();
        foreach (var camera in FindObjectsOfType<Camera>())
            camera.enabled = false;
        if (CameraOrbit.instance)
            CameraOrbit.instance.enabled = false;
        foreach (var canvas in canvasScaler.transform.root.GetComponentsInChildren<Canvas>(true))
            canvas.enabled = false;
        SceneManager.SetActiveScene(gachaScene);
        RenderSettings.sun = sun;
        RenderSettings.skybox = skybox;
        RenderSettings.ambientMode = ambientMode;
        RenderSettings.ambientLight = ambientLight;
        RenderSettings.ambientProbe = ambientProbe;
        RenderSettings.reflectionIntensity = reflectionIntensity;
        yield return SceneManager.UnloadSceneAsync(previousScene);
        yield return null;
        UmaAssetManager.UnloadAllBundle();
        globals?.ApplyDefaultsForLive();
        if (globals)
            globals.enabled = false;
        CreateGachaSurface(renderSize);
        gachaTexture = new RenderTexture(renderSize.x, renderSize.y, 24) { name = "CutIn menu" };
        gachaTexture.Create();
        gachaViewport.texture = gachaTexture;
        gachaReplayResources = new GachaCutInPlayer.ReplayResources();
        using (gachaReplayResources.Enter())
            gachaPlayer = new GachaCutInPlayer(template, gachaTexture, cards, opening,
                replayResources: gachaReplayResources, selections: selections, openingActor: openingActor);
        loading.LoadingProgressChange(0, 1);
        yield return gachaPlayer.PrepareCharacterAssets((completed, total, message) =>
        {
            if (gachaActive)
                loading.LoadingProgressChange(completed, total, message);
        });

        gachaPlayer.SetMuted(true);
        gachaPlayer.SetAudioPaused(true);
        using (gachaReplayResources.Enter())
            gachaPlayer.Load();
        gachaPlayer.CaptureCamera.enabled = false;
        if (!gachaSetPlayback)
            yield return WarmupGachaPlayback(cards[0]);
        if (!gachaSetPlayback)
        using (var timingResources = new GachaCutInPlayer.ReplayResources(gachaReplayResources.Clips))
        {
            GachaCutInPlayer timing;
            using (timingResources.Enter())
                timing = gachaPlayer.CreateTimingProbe(gachaTexture, timingResources);
            using (timing)
            {
                gachaPlaybackStates.Add(timing.CapturePlayback());
                var durationBudget = System.Diagnostics.Stopwatch.StartNew();
                while (!timing.AtFinalName)
                {
                    if (timing.Finished || gachaDurationTicks >= 120 * GachaCutInPlayer.PlaybackFrameRate)
                        throw new InvalidOperationException($"Card {cards[0]} did not reach its final name hold.");
                    using (timingResources.Enter())
                        timing.Tick(GachaStep);
                    gachaDurationTicks++;
                    gachaPlaybackStates.Add(timing.CapturePlayback());
                    if (durationBudget.Elapsed.TotalMilliseconds >= 8)
                    {
                        yield return null;
                        durationBudget.Restart();
                    }
                }
            }
        }
        yield return null;

        gachaPlayer.RenderFrame(gachaTexture);
        gachaFade.color = gachaPlayer.Fade;
        gachaViewport.color = Color.white;
        gachaCanvas.enabled = true;
        CreateGachaPlaybackBar();
        loading.LoadingProgressChange(1, 1);
        yield return loading.HideLoadingScreen();
        gachaProgressCanvas.sortingOrder = gachaProgressOrder;
        gachaPlayer.SetMuted(false);
        gachaPlayer.SetAudioPaused(false);
        gachaReady = true;
        float elapsed = 0f;
        while (!gachaPlayer.Finished)
        {
            yield return null;
            if (Input.GetKeyDown(KeyCode.Space))
                gachaControls.Control.TogglePause();
#if !UNITY_ANDROID || UNITY_EDITOR
            if (Input.GetKeyDown(KeyCode.C))
                SetGachaFreeCamera(!gachaFreeCamera);
            if (gachaFreeCamera && Input.GetKeyDown(KeyCode.Home))
                ResetGachaFreeCamera();
#endif
            if (gachaControls.Control.is_Outed)
            {
                int releasedTick = Mathf.RoundToInt(gachaControls.Progress.value * gachaDurationTicks);
                if (releasedTick != gachaPlaybackTick)
                    gachaRequestedTick = releasedTick;
                gachaControls.Control.is_Outed = false;
                if (gachaFreeCamera && EventSystem.current)
                    EventSystem.current.SetSelectedGameObject(null);
            }
            if (gachaRequestedTick >= 0)
            {
                SeekGachaPlayback();
                elapsed = 0f;
            }
            bool paused = gachaControls.Held;
            gachaPlayer.SetAudioPaused(paused);
            UpdateGachaPlaybackBar();
            if (paused)
            {
                elapsed = 0f;
                if (gachaFreeCamera)
                    gachaPlayer.RenderFrame(GachaPlaybackTexture);
                continue;
            }
            elapsed += Time.unscaledDeltaTime;
            while (elapsed >= GachaStep && !gachaPlayer.Finished)
            {
                StepGachaPlayback();
                gachaPlaybackTick = Mathf.Min(gachaPlaybackTick + 1, gachaDurationTicks);
                elapsed -= GachaStep;
            }
            if (gachaPlayer.Finished)
                yield break;
            gachaPlayer.SynchronizeAudio();
            gachaPlayer.RenderFrame(GachaPlaybackTexture);
            gachaFade.color = gachaPlayer.Fade;
            if (gachaFallbackName) gachaFallbackName.text = gachaPlayer.FallbackName ?? "";
        }
    }

    private void StepGachaPlayback()
    {
        using (gachaReplayResources.Enter())
        {
            if (gachaSetPlayback && gachaPlayer.WaitingForTap && !gachaPlayer.ShowingResultName)
                gachaPlayer.Advance();
            gachaPlayer.Tick(GachaStep);
        }
    }

    private IEnumerator WarmupGachaPlayback(int card)
    {
        var loader = gachaPlayer.CaptureLoader;
        int commentChapter = Enumerable.Range(0, loader.Cuts.Count)
            .First(index => loader.Cuts[index].Name == GachaCutInLoader.CharacterCommentCut);
        if (!gachaReady)
            UmaSceneController.instance.LoadingProgressChange(0, commentChapter);
        var warmupBudget = System.Diagnostics.Stopwatch.StartNew();
        for (int warmup = 0; !gachaPlayer.Finished &&
            loader.Cuts[gachaPlayer.CaptureChapter].Name != GachaCutInLoader.CharacterCommentCut; warmup++)
        {
            if (warmup >= 60 * 30)
                throw new TimeoutException($"Card {card} did not enter the comment cut.");
            int previousChapter = gachaPlayer.CaptureChapter;
            using (gachaReplayResources.Enter())
            {
                if (gachaPlayer.WaitingForTap)
                    gachaPlayer.Advance();
                else
                    gachaPlayer.Tick(GachaStep);
            }
            if (!gachaPlayer.Finished &&
                loader.Cuts[gachaPlayer.CaptureChapter].Name != GachaCutInLoader.CharacterCommentCut &&
                (gachaPlayer.CaptureChapter != previousChapter || warmupBudget.Elapsed.TotalMilliseconds >= 8))
            {
                if (!gachaReady)
                    UmaSceneController.instance.LoadingProgressChange(gachaPlayer.CaptureChapter, commentChapter);
                yield return null;
                warmupBudget.Restart();
            }
        }
        if (gachaPlayer.Finished)
            throw new InvalidOperationException($"Card {card} ended before its comment cut.");

    }

    private void SeekGachaPlayback()
    {
        gachaSeeking = true;
        gachaPlayer.SetAudioPaused(true);
        gachaPlayer.SetMuted(true);
        int target = gachaRequestedTick;
        gachaRequestedTick = -1;
        if (target != gachaPlaybackTick)
        {
            using (gachaReplayResources.Enter())
                gachaPlayer.SeekPlayback(gachaPlaybackStates[target]);
            gachaPlaybackTick = target;
        }
        gachaPlayer.RenderFrame(GachaPlaybackTexture);
        gachaFade.color = gachaPlayer.Fade;
        gachaPlayer.SetAudioPaused(gachaControls.Held);
        gachaPlayer.SynchronizeAudio();
        gachaPlayer.SetMuted(false);
        gachaSeeking = false;
    }

    private void CreateGachaPlaybackBar()
    {
        gachaControls = new CutInPlaybackBar("CutIn", gachaCanvas.sortingOrder + 1, value =>
        {
            gachaRequestedTick = Mathf.Clamp(Mathf.RoundToInt(value * gachaDurationTicks), 0, gachaDurationTicks);
            gachaControls.SetTime(gachaRequestedTick * GachaStep, gachaDurationTicks * GachaStep);
        }, held => gachaPlayer?.SetAudioPaused(held || gachaSeeking));
        gachaSettings = new PlaybackSettings(gachaControls.Bar, visible =>
        {
            gachaPlayer.SetSubtitles(visible);
            gachaPlayer.RenderFrame(GachaPlaybackTexture);
        }, SetGachaFreeCamera, ResetGachaFreeCamera);
        if (gachaSetPlayback) gachaControls.HideTimeline();
        UpdateGachaPlaybackBar();
    }

    private void UpdateGachaPlaybackBar() => gachaControls.Refresh(
        gachaPlaybackTick * GachaStep, gachaDurationTicks * GachaStep, gachaSettings, gachaRequestedTick >= 0);

    private void SetGachaFreeCamera(bool enabled)
    {
        if (!gachaReady || gachaPlayer == null)
            return;
        if (!enabled)
        {
            gachaPlayer.ObservationView = null;
            gachaFreeCamera.enabled = false;
            Destroy(gachaFreeCamera.gameObject);
            gachaFreeCamera = null;
        }
        else
        {
            gachaFreeCamera = FreeCam.CreateObserver(gachaPlayer.CaptureCamera.transform.parent,
                () => gachaReady && Application.isFocused && !gachaControls.Control.IsDragging &&
                    !RectTransformUtility.RectangleContainsScreenPoint(gachaControls.Bar, Input.mousePosition));
            ResetGachaFreeCamera();
            gachaPlayer.ObservationView = gachaFreeCamera.transform;
        }
        SetCutInViewport(gachaViewport, gachaTexture, ref gachaFreeTexture, enabled);
        gachaSettings.SetCamera(enabled);
        if (EventSystem.current)
            EventSystem.current.SetSelectedGameObject(null);
        gachaPlayer.RenderFrame(GachaPlaybackTexture);
    }

    private static RenderTexture SetCutInViewport(RawImage viewport, RenderTexture normal, ref RenderTexture free, bool enabled)
    {
        if (enabled && !free)
        {
            float scale = Mathf.Min(1f, (float)GachaWidth / Mathf.Min(Screen.width, Screen.height));
            free = new RenderTexture(Mathf.RoundToInt(Screen.width * scale),
                Mathf.RoundToInt(Screen.height * scale), 24) { name = "CutIn free view" };
            free.Create();
        }
        var texture = enabled ? free : normal;
        viewport.texture = texture;
        viewport.GetComponent<AspectRatioFitter>().aspectRatio = (float)texture.width / texture.height;
        return texture;
    }

    private void ResetGachaFreeCamera()
    {
        if (!gachaFreeCamera || gachaPlayer == null)
            return;
        var camera = gachaPlayer.CaptureCamera;
        gachaFreeCamera.ResetTo(camera);
        gachaPlayer.ObservationFieldOfView = camera.fieldOfView;
    }

    private void TapGachaPlayback()
    {
        if (!gachaReady || gachaPlayer == null)
            return;
        if (!gachaSeeking && !gachaFreeCamera)
        {
            if (gachaPlayer.AtFinalName)
                CloseGachaPlayback();
            else if (gachaSetPlayback && gachaPlayer.WaitingForTap)
                gachaPlayer.Advance();
        }
    }

    private void FailGachaPlayback(Exception error)
    {
        Debug.LogException(error);
        string message = UiLocalization.T("Unable to play the selected CutIn.") + "\n" + error.Message;
        if (gachaScene.IsValid() && !gachaReturning)
            SceneManager.sceneLoaded += ShowFailure;
        else
            ShowMessage(message, UIMessageType.Error);
        CloseGachaPlayback();

        void ShowFailure(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= ShowFailure;
            Instance.ShowMessage(message, UIMessageType.Error);
        }
    }

    private static Vector2Int CutInRenderSize()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return GetGachaRenderSize(Screen.width, Screen.height);
#else
        return new Vector2Int(GachaWidth, GachaHeight);
#endif
    }

    internal static Vector2Int GetGachaRenderSize(int width, int height)
    {
        int renderWidth = Mathf.Min(width, GachaWidth);
        return new Vector2Int(renderWidth, Mathf.RoundToInt((float)renderWidth * height / width));
    }

    private void CreateGachaSurface(Vector2Int renderSize)
    {
        var root = new GameObject("CutIn playback", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        var display = new GameObject("CutIn presentation camera").AddComponent<Camera>();
        display.transform.SetParent(root.transform, false);
        display.clearFlags = CameraClearFlags.SolidColor;
        display.backgroundColor = Color.black;
        display.cullingMask = 0;
        gachaCanvas = root.GetComponent<Canvas>();
        gachaCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        gachaCanvas.sortingOrder = 500;
        gachaCanvas.enabled = false;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = renderSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var backdrop = new GameObject("Black margins", typeof(RectTransform), typeof(Image), typeof(Button));
        backdrop.transform.SetParent(root.transform, false);
        var backdropRect = (RectTransform)backdrop.transform;
        backdropRect.anchorMin = Vector2.zero;
        backdropRect.anchorMax = Vector2.one;
        backdropRect.offsetMin = backdropRect.offsetMax = Vector2.zero;
        backdrop.GetComponent<Image>().color = Color.black;
        var tap = backdrop.GetComponent<Button>();
        tap.transition = Selectable.Transition.None;
        tap.onClick.AddListener(TapGachaPlayback);

        var surface = new GameObject("CutIn viewport", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        surface.transform.SetParent(backdrop.transform, false);
        gachaViewport = surface.GetComponent<RawImage>();
        gachaPresentation = new Material(Resources.Load<Shader>("GachaPresentation"));
        gachaViewport.material = gachaPresentation;
        gachaViewport.color = Color.clear;
        gachaViewport.raycastTarget = false;
        var fitter = surface.GetComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = (float)renderSize.x / renderSize.y;

        if (gachaSetPlayback)
        {
            gachaFallbackName = LiveRenderUI.Text("", surface.transform, Vector2.zero, new Vector2(0, 60), 32);
            gachaFallbackName.font = HachimiGachaResources.Font;
            gachaFallbackName.rectTransform.anchorMin = new Vector2(0, .16f);
            gachaFallbackName.rectTransform.anchorMax = new Vector2(1, .16f);
            gachaFallbackName.gameObject.AddComponent<Outline>();
        }
        gachaFade = new GameObject("CutIn fade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        gachaFade.rectTransform.SetParent(surface.transform, false);
        gachaFade.rectTransform.anchorMin = Vector2.zero;
        gachaFade.rectTransform.anchorMax = Vector2.one;
        gachaFade.rectTransform.offsetMin = gachaFade.rectTransform.offsetMax = Vector2.zero;
        gachaFade.color = Color.clear;
        gachaFade.raycastTarget = false;
    }

    private void CloseGachaPlayback()
    {
        bool returnToMenu = gachaActive && gachaScene.IsValid() && !gachaReturning;
        bool wasActive = gachaActive;
        gachaActive = false;
        gachaReady = false;
        gachaSetPlayback = false;
#if UNITY_ANDROID && !UNITY_EDITOR
        if (wasActive) RestoreCutInOrientation();
#endif
        if (gachaLoad != null)
            StopCoroutine(gachaLoad);
        gachaLoad = null;
        while (gachaSteps.Count != 0)
            (gachaSteps.Pop() as IDisposable)?.Dispose();
        if (gachaFreeCamera)
            gachaFreeCamera.enabled = false;
        gachaFreeCamera = null;
        gachaPlayer?.Dispose();
        gachaPlayer = null;
        gachaReplayResources?.Dispose();
        gachaReplayResources = null;
        gachaSeeking = false;
        gachaPlaybackTick = gachaDurationTicks = 0;
        gachaRequestedTick = -1;
        gachaPlaybackStates.Clear();
        gachaSettings = null;
        gachaControls?.Close();
        gachaControls = null;
        if (gachaPresentation)
            Destroy(gachaPresentation);
        gachaPresentation = null;
        if (gachaProgressCanvas)
            gachaProgressCanvas.sortingOrder = gachaProgressOrder;
        gachaProgressCanvas = null;
        if (wasActive && UmaSceneController.instance && !gachaReturning)
            UmaSceneController.instance.ClearLoadingScreen();
        if (gachaCanvas)
        {
            gachaCanvas.gameObject.SetActive(false);
            Destroy(gachaCanvas.gameObject);
        }
        if (gachaTexture)
        {
            gachaTexture.Release();
            Destroy(gachaTexture);
        }
        if (gachaFreeTexture)
        {
            gachaFreeTexture.Release();
            Destroy(gachaFreeTexture);
        }
        gachaCanvas = null;
        gachaTexture = null;
        gachaFreeTexture = null;
        gachaViewport = null;
        gachaFade = null;
        if (returnToMenu)
        {
            gachaReturning = true;
            SceneManager.LoadScene(gachaReturnScene);
        }
    }
}
