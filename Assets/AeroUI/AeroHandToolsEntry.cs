using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Hands;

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
    const float CellW = 52f, CellH = 46f, GapX = 8f, GapY = 8f, EditW = 38f, EditH = 38f, EditGap = 10f, PadX = 12f, PadY = 10f;

    sealed class ShortcutDef
    {
        public readonly string Id, Label, Icon;
        public UnityEngine.UI.Button DockButton, EditorTile;
        public TextMeshProUGUI TileLabel;
        public ShortcutDef(string id, string label, string icon) { Id = id; Label = label; Icon = icon; }
    }

    readonly ShortcutDef[] shortcuts =
    {
        new ShortcutDef("box", "框选", "zoom-scan"),
        new ShortcutDef("fov", "视场", "binoculars"),
        new ShortcutDef("hud", "主卡", "browser"),
        new ShortcutDef("sky", "天空", "globe"),
        new ShortcutDef("zoom", "望远", "telescope"),
        new ShortcutDef("elevation", "海拔", "elevation-profile"),
        new ShortcutDef("fusion", "纠偏", "heart-pulse"),
        new ShortcutDef("brightness", "亮度", "sun"),
    };
    readonly List<string> pinned = new List<string>(MaxShortcuts);
    RectTransform dock, dockEditor;
    UnityEngine.UI.Image dockGlass;
    UnityEngine.UI.Button editDockButton, dockResetButton, dockDoneButton;
    TextMeshProUGUI dockCountLabel;
    UnityEngine.UI.Button hoverRight;

    public UnityEngine.UI.Button BoxTool { get; private set; }
    public AeroSpatialLab Lab { get; private set; }
    public bool Selecting { get; private set; }
    public bool HasDailyShortcuts => Root != null && Root.gameObject.activeSelf && dock != null && dock.gameObject.activeSelf;
    public bool DockEditing => dockEditor != null && dockEditor.gameObject.activeSelf;
    public IReadOnlyList<string> PinnedShortcuts => pinned;
    public bool IsPinned(string id) => pinned.Contains(id);
    public bool IsDailyControl(Transform t) => owner != null && !owner.Layout.Editing && t != null &&
        ((dock != null && t.IsChildOf(dock)) || (DockEditing && t.IsChildOf(dockEditor)));
    public UnityEngine.UI.Button DockButton(string id)
    {
        foreach (var def in shortcuts) if (def.Id == id) return def.DockButton;
        return null;
    }
    public UnityEngine.UI.Button EditorTileButton(string id)
    {
        foreach (var def in shortcuts) if (def.Id == id) return def.EditorTile;
        return null;
    }

    RectTransform preview;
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
        dockGlass = AddGlass(dock, "RightDockGlass", dock.sizeDelta);
        BoxTool = MakeIconAction(dock, "BoxZoom", "框选", "zoom-scan", Vector2.zero,
            new Vector2(CellW, CellH), 24, () => { if (Selecting) CancelBox(); else BeginBox(); });
        preview = AeroHudView.NewRect("SelectionPlane", null, Vector2.zero, Vector2.one);
        preview.localScale = Vector3.one * .001f;
        var canvas = preview.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = eye;
        for (int i = 0; i < 4; i++)
            borders[i] = AeroHudView.AddPanelImage(preview, "Edge", AeroUiSprites.White, Vector2.zero, Vector2.one, AeroUiTokens.Mint).rectTransform;
        estimate = AeroDemoCards.Label(preview, "Estimate", "", 0, 0, 150, 40, 26, AeroUiTokens.Ink, true);
        preview.gameObject.SetActive(false);
    }

    void BuildDock()
    {
        shortcuts[0].DockButton = BoxTool;
        shortcuts[1].DockButton = Lab.Tool;
        for (int i = 2; i < shortcuts.Length; i++)
        {
            var def = shortcuts[i];
            string id = def.Id;
            def.DockButton = MakeIconAction(dock, "RightShortcut_" + id, def.Label, def.Icon, Vector2.zero,
                new Vector2(CellW, CellH), 24, () => RunShortcut(id));
        }
        editDockButton = MakeIconAction(dock, "EditDock", "编辑", "edit", Vector2.zero,
            new Vector2(EditW, EditH), 20, ToggleDockEditor);

        dockEditor = AeroHudView.NewRect("RightDockEditor", Root, new Vector2(0, 186), new Vector2(346, 224));
        AddGlass(dockEditor, "RightDockEditorGlass", dockEditor.sizeDelta);
        AeroDemoCards.Label(dockEditor, "DockEditorTitle", "右手快捷键", -156, 86, 154, 34, 20, AeroUiTokens.Ink);
        dockCountLabel = AeroDemoCards.Label(dockEditor, "DockEditorCount", "4/6", 44, 86, 56, 32, 18, AeroUiTokens.Secondary, true);
        dockResetButton = MakeIconAction(dockEditor, "DockReset", "重置", "rotate-ccw",
            new Vector2(100, 86), new Vector2(36, 34), 18, ResetShortcuts);
        dockDoneButton = MakeIconAction(dockEditor, "DockDone", "完成", "check",
            new Vector2(144, 86), new Vector2(36, 34), 20, CloseDockEditor);
        for (int i = 0; i < shortcuts.Length; i++)
        {
            var def = shortcuts[i];
            string id = def.Id;
            int col = i % 4, row = i / 4;
            var tile = AeroDemoCards.Action(dockEditor, "DockTile_" + id, def.Label,
                new Vector2(-117 + col * 78, 22 - row * 70), new Vector2(74, 62), () => TogglePin(id));
            var icon = AeroHudView.AddPanelImage(tile.transform, "ActionIcon", AeroUiIcons.Get(def.Icon),
                new Vector2(0, 11), new Vector2(22, 22), AeroUiTokens.Ink);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var label = tile.GetComponentInChildren<TextMeshProUGUI>(true);
            label.enabled = true;
            label.font = AeroUiFonts.Interface;
            label.fontSize = 16;
            label.characterSpacing = 0;
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.anchoredPosition = new Vector2(0, -17);
            label.rectTransform.sizeDelta = new Vector2(68, 24);
            def.EditorTile = tile;
            def.TileLabel = label;
        }
        dockEditor.gameObject.SetActive(false);
        LoadShortcuts();
    }

    void RunShortcut(string id)
    {
        if (owner == null || unavailable || owner.Layout.Editing) return;
        switch (id)
        {
            case "hud": owner.ToggleFromHand(); break;
            case "sky": owner.ToggleSkyMap(); break;
            case "zoom": owner.ToggleDailyWidget("zoom"); break;
            case "elevation": owner.ToggleDailyWidget("elevation"); break;
            case "fusion": owner.ToggleDailyWidget("fusion"); break;
            case "brightness": owner.RunTempleGesture(2); break;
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
            case "hud": return owner.IsCardOpen;
            case "sky": return owner.Sky != null && owner.Sky.Visible;
            case "zoom": return owner.Layout != null && owner.Layout.WidgetRoot("zoom").gameObject.activeSelf;
            case "elevation": return owner.Layout != null && owner.Layout.WidgetRoot("elevation").gameObject.activeSelf;
            case "fusion": return owner.Layout != null && owner.Layout.WidgetRoot("fusion").gameObject.activeSelf;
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
            if (System.Array.Exists(shortcuts, s => s.Id == id)) pinned.Add(id);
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
        float innerW = gridW + EditGap + EditW;
        var dockSize = new Vector2(innerW + PadX * 2f, Mathf.Max(gridH, EditH) + PadY * 2f);
        dock.sizeDelta = dockSize;
        if (dockGlass != null) dockGlass.rectTransform.sizeDelta = dockSize;
        float gridStartX = -innerW * 0.5f + CellW * 0.5f;
        float gridStartY = (rows - 1) * 0.5f * (CellH + GapY);
        foreach (var def in shortcuts)
        {
            if (def.DockButton == null) continue;
            int idx = pinned.IndexOf(def.Id);
            bool show = idx >= 0;
            def.DockButton.gameObject.SetActive(show && dock.gameObject.activeSelf);
            if (!show) continue;
            int col = idx % cols, row = idx / cols;
            ((RectTransform)def.DockButton.transform).anchoredPosition =
                new Vector2(gridStartX + col * (CellW + GapX), gridStartY - row * (CellH + GapY));
        }
        if (editDockButton != null)
            ((RectTransform)editDockButton.transform).anchoredPosition = new Vector2(innerW * 0.5f - EditW * 0.5f, 0);
        if (dockCountLabel != null)
            dockCountLabel.text = $"{pinned.Count}/{MaxShortcuts}";
    }

    public void ToggleDockEditor()
    {
        if (dockEditor == null || owner == null || owner.Layout.Editing || unavailable) return;
        dockEditor.gameObject.SetActive(!dockEditor.gameObject.activeSelf);
        owner.ClearPresses();
        Physics.SyncTransforms();
        Paint();
    }

    public void CloseDockEditor()
    {
        if (dockEditor == null || !dockEditor.gameObject.activeSelf) return;
        dockEditor.gameObject.SetActive(false);
        Physics.SyncTransforms();
        Paint();
    }

    public bool TogglePin(string id)
    {
        if (!System.Array.Exists(shortcuts, s => s.Id == id)) return false;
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
        CloseDockEditor();
        LayoutDock();
        Physics.SyncTransforms();
        Paint();
    }

#if UNITY_EDITOR
    public void ReloadShortcutsForChecks() => LoadShortcuts();
#endif

    public void BeginBox()
    {
        if (Lab.Moving || owner.Layout.Editing || unavailable) return;
        Selecting=true;
        ready=drawing=false;
        elapsed=0;
        owner.Feedback.Notify("右手捏合框选");
        owner.ClearPresses();
    }

    public void CancelBox()
    {
        Selecting=drawing=false;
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
        CancelBox();
        if(w<55 || h<45)return;
        var aim=preview.TransformPoint(center)-eye.transform.position;
        owner.Layout.OpenSelection(aim,new Vector2(w,h),power);
    }

    bool Blocked => !owner.Layout.Editing || unavailable;
    bool unavailable => paused || owner == null || !owner.isActiveAndEnabled || owner.Layout == null ||
        owner.Layout.Dragging || AeroValueSlider.Active != null ||
        owner.Profiles != null && (owner.Profiles.ModalOpen || owner.Profiles.KeyboardEscapeMode);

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
            foreach(var def in shortcuts)
                if(def.DockButton!=null)
                    def.DockButton.gameObject.SetActive(daily && pinned.Contains(def.Id));
            if(BoxTool!=null) BoxTool.interactable = daily && !Lab.Moving;
        }
        if(!daily) CloseDockEditor();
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
            CloseDockEditor();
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
        foreach (var def in shortcuts)
        {
            var btn = def.DockButton;
            if (btn == null || !btn.gameObject.activeSelf) continue;
            bool hover = btn.interactable && (btn == hoverLeft || btn == hoverRight);
            bool active = IsShortcutActive(def.Id);
            btn.GetComponent<UnityEngine.UI.Image>().color = !btn.interactable ? new Color(.08f, .11f, .12f, .45f)
                : hover ? AeroUiTokens.ButtonHover
                : active ? new Color(.20f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
            AeroUiIcons.Tint(btn, !btn.interactable ? AeroUiTokens.Tertiary : active || hover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        }
        if (editDockButton != null)
        {
            bool editingDock = DockEditing;
            bool hover = editDockButton == hoverLeft || editDockButton == hoverRight;
            AeroUiIcons.Set(editDockButton, editingDock ? "check" : "edit");
            editDockButton.GetComponent<UnityEngine.UI.Image>().color = hover ? AeroUiTokens.ButtonHover
                : editingDock ? new Color(.20f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
            AeroUiIcons.Tint(editDockButton, editingDock || hover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        }
        if (!DockEditing) return;
        foreach (var def in shortcuts)
        {
            var tile = def.EditorTile;
            if (tile == null) continue;
            bool isPinned = pinned.Contains(def.Id);
            bool hover = tile == hoverLeft || tile == hoverRight;
            tile.GetComponent<UnityEngine.UI.Image>().color = hover ? AeroUiTokens.ButtonHover
                : isPinned ? new Color(.20f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
            var tint = isPinned ? AeroUiTokens.Mint : hover ? AeroUiTokens.Ink : AeroUiTokens.Secondary;
            AeroUiIcons.Tint(tile, tint);
            if (def.TileLabel != null) def.TileLabel.color = isPinned ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
        }
        if (dockResetButton != null)
            dockResetButton.GetComponent<UnityEngine.UI.Image>().color =
                dockResetButton == hoverLeft || dockResetButton == hoverRight ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
        if (dockDoneButton != null)
        {
            bool hover = dockDoneButton == hoverLeft || dockDoneButton == hoverRight;
            dockDoneButton.GetComponent<UnityEngine.UI.Image>().color = hover ? AeroUiTokens.ButtonHover : new Color(.20f, .31f, .28f, 1f);
            AeroUiIcons.Tint(dockDoneButton, AeroUiTokens.Mint);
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
