using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Hands;

// Joint poses are in tracking-origin space. Unity XR Hands defines palm as root -Y.
[DefaultExecutionOrder(-20)]
public class HandBackHudEntry : MonoBehaviour
{
    public bool EnabledForEntry = true;
    public bool ShortcutsEnabled;
    public Transform ShortcutRoot { get; private set; }
    public bool ShortcutsVisible => ShortcutRoot!=null&&ShortcutRoot.gameObject.activeInHierarchy;
    public bool TempleShortcuts { get; private set; }
    public UnityEngine.UI.Button[] TempleButtons { get; private set; }
    RectTransform templeGroup;
    public UnityEngine.UI.Button DataShortcut, SkyShortcut, RecallShortcut;
    UnityEngine.UI.Button[] shortcutButtons;
    UnityEngine.UI.Image[] shortcutFills;
    UnityEngine.UI.Button previousLeft, previousRight;
    bool hoverInitialized;
    public bool AnchorTracked { get; private set; }
    public bool Visible => tile != null && tile.activeSelf;
    public Pose Surface { get; private set; }
    public Pose ContactSurface { get; private set; }
    public float HeightOffset { get; private set; } = 0.035f;
    TextMeshProUGUI caption;
    public void RequireRelease() { gate = default; holdTime = 0f; }
    public void SetHeight(float value) { HeightOffset=Mathf.Clamp(value,.025f,.045f);RequireRelease(); }
    public void CycleHeight() { HeightOffset = HeightOffset < 0.03f ? 0.035f : HeightOffset < 0.04f ? 0.045f : 0.025f; RequireRelease(); }
    public void ResetHeight() { HeightOffset = 0.035f; RequireRelease(); }
    Camera eye;
    PinchHudExperiment hud;
    XRHandSubsystem subsystem;
    readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
    GameObject tile;
    UnityEngine.UI.Image fill,entryIcon;
    HandBackTouchGate gate;
    float holdTime;
    bool focused = true;
    float facingTime;
    public AeroMapView PalmMap { get; private set; }

    public void BuildPalm(AeroRouteDemo route)
    {
        var root = AeroHudView.NewRect("PalmTerrain", null, Vector2.zero, new Vector2(540,340));
        var canvas = root.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = eye;
        root.localScale = Vector3.one * .00046f;
        var glass = AeroHudView.AddPanelImage(root,"Glass",Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero,root.sizeDelta,AeroUiTokens.ToolPanelFill);
        glass.type = UnityEngine.UI.Image.Type.Sliced;
        glass.pixelsPerUnitMultiplier = 3;
        glass.gameObject.AddComponent<AeroGlassSurface>().Initialize(glass.color);
        PalmMap = AeroMapView.Build(root,route,true);
        root.gameObject.SetActive(false);
    }

    void HidePalm()
    {
        facingTime = 0;
        if (PalmMap) PalmMap.transform.parent.gameObject.SetActive(false);
    }

    public void Initialize(Camera camera, PinchHudExperiment owner)
    {
        eye = camera; hud = owner;
        tile = new GameObject("HandBackHUD", typeof(RectTransform), typeof(Canvas));
        var canvas = tile.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = eye;
        var rect = (RectTransform)tile.transform;
        rect.sizeDelta = new Vector2(58, 38); rect.localScale = Vector3.one * 0.001f;
        fill = AeroHudView.AddPanelImage(tile.transform, "TouchPad", AeroUiSprites.Pill,
            Vector2.zero, new Vector2(58, 38), AeroUiTokens.ButtonFill);
        caption = AeroHudView.Text(tile.transform, "HandHUDLabel", "HUD", Vector2.zero, new Vector2(54, 34),
            18, AeroUiFonts.SemiBold, AeroUiTokens.Ink, TextAlignmentOptions.Center, 0, 0, true);
        caption.enabled=false;entryIcon=AeroHudView.AddPanelImage(tile.transform,"EntryIcon",AeroUiIcons.Get("browser"),Vector2.zero,new Vector2(24,24),AeroUiTokens.Ink);
        ShortcutRoot=AeroHudView.NewRect("HandShortcuts",tile.transform,Vector2.zero,new Vector2(280,180));
        DataShortcut=AeroHudView.ActionButton(ShortcutRoot,"HandData","数据",new Vector2(92,48),new Vector2(96,38),new Vector3(100,44,8));
        SkyShortcut=AeroHudView.ActionButton(ShortcutRoot,"HandSky","天空",new Vector2(92,0),new Vector2(96,38),new Vector3(100,44,8));
        RecallShortcut=AeroHudView.ActionButton(ShortcutRoot,"HandRecall","召回",new Vector2(92,-48),new Vector2(96,38),new Vector3(100,44,8));
        var mapShortcut=AeroHudView.ActionButton(ShortcutRoot,"HandMap","地图",new Vector2(-76,0),new Vector2(58,42),new Vector3(62,46,8));
        foreach(var b in new[]{DataShortcut,SkyShortcut,RecallShortcut,mapShortcut})
            b.GetComponentInChildren<TextMeshProUGUI>(true).fontSize=15;
        mapShortcut.onClick.AddListener(hud.ShowMapDetail);
        AeroUiIcons.Apply(mapShortcut,"map",24);
        AeroUiIcons.Apply(DataShortcut,"heart-pulse",24);AeroUiIcons.Apply(SkyShortcut,"globe",24);AeroUiIcons.Apply(RecallShortcut,"crosshair",24);
        templeGroup=AeroHudView.NewRect("HandTempleShortcuts",ShortcutRoot,Vector2.zero,new Vector2(280,180));
        TempleButtons=new UnityEngine.UI.Button[4];
        string[] templeIcons={"browser","eye-off","sun","rotate-ccw"};
        for(int i=0;i<TempleButtons.Length;i++)
        {
            int gesture=i;
            TempleButtons[i]=AeroDemoCards.Action(templeGroup,"HandTempleGesture"+i,AeroDemoCards.GestureLabel(i),
                new Vector2(70+i%2*57,27-i/2*49),new Vector2(52,42),()=>hud.RunTempleGesture(gesture));
            TempleButtons[i].GetComponentInChildren<TextMeshProUGUI>(true).fontSize=15;
            AeroUiIcons.Apply(TempleButtons[i],templeIcons[i],22);
        }
        shortcutButtons=new[]{DataShortcut,SkyShortcut,RecallShortcut,mapShortcut,TempleButtons[0],TempleButtons[1],TempleButtons[2],TempleButtons[3]};
        SetTempleShortcuts(false);
        shortcutFills=new UnityEngine.UI.Image[shortcutButtons.Length];
        for(int i=0;i<shortcutButtons.Length;i++)shortcutFills[i]=shortcutButtons[i].GetComponent<UnityEngine.UI.Image>();
        DataShortcut.onClick.AddListener(hud.OpenDataFromShortcut);SkyShortcut.onClick.AddListener(hud.ToggleSkyMap);RecallShortcut.onClick.AddListener(hud.OpenOrRecall);
        ShortcutRoot.gameObject.SetActive(false);
        tile.SetActive(false);
    }

    public void SetTempleShortcuts(bool enabled)
    {
        TempleShortcuts=enabled;
        templeGroup.gameObject.SetActive(enabled);
        DataShortcut.gameObject.SetActive(!enabled);
        SkyShortcut.gameObject.SetActive(!enabled);
        RecallShortcut.gameObject.SetActive(!enabled);
    }

    void Update()
    {
        if (subsystem == null || !subsystem.running)
        {
            SubsystemManager.GetSubsystems(subsystems);
            subsystem = subsystems.Find(s => s.running);
        }
        Pose palm = default, tip = default;
        Quaternion root = Quaternion.identity;
        bool left = subsystem != null && subsystem.running && subsystem.leftHand.isTracked &&
                    subsystem.leftHand.GetJoint(XRHandJointID.Palm).TryGetPose(out palm);
        bool right = subsystem != null && subsystem.running && subsystem.rightHand.isTracked &&
                     subsystem.rightHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out tip);
        if (left) root = subsystem.leftHand.rootPose.rotation;
        SampleTracking(left, palm.position, root, right, tip.position,
                       eye != null ? eye.transform.parent : null, Time.unscaledDeltaTime);
    }

    public void SampleTracking(bool left, Vector3 palm, Quaternion root, bool right, Vector3 tip,
                               Transform space, float dt)
    {
        if (space != null)
        {
            palm = space.TransformPoint(palm);
            root = space.rotation * root;
            tip = space.TransformPoint(tip);
        }
        Sample(left, palm, root, right, tip, dt);
    }

    // Shared by the real joint reader and deterministic Editor samples.
    public void Sample(bool leftValid, Vector3 palm, Quaternion rootRotation,
                       bool rightValid, Vector3 tip, float dt)
    {
        if (tile == null || eye == null || hud == null) return;
        Vector3 normal = rootRotation * Vector3.up;
        // Raising the visual must not move the physical hand-contact proxy.
        var center = palm + normal * 0.014f;
        ContactSurface = new Pose(center, Quaternion.LookRotation(-normal, rootRotation * Vector3.forward));
        Surface = new Pose(palm + normal * HeightOffset, ContactSurface.rotation);
        float distance = Vector3.Distance(eye.transform.position, center);
        AnchorTracked = focused && hud.isActiveAndEnabled && leftValid &&
                    distance >= 0.20f && distance <= 1.0f &&
                    Vector3.Dot(normal, (eye.transform.position - center).normalized) >= 0.2f;
        if (PalmMap)
        {
            var map = PalmMap.transform.parent;
            bool facing = focused && leftValid && EnabledForEntry && hud.isActiveAndEnabled &&
                distance >= .22f && distance <= .85f && !hud.Layout.Editing && !hud.Profiles.ModalOpen &&
                Vector3.Dot(normal,(palm-eye.transform.position).normalized) > (map.gameObject.activeSelf ? .45f : .72f);
            if (!facing) HidePalm();
            else if ((facingTime += dt) >= .18f)
            {
                map.SetPositionAndRotation(palm - normal * .055f, Quaternion.LookRotation(normal, Vector3.up));
                map.gameObject.SetActive(true);
            }
        }
        bool show=EnabledForEntry&&AnchorTracked&&(hud.Profiles==null||!hud.Profiles.ModalOpen);
        bool wasShortcuts=ShortcutsVisible;
        if(tile.activeSelf!=show)tile.SetActive(show);
        bool showShortcuts=show&&ShortcutsEnabled&&(hud.Layout==null||!hud.Layout.Editing);
        if(ShortcutRoot.gameObject.activeSelf!=showShortcuts)ShortcutRoot.gameObject.SetActive(showShortcuts);
        if(wasShortcuts&&!ShortcutsVisible)hud.ClearPresses();
        if (show) tile.transform.SetPositionAndRotation(Surface.position, Surface.rotation);
        Vector3 touchCenter=Surface.position;
        Vector3 local = Quaternion.Inverse(Surface.rotation) * (tip - touchCenter);
        float height = Vector3.Dot(tip - touchCenter, normal);
        bool inside = Mathf.Abs(local.x) <= 0.029f && Mathf.Abs(local.y) <= 0.019f;
    bool contact = show && rightValid && inside && height <= 0.018f && (hud.Layout==null || !hud.Layout.Dragging);
    if (!contact) holdTime = 0f;
    else holdTime += dt;
    bool touch = gate.Step(show && rightValid && (hud.Layout==null || !hud.Layout.Dragging), inside, height, dt);
        fill.color = show && rightValid && inside && height >= -0.006f && height <= 0.035f
            ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
        if (touch)
        {
            Debug.Log("[AeroPulse HandBack] TOUCH TOGGLE");
            hud.ToggleFromHand();
        }
        if (holdTime >= .7f)
        {
            holdTime = 0f;
            gate = default;
            hud.RecallMainFromHand();
        }
        var label=hud.IsCardVisible ? "HIDE" : "HUD";
        if(caption.text!=label){caption.text=label;entryIcon.sprite=AeroUiIcons.Get(hud.IsCardVisible?"eye-off":"browser");}
    }

    public void SetShortcutHover(UnityEngine.UI.Button left,UnityEngine.UI.Button right)
    {
        if(hoverInitialized&&previousLeft==left&&previousRight==right)return;
        hoverInitialized=true;previousLeft=left;previousRight=right;
        for(int i=0;i<shortcutButtons.Length;i++)
            shortcutFills[i].color=shortcutButtons[i]==left||shortcutButtons[i]==right?AeroUiTokens.ButtonHover:AeroUiTokens.ButtonFill;
    }

    void OnApplicationFocus(bool value) { focused = value; gate = default; if(!value){AnchorTracked=false;HidePalm();} if (!value && tile != null) tile.SetActive(false); }
    void OnDisable() { HidePalm(); AnchorTracked=false;gate = default; if (tile != null) tile.SetActive(false); }
    void OnDestroy() { if(PalmMap)Destroy(PalmMap.transform.parent.gameObject); if (tile != null) Destroy(tile); }
}

public struct HandBackTouchGate
{
    bool armed, hasPrevious;
    float previousHeight;
    public bool Step(bool valid, bool inside, float height, float dt)
    {
        if (!valid || !inside || float.IsNaN(height) || float.IsInfinity(height) || height < -0.03f)
        {
            armed = false; hasPrevious = false; return false;
        }
        // Both hands define this surface: use relative height, so either hand may
        // make a deliberate contact. A side/back re-entry cannot reuse an old arm.
        bool crossing = hasPrevious && previousHeight > 0.003f && height <= 0.003f;
        hasPrevious = true; previousHeight = height;
        if (height > 0.018f) { armed = true; return false; }
        if (!armed || !crossing) return false;
        // Fresh front contact confirms immediately; holding cannot repeat.
        armed = false; return true;
    }
}
