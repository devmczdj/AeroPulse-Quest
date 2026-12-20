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
    public AeroRouteDemo Route { get; private set; }
    public AeroMapView MapView { get; private set; }
    public Button SkyButton { get; private set; }
    public Button SettingsButton { get; private set; }
    public AeroHudSettingsView SettingsView { get; private set; }
    public bool IsSettingsOpen => SettingsView != null && SettingsView.gameObject.activeSelf;
    public bool IsMapOpen => !IsSettingsOpen && mapMode;

    public bool SessionPaused { get; private set; }
    public int SessionLap { get; private set; } = 1;
    public int SessionMarks { get; private set; }
    public float SessionElapsed { get; private set; }
    public event Action SessionChanged;

    public Button PauseButton { get; private set; }
    public Button LapButton { get; private set; }
    public Button MarkButton { get; private set; }

    static readonly (string id, string label)[] HubWidgets =
    {
        ("heart", "心率"), ("pace", "配速"), ("distance", "距离"),
        ("next", "下一站"), ("timer", "计时"), ("zoom", "望远镜"),
        ("elevation", "海拔"), ("fusion", "纠偏"),
    };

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
    readonly Image[] routeDots = new Image[5];
    readonly Image[] routeCores = new Image[5];
    readonly TextMeshProUGUI[] routeLabels = new TextMeshProUGUI[5];
    RectTransform routeFill;

    readonly Button[] profileSlots = new Button[3];
    readonly string[] profileSlotIds = new string[3];
    readonly Button[] widgetButtons = new Button[8];
    readonly List<Button> hubButtons = new List<Button>(18);
    Button moreProfilesButton, manageButton;
    PinchHudExperiment boundHud;

    bool mapMode, skyVisible, layoutEditing;
    Button lastLeft, lastRight;
    bool hoverInitialized;
    TextMeshProUGUI settingsLabel, wordmark, zoneHeading;
    RectTransform dataBody;
    TextMeshProUGUI sourceLabel, mapButtonLabel, nextSummaryLabel;
    Image closeFill;
    TextMeshProUGUI closeLabel;
    HudReveal reveal;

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

    void RefreshSessionControls()
    {
        if (PauseButton == null) return;
        AeroUiIcons.Label(PauseButton, SessionPaused ? "play" : "pause", SessionPaused ? "开始" : "暂停", 18, 18);
        var label = PauseButton.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.font = AeroUiFonts.Interface;
        PaintHub(lastLeft, lastRight);
    }

    void Update()
    {
        if (SessionPaused) return;
        float dt = Time.unscaledDeltaTime;
        SessionElapsed += dt;
        zoneSeconds[2] += dt;
    }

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
        bool mapHover = left == MapButton || right == MapButton;
        MapButton.GetComponent<Image>().color = mapHover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
        mapButtonLabel.color = mapHover ? AeroUiTokens.Mint : AeroUiTokens.Ink;
        AeroUiIcons.Tint(MapButton, mapHover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        MapView.SetHover(left, right);
        bool settingsHover = left == SettingsButton || right == SettingsButton;
        SettingsButton.GetComponent<Image>().color = settingsHover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
        AeroUiIcons.Tint(SettingsButton, settingsHover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        SettingsView.SetHover(left, right);
        PaintHub(left, right);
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
        foreach (var button in new[] { MapButton, SettingsButton })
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
        dataBody.gameObject.SetActive(false);
        MapView.gameObject.SetActive(false);
        SettingsView.gameObject.SetActive(true);
        SettingsView.Refresh();
        sourceLabel.text = "";
        SetSettingsButton(true);
        if (SkyButton != null) SkyButton.gameObject.SetActive(false);
        MapButton.gameObject.SetActive(false);
        hoverInitialized = false;
        Physics.SyncTransforms();
    }

    public void ShowMap(bool show)
    {
        mapMode = show;
        wordmark.rectTransform.anchoredPosition = new Vector2(-344, 172);
        wordmark.text = show ? "路线" : "运动会话";
        RefreshSkyButton(skyVisible);
        MapButton.gameObject.SetActive(true);
        hoverInitialized = false;
        SettingsView.gameObject.SetActive(false);
        SetSettingsButton(false);
        dataBody.gameObject.SetActive(!show);
        MapView.gameObject.SetActive(show);
        sourceLabel.text = show ? "示意路线" : "模拟数据";
        AeroUiIcons.Label(MapButton, show ? "heart-pulse" : "map", show ? "数据" : "路线", 20, 20);
        mapButtonLabel = MapButton.GetComponentInChildren<TextMeshProUGUI>(true);
        RefreshHub();
        Physics.SyncTransforms();
    }

    public void RefreshHub()
    {
        RefreshZones();
        RefreshRouteProgress();
        var profiles = boundHud != null && boundHud.Profiles != null ? boundHud.Profiles.Store.Data.profiles : null;
        string activeId = boundHud != null && boundHud.Profiles != null ? boundHud.Profiles.Store.Data.activeId : null;
        for (int i = 0; i < profileSlots.Length; i++)
        {
            var btn = profileSlots[i];
            if (btn == null) continue;
            var label = btn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (profiles != null && i < profiles.Length)
            {
                profileSlotIds[i] = profiles[i].id;
                btn.gameObject.SetActive(true);
                string name = profiles[i].name;
                label.text = name.Length > 4 ? name.Substring(0, 4) : name;
            }
            else if (i == 0 && (profiles == null || profiles.Length == 0))
            {
                profileSlotIds[i] = null;
                btn.gameObject.SetActive(true);
                label.text = "管理档案";
            }
            else
            {
                profileSlotIds[i] = null;
                btn.gameObject.SetActive(false);
            }
        }
        if (moreProfilesButton != null)
            moreProfilesButton.gameObject.SetActive(profiles != null && profiles.Length > 0);
        PaintHub(lastLeft, lastRight);
    }

    void RefreshZones()
    {
        if (zoneBars[0] == null) return;
        float total = 0f;
        for (int i = 0; i < zoneSeconds.Length; i++) total += zoneSeconds[i];
        total = Mathf.Max(1f, total);
        const float barWidth = 360f, gap = 2f;
        float netWidth = barWidth - gap * 4f;
        float cursor = -344f;
        for (int i = 0; i < 5; i++)
        {
            float frac = zoneSeconds[i] / total;
            float w = Mathf.Max(14f, netWidth * frac);
            zoneBars[i].anchoredPosition = new Vector2(cursor + w * .5f, 16f);
            zoneBars[i].sizeDelta = new Vector2(w, 14f);
            cursor += w + gap;
            int pct = Mathf.RoundToInt(frac * 100f);
            zoneLabels[i].text = $"Z{i + 1} {pct}%";
            zoneLabels[i].color = i == 2 ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
        }
        if (zoneHeading != null) zoneHeading.text = "心率档位 · 当前 Z3";
    }

    void RefreshRouteProgress()
    {
        if (Route == null || routeDots[0] == null) return;
        if (nextSummaryLabel != null)
        {
            if (Route.NextIndex >= 0)
            {
                var next = Route.StopAt(Route.NextIndex);
                int etaMin = Mathf.Max(1, Mathf.RoundToInt(Route.Current.NextLegKm * 5.33f));
                string climb = Route.Current.NextClimbMeters > 0 ? $"+{Route.Current.NextClimbMeters}m · " : "";
                nextSummaryLabel.text = $"{next.DisplayName} {climb}预计 {etaMin}m";
            }
            else nextSummaryLabel.text = "已到终点";
        }
        float progress = Route.Count > 1 ? Route.CurrentIndex / (float)(Route.Count - 1) : 1f;
        if (routeFill != null)
        {
            float fw = 356f * progress;
            routeFill.anchoredPosition = new Vector2(-342f + fw * .5f, -82f);
            routeFill.sizeDelta = new Vector2(fw, 4f);
        }
        for (int i = 0; i < routeDots.Length; i++)
        {
            bool done = i < Route.CurrentIndex;
            bool cur = i == Route.CurrentIndex;
            routeDots[i].rectTransform.sizeDelta = cur ? new Vector2(14f, 14f) : new Vector2(10f, 10f);
            routeDots[i].color = cur ? AeroUiTokens.Ink : done ? AeroUiTokens.Mint : AeroUiTokens.Tertiary;
            routeCores[i].gameObject.SetActive(cur);
            routeLabels[i].color = cur || done ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
        }
    }

    void PaintHub(Button left, Button right)
    {
        string activeId = boundHud != null && boundHud.Profiles != null ? boundHud.Profiles.Store.Data.activeId : null;
        for (int i = 0; i < profileSlots.Length; i++)
        {
            var btn = profileSlots[i];
            if (btn == null || !btn.gameObject.activeSelf) continue;
            bool active = !string.IsNullOrEmpty(profileSlotIds[i]) && profileSlotIds[i] == activeId;
            bool hover = btn == left || btn == right;
            btn.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover
                : active ? new Color(.2f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
            btn.GetComponentInChildren<TextMeshProUGUI>(true).color =
                hover || active ? AeroUiTokens.Mint : AeroUiTokens.Ink;
        }
        for (int i = 0; i < widgetButtons.Length; i++)
        {
            var btn = widgetButtons[i];
            if (btn == null) continue;
            bool active = boundHud != null && boundHud.Layout != null &&
                boundHud.Layout.WidgetRoot(HubWidgets[i].id) is Transform w &&
                w.gameObject.activeSelf && !AeroWindowGenie.IsClosingOf(w);
            bool hover = btn == left || btn == right;
            btn.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover
                : active ? new Color(.2f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
            btn.GetComponentInChildren<TextMeshProUGUI>(true).color =
                hover || active ? AeroUiTokens.Mint : AeroUiTokens.Ink;
        }
        foreach (var extra in new[] { moreProfilesButton, manageButton })
        {
            if (extra == null) continue;
            bool hover = extra == left || extra == right;
            extra.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
            extra.GetComponentInChildren<TextMeshProUGUI>(true).color = hover ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
        }
        if (PauseButton != null)
        {
            bool hover = PauseButton == left || PauseButton == right;
            PauseButton.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover
                : SessionPaused ? new Color(.34f, .24f, .10f, 1f) : AeroUiTokens.ButtonFill;
            Color tint = hover ? AeroUiTokens.Mint : SessionPaused ? AeroUiTokens.Amber : AeroUiTokens.Ink;
            PauseButton.GetComponentInChildren<TextMeshProUGUI>(true).color = tint;
            AeroUiIcons.Tint(PauseButton, tint);
        }
        foreach (var sBtn in new[] { LapButton, MarkButton })
        {
            if (sBtn == null) continue;
            bool hover = sBtn == left || sBtn == right;
            sBtn.GetComponent<Image>().color = hover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
            Color tint = hover ? AeroUiTokens.Mint : AeroUiTokens.Ink;
            sBtn.GetComponentInChildren<TextMeshProUGUI>(true).color = tint;
            AeroUiIcons.Tint(sBtn, tint);
        }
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

        wordmark = Text(content, "Wordmark", "运动会话", new Vector2(-344f, 172f), new Vector2(180f, 40f),
            26f, AeroUiFonts.Interface, AeroUiTokens.Ink, TextAlignmentOptions.Left, 0f, 0f);
        sourceLabel = Text(card.transform, "DataSource", "模拟数据", new Vector2(-148f, 172f),
            new Vector2(124f, 32f), 18f, AeroUiFonts.Interface,
            new Color(0.75f, 0.92f, 0.87f, 0.96f), TextAlignmentOptions.Center, 0f, 0f, true);

        SkyButton = ActionButton(card.transform, "OpenSkyMap", "开启天空", new Vector2(0, 172),
            new Vector2(44, 40), new Vector3(44, 40, 8));
        SkyButton.gameObject.SetActive(false);

        MapButton = ActionButton(card.transform, "ToggleMap", "路线", new Vector2(194f, 172f),
            new Vector2(104f, 44f), new Vector3(110f, 52f, 8f));
        AeroUiIcons.Label(MapButton, "map", "路线", 20, 20);
        mapButtonLabel = MapButton.GetComponentInChildren<TextMeshProUGUI>(true);
        mapButtonLabel.font = AeroUiFonts.Interface;
        mapButtonLabel.characterSpacing = 0f;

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

        dataBody = NewRect("DataContent", content, Vector2.zero,
            new Vector2(AeroUiTokens.PanelWidth, AeroUiTokens.PanelHeight));
        Hairline(dataBody, "HeaderDivider", new Vector2(0f, 140f), 692f, 1.5f);
        Hairline(dataBody, "ColumnDivider", new Vector2(46f, 4f), 1.5f, 252f);
        Hairline(dataBody, "FooterDivider", new Vector2(0f, -134f), 692f, 1.5f);

        // Left Zone: Compact context metrics + HR zone bar + 5-stop route progress.
        MetricMini(dataBody, "Heart", "心率", "142", "BPM", -344f, 114f, 64f);
        MetricMini(dataBody, "Pace", "配速", "5:20", "/km", -212f, 114f, 66f);
        MetricMini(dataBody, "Distance", "距离", "3.20", "km", -78f, 114f, 66f);
        Hairline(dataBody, "MetricDivider", new Vector2(-162f, 66f), 364f, 1f);

        zoneHeading = Text(dataBody, "ZoneHeading", "心率档位 · 当前 Z3", new Vector2(-344f, 44f),
            new Vector2(360f, 26f), 18f, AeroUiFonts.Interface, AeroUiTokens.Secondary,
            TextAlignmentOptions.Left, 0f, 0f);
        for (int i = 0; i < 5; i++)
        {
            var seg = AddPanelImage(dataBody, "ZoneBar" + i, AeroUiSprites.White,
                new Vector2(-344f, 16f), new Vector2(68f, 14f), ZoneColors[i]);
            zoneBars[i] = seg.rectTransform;
            zoneLabels[i] = Text(dataBody, "ZonePct" + i, $"Z{i + 1}",
                new Vector2(-308f + i * 72f, -10f), new Vector2(68f, 24f), 16f,
                AeroUiFonts.Interface, AeroUiTokens.Secondary, TextAlignmentOptions.Center, 0f, 0f, true);
        }

        Hairline(dataBody, "RouteDivider", new Vector2(-162f, -32f), 364f, 1f);
        Text(dataBody, "RouteHeading", "赛段进度", new Vector2(-344f, -52f),
            new Vector2(92f, 26f), 18f, AeroUiFonts.Interface, AeroUiTokens.Secondary,
            TextAlignmentOptions.Left, 0f, 0f);
        nextSummaryLabel = Text(dataBody, "NextSummary", "示意路线", new Vector2(-248f, -52f),
            new Vector2(268f, 26f), 16f, AeroUiFonts.Interface, AeroUiTokens.Mint,
            TextAlignmentOptions.Right, 0f, 0f);
        AddPanelImage(dataBody, "RouteTrack", AeroUiSprites.White,
            new Vector2(-164f, -82f), new Vector2(356f, 4f), new Color(1f, 1f, 1f, .18f));
        routeFill = AddPanelImage(dataBody, "RouteFill", AeroUiSprites.White,
            new Vector2(-342f, -82f), new Vector2(1f, 4f), AeroUiTokens.Mint).rectTransform;
        for (int i = 0; i < 5; i++)
        {
            float sx = -342f + i * 89f;
            routeDots[i] = AddPanelImage(dataBody, "RouteStop" + i, AeroUiSprites.Dot,
                new Vector2(sx, -82f), new Vector2(10f, 10f), AeroUiTokens.Tertiary);
            routeCores[i] = AddPanelImage(dataBody, "RouteCore" + i, AeroUiSprites.Dot,
                new Vector2(sx, -82f), new Vector2(8f, 8f), AeroUiTokens.Mint);
            routeLabels[i] = Text(dataBody, "RouteCP" + i, $"CP{i + 1}",
                new Vector2(sx, -108f), new Vector2(54f, 24f), 16f, AeroUiFonts.Interface,
                AeroUiTokens.Secondary, TextAlignmentOptions.Center, 0f, 0f, true);
        }

        // Right Zone: Profile quick-switch + 3x3 spatial widget dispatch.
        Text(dataBody, "ProfilesHeading", "布局档案", new Vector2(64f, 116f), new Vector2(180f, 28f),
            18f, AeroUiFonts.Interface, AeroUiTokens.Secondary, TextAlignmentOptions.Left, 0f, 0f);
        moreProfilesButton = HubButton(dataBody, "MainMoreProfiles", "更多", new Vector2(314f, 116f),
            new Vector2(68f, 30f), 16f, () => { if (boundHud != null && boundHud.Profiles != null) boundHud.Profiles.OpenPicker(); });
        for (int i = 0; i < profileSlots.Length; i++)
        {
            int idx = i;
            profileSlots[i] = HubButton(dataBody, "MainProfile" + i, i == 0 ? "管理档案" : "",
                new Vector2(108f + i * 96f, 78f), new Vector2(88f, 38f), 18f, () =>
                {
                    if (boundHud == null || boundHud.Profiles == null) return;
                    if (!string.IsNullOrEmpty(profileSlotIds[idx])) boundHud.Profiles.ActivateFromMainCard(profileSlotIds[idx]);
                    else boundHud.OpenLayoutProfiles();
                });
        }

        Text(dataBody, "WidgetsHeading", "空间组件", new Vector2(64f, 40f), new Vector2(220f, 28f),
            18f, AeroUiFonts.Interface, AeroUiTokens.Secondary, TextAlignmentOptions.Left, 0f, 0f);
        for (int i = 0; i < HubWidgets.Length; i++)
        {
            string wid = HubWidgets[i].id;
            int col = i % 3;
            int row = i / 3;
            widgetButtons[i] = HubButton(dataBody, "MainWidget_" + wid, HubWidgets[i].label,
                new Vector2(108f + col * 96f, 4f - row * 46f), new Vector2(88f, 38f), 18f, () =>
                {
                    if (boundHud != null) boundHud.ToggleDailyWidget(wid);
                });
        }
        manageButton = HubButton(dataBody, "MainManageWidgets", "管理", new Vector2(300f, -88f),
            new Vector2(88f, 38f), 18f, () =>
            {
                if (boundHud != null) boundHud.OpenLayoutProfiles();
            });

        // Footer: Session controls (Pause/Lap/Mark) + single-line simulated hardware health.
        PauseButton = HubButton(dataBody, "SessionPause", "暂停", new Vector2(-296f, -170f),
            new Vector2(96f, 40f), 18f, ToggleSessionPause);
        AeroUiIcons.Label(PauseButton, "pause", "暂停", 18, 18);
        PauseButton.GetComponentInChildren<TextMeshProUGUI>(true).font = AeroUiFonts.Interface;
        LapButton = HubButton(dataBody, "SessionLap", "计段", new Vector2(-192f, -170f),
            new Vector2(92f, 40f), 18f, RecordSessionLap);
        AeroUiIcons.Label(LapButton, "steps", "计段", 18, 18);
        LapButton.GetComponentInChildren<TextMeshProUGUI>(true).font = AeroUiFonts.Interface;
        MarkButton = HubButton(dataBody, "SessionMark", "标点", new Vector2(-90f, -170f),
            new Vector2(92f, 40f), 18f, RecordSessionMark);
        AeroUiIcons.Label(MarkButton, "pushpin", "标点", 18, 18);
        MarkButton.GetComponentInChildren<TextMeshProUGUI>(true).font = AeroUiFonts.Interface;
        Text(dataBody, "HardwareSummary", "双动脉PPG 优 · ANT+ 2 · 11h 模拟", new Vector2(56f, -170f),
            new Vector2(296f, 30f), 16f, AeroUiFonts.Interface, AeroUiTokens.Secondary,
            TextAlignmentOptions.Right, 0f, 0f);

        Route = new AeroRouteDemo();
        MapView = AeroMapView.Build(content, Route);
        SettingsView = AeroHudSettingsView.Build(content);
        AeroUiIcons.Apply(MapView.AdvanceButton, "arrow-right", 36);
        SettingsButton.onClick.AddListener(ToggleSettings);
        MapButton.onClick.AddListener(() => ShowMap(!mapMode));
        ShowMap(false);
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

    static void MetricMini(Transform parent, string key, string caption, string value, string unit, float x, float y, float valueWidth)
    {
        Text(parent, key + "Label", caption, new Vector2(x, y), new Vector2(96f, 24f),
            16f, AeroUiFonts.Interface, AeroUiTokens.Secondary, TextAlignmentOptions.Left, 0f, 0f);
        Text(parent, key == "Heart" ? "HeartRate" : key, value, new Vector2(x, y - 30f), new Vector2(valueWidth, 38f),
            28f, AeroUiFonts.SemiBold, AeroUiTokens.Ink, TextAlignmentOptions.Left, 0f, 0f);
        Text(parent, key + "Unit", unit, new Vector2(x + valueWidth + 2f, y - 33f), new Vector2(46f, 24f),
            16f, AeroUiFonts.Medium, AeroUiTokens.Secondary, TextAlignmentOptions.Left, 0f, 0f);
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
        return text;
    }
}
