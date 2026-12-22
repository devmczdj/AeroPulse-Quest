using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// AeroUI is a small local component layer: tokens + primitives, not a new input stack.
public class AeroHudView : MonoBehaviour
{
    public Image GlassSurface { get; private set; }
    public Button CloseButton { get; private set; }
    public Button MapButton { get; private set; }
    public Button PrevPageButton { get; private set; }
    public AeroRouteDemo Route { get; private set; }
    public AeroMapView MapView { get; private set; }
    public Button SkyButton { get; private set; }
    public Button PalmDockButton { get; private set; }
    public Button SettingsButton { get; private set; }
    public AeroHudSettingsView SettingsView { get; private set; }
    public bool IsSettingsOpen => SettingsView != null && SettingsView.gameObject.activeSelf;
    public bool IsMapOpen => !IsSettingsOpen && mapMode;

    public bool SessionPaused { get; private set; }
    public bool Navigating { get; private set; }
    public int SessionLap { get; private set; } = 1;
    public int SessionMarks { get; private set; }
    public float SessionElapsed { get; private set; }
    public float SimulatedHeartRate { get; private set; } = 142f;
    public float SimulatedDistanceKm { get; private set; } = 3.20f;
    public string SimulatedPaceText { get; private set; } = "5:20";
    public event Action SessionChanged;

#if UNITY_EDITOR
    public static bool ForceTelemetryTickForChecks;
    public static bool InstantPageSlideForChecks;
    static bool InstantSlide => InstantPageSlideForChecks;
#else
    static bool InstantSlide => false;
#endif

    public Button PauseButton { get; private set; }
    public Button LapButton { get; private set; }
    public Button MarkButton { get; private set; }
    public Button StopButton { get; private set; }
    public Button ManageWidgetsButton { get; private set; }
    public readonly Button[] PresetCards = new Button[3];

    static readonly Color[] ZoneColors =
    {
        new Color(.22f, .34f, .34f, 1f),
        new Color(.28f, .52f, .48f, 1f),
        AeroUiTokens.Mint,
        new Color(1f, .71f, .36f, .65f),
        AeroUiTokens.Amber,
    };

    readonly float[] zoneSeconds = { 72f, 168f, 270f, 78f, 12f };
    readonly RectTransform[] zoneBars = new RectTransform[5];
    readonly TextMeshProUGUI[] zoneLabels = new TextMeshProUGUI[5];
    readonly Image[,] presetBorders = new Image[3, 4];
    readonly Image[] pageDots = new Image[2];
    readonly List<Button> hubButtons = new List<Button>(10);

    PinchHudExperiment boundHud;
    bool mapMode, skyVisible, layoutEditing;
    Button lastLeft, lastRight;
    bool hoverInitialized;
    TextMeshProUGUI settingsLabel, wordmark, timerLabel, heartLabel, distanceLabel;
    TextMeshProUGUI pauseLabel, lapLabel, markLabel, stopLabel, manageLabel;
    readonly TextMeshProUGUI[] presetLabels = new TextMeshProUGUI[3];
    RectTransform dataBody;
    CanvasGroup dataGroup, mapGroup;
    float pageSlide;
    bool pageSliding;
    float pageSlideFrom, pageSlideTo, pageSlideElapsed;
    const float PageSlideDuration = 0.22f;
    public bool PageSlideActive => pageSliding;
    TextMeshProUGUI sourceLabel;
    Image closeFill;
    TextMeshProUGUI closeLabel;
    HudReveal reveal;
    int lastTimerSecond = -1;

    public static AeroHudView Build(GameObject card)
    {
        var existing = card.GetComponent<AeroHudView>();
        if (existing != null) return existing;
        var view = card.AddComponent<AeroHudView>();
        view.Create(card);
        return view;
    }

    public void ToggleSessionPause()
    {
        SessionPaused = !SessionPaused;
        RefreshSessionControls();
        SessionChanged?.Invoke();
        if (boundHud != null && boundHud.Feedback != null)
            boundHud.Feedback.Notify(SessionPaused ? "会话已暂停" : "会话已开始");
    }

    public void RecordSessionLap()
    {
        SessionLap++;
        SessionChanged?.Invoke();
        if (boundHud != null && boundHud.Feedback != null)
            boundHud.Feedback.Notify($"已计第 {SessionLap} 段");
    }

    public void RecordSessionMark()
    {
        SessionMarks++;
        SessionChanged?.Invoke();
        if (boundHud != null && boundHud.Feedback != null)
            boundHud.Feedback.Notify($"已标第 {SessionMarks} 个补给点");
    }

    public void ToggleNavigation()
    {
        if (!Navigating)
        {
            Navigating = true;
            SessionPaused = false;
            if (MapView != null) MapView.SetNavigating(true);
            RefreshSessionControls();
            SessionChanged?.Invoke();
            if (boundHud != null)
            {
                boundHud.SetSkyVisible(true);
                if (boundHud.Layout != null) boundHud.Layout.EnsureWidgetVisibleForNav("next");
                if (boundHud.Feedback != null) boundHud.Feedback.Notify("已开始巡航");
                boundHud.CloseFromNavigation();
            }
        }
        else
        {
            Navigating = false;
            if (MapView != null) MapView.SetNavigating(false);
            RefreshSessionControls();
            SessionChanged?.Invoke();
            if (boundHud != null && boundHud.Feedback != null)
                boundHud.Feedback.Notify("已停止巡航");
        }
    }

    void RefreshSessionControls()
    {
        if (PauseButton != null)
        {
            AeroUiIcons.Label(PauseButton, SessionPaused ? "play" : "pause", SessionPaused ? "开始" : "暂停", 18, 18);
            var label = PauseButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.font = AeroUiFonts.Interface;
        }
        if (StopButton != null) StopButton.gameObject.SetActive(SessionPaused || Navigating);
        PaintHub(lastLeft, lastRight);
    }

    public void StopSession()
    {
        Navigating = false;
        SessionPaused = false;
        SessionElapsed = 0f;
        SessionLap = 1;
        SessionMarks = 0;
        SimulatedHeartRate = 142f;
        SimulatedDistanceKm = 3.20f;
        float[] initialZones = { 72f, 168f, 270f, 78f, 12f };
        Array.Copy(initialZones, zoneSeconds, zoneSeconds.Length);
        lastTimerSecond = -1;
        if (MapView != null) MapView.SetNavigating(false);
        ApplyTelemetryText(0);
        RefreshZones();
        RefreshSessionControls();
        SessionChanged?.Invoke();
        if (boundHud != null && boundHud.Feedback != null)
            boundHud.Feedback.Notify("本次会话已停止");
    }

    public int CurrentHeartZone() =>
        SimulatedHeartRate < 120f ? 0 : SimulatedHeartRate < 135f ? 1 : SimulatedHeartRate < 152f ? 2 : SimulatedHeartRate < 168f ? 3 : 4;

    public void TickSession(float dt)
    {
        if (SessionPaused || dt <= 0f) return;
        bool drift = true;
#if UNITY_EDITOR
        if (boundHud != null && boundHud.DirectInputForChecks && !ForceTelemetryTickForChecks) drift = false;
#endif
        SessionElapsed += dt;
        if (drift)
        {
            if (SessionElapsed > 2f
#if UNITY_EDITOR
                || ForceTelemetryTickForChecks
#endif
               )
            {
                SimulatedHeartRate = 142f + Mathf.Sin(SessionElapsed * 0.45f) * 2.6f + Mathf.Sin(SessionElapsed * 1.1f) * 0.9f;
                SimulatedDistanceKm += dt / 320f;
            }
            zoneSeconds[CurrentHeartZone()] += dt;
        }
        int sec = Mathf.FloorToInt(SessionElapsed);
        if (sec != lastTimerSecond)
        {
            lastTimerSecond = sec;
            ApplyTelemetryText(sec);
            if (drift) RefreshZones();
        }
    }

    void ApplyTelemetryText(int sec)
    {
        if (timerLabel != null) timerLabel.text = FormatTime(sec);
        if (heartLabel != null) heartLabel.text = Mathf.RoundToInt(SimulatedHeartRate).ToString();
        if (distanceLabel != null) distanceLabel.text = SimulatedDistanceKm.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
    }



    static string FormatTime(int seconds) => seconds >= 3600
        ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
        : $"{seconds / 60:00}:{seconds % 60:00}";

    public void SetCloseHover(bool hover)
    {
        if (closeFill == null) return;
        closeFill.color = hover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
        AeroUiIcons.Tint(CloseButton, hover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
    }

    public void SetHover(Button left, Button right)
    {
        if (layoutEditing) return;
        if (hoverInitialized && left == lastLeft && right == lastRight) return;
        hoverInitialized = true;
        lastLeft = left;
        lastRight = right;
        SetCloseHover(left == CloseButton || right == CloseButton);
        PaintPager(MapButton, left == MapButton || right == MapButton);
        PaintPager(PrevPageButton, left == PrevPageButton || right == PrevPageButton);
        MapView.SetHover(left, right);
        bool settingsHover = left == SettingsButton || right == SettingsButton;
        SettingsButton.GetComponent<Image>().color = settingsHover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
        AeroUiIcons.Tint(SettingsButton, settingsHover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        SettingsView.SetHover(left, right);
        PaintHub(left, right);
    }

    static void PaintPager(Button button, bool hover)
    {
        if (button == null) return;
        button.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover : new Color(.04f, .075f, .08f, .84f);
        AeroUiIcons.Tint(button, hover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
    }

    public void BindControls(PinchHudExperiment hud)
    {
        boundHud = hud;
        SettingsView.Bind(hud);
        RefreshSkyButton(hud.Sky.Visible);
        SkyButton.onClick.AddListener(hud.ToggleSkyMap);
        Route.Changed -= RefreshHub;
        Route.Changed += RefreshHub;
        RefreshHub();
    }

    public void RefreshSkyButton(bool visible)
    {
        skyVisible = visible;
        if (SkyButton != null) SkyButton.gameObject.SetActive(false);
    }

    public void SetLayoutEditing(bool editing)
    {
        layoutEditing = editing;
        hoverInitialized = false;
        foreach (var button in new[] { MapButton, PrevPageButton, PalmDockButton, SettingsButton })
            SetButtonDim(button, editing);
        foreach (var button in hubButtons)
            SetButtonDim(button, editing);
    }

    static void SetButtonDim(Button button, bool dim)
    {
        if (button == null) return;
        button.interactable = !dim;
        var group = button.GetComponent<CanvasGroup>();
        if (group == null) group = button.gameObject.AddComponent<CanvasGroup>();
        group.alpha = dim ? .25f : 1f;
    }

    void SetSettingsButton(bool back)
    {
        var rect = (RectTransform)SettingsButton.transform;
        rect.anchoredPosition = back ? new Vector2(-318, 169) : new Vector2(278, 172);
        rect.sizeDelta = back ? new Vector2(52, 52) : new Vector2(44, 44);
        SettingsButton.GetComponent<BoxCollider>().size = back ? new Vector3(64, 64, 8) : new Vector3(52, 52, 8);
        var image = SettingsButton.GetComponent<Image>();
        image.sprite = back ? AeroUiSprites.Dot : Resources.Load<Sprite>("JetStyle/RoundedRect");
        image.type = back ? Image.Type.Simple : Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 12f;
        settingsLabel.text = back ? "返回" : "设置";
        AeroUiIcons.Apply(SettingsButton, back ? "undo" : "settings", back ? 30 : 24);
    }

    public void ToggleSettings()
    {
        if (IsSettingsOpen)
        {
            if (!SettingsView.Back()) ShowMap(mapMode);
            return;
        }
        wordmark.text = "设置";
        wordmark.rectTransform.anchoredPosition = new Vector2(-276, 169);
        pageSliding = false;
        dataBody.gameObject.SetActive(false);
        MapView.gameObject.SetActive(false);
        SettingsView.gameObject.SetActive(true);
        sourceLabel.text = "";
        SetSettingsButton(true);
        if (SkyButton != null) SkyButton.gameObject.SetActive(false);
        MapButton.gameObject.SetActive(false);
        if (PrevPageButton != null) PrevPageButton.gameObject.SetActive(false);
        if (PalmDockButton != null) PalmDockButton.gameObject.SetActive(false);
        SetPageDotsVisible(false);
        hoverInitialized = false;
        Physics.SyncTransforms();
    }

    public void ShowMap(bool show)
    {
        bool changed = mapMode != show;
        wordmark.rectTransform.anchoredPosition = new Vector2(-344, 172);
        wordmark.text = "";
        RefreshSkyButton(skyVisible);
        MapButton.gameObject.SetActive(true);
        if (PrevPageButton != null) PrevPageButton.gameObject.SetActive(true);
        if (PalmDockButton != null) PalmDockButton.gameObject.SetActive(true);
        SetPageDotsVisible(true);
        hoverInitialized = false;
        SettingsView.gameObject.SetActive(false);
        SetSettingsButton(false);
        mapMode = show;
        bool visible = dataBody.gameObject.activeSelf || MapView.gameObject.activeSelf;
        bool animate = changed && visible && Application.isPlaying && !InstantSlide && gameObject.activeInHierarchy;
        if (animate)
        {
            pageSliding = true;
            pageSlideFrom = pageSlide;
            pageSlideTo = show ? 1f : 0f;
            pageSlideElapsed = 0f;
            dataBody.gameObject.SetActive(true);
            MapView.gameObject.SetActive(true);
            SetPageInteraction(false, false);
        }
        else
        {
            pageSliding = false;
            pageSlide = show ? 1f : 0f;
            ApplyPageSlide(pageSlide);
            dataBody.gameObject.SetActive(!show);
            MapView.gameObject.SetActive(show);
            SetPageInteraction(!show, show);
        }
        sourceLabel.text = show ? "示意路线" : "模拟数据";
        RefreshPageDots();
        RefreshHub();
        Physics.SyncTransforms();
    }

    void SetPageDotsVisible(bool visible)
    {
        foreach (var dot in pageDots)
            if (dot != null) dot.gameObject.SetActive(visible);
    }

    void RefreshPageDots()
    {
        for (int i = 0; i < pageDots.Length; i++)
        {
            if (pageDots[i] == null) continue;
            bool active = (i == 1) == mapMode;
            pageDots[i].sprite = active ? AeroUiSprites.Pill : AeroUiSprites.Dot;
            pageDots[i].rectTransform.sizeDelta = active ? new Vector2(22f, 6f) : new Vector2(6f, 6f);
            pageDots[i].color = active ? AeroUiTokens.Mint : new Color(1f, 1f, 1f, .28f);
        }
    }

    public void RefreshHub()
    {
        RefreshZones();
        PaintHub(lastLeft, lastRight);
    }

    void RefreshZones()
    {
        if (zoneBars[0] == null) return;
        float total = 0f;
        for (int i = 0; i < zoneSeconds.Length; i++) total += zoneSeconds[i];
        total = Mathf.Max(1f, total);
        const float barWidth = 628f, gap = 3f;
        float netWidth = barWidth - gap * 4f;
        float[] widths = new float[5];
        float sum = 0f;
        for (int i = 0; i < 5; i++) { widths[i] = Mathf.Max(16f, netWidth * (zoneSeconds[i] / total)); sum += widths[i]; }
        float scale = netWidth / sum;
        float cursor = -314f;
        for (int i = 0; i < 5; i++)
        {
            float frac = zoneSeconds[i] / total;
            float w = widths[i] * scale;
            zoneBars[i].anchoredPosition = new Vector2(cursor + w * .5f, 74f);
            zoneBars[i].sizeDelta = new Vector2(w, 18f);
            cursor += w + gap;
            int pct = Mathf.RoundToInt(frac * 100f);
            zoneLabels[i].text = $"Z{i + 1} {pct}%";
            zoneLabels[i].color = i == 2 ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
        }
    }

    void PaintHub(Button left, Button right)
    {
        int activePreset = boundHud != null && boundHud.Layout != null ? boundHud.Layout.ActiveViewportMode : -1;
        for (int i = 0; i < PresetCards.Length; i++)
        {
            var card = PresetCards[i];
            if (card == null) continue;
            bool active = activePreset == i;
            bool hover = card == left || card == right;
            card.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover
                : active ? new Color(.14f, .23f, .21f, .96f) : AeroUiTokens.ToolSectionFill;
            Color edge = active ? AeroUiTokens.Mint : hover ? new Color(.48f, .91f, .77f, .6f) : AeroUiTokens.Hairline;
            for (int e = 0; e < 4; e++)
                if (presetBorders[i, e] != null) presetBorders[i, e].color = edge;
            var label = presetLabels[i] ?? (presetLabels[i] = card.transform.Find("PresetCaption")?.GetComponent<TextMeshProUGUI>());
            if (label != null)
            {
                if (i == 2)
                    label.text = boundHud != null && boundHud.Layout != null && boundHud.Layout.CanRestoreClearedView
                        ? "恢复视野" : "清空视野";
                label.color = active || hover ? AeroUiTokens.Mint : AeroUiTokens.Ink;
            }
        }
        if (PauseButton != null)
        {
            bool hover = PauseButton == left || PauseButton == right;
            PauseButton.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover
                : SessionPaused ? new Color(.34f, .24f, .10f, 1f) : AeroUiTokens.ButtonFill;
            Color tint = hover ? AeroUiTokens.Mint : SessionPaused ? AeroUiTokens.Amber : AeroUiTokens.Ink;
            if (pauseLabel != null) pauseLabel.color = tint;
            AeroUiIcons.Tint(PauseButton, tint);
        }
        foreach (var sBtn in new[] { LapButton, MarkButton })
        {
            if (sBtn == null) continue;
            bool hover = sBtn == left || sBtn == right;
            sBtn.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
            Color tint = hover ? AeroUiTokens.Mint : AeroUiTokens.Ink;
            if (sBtn == LapButton && lapLabel != null) lapLabel.color = tint; else if (sBtn == MarkButton && markLabel != null) markLabel.color = tint;
            AeroUiIcons.Tint(sBtn, tint);
        }
        if (StopButton != null)
        {
            bool hover = StopButton == left || StopButton == right;
            StopButton.GetComponent<Image>().color = hover ? new Color(.34f, .24f, .10f, 1f) : AeroUiTokens.ButtonFill;
            if (stopLabel != null) stopLabel.color = hover ? AeroUiTokens.Amber : AeroUiTokens.Secondary;
        }
        if (PalmDockButton != null)
        {
            bool inPalm = boundHud != null && boundHud.MainInPalm;
            bool hover = PalmDockButton == left || PalmDockButton == right;
            AeroUiIcons.Set(PalmDockButton, inPalm ? "maximize" : "hand-open");
            PalmDockButton.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover
                : inPalm ? new Color(.2f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
            AeroUiIcons.Tint(PalmDockButton, hover || inPalm ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        }
        if (ManageWidgetsButton != null)
        {
            bool hover = ManageWidgetsButton == left || ManageWidgetsButton == right;
            ManageWidgetsButton.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover : new Color(0f, 0f, 0f, 0f);
            if (manageLabel != null) manageLabel.color = hover ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
        }
    }

    void Update() { StepPageSlide(Time.unscaledDeltaTime); }
    public void StepPageSlideForChecks(float dt) { StepPageSlide(dt); }

    void OnDisable()
    {
        if (!pageSliding) return;
        pageSliding = false;
        pageSlide = mapMode ? 1f : 0f;
        ApplyPageSlide(pageSlide);
        if (!IsSettingsOpen)
        {
            if (dataBody != null) dataBody.gameObject.SetActive(!mapMode);
            if (MapView != null) MapView.gameObject.SetActive(mapMode);
            SetPageInteraction(!mapMode, mapMode);
        }
    }

    void StepPageSlide(float dt)
    {
        if (!pageSliding) return;
        if (IsSettingsOpen) { pageSliding = false; return; }
        pageSlideElapsed += dt;
        float t = Mathf.Clamp01(pageSlideElapsed / PageSlideDuration);
        float e = 1f - (1f - t) * (1f - t) * (1f - t);
        pageSlide = Mathf.Lerp(pageSlideFrom, pageSlideTo, e);
        ApplyPageSlide(pageSlide);
        if (t < 1f) return;
        pageSliding = false;
        pageSlide = pageSlideTo;
        ApplyPageSlide(pageSlide);
        dataBody.gameObject.SetActive(!mapMode);
        MapView.gameObject.SetActive(mapMode);
        SetPageInteraction(!mapMode, mapMode);
    }

    void ApplyPageSlide(float t)
    {
        if (dataBody != null) dataBody.anchoredPosition = new Vector2(-t * AeroUiTokens.PanelWidth, 0f);
        if (MapView != null) ((RectTransform)MapView.transform).anchoredPosition = new Vector2((1f - t) * AeroUiTokens.PanelWidth, 0f);
    }

    void SetPageInteraction(bool data, bool map)
    {
        if (dataGroup != null) { dataGroup.interactable = data; dataGroup.blocksRaycasts = data; }
        if (mapGroup != null) { mapGroup.interactable = map; mapGroup.blocksRaycasts = map; }
    }

    public void PlayReveal()
    {
        if (reveal == null) reveal = GetComponent<HudReveal>();
        if (reveal != null) reveal.Play();
    }

    void Create(GameObject card)
    {
        var rect = (RectTransform)card.transform;
        rect.sizeDelta = new Vector2(AeroUiTokens.PanelWidth, AeroUiTokens.PanelHeight);
        var group = card.GetComponent<CanvasGroup>();
        if (group == null) group = card.AddComponent<CanvasGroup>();
        group.alpha = 1f;
        group.interactable = true;
        group.blocksRaycasts = true;
        reveal = card.AddComponent<HudReveal>();

        var glass = AddPanelImage(card.transform, "GlassBase", LoadGlassSprite(), Vector2.zero,
            new Vector2(AeroUiTokens.PanelWidth, AeroUiTokens.PanelHeight), new Color(.04f, .065f, .07f, .94f));
        glass.type = Image.Type.Sliced;
        glass.pixelsPerUnitMultiplier = 4f;
        glass.material = null;
        GlassSurface = glass;
        glass.gameObject.AddComponent<AeroGlassSurface>().Initialize(glass.color);

        var content = NewRect("Content", card.transform, Vector2.zero,
            new Vector2(AeroUiTokens.PanelWidth, AeroUiTokens.PanelHeight));
        content.SetAsLastSibling();
        content.gameObject.AddComponent<RectMask2D>();

        wordmark = Text(content, "Wordmark", "", new Vector2(-344f, 172f), new Vector2(180f, 40f),
            26f, AeroUiFonts.Interface, AeroUiTokens.Ink, TextAlignmentOptions.Left, 0f, 0f);
        // Ultra-low-opacity disclosure watermark keeps demo honesty without cluttering real-device optics.
        sourceLabel = Text(card.transform, "DataSource", "模拟数据", new Vector2(-344f, 172f),
            new Vector2(124f, 28f), 16f, AeroUiFonts.Interface,
            new Color(0.75f, 0.92f, 0.87f, 0.18f), TextAlignmentOptions.Left, 0f, 0f);

        SkyButton = ActionButton(card.transform, "OpenSkyMap", "开启天空", new Vector2(0, 172),
            new Vector2(44, 40), new Vector3(44, 40, 8));
        SkyButton.gameObject.SetActive(false);

        PalmDockButton = ActionButton(card.transform, "TogglePalmDock", "掌心", new Vector2(226f, 172f),
            new Vector2(44f, 44f), new Vector3(52f, 52f, 8f));
        PalmDockButton.GetComponentInChildren<TextMeshProUGUI>(true).font = AeroUiFonts.Interface;
        AeroUiIcons.Apply(PalmDockButton, "hand-open", 22);
        PalmDockButton.onClick.AddListener(() => { if (boundHud != null) boundHud.ToggleMainInPalm(); });

        SettingsButton = ActionButton(card.transform, "ToggleSettings", "设置", new Vector2(278f, 172f),
            new Vector2(44f, 44f), new Vector3(52f, 52f, 8f));
        settingsLabel = SettingsButton.GetComponentInChildren<TextMeshProUGUI>(true);
        settingsLabel.font = AeroUiFonts.Interface;
        settingsLabel.characterSpacing = 0f;
        AeroUiIcons.Apply(SettingsButton, "settings", 24);

        var close = new GameObject("MainClose", typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider));
        close.transform.SetParent(card.transform, false);
        var closeRect = (RectTransform)close.transform;
        closeRect.sizeDelta = new Vector2(44f, 44f);
        closeRect.anchoredPosition = new Vector2(330f, 172f);
        closeFill = close.GetComponent<Image>();
        closeFill.sprite = LoadGlassSprite();
        closeFill.pixelsPerUnitMultiplier = 12f;
        closeFill.type = Image.Type.Sliced;
        closeFill.color = AeroUiTokens.ButtonFill;
        closeFill.raycastTarget = true;
        close.GetComponent<BoxCollider>().size = new Vector3(52f, 52f, 8f);
        CloseButton = close.GetComponent<Button>();
        CloseButton.targetGraphic = closeFill;
        CloseButton.transition = Selectable.Transition.None;
        closeLabel = Text(close.transform, "CloseLabel", "关闭", Vector2.zero,
            new Vector2(44f, 36f), 22f, AeroUiFonts.Interface, AeroUiTokens.Ink,
            TextAlignmentOptions.Center, 0f, 0f, true);
        AeroUiIcons.Apply(CloseButton, "close", 24);

        // Smartphone-style edge pager arrows + bottom dots.
        MapButton = ActionButton(card.transform, "ToggleMap", "切换", new Vector2(416f, -4f),
            new Vector2(48f, 48f), new Vector3(64f, 64f, 8f));
        AeroUiIcons.Apply(MapButton, "arrow-right", 22);
        var MapButtonFill = MapButton.GetComponent<Image>();
        MapButtonFill.sprite = AeroUiSprites.Dot;
        MapButtonFill.type = Image.Type.Simple;
        PaintPager(MapButton, false);
        PrevPageButton = ActionButton(card.transform, "PrevPage", "切换", new Vector2(-416f, -4f),
            new Vector2(48f, 48f), new Vector3(64f, 64f, 8f));
        AeroUiIcons.Apply(PrevPageButton, "arrow-right", 22);
        PrevPageButton.transform.Find("ActionIcon").localEulerAngles = new Vector3(0f, 0f, 180f);
        var PrevPageButtonFill = PrevPageButton.GetComponent<Image>();
        PrevPageButtonFill.sprite = AeroUiSprites.Dot;
        PrevPageButtonFill.type = Image.Type.Simple;
        PaintPager(PrevPageButton, false);
        PrevPageButton.onClick.AddListener(() => ShowMap(!mapMode));

        pageDots[0] = AddPanelImage(card.transform, "PageDot0", AeroUiSprites.Pill,
            new Vector2(-14f, -196f), new Vector2(22f, 6f), AeroUiTokens.Mint);
        pageDots[1] = AddPanelImage(card.transform, "PageDot1", AeroUiSprites.Dot,
            new Vector2(14f, -196f), new Vector2(6f, 6f), new Color(1f, 1f, 1f, .28f));

        // Page 1: Airy fitness load + 3 built-in thumbnail viewport presets.
        dataBody = NewRect("DataContent", content, Vector2.zero,
            new Vector2(AeroUiTokens.PanelWidth, AeroUiTokens.PanelHeight));
        dataGroup = dataBody.gameObject.AddComponent<CanvasGroup>();

        timerLabel = Text(dataBody, "SessionTimer", "00:00", new Vector2(-314f, 120f), new Vector2(116f, 38f),
            28f, AeroUiFonts.SemiBold, AeroUiTokens.Ink, TextAlignmentOptions.Left, 0f, 0f);
        heartLabel = CompactMetric(dataBody, "HeartRate", "142", "BPM", -166f, 120f, 54f);
        CompactMetric(dataBody, "Pace", "5:20", "/km", -16f, 120f, 58f);
        distanceLabel = CompactMetric(dataBody, "Distance", "3.20", "km", 136f, 120f, 58f);

        for (int i = 0; i < 5; i++)
        {
            var seg = AddPanelImage(dataBody, "ZoneBar" + i, AeroUiSprites.White,
                new Vector2(-314f, 74f), new Vector2(120f, 18f), ZoneColors[i]);
            zoneBars[i] = seg.rectTransform;
            zoneLabels[i] = Text(dataBody, "ZonePct" + i, $"Z{i + 1}",
                new Vector2(-252f + i * 126f, 46f), new Vector2(110f, 24f), 16f,
                AeroUiFonts.Interface, AeroUiTokens.Secondary, TextAlignmentOptions.Center, 0f, 0f, true);
        }

        PauseButton = HubButton(dataBody, "SessionPause", "暂停", new Vector2(-254f, -8f),
            new Vector2(118f, 40f), 18f, ToggleSessionPause);
        AeroUiIcons.Label(PauseButton, "pause", "暂停", 18, 18);
        pauseLabel = PauseButton.GetComponentInChildren<TextMeshProUGUI>(true);
        pauseLabel.font = AeroUiFonts.Interface;
        LapButton = HubButton(dataBody, "SessionLap", "计段", new Vector2(-126f, -8f),
            new Vector2(110f, 40f), 18f, RecordSessionLap);
        AeroUiIcons.Label(LapButton, "steps", "计段", 18, 18);
        lapLabel = LapButton.GetComponentInChildren<TextMeshProUGUI>(true);
        lapLabel.font = AeroUiFonts.Interface;
        MarkButton = HubButton(dataBody, "SessionMark", "标点", new Vector2(-4f, -8f),
            new Vector2(110f, 40f), 18f, RecordSessionMark);
        AeroUiIcons.Label(MarkButton, "pushpin", "标点", 18, 18);
        markLabel = MarkButton.GetComponentInChildren<TextMeshProUGUI>(true);
        markLabel.font = AeroUiFonts.Interface;
        StopButton = HubButton(dataBody, "SessionStop", "停止", new Vector2(118f, -8f),
            new Vector2(104f, 40f), 18f, StopSession);
        stopLabel = StopButton.GetComponentInChildren<TextMeshProUGUI>(true);
        StopButton.gameObject.SetActive(false);

        string[] presetNames = { "轻巡模式", "全显模式", "清空视野" };
        for (int i = 0; i < 3; i++)
        {
            int mode = i;
            PresetCards[i] = BuildPresetCard(dataBody, i, presetNames[i], new Vector2(-212f + i * 212f, -88f), () =>
            {
                if (boundHud != null && boundHud.Layout != null) boundHud.Layout.ApplyViewportMode(mode);
                RefreshHub();
            });
        }

        Text(dataBody, "HardwareSummary", "双动脉PPG 优 · ANT+ 2 · 11h", new Vector2(-314f, -162f),
            new Vector2(360f, 28f), 16f, AeroUiFonts.Interface, AeroUiTokens.Secondary,
            TextAlignmentOptions.Left, 0f, 0f);
        ManageWidgetsButton = HubButton(dataBody, "ManageWidgets", "管理组件 →", new Vector2(240f, -162f),
            new Vector2(150f, 44f), 17f, () => { if (boundHud != null) boundHud.OpenLayoutTools(false); });
        manageLabel = ManageWidgetsButton.GetComponentInChildren<TextMeshProUGUI>(true);
        ManageWidgetsButton.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);

        Route = new AeroRouteDemo();
        MapView = AeroMapView.Build(content, Route);
        mapGroup = MapView.gameObject.AddComponent<CanvasGroup>();
        MapView.NavRequested += ToggleNavigation;
        SettingsView = AeroHudSettingsView.Build(content);
        AeroUiIcons.Label(MapView.AdvanceButton, "arrow-right", "下一站", 18, 18);
        SettingsButton.onClick.AddListener(ToggleSettings);
        MapButton.onClick.AddListener(() => ShowMap(!mapMode));
        ShowMap(false);
    }

    Button BuildPresetCard(Transform parent, int index, string caption, Vector2 pos, Action click)
    {
        var size = new Vector2(196f, 96f);
        var btn = HubButton(parent, "PresetCard" + index, "", pos, size, 16f, click);
        btn.GetComponentInChildren<TextMeshProUGUI>(true).enabled = false;
        btn.GetComponent<Image>().color = AeroUiTokens.ToolSectionFill;
        // Thin outline borders reflect active/hover state without nested background cards.
        presetBorders[index, 0] = AddPanelImage(btn.transform, "Top", AeroUiSprites.White, new Vector2(0, size.y * .5f), new Vector2(size.x, 2f), AeroUiTokens.Hairline);
        presetBorders[index, 1] = AddPanelImage(btn.transform, "Bottom", AeroUiSprites.White, new Vector2(0, -size.y * .5f), new Vector2(size.x, 2f), AeroUiTokens.Hairline);
        presetBorders[index, 2] = AddPanelImage(btn.transform, "Left", AeroUiSprites.White, new Vector2(-size.x * .5f, 0), new Vector2(2f, size.y), AeroUiTokens.Hairline);
        presetBorders[index, 3] = AddPanelImage(btn.transform, "Right", AeroUiSprites.White, new Vector2(size.x * .5f, 0), new Vector2(2f, size.y), AeroUiTokens.Hairline);

        var thumb = NewRect("Thumb", btn.transform, new Vector2(0, 14f), new Vector2(128f, 40f));
        Color wire = new Color(1f, 1f, 1f, .24f);
        if (index == 0)
        {
            AddPanelImage(thumb, "L", AeroUiSprites.Pill, new Vector2(-42f, 2f), new Vector2(30f, 18f), AeroUiTokens.Mint);
            AddPanelImage(thumb, "R", AeroUiSprites.Pill, new Vector2(42f, 2f), new Vector2(30f, 18f), AeroUiTokens.Mint);
        }
        else if (index == 1)
        {
            for (int k = 0; k < 4; k++)
                AddPanelImage(thumb, "M" + k, AeroUiSprites.Pill, new Vector2(-45f + k * 30f, 9f), new Vector2(22f, 14f), AeroUiTokens.Mint);
            AddPanelImage(thumb, "Bar", AeroUiSprites.Pill, new Vector2(0f, -10f), new Vector2(96f, 6f), AeroUiTokens.Secondary);
        }
        else
        {
            AddPanelImage(thumb, "E1", AeroUiSprites.White, new Vector2(0f, 14f), new Vector2(90f, 1.5f), wire);
            AddPanelImage(thumb, "E2", AeroUiSprites.White, new Vector2(0f, -14f), new Vector2(90f, 1.5f), wire);
            AddPanelImage(thumb, "E3", AeroUiSprites.White, new Vector2(-45f, 0f), new Vector2(1.5f, 28f), wire);
            AddPanelImage(thumb, "E4", AeroUiSprites.White, new Vector2(45f, 0f), new Vector2(1.5f, 28f), wire);
        }
        Text(btn.transform, "PresetCaption", caption, new Vector2(0f, -28f), new Vector2(168f, 26f),
            18f, AeroUiFonts.Interface, AeroUiTokens.Ink, TextAlignmentOptions.Center, 0f, 0f, true);
        return btn;
    }

    Button HubButton(Transform parent, string name, string caption, Vector2 pos, Vector2 size, float fontSize, Action click)
    {
        var button = ActionButton(parent, name, caption, pos, size, new Vector3(size.x + 4f, size.y + 6f, 8f));
        var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        label.font = AeroUiFonts.Interface;
        label.fontSize = fontSize;
        label.characterSpacing = 0f;
        label.overflowMode = TextOverflowModes.Ellipsis;
        button.onClick.AddListener(() => click());
        hubButtons.Add(button);
        return button;
    }

    static TextMeshProUGUI CompactMetric(Transform parent, string name, string value, string unit, float x, float y, float valueWidth)
    {
        var label = Text(parent, name, value, new Vector2(x, y), new Vector2(valueWidth, 34f),
            24f, AeroUiFonts.SemiBold, AeroUiTokens.Ink, TextAlignmentOptions.Left, 0f, 0f);
        Text(parent, name + "Unit", unit, new Vector2(x + valueWidth + 2f, y - 3f), new Vector2(46f, 24f),
            16f, AeroUiFonts.Medium, AeroUiTokens.Secondary, TextAlignmentOptions.Left, 0f, 0f);
        return label;
    }

    internal static Button ActionButton(Transform parent, string name, string label, Vector2 position,
        Vector2 size, Vector3 hitSize)
    {
        var image = AddPanelImage(parent, name, AeroUiSprites.Pill, position, size, AeroUiTokens.ButtonFill);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;
        image.sprite = Resources.Load<Sprite>("JetStyle/RoundedRect");
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 12f;
        image.gameObject.AddComponent<BoxCollider>().size = hitSize;
        Text(image.transform, name + "Label", label, Vector2.zero, size - new Vector2(12, 8), 22,
            AeroUiFonts.SemiBold, AeroUiTokens.Ink, TextAlignmentOptions.Center, 2, 0, true);
        return button;
    }

    static Sprite LoadGlassSprite()
    {
        var sprite = Resources.Load<Sprite>("JetStyle/RoundedRect");
        if (sprite == null) Debug.LogWarning("[AeroUI] JetStyle/RoundedRect missing");
        return sprite;
    }

    internal static RectTransform NewRect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    internal static Image AddPanelImage(Transform parent, string name, Sprite sprite, Vector2 position,
        Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.type = Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
        if (sprite == null) image.enabled = false;
        return image;
    }

    static void Hairline(Transform parent, string name, Vector2 position, float width, float height = 2.5f)
    {
        var image = AddPanelImage(parent, name, AeroUiSprites.White, position, new Vector2(width, height), AeroUiTokens.Hairline);
        image.color = AeroUiTokens.Hairline;
    }

    internal static TextMeshProUGUI Text(Transform parent, string name, string content, Vector2 position,
        Vector2 size, float fontSize, TMP_FontAsset font, Color color,
        TextAlignmentOptions alignment, float tracking, float verticalOffset,
        bool centered = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = centered ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0.5f);
        rect.anchoredPosition = position + new Vector2(0f, verticalOffset);
        rect.sizeDelta = new Vector2(size.x, Mathf.Max(size.y, fontSize * 1.6f));
        var text = go.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.characterSpacing = tracking;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.raycastTarget = false;
        text.margin = Vector4.zero;
        text.extraPadding = true;
        text.UpdateMeshPadding();
        AeroLocalizationRuntime.Bind(text, content);
        return text;
    }
}
