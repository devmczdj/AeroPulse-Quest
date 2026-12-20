using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.UI;

// Right hand opens editing tools; the existing left-hand entry still owns HUD visibility.
[DefaultExecutionOrder(-15)]
public sealed class AeroHandToolsEntry : MonoBehaviour
{
    public Transform Root { get; private set; }
    public UnityEngine.UI.Button Button { get; private set; }
    public bool AnchorTracked { get; private set; }
    public bool Visible => Root != null && Root.gameObject.activeSelf && Button.gameObject.activeSelf;
    public Pose Surface { get; private set; }
    public bool ActivatedThisFrame => activatedFrame == Time.frameCount;

    Camera eye;
    PinchHudExperiment owner;
    XRHandSubsystem subsystem;
    readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
    HandBackTouchGate gate;
    float holdTime;
    UnityEngine.UI.Image fill;
    bool paused, touchHover;
    UnityEngine.UI.Button hoverLeft;
    int activatedFrame = -1;

    public const string ShortcutsPreferenceKey = "AeroPulse.RightHandShortcuts";
    const string DefaultShortcuts = "box,fov,hud,sky";
    const int MinShortcuts = 1, MaxShortcuts = 6;
    const float CellW = 52f, CellH = 46f, GapX = 8f, GapY = 8f, PadX = 12f, PadY = 10f;

    public readonly struct ShortcutSpec
    {
        public readonly string Id, Label, Icon;
        public ShortcutSpec(string id, string label, string icon) { Id = id; Label = label; Icon = icon; }
    }

    public static readonly ShortcutSpec[] Specs =
    {
        new ShortcutSpec("box", "框选", "zoom-scan"),
        new ShortcutSpec("fov", "视场", "binoculars"),
        new ShortcutSpec("hud", "主卡", "browser"),
        new ShortcutSpec("sky", "天空", "globe"),
        new ShortcutSpec("zoom", "望远", "telescope"),
        new ShortcutSpec("elevation", "海拔", "elevation-profile"),
        new ShortcutSpec("fusion", "纠偏", "heart-pulse"),
        new ShortcutSpec("brightness", "亮度", "sun"),
        new ShortcutSpec("profiles", "档案", "browser"),
    };

    readonly UnityEngine.UI.Button[] dockButtons = new UnityEngine.UI.Button[Specs.Length];
    readonly List<string> pinned = new List<string>(MaxShortcuts);
    RectTransform dock;
    UnityEngine.UI.Image dockGlass;
    BoxCollider dockCollider;
    UnityEngine.UI.Button hoverRight;

    public UnityEngine.UI.Button BoxTool { get; private set; }
    public AeroSpatialLab Lab { get; private set; }
    public bool Selecting { get; private set; }
    public bool HasDailyShortcuts => Root != null && Root.gameObject.activeSelf && dock != null && dock.gameObject.activeSelf;
    public IReadOnlyList<string> PinnedShortcuts => pinned;
    public bool IsPinned(string id) => pinned.Contains(id);
    public bool IsDailyControl(Transform t) => owner != null && !owner.Layout.Editing && t != null && dock != null && t.IsChildOf(dock);
    public UnityEngine.UI.Button DockButton(string id)
    {
        for (int i = 0; i < Specs.Length; i++) if (Specs[i].Id == id) return dockButtons[i];
        return null;
    }

    RectTransform preview;
    CanvasGroup previewGroup;
    float previewFade;
    const float PreviewFadeDuration = 0.12f;
    readonly RectTransform[] borders = new RectTransform[4];
    TextMeshProUGUI estimate;
    Vector3 first;
    bool ready, drawing;
    float elapsed;

    static UnityEngine.UI.Image AddGlass(Transform parent, string name, Vector2 size)
    {
        var image = AeroHudView.AddPanelImage(parent, name, Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero, size, AeroUiTokens.ToolPanelFill);
        image.type = UnityEngine.UI.Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 3f;
        image.gameObject.AddComponent<AeroGlassSurface>().Initialize(image.color);
        return image;
    }

    static UnityEngine.UI.Button MakeIconAction(Transform parent, string name, string label, string icon,
        Vector2 position, Vector2 size, float iconSize, System.Action action)
    {
        var btn = AeroDemoCards.Action(parent, name, label, position, size, action);
        var text = btn.GetComponentInChildren<TextMeshProUGUI>(true);
        text.fontSize = 15;
        AeroUiIcons.Apply(btn, icon, iconSize);
        return btn;
    }

    void BuildSelection()
    {
        dock = AeroHudView.NewRect("RightDock", Root, Vector2.zero, new Vector2(180, 120));
        dockCollider = dock.gameObject.AddComponent<BoxCollider>();
        dockCollider.size = new Vector3(180, 120, 3);
        dockGlass = AddGlass(dock, "RightDockGlass", dock.sizeDelta);
        BoxTool = MakeIconAction(dock, "BoxZoom", "框选", "zoom-scan", Vector2.zero,
            new Vector2(CellW, CellH), 24, () => { if (Selecting) CancelBox(); else BeginBox(); });
        preview = AeroHudView.NewRect("SelectionPlane", null, Vector2.zero, Vector2.one);
        preview.localScale = Vector3.one * .001f;
        var canvas = preview.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = eye;
        previewGroup = preview.gameObject.AddComponent<CanvasGroup>();
        for (int i = 0; i < 4; i++)
            borders[i] = AeroHudView.AddPanelImage(preview, "Edge", AeroUiSprites.White, Vector2.zero, Vector2.one, AeroUiTokens.Mint).rectTransform;
        estimate = AeroDemoCards.Label(preview, "Estimate", "", 0, 0, 150, 40, 26, AeroUiTokens.Ink, true);
        preview.gameObject.SetActive(false);
    }

    void BuildDock()
    {
        dockButtons[0] = BoxTool;
        dockButtons[1] = Lab.Tool;
        for (int i = 2; i < Specs.Length; i++)
        {
            var spec = Specs[i];
            string id = spec.Id;
            dockButtons[i] = MakeIconAction(dock, "RightShortcut_" + id, spec.Label, spec.Icon, Vector2.zero,
                new Vector2(CellW, CellH), 24, () => RunShortcut(id));
        }
        LoadShortcuts();
    }

    public Transform ShortcutOrigin(string id)
    {
        if (Root == null || !Root.gameObject.activeInHierarchy) return null;
        var btn = id == "fov" ? Lab?.Tool : DockButton(id);
        return btn != null && btn.gameObject.activeInHierarchy ? btn.transform : null;
    }

    void RunShortcut(string id)
    {
        if (owner == null || unavailable || owner.Layout.Editing) return;
        switch (id)
        {
            case "profiles": owner.Profiles.ToggleQuickPicker(); break;
            case "hud": owner.ToggleFromHand(ShortcutOrigin("hud")); break;
            case "sky": owner.ToggleSkyMap(); break;
            case "zoom": owner.ToggleDailyWidget("zoom"); break;
            case "elevation": owner.ToggleDailyWidget("elevation"); break;
            case "fusion": owner.ToggleDailyWidget("fusion"); break;
            case "brightness": owner.RefreshSettings(owner.GlassOpacity.CycleReadabilityPreset()); break;
        }
        owner.ClearPresses();
        Paint();
    }

    bool IsShortcutActive(string id)
    {
        if (owner == null) return false;
        switch (id)
        {
            case "box": return Selecting;
            case "fov": return Lab != null && (Lab.HasVisibleUi || Lab.Selected >= 0);
            case "profiles": return owner.Profiles != null && owner.Profiles.QuickOpen;
            case "hud": return owner.IsCardOpen;
            case "sky": return owner.Sky != null && owner.Sky.Visible;
            case "zoom": return owner.Layout != null && owner.Layout.WidgetRoot("zoom").gameObject.activeSelf && !AeroWindowGenie.IsClosingOf(owner.Layout.WidgetRoot("zoom"));
            case "elevation": return owner.Layout != null && owner.Layout.WidgetRoot("elevation").gameObject.activeSelf && !AeroWindowGenie.IsClosingOf(owner.Layout.WidgetRoot("elevation"));
            case "fusion": return owner.Layout != null && owner.Layout.WidgetRoot("fusion").gameObject.activeSelf && !AeroWindowGenie.IsClosingOf(owner.Layout.WidgetRoot("fusion"));
            case "brightness": return owner.GlassOpacity != null && owner.GlassOpacity.ReadabilityPresetActive;
            default: return false;
        }
    }

    void LoadShortcuts()
    {
        pinned.Clear();
        string raw = PlayerPrefs.GetString(ShortcutsPreferenceKey, DefaultShortcuts);
        foreach (string part in raw.Split(','))
        {
            string id = part.Trim();
            if (string.IsNullOrEmpty(id) || pinned.Contains(id) || pinned.Count >= MaxShortcuts) continue;
            if (System.Array.Exists(Specs, s => s.Id == id)) pinned.Add(id);
        }
        if (pinned.Count == 0)
            foreach (string id in DefaultShortcuts.Split(',')) pinned.Add(id);
        LayoutDock();
        Paint();
    }

    void SaveShortcuts()
    {
        PlayerPrefs.SetString(ShortcutsPreferenceKey, string.Join(",", pinned));
        PlayerPrefs.Save();
    }

    void LayoutDock()
    {
        if (dock == null) return;
        int count = Mathf.Max(1, pinned.Count);
        int cols = count == 4 ? 2 : Mathf.Min(3, count);
        int rows = (count + cols - 1) / cols;
        float gridW = cols * CellW + (cols - 1) * GapX;
        float gridH = rows * CellH + (rows - 1) * GapY;
        var dockSize = new Vector2(gridW + PadX * 2f, gridH + PadY * 2f);
        dock.sizeDelta = dockSize;
        if (dockCollider != null) dockCollider.size = new Vector3(dockSize.x, dockSize.y, 3f);
        if (dockGlass != null) dockGlass.rectTransform.sizeDelta = dockSize;
        float gridStartX = -gridW * 0.5f + CellW * 0.5f;
        float gridStartY = (rows - 1) * 0.5f * (CellH + GapY);
        for (int i = 0; i < Specs.Length; i++)
        {
            var btn = dockButtons[i];
            if (btn == null) continue;
            int idx = pinned.IndexOf(Specs[i].Id);
            bool show = idx >= 0;
            btn.gameObject.SetActive(show && dock.gameObject.activeSelf);
            if (!show) continue;
            int col = idx % cols, row = idx / cols;
            ((RectTransform)btn.transform).anchoredPosition =
                new Vector2(gridStartX + col * (CellW + GapX), gridStartY - row * (CellH + GapY));
        }
    }

    public bool TogglePin(string id)
    {
        if (!System.Array.Exists(Specs, s => s.Id == id)) return false;
        int idx = pinned.IndexOf(id);
        if (idx >= 0)
        {
            if (pinned.Count <= MinShortcuts)
            {
                if (owner != null && owner.Feedback != null) owner.Feedback.Notify("至少保留 1 项快捷键");
                return false;
            }
            pinned.RemoveAt(idx);
        }
        else
        {
            if (pinned.Count >= MaxShortcuts)
            {
                if (owner != null && owner.Feedback != null) owner.Feedback.Notify("最多固定 6 项快捷键");
                return false;
            }
            pinned.Add(id);
        }
        SaveShortcuts();
        LayoutDock();
        if (owner != null) owner.ClearPresses();
        Physics.SyncTransforms();
        Paint();
        return true;
    }

    public void ResetShortcuts()
    {
        pinned.Clear();
        foreach (string id in DefaultShortcuts.Split(',')) pinned.Add(id);
        SaveShortcuts();
        LayoutDock();
        Physics.SyncTransforms();
        Paint();
    }

#if UNITY_EDITOR
    public void ReloadShortcutsForChecks() => LoadShortcuts();
#endif

    public void BeginBox()
    {
        if (owner.Layout.Editing || unavailable) return;
        previewFade = 0f;
        if (previewGroup != null) previewGroup.alpha = 1f;
        if (estimate != null) estimate.gameObject.SetActive(true);
        if (preview != null) preview.gameObject.SetActive(false);
        Selecting=true;
        ready=drawing=false;
        elapsed=0;
        owner.Feedback.Notify("右手捏合框选");
        owner.ClearPresses();
    }

    public void CancelBox()
    {
        Selecting=drawing=false;
        previewFade = 0f;
        if (previewGroup != null) previewGroup.alpha = 1f;
        if (estimate != null) estimate.gameObject.SetActive(true);
        if(preview)preview.gameObject.SetActive(false);
    }

    public void StepBox(bool valid,bool pressed,Ray ray)
    {
        if(!Selecting)return;
        elapsed+=Time.unscaledDeltaTime;
        if(unavailable || owner.Layout.Editing || elapsed>12 || (!valid && (ready || elapsed>1)))
        { CancelBox(); return; }
        if(!valid)return;
        if(!ready){ready=!pressed;return;}
        if(!drawing)
        {
            if(!pressed)return;
            preview.SetPositionAndRotation(eye.transform.position+eye.transform.forward*1.2f,eye.transform.rotation);
        }
        var plane=new Plane(preview.forward,preview.position);
        if(!plane.Raycast(ray,out float d)||d>4){CancelBox();return;}
        var end=preview.InverseTransformPoint(ray.GetPoint(d));
        if(!drawing){drawing=true;first=end;preview.gameObject.SetActive(true);}
        var center=(end+first)*.5f;
        float w=Mathf.Abs(end.x-first.x), h=Mathf.Abs(end.y-first.y);
        float power=Mathf.Clamp(1100/Mathf.Max(1,w,h),1,6);
        for(int i=0;i<4;i++)
        {
            float sign=i%2==0?1:-1;
            borders[i].sizeDelta=i<2?new Vector2(w,3):new Vector2(3,h);
            borders[i].anchoredPosition=(Vector2)center+(i<2?Vector2.up*h:Vector2.right*w)*(.5f*sign);
        }
        estimate.rectTransform.anchoredPosition=(Vector2)center+Vector2.up*(h*.5f+26);
        estimate.text=power.ToString("0.0")+"×";
        if(pressed)return;
        if(w<55 || h<45){CancelBox();return;}
        Vector3 boxWorldCenter=preview.TransformPoint(center);
        Vector2 boxWorldSize=new Vector2(w,h)*preview.localScale.x;
        var aim=boxWorldCenter-eye.transform.position;
        Selecting=drawing=false;
        if(!Application.isBatchMode && previewGroup!=null)
        {
            if(estimate!=null)estimate.gameObject.SetActive(false);
            previewFade=PreviewFadeDuration;
        }
        else if(preview)preview.gameObject.SetActive(false);
        owner.Layout.OpenSelection(aim,new Vector2(w,h),power,boxWorldCenter,boxWorldSize);
    }

    bool Blocked => !owner.Layout.Editing || unavailable;
    bool unavailable => paused || owner == null || !owner.isActiveAndEnabled || owner.Layout == null ||
        owner.Layout.Dragging || AeroValueSlider.Active != null ||
        owner.Profiles != null && ((owner.Profiles.ModalOpen && !owner.Profiles.Picking) || owner.Profiles.KeyboardEscapeMode);

    public void Initialize(Camera camera, PinchHudExperiment hud)
    {
        eye = camera; owner = hud;
        var rect = AeroHudView.NewRect("RightHandToolsEntry", null, Vector2.zero, new Vector2(76, 40));
        Root = rect; rect.localScale = Vector3.one * .001f;
        var canvas = rect.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = eye;canvas.sortingOrder=110;
        rect.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
        Button = AeroHudView.ActionButton(rect, "ToggleHudTools", "TOOLS", Vector2.zero,
            new Vector2(76, 40), new Vector3(76, 40, 8));
        AeroUiIcons.Apply(Button, "settings", 21);
        ((RectTransform)Button.transform.Find("ActionIcon")).anchoredPosition = new Vector2(-22, 0);
        AeroHudView.Text(Button.transform, "ToolsCaption", "工具", new Vector2(12, 0), new Vector2(42, 34),
            18, AeroUiFonts.Interface, AeroUiTokens.Ink, TextAlignmentOptions.Center, 0, 0, true);
        fill = Button.GetComponent<UnityEngine.UI.Image>();
        Button.onClick.AddListener(Activate);
        BuildSelection();
        Lab=gameObject.AddComponent<AeroSpatialLab>();
        Lab.Build(camera,dock);
        BuildDock();
        Root.gameObject.SetActive(false);
    }

    static bool Allowed(MetaAimHand hand) => hand == null || !hand.added ||
        (((MetaAimFlags)hand.aimFlags.ReadValue() & (MetaAimFlags.SystemGesture | MetaAimFlags.MenuPressed)) == 0);

    void Update()
    {
        if (previewFade > 0f && preview != null && previewGroup != null)
        {
            previewFade -= Time.unscaledDeltaTime;
            if (previewFade <= 0f)
            {
                previewFade = 0f;
                previewGroup.alpha = 1f;
                if (estimate != null) estimate.gameObject.SetActive(true);
                preview.gameObject.SetActive(false);
            }
            else previewGroup.alpha = Mathf.Clamp01(previewFade / PreviewFadeDuration);
        }
        if (subsystem == null || !subsystem.running)
        {
            SubsystemManager.GetSubsystems(subsystems);
            subsystem = subsystems.Find(s => s.running);
        }
        Pose palm = default, tip = default;
        bool right = subsystem != null && subsystem.running && subsystem.rightHand.isTracked &&
            Allowed(MetaAimHand.right) && subsystem.rightHand.GetJoint(XRHandJointID.Palm).TryGetPose(out palm);
        bool left = subsystem != null && subsystem.running && subsystem.leftHand.isTracked &&
            Allowed(MetaAimHand.left) && subsystem.leftHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out tip);
        var rotation = right ? subsystem.rightHand.rootPose.rotation : Quaternion.identity;
        SampleTracking(right, palm.position, rotation, left, tip.position, eye != null ? eye.transform.parent : null, Time.unscaledDeltaTime);
    }

    public void SampleTracking(bool rightValid, Vector3 palm, Quaternion rotation, bool leftValid,
        Vector3 tip, Transform space, float dt)
    {
        if (space != null)
        {
            palm = space.TransformPoint(palm); rotation = space.rotation * rotation;
            tip = space.TransformPoint(tip);
        }
        Sample(rightValid, palm, rotation, leftValid, tip, dt);
    }

    public void Sample(bool rightValid, Vector3 palm, Quaternion rotation, bool leftValid, Vector3 tip, float dt)
    {
        if (Root == null || eye == null || owner == null) return;
        var normal = rotation * Vector3.up;
        var contact = palm + normal * .014f;
        float distance = Vector3.Distance(eye.transform.position, contact);
        AnchorTracked = !paused && owner.isActiveAndEnabled && rightValid && distance >= .20f && distance <= 1f &&
            Vector3.Dot(normal, (eye.transform.position - contact).normalized) >= .2f;
        float height = owner.HandEntry != null ? owner.HandEntry.HeightOffset : .035f;
        Surface = new Pose(palm + normal * height, Quaternion.LookRotation(-normal, rotation * Vector3.forward));
        bool show = AnchorTracked && !Blocked;
        UpdateVisibility();
        var local = Quaternion.Inverse(Surface.rotation) * (tip - Surface.position);
        bool inside = Mathf.Abs(local.x) <= .038f && Mathf.Abs(local.y) <= .020f;
        float depth = Vector3.Dot(tip - Surface.position, normal);
        bool touching = show && leftValid && inside && depth <= .018f;
        if (!touching) holdTime = 0f;
        else holdTime += dt;
        touchHover = show && leftValid && inside && depth >= -.006f && depth <= .035f;
        if (gate.Step(show && leftValid, inside, depth, dt)) Activate();
        if (holdTime >= .7f)
        {
            holdTime = 0f;
            gate = default;
            activatedFrame = Time.frameCount;
            owner.RecallToolsFromHand();
        }
        Paint();
    }

    void Activate()
    {
        if (!Visible || !Button.IsInteractable() || Blocked) return;
        RequireRelease();
        activatedFrame = Time.frameCount;
        owner.Layout.ToggleTools();
        owner.ClearPresses();
        Paint();
    }

    public void RefreshAvailability() { RequireRelease(); UpdateVisibility(); }
    void UpdateVisibility()
    {
        if(Root==null||Button==null)return;
        bool show=AnchorTracked&&!Blocked;
        bool daily=AnchorTracked && !unavailable && !owner.Layout.Editing && !Selecting;
        Root.gameObject.SetActive(show||daily);
        Button.gameObject.SetActive(show);
        Button.interactable=show;
        if(dock!=null)
        {
            dock.gameObject.SetActive(daily);
            for(int i=0;i<Specs.Length;i++)
                if(dockButtons[i]!=null)
                    dockButtons[i].gameObject.SetActive(daily && pinned.Contains(Specs[i].Id));
            if(BoxTool!=null) BoxTool.interactable = daily;
        }
        if(owner.Layout.Editing && Lab.HasVisibleUi)Lab.Hide();
        if(show||daily)Root.SetPositionAndRotation(Surface.position,Surface.rotation);
        Paint();
    }
    public void RequireRelease() { gate = default; holdTime = 0f; touchHover = false; }
    public void SetPaused(bool value)
    {
        paused = value; RequireRelease(); hoverLeft = hoverRight = null;
        if (value)
        {
            CancelBox();
            AnchorTracked = false;
            if (Root != null) Root.gameObject.SetActive(false);
            if (Button != null) Button.interactable = false;
        }
    }
    public void SetHover(UnityEngine.UI.Button left, UnityEngine.UI.Button right)
    { hoverLeft = left; hoverRight = right; Paint(); }
    void LateUpdate()
    {
        if (HasDailyShortcuts) Paint();
    }
    void Paint()
    {
        if (fill != null)
            fill.color = touchHover || hoverLeft == Button || hoverRight == Button ? AeroUiTokens.ButtonHover :
                owner != null && owner.Widgets != null && owner.Widgets.IsOpen ? new Color(.2f, .31f, .28f, 1) : AeroUiTokens.ButtonFill;
        if (dock == null || !dock.gameObject.activeSelf) return;
        for (int i = 0; i < Specs.Length; i++)
        {
            var btn = dockButtons[i];
            if (btn == null || !btn.gameObject.activeSelf) continue;
            bool hover = btn.interactable && (btn == hoverLeft || btn == hoverRight);
            bool active = IsShortcutActive(Specs[i].Id);
            btn.GetComponent<UnityEngine.UI.Image>().color = !btn.interactable ? new Color(.08f, .11f, .12f, .45f)
                : hover ? AeroUiTokens.ButtonHover
                : active ? new Color(.20f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
            AeroUiIcons.Tint(btn, !btn.interactable ? AeroUiTokens.Tertiary : active || hover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        }
    }
    void OnEnable() => SetPaused(!Application.isFocused);
    void OnApplicationFocus(bool focused) => SetPaused(!focused);
    void OnDisable() => SetPaused(true);
    void OnDestroy()
    {
        if(preview)Destroy(preview.gameObject);
        if (Root != null)
        {
            if (Application.isPlaying) Destroy(Root.gameObject); else DestroyImmediate(Root.gameObject);
        }
    }
}
