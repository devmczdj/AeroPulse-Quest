using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

// One instance per metric, created before direct-touch input caches its buttons.
public sealed class AeroWidgetCatalog : MonoBehaviour
{
    public sealed class Item
    {
        public string Id;
        public string Title;
        public Transform Root;
        public bool Interactive;
        public UnityEngine.UI.Button EntryButton;
        public UnityEngine.UI.Button CloseButton;
        public UnityEngine.UI.Button RecallButton;
        internal TextMeshProUGUI Status;
    }

    public IReadOnlyList<Item> Items => items;
    public Transform CatalogRoot { get; private set; }
    public UnityEngine.UI.Button DoneButton { get; private set; }
    public UnityEngine.UI.Button ComponentsTab { get; private set; }
    public UnityEngine.UI.Button ProfilesTab { get; private set; }
    public RectTransform ComponentsPage { get; private set; }
    public RectTransform DemoPage { get; private set; }
    public UnityEngine.UI.Button BasicPageButton { get; private set; }
    public UnityEngine.UI.Button DemoPageButton { get; private set; }
    public bool ShowingDemos => DemoPage.gameObject.activeSelf;
    public RectTransform ProfilesPage { get; private set; }
    public bool ShowingProfiles { get; private set; }
    public bool KeepOpen { get; private set; }
    public int LayerMask { get; private set; } = 7;
    public UnityEngine.UI.Button[] LayerButtons { get; private set; }
    public UnityEngine.UI.Button KeepOpenButton { get; private set; }
    public UnityEngine.UI.Button RecallButton { get; private set; }
    public bool PlacementFixed { get; private set; }
    public Transform LayerControls { get; private set; }
    public UnityEngine.UI.Button CloseButton { get; private set; }
    public UnityEngine.UI.Button CatalogBarClose { get; private set; }
    public AeroDragHandle CatalogMoveHandle { get; private set; }
    public AeroDragHandle CatalogDepthHandle { get; private set; }
    public AeroDragHandle CatalogScaleHandle { get; private set; }
    public Action<AeroEditLayer> LayerRequested;
    public Action RecallRequested;
    public Action PageChanged;
    bool modal,handAvailable;
    TextMeshProUGUI catalogHint;
    public bool IsOpen => CatalogRoot != null && CatalogRoot.gameObject.activeInHierarchy && catalogCanvas!=null && catalogCanvas.enabled;
    Canvas catalogCanvas;
    public Action<string> Requested;
    public Action<string> WidgetCloseRequested;
    public Action<string> WidgetRecallRequested;
    public Action<Transform> WidgetResized;
    public Action Finished;
    public Action Hidden;

    readonly List<Item> items = new List<Item>();
    Camera viewCamera;
    PinchHudExperiment catalogOwner;
    UnityEngine.UI.Image catalogChromeBar;
    bool catalogChromeExpanded;
    float catalogChromeBlend, catalogChromeTimer;
    const float CatalogBarWidth = 300f;
    const float CatalogBarY = -PanelHeight * .5f - 36f;
    AeroRouteDemo route;
    TextMeshProUGUI nextValue, nextDetail, timerValue, timerDetail, heartValue, heartZone, distanceValue;
    AeroHudView sessionView;
    UnityEngine.UI.Image timerDot, heartArc;
    RectTransform distanceFill;
    static Sprite gaugeRingSprite;
    float sessionStart;
    int lastElapsedSecond = -1, lastTimerLen = -1;
    const float PanelWidth = 540f;
    const float PanelHeight = 700f;
    const float PanelScale = .00065f;
    const float MetricPadX = 20f;
    const float MetricMinWidth = 220f;
    const float MetricMaxWidth = 420f;
    const float MetricMinHeight = 148f;

    public void BindSession(AeroHudView view)
    {
        if (sessionView != null) sessionView.SessionChanged -= SyncTimerSession;
        sessionView = view;
        if (sessionView != null) sessionView.SessionChanged += SyncTimerSession;
        SyncTimerSession();
    }

    void SyncTimerSession()
    {
        if (sessionView == null) return;
        if (timerDetail != null)
        {
            timerDetail.text = sessionView.SessionPaused
                ? $"已暂停 · 第 {sessionView.SessionLap} 段"
                : $"第 {sessionView.SessionLap} 段 · 运行中";
            FitMetricCard((RectTransform)timerValue.transform.parent);
        }
        if (timerDot != null)
            timerDot.color = sessionView.SessionPaused ? AeroUiTokens.Amber : AeroUiTokens.Mint;
        SyncLiveMetrics();
    }

    static bool Visible(TextMeshProUGUI text) => text && text.canvas && text.canvas.isActiveAndEnabled;

    void SyncLiveMetrics()
    {
        if (sessionView == null) return;
        float hr = sessionView.SimulatedHeartRate;
        if (Visible(heartValue))
        {
            heartValue.text = Mathf.RoundToInt(hr).ToString();
            if (heartArc != null) heartArc.fillAmount = Mathf.InverseLerp(60f, 200f, hr);
            if (heartZone != null) heartZone.text = "Z" + (sessionView.CurrentHeartZone() + 1);
        }
        if (!Visible(distanceValue)) return;
        distanceValue.text = sessionView.SimulatedDistanceKm.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        SyncDistanceBar(((RectTransform)distanceValue.transform.parent).rect.width - MetricPadX * 2f);
    }

    public static AeroWidgetCatalog Build(Camera camera, AeroRouteDemo route, PinchHudExperiment owner = null)
    {
        var catalog = new GameObject("WidgetCatalogController").AddComponent<AeroWidgetCatalog>();
        catalog.viewCamera = camera;
        catalog.route = route;
        catalog.sessionStart = Time.unscaledTime;
        catalog.Create(owner);
        if (route != null) route.Changed += catalog.Refresh;
        catalog.Refresh();
        catalog.UpdateTimer();
        catalog.SetOpen(false);
        return catalog;
    }

    void Create(PinchHudExperiment owner)
    {
        catalogOwner = owner;
        CatalogRoot = CreateCanvas("WidgetCatalog", new Vector2(PanelWidth, PanelHeight), PanelScale);
        catalogCanvas=CatalogRoot.GetComponent<Canvas>();catalogCanvas.sortingOrder=100;
        CatalogRoot.gameObject.AddComponent<BoxCollider>().size=new Vector3(PanelWidth,PanelHeight,3);
        Backing(CatalogRoot, new Vector2(PanelWidth, PanelHeight),true);
        CloseButton = AeroHudView.ActionButton(CatalogRoot, "CatalogClose", "关闭", new Vector2(250, 330),
            new Vector2(40, 40), new Vector3(48, 48, 8));
        AeroUiIcons.Apply(CloseButton, "close", 28);
        RoundButton(CloseButton, 6f);
        CloseButton.onClick.AddListener(() => { if (!modal) Hidden?.Invoke(); });
        CreateLayerControls();
        var chrome = AeroHudView.AddPanelImage(CatalogRoot, "CatalogChromeBar", Resources.Load<Sprite>("JetStyle/RoundedRect"),
            new Vector2(0f, CatalogBarY), new Vector2(76f, 6f), new Color(1f, 1f, 1f, .84f));
        chrome.type = UnityEngine.UI.Image.Type.Sliced; chrome.pixelsPerUnitMultiplier = 3f; chrome.raycastTarget = false;
        catalogChromeBar = chrome;
        CatalogMoveHandle = ToolHandle("CatalogMove", new Vector2(0f, CatalogBarY), new Vector2(110f, 38f), "grip-vertical", "环绕", false, false);
        CatalogDepthHandle = ToolHandle("CatalogDepth", new Vector2(-CatalogBarWidth * .5f + 26f, CatalogBarY), new Vector2(40f, 36f), "crosshair", "远近", true, false);
        ToolHandle("CatalogScale", new Vector2(296, -384), new Vector2(52, 52), "move-diagonal", "缩放", false, true);
        CatalogBarClose = AeroHudView.ActionButton(CatalogRoot, "CatalogBarClose", "关闭",
            new Vector2(CatalogBarWidth * .5f - 26f, CatalogBarY), new Vector2(40f, 36f), new Vector3(46f, 56f, 8f));
        AeroUiIcons.Apply(CatalogBarClose, "close", 20);
        CatalogBarClose.GetComponent<UnityEngine.UI.Image>().color = Color.clear;
        CatalogBarClose.onClick.AddListener(() => { if (!modal) Hidden?.Invoke(); });
        CatalogBarClose.gameObject.SetActive(false);
        ApplyCatalogChrome(false);
        ComponentsTab = Tab("ComponentsTab", "组件", -117, false);
        ProfilesTab = Tab("ProfilesTab", "档案", 117, true);
        ComponentsPage = AeroHudView.NewRect("ComponentsPage", CatalogRoot, new Vector2(0,-55), new Vector2(460, 320));
        DemoPage = AeroHudView.NewRect("DemoRows", ComponentsPage, Vector2.zero, ComponentsPage.sizeDelta);
        DemoPage.gameObject.SetActive(false);
        ProfilesPage = AeroHudView.NewRect("ProfilesPage", CatalogRoot, new Vector2(0,-55), new Vector2(460, 320));
        ProfilesPage.gameObject.SetActive(false);
        catalogHint=Label(ComponentsPage, "CatalogHint", "左侧选择组件；右侧可关闭或召回", new Vector2(-222, 140), new Vector2(428, 28), 20, AeroUiTokens.Secondary);

        heartValue = AddItem("heart", "心率", "heart-pulse", "142", "BPM · 模拟数据");
        AddHeartGauge((RectTransform)heartValue.transform.parent);
        var paceValue = AddItem("pace", "配速", "fast-forward", "5:20", "/km · 模拟数据");
        AddPaceBar((RectTransform)paceValue.transform.parent);
        distanceValue = AddItem("distance", "距离", "map", "3.20", "km · 模拟数据");
        AddDistanceBar((RectTransform)distanceValue.transform.parent);
        nextValue = AddItem("next", "下一站", "arrow-right", "", "示意路线");
        nextValue.font = AeroUiFonts.Interface;
        nextValue.fontSize = 32;
        nextDetail = nextValue.transform.parent.Find("Disclosure").GetComponent<TextMeshProUGUI>();
        nextDetail.fontSize = 20;
        FitMetricCard((RectTransform)nextValue.transform.parent);
        timerValue = AddItem("timer", "会话计时", "rotate-ccw", "00:00", "应用运行时长");
        timerDetail = timerValue.transform.parent.Find("Disclosure").GetComponent<TextMeshProUGUI>();
        timerDot = AeroHudView.AddPanelImage(timerValue.transform.parent, "TimerDot", AeroUiSprites.Dot,
            new Vector2(18f, 44f), new Vector2(8f, 8f), AeroUiTokens.Mint);

        AddDemo("zoom", "远景望远镜", "crosshair", new Vector2(420, 290),
            root => AeroTelephotoCamera.Build(root, viewCamera));
        AddDemo("elevation", "5 站赛段海拔", "map", new Vector2(420, 220),
            root => AeroDemoCards.BuildElevation(root, route));
        AddDemo("fusion", "双动脉纠偏", "heart-pulse", new Vector2(420, 220),
            AeroDemoCards.BuildFusion);
        AddDemo("temple", "镜腿手势演示", "hand-open", new Vector2(420, 220),
            root => AeroDemoCards.BuildTemple(root, owner));

        BasicPageButton = PageButton("BasicWidgets", "基础指标", -117, false);
        DemoPageButton = PageButton("DemoWidgets", "演示拓展", 117, true);
        DoneButton = FooterButton("CatalogDone", "完成编辑", "check", new Vector2(0, -285), new Vector2(460, 46),
            () => Finished?.Invoke());
        RefreshTabs(null, null);
    }

    void CreateLayerControls()
    {
        LayerControls = AeroHudView.NewRect("EditorToolsHeader", CatalogRoot, new Vector2(0, 252), new Vector2(460, 112));
        LayerControls.gameObject.AddComponent<BoxCollider>().size=new Vector3(460,112,3);
        LayerButtons = new UnityEngine.UI.Button[3];
        string[] names = { "环境", "手部", "面前" }, icons = { "cube", "hand-open", "vr-headset" };
        for (int i = 0; i < LayerButtons.Length; i++)
        {
            var layer = (AeroEditLayer)i;
            LayerButtons[i] = ToolButton("EditLayer" + layer, names[i], new Vector2((i - 1) * 155, 28), new Vector2(150, 40),
                () => { if (!modal) LayerRequested?.Invoke(layer); });
            AeroUiIcons.Label(LayerButtons[i], icons[i], names[i], 22);
        }
        RecallButton = ToolButton("RecallCatalog", "回到面前", new Vector2(-119, -28), new Vector2(222, 40),
            () => { if (!modal) RecallRequested?.Invoke(); });
        AeroUiIcons.Label(RecallButton, "crosshair", "回到面前", 22);
        KeepOpenButton = ToolButton("KeepToolsOpen", "保持打开", new Vector2(119, -28), new Vector2(222, 40),
            () => { if (!modal) SetKeepOpen(!KeepOpen); });
        AeroUiIcons.Label(KeepOpenButton, "pushpin-off", "保持打开", 22);
    }

    static void RoundButton(UnityEngine.UI.Button button, float ppu)
    {
        var image = button != null ? button.GetComponent<UnityEngine.UI.Image>() : null;
        if (image != null) image.pixelsPerUnitMultiplier = ppu;
    }

    UnityEngine.UI.Button ToolButton(string name, string title, Vector2 position, Vector2 size, Action action)
    {
        var button = AeroHudView.ActionButton(LayerControls, name, title, position, size, new Vector3(size.x, size.y + 4, 8));
        var text = button.GetComponentInChildren<TextMeshProUGUI>(true);
        text.font = AeroUiFonts.Interface; text.characterSpacing = 0; text.fontSize = 22;
        RoundButton(button, 6f);
        button.onClick.AddListener(() => action());
        return button;
    }

    UnityEngine.UI.Button FooterButton(string name, string label, string icon, Vector2 position, Vector2 size, Action action)
    {
        var button = AeroHudView.ActionButton(CatalogRoot, name, label, position, size, new Vector3(size.x, size.y + 6, 8));
        AeroUiIcons.Label(button, icon, label, 22);
        RoundButton(button, 6f);
        button.onClick.AddListener(() => action());
        return button;
    }

    AeroDragHandle ToolHandle(string name, Vector2 position, Vector2 size, string icon, string caption, bool depth, bool resize)
    {
        var image = AeroHudView.AddPanelImage(CatalogRoot, name, Resources.Load<Sprite>("JetStyle/RoundedRect"), position, size, AeroUiTokens.ButtonFill);
        image.type = UnityEngine.UI.Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 4f;
        image.gameObject.AddComponent<BoxCollider>().size = new Vector3(size.x + 8, size.y + 8, 8);
        AeroHudView.AddPanelImage(image.transform, "Icon", AeroUiIcons.Get(icon),
            Vector2.zero, new Vector2(24, 24), AeroUiTokens.Ink);
        var label = AeroHudView.Text(image.transform, "Caption", caption, Vector2.zero, new Vector2(64, 30),
            18, AeroUiFonts.Interface, AeroUiTokens.Ink, TextAlignmentOptions.Center, 0, 0, true);
        label.enabled = false;
        var handle = image.gameObject.AddComponent<AeroDragHandle>();
        handle.CatalogMove = true; handle.Depth = depth; handle.Resize = resize;
        if (resize) CatalogScaleHandle = handle;
        return handle;
    }

    public void UpdateChrome(AeroDragHandle rayL, AeroDragHandle rayR, UnityEngine.UI.Button btnL, UnityEngine.UI.Button btnR, float dt)
    {
        if (!IsOpen || modal || CatalogRoot == null || catalogChromeBar == null) return;
        var nearL = catalogOwner != null && catalogOwner.Near != null ? catalogOwner.Near.HoverLeft : null;
        var nearR = catalogOwner != null && catalogOwner.Near != null ? catalogOwner.Near.HoverRight : null;
        bool hovered = rayL == CatalogMoveHandle || rayR == CatalogMoveHandle || nearL == CatalogMoveHandle || nearR == CatalogMoveHandle ||
            (catalogChromeExpanded && (rayL == CatalogDepthHandle || rayR == CatalogDepthHandle || nearL == CatalogDepthHandle || nearR == CatalogDepthHandle ||
                btnL == CatalogBarClose || btnR == CatalogBarClose));
        bool prev = catalogChromeExpanded;
        float clampedDt = Mathf.Clamp(dt, 0f, .25f);
        if (hovered) { catalogChromeExpanded = true; catalogChromeTimer = .5f; }
        else if (catalogChromeExpanded)
        {
            catalogChromeTimer -= clampedDt;
            if (catalogChromeTimer <= 0f) catalogChromeExpanded = false;
        }
        if (prev != catalogChromeExpanded) ApplyCatalogChrome(catalogChromeExpanded);
        float target = catalogChromeExpanded ? 1f : 0f;
        if (!Mathf.Approximately(catalogChromeBlend, target))
        {
            catalogChromeBlend = Mathf.MoveTowards(catalogChromeBlend, target, Mathf.Clamp01(dt * 10f));
            LerpCatalogChrome(catalogChromeBlend);
        }
        if (CatalogBarClose != null && CatalogBarClose.gameObject.activeInHierarchy)
        {
            bool closeHover = btnL == CatalogBarClose || btnR == CatalogBarClose;
            CatalogBarClose.GetComponent<UnityEngine.UI.Image>().color = closeHover ? AeroUiTokens.ButtonHover : Color.clear;
            AeroUiIcons.Tint(CatalogBarClose, closeHover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        }
    }

    void ApplyCatalogChrome(bool expanded)
    {
        if (CatalogMoveHandle != null)
        {
            CatalogMoveHandle.gameObject.SetActive(true);
            ((RectTransform)CatalogMoveHandle.transform).sizeDelta = expanded ? new Vector2(CatalogBarWidth - 104f, 38f) : new Vector2(110f, 38f);
            var col = CatalogMoveHandle.GetComponent<BoxCollider>();
            if (col != null) col.size = expanded ? new Vector3(CatalogBarWidth - 100f, 56f, 8f) : new Vector3(CatalogBarWidth + 32f, 72f, 8f);
            var img = CatalogMoveHandle.GetComponent<UnityEngine.UI.Image>();
            if (img != null) img.color = Color.clear;
            var icon = CatalogMoveHandle.transform.Find("Icon");
            if (icon != null) icon.gameObject.SetActive(expanded);
        }
        if (CatalogDepthHandle != null)
        {
            CatalogDepthHandle.gameObject.SetActive(expanded);
            var img = CatalogDepthHandle.GetComponent<UnityEngine.UI.Image>();
            if (img != null) img.color = Color.clear;
        }
        if (CatalogBarClose != null)
        {
            CatalogBarClose.gameObject.SetActive(expanded);
            CatalogBarClose.interactable = expanded;
        }
        LerpCatalogChrome(catalogChromeBlend);
    }

    void LerpCatalogChrome(float t)
    {
        if (catalogChromeBar == null) return;
        catalogChromeBar.rectTransform.sizeDelta = Vector2.Lerp(new Vector2(76f, 6f), new Vector2(CatalogBarWidth, 44f), t);
        catalogChromeBar.color = Color.Lerp(new Color(1f, 1f, 1f, .84f), new Color(.04f, .07f, .08f, .92f), t);
    }

    public void SetEditingView(int mask)
    {
        LayerMask = mask;
        RefreshHint();RefreshTabs(null, null);
    }

    public void SetHandAvailable(bool value)
    {if(handAvailable==value)return;handAvailable=value;RefreshHint();}
    void RefreshHint()
    {if(catalogHint!=null)catalogHint.text=(LayerMask&4)!=0&&!handAvailable?"手部未追踪，请抬起左手":"点按添加，捏合拖出";}

    public void SetKeepOpen(bool value)
    {
        KeepOpen = value;
        AeroUiIcons.Set(KeepOpenButton, value ? "pushpin" : "pushpin-off");
        RefreshTabs(null, null);
    }

    UnityEngine.UI.Button Tab(string name, string title, float x, bool profiles)
    {
        var button = AeroHudView.ActionButton(CatalogRoot, name, title, new Vector2(x, 168), new Vector2(226, 44), new Vector3(226, 48, 8));
        var text = button.GetComponentInChildren<TextMeshProUGUI>(true);
        text.font = AeroUiFonts.Interface; text.characterSpacing = 0;
        RoundButton(button, 6f);
        button.onClick.AddListener(() => SetPage(profiles));
        return button;
    }

    public void SetPage(bool profiles)
    {
        if (modal) return;
        ShowingProfiles = profiles;
        ComponentsPage.gameObject.SetActive(!profiles);
        ProfilesPage.gameObject.SetActive(profiles);
        RefreshTabs(null, null);
        PageChanged?.Invoke();
        Physics.SyncTransforms();
    }

    UnityEngine.UI.Button PageButton(string name, string title, float x, bool demos)
    {
        var button = AeroDemoCards.Action(ComponentsPage, name, title, new Vector2(x, -180), new Vector2(226, 38),
            () => SetDemoPage(demos));
        RoundButton(button, 6f);
        return button;
    }

    public void SetDemoPage(bool demos)
    {
        if (modal) return;
        DemoPage.gameObject.SetActive(demos);
        foreach (var item in items)
            if (!item.Interactive) item.EntryButton.transform.parent.gameObject.SetActive(!demos);
        RefreshTabs(null, null);
        PageChanged?.Invoke();
        Physics.SyncTransforms();
    }

    public void SetModal(bool value)
    {
        modal = value;
        ComponentsTab.interactable = ProfilesTab.interactable = DoneButton.interactable = !value;
        ComponentsTab.gameObject.SetActive(!value);ProfilesTab.gameObject.SetActive(!value);
        DoneButton.gameObject.SetActive(!value);
        LayerControls.gameObject.SetActive(!value);
        if (value)
        {
            catalogChromeExpanded = false; catalogChromeTimer = 0f; catalogChromeBlend = 0f;
            if (catalogChromeBar != null) catalogChromeBar.gameObject.SetActive(false);
            if (CatalogBarClose != null) { CatalogBarClose.gameObject.SetActive(false); CatalogBarClose.interactable = false; }
            if (CatalogMoveHandle != null) CatalogMoveHandle.gameObject.SetActive(false);
            if (CatalogDepthHandle != null) CatalogDepthHandle.gameObject.SetActive(false);
            if (CatalogScaleHandle != null) CatalogScaleHandle.gameObject.SetActive(false);
        }
        else
        {
            if (catalogChromeBar != null) catalogChromeBar.gameObject.SetActive(true);
            if (CatalogScaleHandle != null) CatalogScaleHandle.gameObject.SetActive(true);
            ApplyCatalogChrome(false);
        }
        foreach (var button in LayerButtons) button.interactable = !value;
        RecallButton.interactable = KeepOpenButton.interactable = !value;
        RefreshTabs(null, null);
    }

    public void RefreshTabs(UnityEngine.UI.Button left, UnityEngine.UI.Button right)
    {
        PaintButton(ComponentsTab, !ShowingProfiles, left, right);
        PaintButton(ProfilesTab, ShowingProfiles, left, right);
        PaintButton(DoneButton, false, left, right);
        PaintButton(BasicPageButton, !ShowingDemos, left, right);
        PaintButton(DemoPageButton, ShowingDemos, left, right);
        foreach (var item in items)
        {
            PaintButton(item.CloseButton, false, left, right);
            PaintButton(item.RecallButton, false, left, right);
        }
        if (LayerButtons == null) return;
        for (int i = 0; i < LayerButtons.Length; i++)
            PaintButton(LayerButtons[i], (LayerMask & (1 << i)) != 0, left, right);
        PaintButton(RecallButton, false, left, right);
        PaintButton(KeepOpenButton, KeepOpen, left, right);
    }

    static void PaintButton(UnityEngine.UI.Button button, bool selected, UnityEngine.UI.Button left, UnityEngine.UI.Button right)
    {
        if (button == null) return;
        button.GetComponent<UnityEngine.UI.Image>().color = !button.interactable ? new Color(.06f, .08f, .08f, .6f)
            : button == left || button == right ? AeroUiTokens.ButtonHover
            : selected ? new Color(.2f, .31f, .28f, 1) : AeroUiTokens.ButtonFill;
        button.GetComponentInChildren<TextMeshProUGUI>(true).color = button.interactable ? AeroUiTokens.Ink : AeroUiTokens.Tertiary;
    }

    TextMeshProUGUI AddItem(string id, string title, string iconName, string value, string disclosure)
    {
        var root = CreateCanvas("Widget_" + id, new Vector2(MetricMinWidth, MetricMinHeight), .00075f);
        if (viewCamera != null)
        {
            root.position = viewCamera.transform.TransformPoint(new Vector3(0, 0, .8f));
            root.rotation = HudSoftFollow.ComputeFacing(root.position, viewCamera.transform.position, viewCamera.transform.rotation);
        }
        Backing(root, new Vector2(MetricMinWidth, MetricMinHeight));
        float contentX = -MetricMinWidth * .5f + MetricPadX;
        float contentW = MetricMinWidth - MetricPadX * 2f;
        Label(root, "Title", title, new Vector2(contentX, 44), new Vector2(contentW, 34), 24, AeroUiTokens.Secondary);
        var valueLabel = AeroHudView.Text(root, "Value", value, new Vector2(contentX, 0), new Vector2(contentW, 58),
            40, AeroUiFonts.SemiBold, AeroUiTokens.Ink, TextAlignmentOptions.Left, 0, 0);
        Label(root, "Disclosure", disclosure, new Vector2(contentX, -46), new Vector2(contentW, 30), 22, AeroUiTokens.Secondary);
        FitMetricCard(root);

        AddRow(id, title, iconName, root, false);
        return valueLabel;
    }

    void AddHeartGauge(RectTransform root)
    {
        if (gaugeRingSprite == null)
        {
            var tex = GazeInteractor.MakeRingTexture();
            gaugeRingSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * .5f);
        }
        var gauge = AeroHudView.NewRect("HeartGauge", root, new Vector2(62f, 0f), new Vector2(52f, 52f));
        AeroHudView.AddPanelImage(gauge, "RingBg", gaugeRingSprite, Vector2.zero, new Vector2(52f, 52f),
            new Color(1f, 1f, 1f, .16f));
        heartArc = AeroHudView.AddPanelImage(gauge, "RingFill", gaugeRingSprite, Vector2.zero, new Vector2(52f, 52f),
            AeroUiTokens.Mint);
        heartArc.type = UnityEngine.UI.Image.Type.Filled;
        heartArc.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
        heartArc.fillOrigin = (int)UnityEngine.UI.Image.Origin360.Top;
        heartArc.fillClockwise = true;
        heartArc.fillAmount = Mathf.InverseLerp(60f, 200f, 142f);
        heartZone = AeroHudView.Text(gauge, "ZoneLabel", "Z3", Vector2.zero, new Vector2(40f, 24f),
            16f, AeroUiFonts.Interface, AeroUiTokens.Mint, TextAlignmentOptions.Center, 0f, 0f, true);
    }

    void AddPaceBar(RectTransform root)
    {
        float barW = MetricMinWidth - MetricPadX * 2f;
        var bar = AeroHudView.NewRect("PaceBar", root, new Vector2(0f, -66f), new Vector2(barW, 10f));
        AeroHudView.AddPanelImage(bar, "Track", AeroUiSprites.White, Vector2.zero, new Vector2(barW, 4f),
            new Color(1f, 1f, 1f, .16f));
        AeroHudView.AddPanelImage(bar, "TargetTick", AeroUiSprites.White, Vector2.zero, new Vector2(2f, 10f),
            AeroUiTokens.Secondary);
        AeroHudView.AddPanelImage(bar, "CurrentDot", AeroUiSprites.Dot, new Vector2(18f, 0f), new Vector2(8f, 8f),
            AeroUiTokens.Mint);
    }

    void AddDistanceBar(RectTransform root)
    {
        float barW = MetricMinWidth - MetricPadX * 2f;
        var bar = AeroHudView.NewRect("DistanceBar", root, new Vector2(0f, -66f), new Vector2(barW, 6f));
        AeroHudView.AddPanelImage(bar, "Track", AeroUiSprites.White, Vector2.zero, new Vector2(barW, 4f),
            new Color(1f, 1f, 1f, .16f));
        distanceFill = AeroHudView.AddPanelImage(bar, "Fill", AeroUiSprites.White, Vector2.zero, new Vector2(barW, 4f),
            AeroUiTokens.Mint).rectTransform;
        SyncDistanceBar(barW);
    }

    void SyncDistanceBar(float barW)
    {
        if (distanceFill == null) return;
        float progress = route != null && route.CurrentIndex > 0 && route.Count > 1
            ? Mathf.Clamp01(route.CurrentIndex / (float)(route.Count - 1))
            : 3.20f / 5.6f;
        float fw = barW * progress;
        distanceFill.anchoredPosition = new Vector2(-barW * .5f + fw * .5f, 0f);
        distanceFill.sizeDelta = new Vector2(fw, 4f);
    }

    void FitMetricCard(RectTransform root)
    {
        if (root == null) return;
        var title = root.Find("Title")?.GetComponent<TextMeshProUGUI>();
        var value = root.Find("Value")?.GetComponent<TextMeshProUGUI>();
        var disclosure = root.Find("Disclosure")?.GetComponent<TextMeshProUGUI>();
        float maxW = 0f;
        if (title != null) maxW = Mathf.Max(maxW, title.GetPreferredValues(title.text).x);
        if (value != null) maxW = Mathf.Max(maxW, value.GetPreferredValues(value.text).x);
        if (disclosure != null) maxW = Mathf.Max(maxW, disclosure.GetPreferredValues(disclosure.text).x);
        float width = Mathf.Clamp(Mathf.Ceil(maxW) + MetricPadX * 2f, MetricMinWidth, MetricMaxWidth);
        var nextSize = new Vector2(width, MetricMinHeight);
        bool sizeChanged = Mathf.Abs(root.sizeDelta.x - nextSize.x) >= .5f || Mathf.Abs(root.sizeDelta.y - nextSize.y) >= .5f;
        if (sizeChanged) root.sizeDelta = nextSize;
        var backing = root.Find("Backing") as RectTransform;
        if (backing != null) backing.sizeDelta = nextSize;
        var col = root.GetComponent<BoxCollider>();
        if (col != null) col.size = new Vector3(width, MetricMinHeight, 3f);
        float contentW = width - MetricPadX * 2f;
        foreach (var label in new[] { title, value, disclosure })
        {
            if (label == null) continue;
            var rt = label.rectTransform;
            rt.anchoredPosition = new Vector2(-width * .5f + MetricPadX, rt.anchoredPosition.y);
            rt.sizeDelta = new Vector2(contentW, rt.sizeDelta.y);
        }
        var paceBar = root.Find("PaceBar") as RectTransform;
        if (paceBar != null)
        {
            paceBar.sizeDelta = new Vector2(contentW, paceBar.sizeDelta.y);
            var track = paceBar.Find("Track") as RectTransform;
            if (track != null) track.sizeDelta = new Vector2(contentW, track.sizeDelta.y);
        }
        var distBar = root.Find("DistanceBar") as RectTransform;
        if (distBar != null)
        {
            distBar.sizeDelta = new Vector2(contentW, distBar.sizeDelta.y);
            var track = distBar.Find("Track") as RectTransform;
            if (track != null) track.sizeDelta = new Vector2(contentW, track.sizeDelta.y);
            SyncDistanceBar(contentW);
        }
        if (sizeChanged) WidgetResized?.Invoke(root);
    }

    void AddDemo(string id, string title, string icon, Vector2 size, Action<RectTransform> build)
    {
        var root = CreateCanvas("Widget_" + id, size, .00075f);
        root.gameObject.SetActive(false);
        Backing(root, size, true);
        build(root);
        AddRow(id, title, icon, root, true);
    }

    void AddRow(string id, string title, string iconName, RectTransform root, bool demo)
    {
        const int basicCount = 5;
        var row = AeroHudView.NewRect("CatalogRow_" + id, demo ? DemoPage : ComponentsPage,
            new Vector2(0, 100 - (demo ? items.Count - basicCount : items.Count) * 56), new Vector2(460, 52));
        var rowBacking = AeroHudView.AddPanelImage(row, "RowBacking", Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero, new Vector2(460, 52), AeroUiTokens.ToolSectionFill);
        rowBacking.type = UnityEngine.UI.Image.Type.Sliced;
        rowBacking.pixelsPerUnitMultiplier = 8;
        rowBacking.gameObject.AddComponent<AeroGlassSurface>().Initialize(rowBacking.color);
        var entry = AeroHudView.ActionButton(row, "CatalogEntry_" + id, title,
            new Vector2(-70, 0), new Vector2(288, 46), new Vector3(288, 52, 8));
        var titleLabel = entry.GetComponentInChildren<TextMeshProUGUI>(true);
        titleLabel.font = AeroUiFonts.Interface;
        titleLabel.fontSize = 24;
        titleLabel.characterSpacing = 0;
        titleLabel.alignment = TextAlignmentOptions.Left;
        titleLabel.rectTransform.pivot = new Vector2(0, .5f);
        titleLabel.rectTransform.anchoredPosition = new Vector2(-100, 0);
        titleLabel.rectTransform.sizeDelta = new Vector2(134, 44);
        var icon = AeroHudView.AddPanelImage(entry.transform, "MetricIcon", AeroUiIcons.Get(iconName),
            new Vector2(-130, 0), new Vector2(28, 28), AeroUiTokens.Ink);
        icon.preserveAspect = true;
        var status = AeroHudView.Text(entry.transform, "EntryStatus", "添加", new Vector2(85, 0), new Vector2(72, 38),
            22, AeroUiFonts.Interface, AeroUiTokens.Mint, TextAlignmentOptions.Center, 0, 0, true);
        var recallButton = RowActionButton(row, "CatalogWidgetRecall_" + id, "召回", "rotate-ccw", 121,
            () => WidgetRecallRequested?.Invoke(id));
        var closeButton = RowIconButton(row, "CatalogWidgetClose_" + id, 195,
            () => WidgetCloseRequested?.Invoke(id));
        entry.gameObject.AddComponent<AeroDragHandle>().CatalogId = id;
        entry.onClick.AddListener(() => Requested?.Invoke(id));

        items.Add(new Item
        {
            Id = id, Title = title, Root = root, EntryButton = entry, Interactive = demo,
            CloseButton = closeButton, RecallButton = recallButton, Status = status
        });
        root.gameObject.SetActive(false);
    }

    UnityEngine.UI.Button RowActionButton(Transform parent, string name, string label, string icon, float x, Action action)
    {
        var button = AeroHudView.ActionButton(parent, name, label, new Vector2(x, 0),
            new Vector2(82, 42), new Vector3(84, 48, 8));
        AeroUiIcons.Label(button, icon, label, 18);
        button.onClick.AddListener(() => action());
        return button;
    }

    UnityEngine.UI.Button RowIconButton(Transform parent, string name, float x, Action action)
    {
        var button = AeroHudView.ActionButton(parent, name, "关闭", new Vector2(x, 0),
            new Vector2(42, 42), new Vector3(46, 48, 8));
        AeroUiIcons.Apply(button, "close", 22);
        button.onClick.AddListener(() => action());
        return button;
    }

    internal RectTransform CreateCanvas(string name, Vector2 size, float scale)
    {
        var rect = AeroHudView.NewRect(name, null, Vector2.zero, size);
        rect.localScale = Vector3.one * scale;
        var canvas = rect.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = viewCamera;
        rect.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
        return rect;
    }

    static void Backing(Transform parent, Vector2 size,bool opaque=false)
    {
        var backing = AeroHudView.AddPanelImage(parent, "Backing", Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero, size, opaque?AeroUiTokens.ToolPanelFill:AeroUiTokens.ToolSectionFill);
        backing.type = UnityEngine.UI.Image.Type.Sliced;
        backing.pixelsPerUnitMultiplier = 4;
        backing.gameObject.AddComponent<AeroGlassSurface>().Initialize(backing.color);
    }

    static TextMeshProUGUI Label(Transform parent, string name, string text, Vector2 position, Vector2 size, float fontSize, Color color)
    {
        return AeroHudView.Text(parent, name, text, position, size, fontSize, AeroUiFonts.Interface,
            color, TextAlignmentOptions.Left, 0, 0);
    }

    public void SetOpen(bool open, bool reposition = true)
    {
        if (CatalogRoot == null) return;
        bool wasOpen = IsOpen;
        if (open)
        {
            if (reposition && !PlacementFixed) PlaceCatalog();
            Refresh();
            PageChanged?.Invoke();
            if (!wasOpen)
            {
                catalogChromeExpanded = false; catalogChromeTimer = 0f; catalogChromeBlend = 0f;
                ApplyCatalogChrome(false);
            }
        }
        CatalogRoot.gameObject.SetActive(open);
        Physics.SyncTransforms();
    }

    public void Refresh()
    {
        foreach (var item in items)
        {
            bool visible = item.Root != null && item.Root.gameObject.activeSelf;
            item.Status.text = visible ? "编辑" : "添加";
            item.Status.color = visible ? AeroUiTokens.Secondary : AeroUiTokens.Mint;
            // Existing items stay clickable so a request selects their current instance.
            item.EntryButton.interactable = true;
            item.CloseButton.gameObject.SetActive(visible);
            item.RecallButton.gameObject.SetActive(visible);
        }
        if (nextValue == null) return;
        bool hasNext = route != null && route.NextIndex >= 0;
        nextValue.text = hasNext ? route.StopAt(route.NextIndex).DisplayName : route?.NextLegSummary ?? "—";
        nextDetail.text = "示意路线";
        if (hasNext)
        {
            var leg = route.Current;
            var climb = leg.NextClimbMeters > 0 ? $"+{leg.NextClimbMeters}m · " : "";
            nextDetail.text = FormattableString.Invariant($"{climb}{leg.NextLegKm:0.0}km · 示意路线");
        }
        FitMetricCard((RectTransform)nextValue.transform.parent);
        var distRoot = items.Find(item => item.Id == "distance")?.Root as RectTransform;
        if (distRoot != null) SyncDistanceBar(distRoot.rect.width - MetricPadX * 2f);
        RefreshTabs(null, null);
    }

    public void SetItemVisible(string id, bool visible)
    {
        foreach (var item in items)
        {
            if (item.Id != id) continue;
            item.Root.gameObject.SetActive(visible);
            if (visible) RefreshReadouts();
            Refresh();
            Physics.SyncTransforms();
            return;
        }
    }

    public void ResetWidgets()
    {
        foreach (var item in items)
            if (item.Root != null) item.Root.gameObject.SetActive(false);
        Refresh();
        Physics.SyncTransforms();
    }

    bool settlingScale;
    public void SetCatalogScale(float scale)
    {
        CatalogRoot.localScale = Vector3.one * Mathf.Clamp(scale, PanelScale * .7f, PanelScale * 1.6f);
    }

    void Update()
    {
        // The session continues when the main HUD is closed.
        if (sessionView != null) sessionView.TickSession(Time.unscaledDeltaTime);
        UpdateTimer();
        if (!IsOpen || viewCamera == null || CatalogRoot == null) return;
        // Keep the projection plane fixed during a corner resize.
        if (catalogOwner != null && catalogOwner.Layout != null && catalogOwner.Layout.ResizingCatalog)
        {
            settlingScale = true;
            return;
        }
        var facing = HudSoftFollow.ComputeFacing(CatalogRoot.position, viewCamera.transform.position, viewCamera.transform.rotation);
        if (catalogOwner != null && catalogOwner.Layout != null && catalogOwner.Layout.Dragging) settlingScale = false;
        CatalogRoot.rotation = settlingScale
            ? Quaternion.RotateTowards(CatalogRoot.rotation, facing, 90f * Mathf.Min(Time.unscaledDeltaTime, .05f))
            : facing;
        if (settlingScale && Quaternion.Angle(CatalogRoot.rotation, facing) < .1f) settlingScale = false;
    }

    internal void RefreshReadouts()
    {
        lastElapsedSecond = -1;
        UpdateTimer();
    }

    void UpdateTimer()
    {
        if (timerValue == null) return;
        float elapsed = sessionView != null ? sessionView.SessionElapsed : Mathf.Max(0, Time.unscaledTime - sessionStart);
        int seconds = Mathf.FloorToInt(elapsed);
        if (seconds == lastElapsedSecond) return;
        lastElapsedSecond = seconds;
        SyncLiveMetrics();
        if (!Visible(timerValue)) return;
        timerValue.text = seconds >= 3600
            ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
            : $"{seconds / 60:00}:{seconds % 60:00}";
        if (timerValue.text.Length != lastTimerLen)
        {
            lastTimerLen = timerValue.text.Length;
            FitMetricCard((RectTransform)timerValue.transform.parent);
        }
    }

    public void RecallPlacement(){PlacementFixed=false;settlingScale=false;SetCatalogScale(PanelScale);PlaceCatalog();}
    public void FixPlacement(){PlacementFixed=true;}
    void PlaceCatalog()
    {
        if (viewCamera == null || CatalogRoot == null) return;
        CatalogRoot.position = viewCamera.transform.TransformPoint(new Vector3(0, -.05f, .55f));
        CatalogRoot.rotation = HudSoftFollow.ComputeFacing(CatalogRoot.position, viewCamera.transform.position, viewCamera.transform.rotation);
    }

    void OnDestroy()
    {
        if (route != null) route.Changed -= Refresh;
        if (sessionView != null) sessionView.SessionChanged -= SyncTimerSession;
        foreach (var item in items) DestroyRoot(item.Root);
        DestroyRoot(CatalogRoot);
    }

    static void DestroyRoot(Transform root)
    {
        if (root == null) return;
        if (Application.isPlaying) Destroy(root.gameObject);
        else DestroyImmediate(root.gameObject);
    }
}
