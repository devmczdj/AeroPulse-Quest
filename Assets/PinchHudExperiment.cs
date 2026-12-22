using TMPro;
using System.Collections.Generic;
using UnityEngine.XR.Hands.Gestures;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Hands;

// Native hand aim selects; a fresh pinch confirms. Left and right hands work independently.
public class PinchHudExperiment : MonoBehaviour
{
    public bool HasTrackedHand { get; private set; }
    public bool IsCardOpen => card != null && card.activeSelf && !AeroWindowGenie.IsClosingOf(card.transform);
    public bool IsCardVisible => IsCardOpen&&cardCanvas!=null&&cardCanvas.enabled;
    // Before the first layout is saved, use the current card state as its default.
    internal bool? MainVisibilityPreference { get; set; }
    internal bool PreferredMainVisibility => MainVisibilityPreference ?? IsCardOpen;
    Canvas cardCanvas;
    public AeroSkyMap Sky { get; private set; }
    bool legacyEntry;
    public AeroWindowLayout Layout { get; private set; }
    public AeroCompactHud Compact { get; private set; }
    public AeroWidgetCatalog Widgets { get; private set; }
    public HandBackHudEntry HandEntry { get; private set; }
    public HudSoftFollow Follow => follow;
    public AeroInteractionFeedback Feedback { get; private set; }
    public AeroDirectTouch DirectTouch { get; private set; }
    public AeroNearManipulation Near { get; private set; }
    public AeroLayoutProfileView Profiles { get; private set; }
    public AeroTempleBindings Temple {get;private set;}
    public AeroGlassOpacityController GlassOpacity { get; private set; }
    public AeroHandToolsEntry ToolsEntry { get; private set; }
    bool wasKeyboardActive;
    bool directLeftValid,directRightValid;
    bool restoreAttempted;
    int initializedFrame;
    public bool FeedbackSoundEnabled => Feedback!=null&&Feedback.SoundEnabled;
    Camera view;
    float maxDistance;
    GameObject card;
    GazeHotspot entry;
    HudSoftFollow follow;
    AeroHudView hudView;
    UnityEngine.UI.Button closeButton;
    HandPointer leftPointer, rightPointer;

    float diagnosticsUntil;
    XRHandSubsystem handSubsystem;
    readonly List<XRHandSubsystem> handSubsystems = new List<XRHandSubsystem>();

    sealed class HandPointer
    {
        public LineRenderer line;
        public Transform tip;
        public Renderer tipRenderer;
        public readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        public readonly MaterialPropertyBlock tipTint = new MaterialPropertyBlock();
        public GazeHotspot target;
        public UnityEngine.UI.Button button;
        public Ray ray;
        public float hitDistance;
        public AeroDragHandle handle;
        public AeroDockZone zone;
        public bool overCard;
        public bool pressed;
        public PinchPressGate gate;
        public PinchSourceLatch pinch;
        public float lastDiagnostic;
        public bool wasValid,wasNear,controllerSource;
        public bool pendingPress;
        public float pressStarted;
    }
    bool focused = true;

    public void Initialize(Camera camera, float distance)
    {
        view = camera;
        maxDistance = distance;
        diagnosticsUntil = Time.unscaledTime + 90f;
        Temple=new AeroTempleBindings(this);
        BuildCard();
        BuildEntryLabel();
        entry.gameObject.SetActive(false);
        HandEntry = gameObject.AddComponent<HandBackHudEntry>();
        HandEntry.Initialize(view, this);
        foreach (var sign in FindObjectsByType<AeroTrailSign>(FindObjectsInactive.Exclude))
            sign.Bind(hudView.Route, view);
        Sky = AeroSkyMap.Build(view,hudView.Route);
        HandEntry.BuildPalm(hudView.Route);
        Sky.Show();
        Compact = AeroCompactHud.Build(view,hudView.Route,OpenOrRecall);
        Widgets=AeroWidgetCatalog.Build(view,hudView.Route,this);
        Layout = gameObject.AddComponent<AeroWindowLayout>();
        Layout.Initialize(this,view,card.transform,Sky.transform);
        Feedback=AeroInteractionFeedback.Build(view);
        hudView.BindControls(this);
        Widgets.BindSession(hudView);
        Profiles=AeroLayoutProfileView.Build(view,this,Widgets);
        GlassOpacity=AeroGlassOpacityController.Build(view,transform);
        ToolsEntry=gameObject.AddComponent<AeroHandToolsEntry>();ToolsEntry.Initialize(view,this);
        leftPointer = BuildPointer("LeftHandRay");
        rightPointer = BuildPointer("RightHandRay");
        DirectTouch=gameObject.AddComponent<AeroDirectTouch>();DirectTouch.Initialize(this);
        Near=gameObject.AddComponent<AeroNearManipulation>();Near.Initialize(this);
        DirectTouch.IgnoreRightRoot=ToolsEntry.Root;
        DirectTouch.IgnoreLeftRoot=HandEntry.ShortcutRoot;
        DirectTouch.RebuildTargets(UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include));
        initializedFrame=Time.frameCount;
    }

    static bool ReadHand(MetaAimHand hand)
    {
        if (hand == null || !hand.added || !hand.isTracked.isPressed) return false;
        var flags = (MetaAimFlags)hand.aimFlags.ReadValue();
        if ((flags & MetaAimFlags.Valid) == 0 ||
            (flags & (MetaAimFlags.SystemGesture | MetaAimFlags.MenuPressed)) != 0) return false;
        return true;
    }

    readonly UnityEngine.XR.InputDevice[] controllers = new UnityEngine.XR.InputDevice[2];
    readonly List<UnityEngine.XR.InputDevice> controllerCandidates = new List<UnityEngine.XR.InputDevice>();
#if UNITY_EDITOR
    public System.Func<bool, (Vector3 position, Quaternion rotation, bool pressed)?> ControllerPoseForChecks;
#endif
    bool ControllerRay(bool left, out Vector3 position, out Quaternion rotation, out bool trigger)
    {
        position=default;rotation=Quaternion.identity;trigger=false;
#if UNITY_EDITOR
        if (ControllerPoseForChecks != null)
        {
            var sample = ControllerPoseForChecks(left);
            if (!sample.HasValue) return false;
            (position, rotation, trigger) = sample.Value;
            return true;
        }
#endif
        int index=left?0:1;
        var device=controllers[index];
        if(!device.isValid)
        {
            var side = left ? UnityEngine.XR.InputDeviceCharacteristics.Left : UnityEngine.XR.InputDeviceCharacteristics.Right;
            UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(
                side | UnityEngine.XR.InputDeviceCharacteristics.Controller, controllerCandidates);
            if(controllerCandidates.Count==0)return false;
            device=controllerCandidates[0];controllers[index]=device;
        }
        if(!device.isValid||!device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked,out bool tracked)||!tracked||
           !device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition,out position)||
           !device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation,out rotation))return false;
        device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton,out trigger);
        return true;
    }

    void Update() => ProcessInput();

    // Exact production input path, also called directly by deterministic Editor checks.
    public void ProcessInput()
    {
        if (view == null || card == null) return;
        if (handSubsystem == null || !handSubsystem.running)
        {
            SubsystemManager.GetSubsystems(handSubsystems);
            handSubsystem = handSubsystems.Find(x => x.running);
        }
        bool keyboard=Profiles!=null&&Profiles.KeyboardEscapeMode;
        if(wasKeyboardActive!=keyboard){ClearPresses();wasKeyboardActive=keyboard;}
        Layout.PrepareFrame();
        Temple.SyncSlider();
        TryRestoreProfile();
        if(!ToolsEntry.Selecting)SampleDirectHands();
        bool needsControllerEntry = Layout.Editing ? !Widgets.IsOpen && !ToolsEntry.Visible : !IsCardOpen && !HandEntry.AnchorTracked;
        bool hasControllerEntry = focused && !Profiles.ModalOpen && !Layout.Dragging && needsControllerEntry &&
            (ControllerRay(true, out _, out _, out _) || ControllerRay(false, out _, out _, out _));
        bool recoverTools = Layout.Editing && hasControllerEntry;
        bool recoverHud=!Layout.Editing&&!legacyEntry&&focused&&
            ((!IsCardOpen&&(!HandEntry.EnabledForEntry||hasControllerEntry))||Layout.NeedsRecall);
        Compact.SetFallbackVisible(recoverTools||recoverHud,!recoverTools&&Layout.NeedsRecall,recoverTools);
        // Batch all hand/layout transforms before the two ray queries.
        Physics.SyncTransforms();
        ClearHover(leftPointer);
        ClearHover(rightPointer);
        bool leftSelect = UpdatePointer(leftPointer, MetaAimHand.left, out bool leftValid);
        bool rightSelect = UpdatePointer(rightPointer, MetaAimHand.right, out bool rightValid);
        if(ToolsEntry.Selecting)
        {
            ToolsEntry.StepBox(rightValid,rightPointer.pressed,rightPointer.ray);
            if(!ToolsEntry.Selecting)ClearPresses();
            return;
        }
        HasTrackedHand = leftValid || rightValid || directLeftValid || directRightValid;
        if (leftPointer.target != null) leftPointer.target.SetGazed(true);
        if (rightPointer.target != null) rightPointer.target.SetGazed(true);
        if (hudView != null) hudView.SetHover(DirectTouch.HoverLeft??leftPointer.button, DirectTouch.HoverRight??rightPointer.button);

        var hoverL = DirectTouch.HoverLeft ?? leftPointer.button;
        var hoverR = DirectTouch.HoverRight ?? rightPointer.button;
        Layout.UpdateTransientChrome(leftPointer.handle,rightPointer.handle,hoverL,hoverR,Time.unscaledDeltaTime);
        Near.PaintRays(leftPointer.handle,rightPointer.handle);
        Layout.SetHover(hoverL, hoverR);
        Profiles.SetHover(hoverL, hoverR);
        HandEntry.SetShortcutHover(hoverL, hoverR);
        if (HandEntry.PalmMap != null) HandEntry.PalmMap.SetHover(hoverL, hoverR);
        ToolsEntry.SetHover(hoverL, hoverR);
        if (ToolsEntry.Lab != null) ToolsEntry.Lab.SetHover(hoverL, hoverR);
        Component hoverTarget = Layout.Dragging ? null
            : (Component)(hoverL ?? hoverR) ?? Near.HoverLeft ?? Near.HoverRight ?? leftPointer.handle ?? rightPointer.handle;
        if (Feedback != null) Feedback.UpdateTooltip(hoverTarget, Time.unscaledDeltaTime);
        var zoomCard = Layout.WidgetRoot("zoom");
        if (zoomCard != null)
        {
            var tele = zoomCard.GetComponent<AeroTelephotoCamera>();
            if (tele != null) tele.SetHover(hoverL, hoverR);
        }
        if(keyboard)
        {
            if(leftSelect)Select(leftPointer,"left");
            else if(rightSelect)Select(rightPointer,"right");
            TickFeedback();return;
        }
        if(ToolsEntry.ActivatedThisFrame){TickFeedback();return;}
        if(Layout.NearDragging||Near.ConsumedThisSample){TickFeedback();return;}
        if(Layout.Dragging)
        {
            var held=Layout.DragOwner=="left"?leftPointer:rightPointer;
            bool valid=Layout.DragOwner=="left"?leftValid:rightValid;
            Layout.StepDrag(valid,held.pressed,held.ray,held.zone,Time.unscaledDeltaTime);
            TickFeedback();
            return;
        }
        var slider=AeroValueSlider.Active;
        if(slider!=null)
        {
            if(slider.InteractionOwner=="ray-left"||slider.InteractionOwner=="ray-right")
            {
                bool left=slider.InteractionOwner=="ray-left";var pointer=left?leftPointer:rightPointer;
                if(!(left?leftValid:rightValid)||(left?DirectTouch.NearLeft:DirectTouch.NearRight))slider.CancelInteraction();
                else if(!pointer.pressed)slider.EndInteraction(left?"ray-left":"ray-right");
                else slider.SetFromRay(pointer.ray);
            }
            TickFeedback();return;
        }
        var activePan=AeroTelephotoCamera.ActivePan;
        if(activePan!=null)
        {
            if(activePan.PanOwner=="ray-left"||activePan.PanOwner=="ray-right")
            {
                bool left=activePan.PanOwner=="ray-left";var pointer=left?leftPointer:rightPointer;
                if(!(left?leftValid:rightValid)||(left?DirectTouch.NearLeft:DirectTouch.NearRight)||!pointer.pressed)activePan.EndPan(activePan.PanOwner);
                else activePan.StepPanFromRay(pointer.ray);
            }
            TickFeedback();return;
        }
        if(DirectTouch.PressedButtonThisSample!=null){TickFeedback();return;}
        if (leftSelect) Select(leftPointer, "left");
        else if (rightSelect) Select(rightPointer, "right");
        TickFeedback();
    }

    void TickFeedback()
    {
        Feedback.HandEntryEnabled=HandEntry.EnabledForEntry;
        Feedback.RecoveryControlVisible=Compact.FallbackVisible;
        Feedback.Tick(IsCardOpen||Layout.HasVisibleWidgets||Widgets.IsOpen,HandEntry.AnchorTracked,HasTrackedHand,focused&&!Profiles.KeyboardEscapeMode,Time.unscaledDeltaTime);
    }

    void LateUpdate()
    {
        if(Layout!=null){Layout.PrepareFrame();Layout.UpdateWidgetOcclusion();}
        if(Sky!=null)Sky.Tick(Time.unscaledDeltaTime);
        if (focused && Layout != null)
        {
            if (Layout.RetreatEnabled && !Layout.Editing)
            {
                var head = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.CenterEye);
                bool tracked = head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool valid) && valid;
                Layout.SampleMotion(view.transform.position, tracked || Layout.SimulatingMotion || Application.isEditor, Time.unscaledDeltaTime);
            }
            Layout.Tick(Time.unscaledDeltaTime, FollowPaused);
        }
    }

    public bool FollowPaused => (IsCardOpen || Layout.HasVisibleWidgets) &&
        ((DirectTouch!=null&&DirectTouch.AnyNear) || AeroTelephotoCamera.ActivePan!=null || (leftPointer.overCard && leftPointer.button != null && leftPointer.pressed) || (rightPointer.overCard && rightPointer.button != null && rightPointer.pressed));

    public bool IsPanelInteracting(Transform root)
    {
        if (root == null) return false;
        if (DirectTouch != null && (
            (DirectTouch.HoverLeft != null && DirectTouch.HoverLeft.transform.IsChildOf(root)) ||
            (DirectTouch.HoverRight != null && DirectTouch.HoverRight.transform.IsChildOf(root)))) return true;
        if (Near != null && (
            (Near.HoverLeft != null && Near.HoverLeft.transform.IsChildOf(root)) ||
            (Near.HoverRight != null && Near.HoverRight.transform.IsChildOf(root)))) return true;
        if (leftPointer != null && leftPointer.pressed && (
            (leftPointer.button != null && leftPointer.button.transform.IsChildOf(root)) ||
            (leftPointer.handle != null && leftPointer.handle.transform.IsChildOf(root)))) return true;
        if (rightPointer != null && rightPointer.pressed && (
            (rightPointer.button != null && rightPointer.button.transform.IsChildOf(root)) ||
            (rightPointer.handle != null && rightPointer.handle.transform.IsChildOf(root)))) return true;
        return false;
    }

    public void ClearPresses(){ResetPresses();if(Feedback!=null)Feedback.ClearTooltip();if(ToolsEntry!=null)ToolsEntry.RequireRelease();if(Near!=null)Near.ResetGates();if(DirectTouch!=null)DirectTouch.ResetGates();if(AeroValueSlider.Active!=null)AeroValueSlider.Active.CancelInteraction();if(AeroTelephotoCamera.ActivePan!=null)AeroTelephotoCamera.ActivePan.EndPan();}
    public void ActivateButton(UnityEngine.UI.Button button, Vector3? point = null)
    {
        if(button==null||!button.isActiveAndEnabled||!button.IsInteractable()||AeroValueSlider.Active!=null||AeroTelephotoCamera.ActivePan!=null||Layout.Dragging)return;
        if(Profiles!=null&&!Profiles.AllowButton(button)||!Layout.CanInteract(button.transform))return;
        if(Layout.Editing&&!Layout.ToolbarButton(button)&&button!=Compact.OpenButton&&button!=hudView.CloseButton)return;
        if (point.HasValue && button.TryGetComponent<RectTransform>(out var rect) &&
            button.GetComponentInParent<AeroMapView>() is AeroMapView map && map.Board == rect)
            map.Pick(point.Value);
        if (Feedback != null) Feedback.ClearTooltip();
        Layout.FocusShortcut(button.transform);
        button.onClick.Invoke();ResetPresses();Feedback.Confirm(button);
    }
    bool JointAllowed(MetaAimHand hand)
    {return (focused||(Profiles!=null&&Profiles.KeyboardEscapeMode))&&(hand==null||!hand.added||(((MetaAimFlags)hand.aimFlags.ReadValue()&(MetaAimFlags.SystemGesture|MetaAimFlags.MenuPressed))==0));}
    void SampleDirectHands()
    {
        if(DirectTouch==null)return;
#if UNITY_EDITOR
        if(DirectInputForChecks)return;
#endif
        Pose left=default,right=default,leftThumb=default,rightThumb=default;
        directLeftValid=handSubsystem!=null&&handSubsystem.running&&handSubsystem.leftHand.isTracked&&JointAllowed(MetaAimHand.left)&&handSubsystem.leftHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out left);
        directRightValid=handSubsystem!=null&&handSubsystem.running&&handSubsystem.rightHand.isTracked&&JointAllowed(MetaAimHand.right)&&handSubsystem.rightHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out right);
        var space=view.transform.parent;
        Vector3 World(Vector3 p)=>space?space.TransformPoint(p):p;
        bool leftNear=directLeftValid&&handSubsystem.leftHand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out leftThumb);
        bool rightNear=directRightValid&&handSubsystem.rightHand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out rightThumb);
        // Crossing a nearer button must not steal an ongoing ray manipulation.
        var pan=AeroTelephotoCamera.ActivePan;
        var slider=AeroValueSlider.Active;
        var capture=pan!=null?pan.PanOwner:slider!=null?slider.InteractionOwner:null;
        if(capture=="ray-left"||Layout.DragOwner=="left")leftNear=directLeftValid=false;
        if(capture=="ray-right"||Layout.DragOwner=="right")rightNear=directRightValid=false;
        Near.Sample(leftNear,World(left.position),World(leftThumb.position),rightNear,World(right.position),World(rightThumb.position),Time.unscaledDeltaTime);
        bool consumed=Near.ConsumedThisSample;
        DirectTouch.Sample(directLeftValid&&!Near.NearLeft&&!consumed,World(left.position),directRightValid&&!Near.NearRight&&!consumed,World(right.position),Time.unscaledDeltaTime);
    }
    void TryRestoreProfile()
    {
        if(restoreAttempted||Profiles==null||!focused||Time.frameCount<=initializedFrame+2)return;
#if UNITY_EDITOR
        if(DirectInputForChecks)return;
#else
        var head=UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.CenterEye);
        if(!head.isValid||!head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked,out bool tracked)||!tracked)return;
#endif
        restoreAttempted=true;Profiles.RestoreSavedLayout();
    }
    // Profile restoration does not replay the user's open/close gesture or mark dirty.
    public void RestoreMainVisibility(bool visible)
    {
        AeroWindowGenie.Cancel(card.transform);
        card.SetActive(visible);entry.gameObject.SetActive(false);
        if(visible)hudView.PlayReveal();
    }
#if UNITY_EDITOR
    public void CloseCardForChecks() { AeroWindowGenie.Cancel(card.transform); CloseCard((Transform)null); }
    public bool DirectInputForChecks;
#endif
    public void OpenOrRecall() { if(Compact.ToolsFallbackVisible){Layout.ToggleTools();return;}if(Layout.NeedsRecall){if(!IsCardOpen)OpenFromHand();Recenter();}else if(IsCardOpen)Recenter();else OpenFromHand(); }
    public void CycleFollowMode()
    {
        SetFollowMode(Layout.MainAnchor==AeroWindowAnchor.Hand||Layout.MainAnchor==AeroWindowAnchor.View
            ?HudSoftFollow.FollowMode.Soft:(HudSoftFollow.FollowMode)(((int)follow.Mode+1)%3));
    }
    public void Recenter()
    {
        Layout.Recall();Physics.SyncTransforms();RefreshSettings("主卡已移到面前");
    }
    public void RecenterSky() { if(Sky!=null)Sky.Recall();RefreshSettings("天空地图已回到前上方"); }
    public bool MainInPalm => Layout != null && Layout.MainInPalm;

    public void ToggleMainInPalm()
    {
        if (Layout == null) return;
        if (Layout.MainInPalm) Layout.UndockMainFromPalm(true);
        else Layout.DockMainToPalm();
    }

    public void RecallMainFromHand()
    {
        if (MainInPalm) { Layout.UndockMainFromPalm(true); return; }
        if (!IsCardOpen) OpenFromHand();
        Layout.Recall();
        Physics.SyncTransforms();
        if(Feedback!=null)Feedback.Notify("主卡已回到面前");
    }
    public void RecallToolsFromHand()
    {
        if (!Layout.Editing) Layout.BeginEdit(false);
        Layout.OpenTools();
        Widgets.RecallPlacement();
        Physics.SyncTransforms();
        if(Feedback!=null)Feedback.Notify("设置面板已回到面前");
    }
    public void ToggleRightShortcut(string id)
    {
        if (ToolsEntry != null) ToolsEntry.TogglePin(id);
        RefreshSettings();
    }

    public void ToggleDailyWidget(string id)
    {
        if (Layout == null || Widgets == null) return;
        bool opened = Layout.ToggleDailyWidget(id);
        string title = id;
        foreach (var item in Widgets.Items) if (item.Id == id) { title = item.Title; break; }
        if (hudView != null) hudView.RefreshHub();
        if (Feedback != null) Feedback.Notify(title + (opened ? "已打开" : "已关闭"));
    }

    public void ToggleSkyMap() => SetSkyVisible(!Sky.Visible);
    public enum ResetScope { Display, Interaction, Layout, All, Temple }
    public void ResetViewOptions()=>ResetSettings(ResetScope.All);
    public void ResetSettings(ResetScope scope)
    {
        ClearPresses();
        if(scope==ResetScope.All||scope==ResetScope.Display)
        {
            Layout.SetShortcutPriority(true,true);
            GlassOpacity.ResetDefaults();
        }
        if(scope==ResetScope.All||scope==ResetScope.Interaction)
        {
            HandEntry.ResetHeight();
            SetHandEntryMode(0);
            ToolsEntry.ResetShortcuts();
        }
        if(scope==ResetScope.All||scope==ResetScope.Interaction||scope==ResetScope.Temple)Temple.Reset();
        if(scope==ResetScope.All||scope==ResetScope.Layout)
        {
            Compact.SetPlacement(AeroCompactHud.Placement.Hidden);
            Layout.ConfigureMotion(true, 1.2f, true);
            Layout.ResetAll();
        }
        if(scope==ResetScope.All)Feedback.SetSoundEnabled(true);
        Physics.SyncTransforms();
        RefreshSettings("已恢复默认设置");
    }
    public void OpenLayoutProfiles() => OpenLayoutTools(true);

    public void OpenLayoutTools(bool profiles)
    {
        Layout.BeginEdit(false);
        Layout.OpenTools();
        Widgets.SetPage(profiles);
    }
    public void ShowDetailForLayout()
    {
        AeroWindowGenie.Cancel(card.transform);
        if(hudView.IsSettingsOpen)hudView.ShowMap(false);card.SetActive(true);Layout.PlaceOpenedCard();
    }
    public void ToggleHandEntry()
    {
        legacyEntry=false;entry.gameObject.SetActive(false);
        if(!HandEntry.EnabledForEntry){HandEntry.EnabledForEntry=true;HandEntry.ShortcutsEnabled=false;}
        else if(!HandEntry.ShortcutsEnabled)HandEntry.ShortcutsEnabled=true;
        else{HandEntry.EnabledForEntry=false;HandEntry.ShortcutsEnabled=false;}
        HandEntry.RequireRelease();ResetPresses();
    }
    public void RefreshSettings(string message=null)
    {
        if(hudView!=null&&hudView.SettingsView!=null)hudView.SettingsView.Refresh();
        if(hudView!=null)hudView.RefreshHub();
        if(message!=null&&Feedback!=null)Feedback.Notify(message);
    }
    public void SetSkyVisible(bool visible)
    {
        if(Sky.Visible!=visible){if(visible)Sky.Show();else Sky.Hide();}
        hudView.RefreshSkyButton(Sky.Visible);RefreshSettings(visible?"天空地图已开启":"天空地图已关闭");
    }
    public void SetCompactPlacement(AeroCompactHud.Placement side) { Compact.SetPlacement(side);RefreshSettings("小型读数位置已更新"); }
    public void SetHandEntryMode(int mode)
    {
        HandEntry.EnabledForEntry=mode!=2;HandEntry.ShortcutsEnabled=mode==1;legacyEntry=false;entry.gameObject.SetActive(false);
        HandEntry.RequireRelease();ResetPresses();RefreshSettings("入口方式已更新");
    }
    public void SetHandHeight(float height){HandEntry.SetHeight(height);RefreshSettings("手背按钮高度已更新");}
    public void SetFollowMode(HudSoftFollow.FollowMode mode)
    {
        bool detached=Layout.MainAnchor==AeroWindowAnchor.Hand||Layout.MainAnchor==AeroWindowAnchor.View;
        if(!detached&&follow.Mode==mode){RefreshSettings();return;}
        if(detached)Layout.ReleaseToFollow();follow.SetMode(mode);Layout.SetAnchorFromFollowMode();Profiles.MarkChanged();
        RefreshSettings(mode==HudSoftFollow.FollowMode.Fixed?"主卡已固定在环境中":"主卡跟随方式已更新");
    }
    public bool SetPanelDistance(float distance)
    {
        if(Layout.MainAnchor==AeroWindowAnchor.Hand||Layout.MainAnchor==AeroWindowAnchor.View){RefreshSettings("移回面前后可调距离");return false;}
        if(Mathf.Approximately(follow.Distance,distance)){RefreshSettings();return true;}
        Layout.InvalidateMainUndo();follow.CaptureOffset();follow.SetDistance(distance);follow.ApplyOffset();Physics.SyncTransforms();RefreshSettings("面板距离已更新");Profiles.MarkChanged();return true;
    }
    public void ShowHelp(){if(Feedback!=null)Feedback.ShowHelp();}
    public void SetFeedbackSound(bool enabled){if(Feedback!=null)Feedback.SetSoundEnabled(enabled);RefreshSettings(enabled?"确认提示音已开启":"确认提示音已关闭");}
    public void SetGlassOpacityMode(AeroGlassOpacityMode mode)
    {
        if(GlassOpacity==null)return;
        GlassOpacity.SetMode(mode);
        RefreshSettings(mode==AeroGlassOpacityMode.Auto?"玻璃透明度已切换为自动":"玻璃透明度已切换为手动");
    }
    public void SetGlassTransparency(float value)
    {
        if(GlassOpacity==null)return;
        bool wasAuto=GlassOpacity.Mode==AeroGlassOpacityMode.Auto;
        GlassOpacity.SetManualTransparency(value);
        RefreshSettings(wasAuto?"玻璃透明度已切换为手动":$"玻璃透明度已设为{Mathf.RoundToInt(GlassOpacity.EffectiveTransparency*100f)}%");
    }

    public void OpenDataFromShortcut() { if(!IsCardOpen)OpenFromHand();hudView.ShowMap(false); }

    public void CloseFromNavigation() =>
        CloseCard(ToolsEntry != null ? ToolsEntry.ShortcutOrigin("hud") : null);

    public void ToggleFromHand() => ToggleFromHand(null);

    public void ToggleFromHand(Transform source)
    {
        if(Layout.Dragging||Profiles!=null&&Profiles.ModalOpen)return;
        if(Layout.Editing&&IsCardOpen&&!IsCardVisible){Layout.SelectWidget("main");return;}
        if(AeroWindowGenie.IsClosingOf(card.transform))AeroWindowGenie.Cancel(card.transform);
        if(MainInPalm && !IsCardVisible){Layout.UndockMainFromPalm(true);return;}
        if(IsCardOpen)CloseCard(source);
        else OpenFromHand(source);
    }

    bool UpdatePointer(HandPointer pointer, MetaAimHand hand, out bool valid)
    {
        bool near=(DirectTouch!=null&&(pointer==leftPointer?DirectTouch.NearLeft:DirectTouch.NearRight))
            ||(Near!=null&&(pointer==leftPointer?Near.NearLeft:Near.NearRight));
        bool keyboardEscape=Profiles!=null&&Profiles.KeyboardEscapeMode;
        bool inputFocus=focused||keyboardEscape;
        if(pointer.wasNear!=near){pointer.gate=default;pointer.pinch=default;pointer.pendingPress=false;pointer.wasNear=near;}
        bool handValid=ReadHand(hand)&&inputFocus&&!near;
        Vector3 controlPos=default;Quaternion controlRot=Quaternion.identity;bool trigger=false;
        bool controller=!handValid&&ControllerRay(pointer==leftPointer,out controlPos,out controlRot,out trigger)&&
            inputFocus&&!near;
        valid = handValid||controller;
        if (pointer.wasValid != valid && Time.unscaledTime < diagnosticsUntil)
        {
            Debug.Log("[AeroPulse Hands] TRACK " + pointer.line.name + " valid=" + valid +
                      " flags=" + (hand != null ? hand.aimFlags.ReadValue().ToString() : "none"));
            pointer.wasValid = valid;
        }
        bool showRay = Profiles.QuickOpen || ToolsEntry.Lab.HasVisibleUi || ToolsEntry.Selecting || (pointer==leftPointer && ToolsEntry.HasDailyShortcuts) || HandEntry.PalmMap.isActiveAndEnabled || (MainInPalm && HandEntry.PalmFacing) || ToolsEntry!=null&&ToolsEntry.Visible || IsCardOpen || Layout.HasVisibleInteractiveWidgets || Layout.Editing || Compact.FallbackVisible || (HandEntry != null && (!HandEntry.EnabledForEntry || HandEntry.ShortcutsVisible));
        pointer.line.enabled = valid && showRay;
        pointer.tip.gameObject.SetActive(false);
        pointer.target = null;
        pointer.button = null;
        pointer.handle = null;pointer.zone=null;
        pointer.overCard = false;
        pointer.pressed = false;
        if (!valid)
        {
            pointer.gate.Step(false, false);
            pointer.pinch = default;pointer.pendingPress=false;
            return false;
        }
        float strength = controller?0f:hand.pinchStrengthIndex.ReadValue();
        float jointStrength = -1f;
        if (handSubsystem != null && handSubsystem.running)
        {
            var trackedHand = pointer == leftPointer ? handSubsystem.leftHand : handSubsystem.rightHand;
            if (trackedHand.isTracked && trackedHand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out _) &&
                trackedHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out _))
            {
                var shape = trackedHand.CalculateFingerShapeUncached(XRHandFingerID.Index, XRFingerShapeTypes.Pinch);
                if (shape.TryGetPinch(out float value))
                {
                    jointStrength = value;

                }
            }
        }
        bool sourceChanged=false;
        bool pressed = controller?trigger:pointer.pinch.Step(strength, hand.indexPressed.isPressed,jointStrength,out sourceChanged);
        if (sourceChanged || pointer.controllerSource != controller)
        {
            pointer.gate = default;
            pointer.pendingPress = false;
            pointer.controllerSource = controller;
        }
        pointer.pressed = pressed;
        bool select = pointer.gate.Step(true, pressed);
        if(!pressed)pointer.pendingPress=false;
        if(select){pointer.pendingPress=true;pointer.pressStarted=Time.unscaledTime;}
        // Meta Aim is in the same tracking space as the HMD pose driver.
        var space = view.transform.parent;
        Vector3 position = controller?controlPos:hand.devicePosition.ReadValue();
        Quaternion rotation = controller?controlRot:hand.deviceRotation.ReadValue();
        if (space != null)
        {
            position = space.TransformPoint(position);
            rotation = space.rotation * rotation;
        }
        var ray = new Ray(position, rotation * Vector3.forward);
        pointer.ray=ray;
        bool hitSomething = Layout.Raycast(ray,maxDistance,out RaycastHit hit,pointer==rightPointer&&ToolsEntry!=null?ToolsEntry.Root:null);
        pointer.hitDistance=hitSomething?hit.distance:maxDistance;
        if (hitSomething)
        {
            pointer.overCard = Profiles.QuickOpen || ToolsEntry.Lab.Owns(hit.collider.transform) || Layout.Owns(hit.collider.transform) || (pointer == rightPointer && hit.collider.transform.IsChildOf(HandEntry.PalmMap.transform));
            if(keyboardEscape)
            {
                var button = hit.collider.GetComponent<UnityEngine.UI.Button>();
                if(button!=null&&button.IsInteractable()&&Profiles.AllowButton(button))pointer.button=button;
            }
            else
            {
                var handle=hit.collider.GetComponent<AeroDragHandle>();
                if(Layout.CanDragHandle(handle))pointer.handle=handle;
                if(Layout.Editing)pointer.zone=hit.collider.GetComponent<AeroDockZone>();
                if (!IsCardOpen) pointer.target = hit.collider.GetComponent<GazeHotspot>();
                if (pointer.overCard || (Compact.FallbackVisible && hit.collider.gameObject == Compact.OpenButton.gameObject) || (HandEntry.ShortcutsVisible && hit.collider.transform.IsChildOf(HandEntry.ShortcutRoot)))
                {
                    var button = hit.collider.GetComponent<UnityEngine.UI.Button>();
                    if (button != null && button.IsInteractable() && (!Layout.Editing || Layout.ToolbarButton(button) || button==Compact.OpenButton || Layout.IsOwnPanel(button.transform))) pointer.button = button;
                }
            }
        }
        // A cursor is meaningful only at a real surface, never at an arbitrary depth.
        pointer.tip.gameObject.SetActive(hitSomething && showRay);
        Vector3 end = hitSomething ? hit.point - ray.direction * .015f : ray.GetPoint(maxDistance);
        if (Debug.isDebugBuild && Time.unscaledTime < diagnosticsUntil && Time.unscaledTime - pointer.lastDiagnostic >= 1f)
        {
            pointer.lastDiagnostic = Time.unscaledTime;
            Debug.Log("[AeroPulse Hands] INPUT " + pointer.line.name +
                      " strength=" + (controller?"controller":hand.pinchStrengthIndex.ReadValue().ToString("F2")) +
                      " joints=" + jointStrength.ToString("F2") +
                      " native=" + (!controller && hand.indexPressed.isPressed) + " pressed=" + pressed +
                      " target=" + (pointer.target != null ? pointer.target.label : "none"));
        }
        pointer.line.SetPosition(0, position);
        pointer.line.SetPosition(1, end);
        pointer.tip.position = end;
        bool interactive = pointer.target != null || pointer.button != null || pointer.handle != null || pointer.zone != null;
        Color beamColor = interactive
            ? new Color(AeroUiTokens.Mint.r, AeroUiTokens.Mint.g, AeroUiTokens.Mint.b, pressed ? 0.96f : 0.88f)
            : new Color(0.92f, 0.97f, 0.96f, 0.72f);
        Color tipColor = interactive
            ? (pressed ? AeroUiTokens.Ink : AeroUiTokens.Mint)
            : new Color(0.95f, 0.98f, 0.98f, 0.92f);
        float dotScale = interactive ? (pressed ? 0.009f : 0.014f) : 0.011f;
        pointer.tip.localScale = Vector3.one * dotScale;
        pointer.line.startColor = pointer.line.endColor = Color.white;
        pointer.tint.SetTexture("_MainTex", RayBeamTexture());
        pointer.tint.SetColor("_Color", beamColor);
        pointer.line.SetPropertyBlock(pointer.tint);
        pointer.tipTint.SetTexture("_MainTex", Texture2D.whiteTexture);
        pointer.tipTint.SetColor("_Color", tipColor);
        pointer.tipRenderer.SetPropertyBlock(pointer.tipTint);
        // Pose and pinch arrive in separate tracking samples. Accept an actual target
        // reached just after the press edge, without delaying a correctly aimed click.
        bool selectable=pointer.button!=null||pointer.handle!=null||pointer.target!=null;
        bool confirm=pointer.pendingPress&&pressed&&selectable&&Time.unscaledTime-pointer.pressStarted<=0.12f;
        if(confirm||Time.unscaledTime-pointer.pressStarted>0.12f)pointer.pendingPress=false;
        return confirm;
    }

    void Select(HandPointer pointer, string hand)
    {
        Debug.Log("[AeroPulse Hands] SELECT " + hand + " target=" +
                  (pointer.button != null ? pointer.button.name : pointer.target != null ? pointer.target.label : "none"));
        if(Layout.CanDragHandle(pointer.handle))Layout.StartDrag(hand,pointer.handle,pointer.ray,pointer.hitDistance);
        else if (pointer.button != null)
        {
            Layout.FocusShortcut(pointer.button.transform);
            var slider=pointer.button.GetComponentInParent<AeroValueSlider>();
            var pan=pointer.button.GetComponentInParent<AeroTelephotoCamera>();
            if(slider!=null&&slider.Button==pointer.button){if(slider.BeginInteraction("ray-"+hand))slider.SetFromRay(pointer.ray);}
            else if(pan!=null&&pan.PanSurface==pointer.button){pan.BeginPanFromRay("ray-"+hand,pointer.ray);}
            else ActivateButton(pointer.button,pointer.ray.GetPoint(pointer.hitDistance));
        }
        else if (pointer.target != null) OpenCard(pointer.target);
        ResetPresses();
        if(Feedback!=null&&pointer.button!=null&&pointer.button.GetComponentInParent<AeroValueSlider>()!=null)Feedback.Confirm(pointer.button);
    }

    static void ClearHover(HandPointer pointer)
    {
        if (pointer != null && pointer.target != null) pointer.target.SetGazed(false);
    }

    static Texture2D rayBeamTexture;
    static Texture2D RayBeamTexture()
    {
        if (rayBeamTexture != null) return rayBeamTexture;
        const int width = 128;
        var tex = new Texture2D(width, 1, TextureFormat.RGBA32, false)
        {
            name = "AeroHandRayBeam",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        var pixels = new Color[width];
        for (int i = 0; i < width; i++)
        {
            float u = i / (float)(width - 1);
            // Fade in cleanly out of the hand, stay solid in the middle, fade out before the cursor dot.
            float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.24f, u));
            float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 0.98f, u));
            pixels[i] = new Color(1f, 1f, 1f, fadeIn * fadeOut);
        }
        tex.SetPixels(pixels);
        tex.Apply(false, false);
        return rayBeamTexture = tex;
    }

    HandPointer BuildPointer(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = Resources.Load<Material>("AeroHandRay");
        line.useWorldSpace = true;
        line.textureMode = LineTextureMode.Stretch;
        line.positionCount = 2;
        line.startWidth = 0.0022f;
        line.endWidth = 0.0011f;
        line.sortingOrder = 300;
        line.enabled = false;
        var tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        tip.name = name + "Tip";
        tip.layer = 2; // Ignore Raycast: the cursor must never block its own ray.
        Destroy(tip.GetComponent<Collider>());
        var tipRenderer = tip.GetComponent<Renderer>();
        tipRenderer.sharedMaterial = line.sharedMaterial;
        tipRenderer.sortingOrder = 300;
        tip.transform.SetParent(go.transform, false);
        tip.transform.localScale = Vector3.one * 0.012f;
        tip.SetActive(false);
        return new HandPointer { line = line, tip = tip.transform, tipRenderer = tipRenderer };
    }

    void ResetPresses()
    {
        if(leftPointer!=null){leftPointer.gate=default;leftPointer.pendingPress=false;}
        if(rightPointer!=null){rightPointer.gate=default;rightPointer.pendingPress=false;}
    }
    public void ShowSkyMap() { Sky.Show();hudView.RefreshSkyButton(true); }
    public void ShowMapDetail()
    {
        entry.gameObject.SetActive(false);HandEntry.RequireRelease();hudView.ShowMap(true);card.SetActive(true);
        Layout.PlaceOpenedCard();hudView.PlayReveal();ResetPresses();Physics.SyncTransforms();
    }

    public void OpenFromHand() => OpenFromHand(null);

    public void OpenFromHand(Transform source)
    {
        if (IsCardOpen) return;
        // A touch that opens the card must not also click a newly visible button.
        ClearPresses();
        HandEntry.RequireRelease();
        OpenCard(null);
        if (source != null) AeroWindowGenie.PlayOpenIf(card.transform, source);
        if(Feedback!=null)Feedback.Notify("主卡已打开；近处用食指点按");
    }

#if UNITY_EDITOR
    public void LegacyEntryForChecks(bool legacy)
    {
        legacyEntry=legacy;
        HandEntry.EnabledForEntry = !legacy;
        entry.gameObject.SetActive(legacy && !IsCardOpen);
    }
#endif

    void OpenCard(GazeHotspot target)
    {
        AeroWindowGenie.Cancel(card.transform);
        RecordMainVisibilityEdit(true);
        card.SetActive(true);
        if(Layout!=null)Layout.PlaceOpenedCard();else follow.SnapToView();
        if (hudView != null) hudView.PlayReveal();
        if (target != null) target.SetGazed(false);
        entry.gameObject.SetActive(false);
        Debug.Log("[AeroPulse Hands] OPEN " + (target != null ? target.label : "HAND BACK"));
    }

    void RecordMainVisibilityEdit(bool visible)
    {
        if (Layout == null || !Layout.Editing) return;
        bool changed = visible != PreferredMainVisibility;
        MainVisibilityPreference = visible;
        if (changed) Profiles.MarkChanged();
    }

    void CloseCard() => CloseCard(null);

    void CloseCard(Transform sink)
    {
        if (!IsCardOpen || Layout.Dragging || Profiles.ModalOpen) return;
        RecordMainVisibilityEdit(false);
        ClearPresses();
        if (HandEntry != null) HandEntry.RequireRelease();
        if (sink != null)
            AeroWindowGenie.PlayCloseIf(card.transform, sink, FinishCloseCard);
        else
            FinishCloseCard();
    }

    void FinishCloseCard()
    {
        card.SetActive(false);if(Layout!=null)Layout.MainHidden();
        var forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        entry.transform.position = view.transform.position + forward * 3f - Vector3.up * 0.2f;
        entry.transform.rotation = Quaternion.LookRotation(forward);
        entry.transform.Find("HudEntryLabel").rotation = Quaternion.LookRotation(forward);
        entry.gameObject.SetActive(legacyEntry);
        Physics.SyncTransforms();
        if(Feedback!=null)Feedback.Notify("主面板已收起，组件保留");
        Debug.Log("[AeroPulse Hands] CLOSE");
    }

    void OnApplicationFocus(bool hasFocus)
    {
        focused = hasFocus;
        bool keyboardEscape=Profiles!=null&&Profiles.KeyboardEscapeMode;
        if(Profiles!=null)Profiles.SetAppFocused(hasFocus);if(ToolsEntry!=null)ToolsEntry.SetPaused(!hasFocus);
        if(Near!=null)Near.SetPaused(!hasFocus);
        if(!hasFocus)ClearPresses();
        if(!hasFocus&&Layout!=null&&Layout.Dragging)Layout.CancelDrag("APP PAUSED - RESTORED");
        if(Compact!=null)Compact.SetPaused(!hasFocus);
        if(Layout!=null)Layout.SetPaused(!hasFocus&&!keyboardEscape);
        if(Sky!=null)Sky.SetPaused(!hasFocus);
        if(!hasFocus&&Feedback!=null)Feedback.Tick(IsCardOpen,false,false,false,0);
        if (leftPointer != null) { leftPointer.gate = default; leftPointer.pinch = default;leftPointer.pendingPress=false; }
        if (rightPointer != null) { rightPointer.gate = default; rightPointer.pinch = default;rightPointer.pendingPress=false; }
    }

    void OnEnable() { if(ToolsEntry!=null)ToolsEntry.SetPaused(!focused);if(Near!=null)Near.SetPaused(!focused);if(Layout!=null)Layout.SetPaused(!focused);if(Compact!=null)Compact.SetPaused(!focused);if(Sky!=null)Sky.SetPaused(!focused); }

    void OnDisable()
    {
        if(Layout!=null&&!Layout.SurfacesAvailable){Layout.AbandonForTeardown();return;}
        ClearPresses();
        if(ToolsEntry!=null)ToolsEntry.SetPaused(true);
        if(Near!=null)Near.SetPaused(true);
        if(Layout!=null&&Layout.Editing)Layout.EndEdit();
        if(Compact!=null)Compact.SetPaused(true);if(Layout!=null)Layout.SetPaused(true);
        if(Feedback!=null)Feedback.Tick(false,false,false,false,0);
        if (leftPointer != null) { leftPointer.gate = default; leftPointer.pinch = default;leftPointer.pendingPress=false; }
        if (rightPointer != null) { rightPointer.gate = default; rightPointer.pinch = default;rightPointer.pendingPress=false; }
        HasTrackedHand = false;
        ClearHover(leftPointer);
        ClearHover(rightPointer);
        foreach (var pointer in new[] { leftPointer, rightPointer })
            if (pointer != null) { pointer.line.enabled = false; pointer.tip.gameObject.SetActive(false); }
        if (card != null) { AeroWindowGenie.Cancel(card.transform); card.SetActive(false); }
        if (Sky != null) Sky.SetPaused(true);
        if (entry != null) entry.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (card != null) Destroy(card);
        if (Sky != null) Destroy(Sky.gameObject);
        if (Compact != null) Destroy(Compact.gameObject);
        if (Widgets != null) Destroy(Widgets.gameObject);
        if (Feedback != null) Destroy(Feedback.gameObject);
    }

    void BuildCard()
    {
        if (EventSystem.current == null)
            new GameObject("HandExperimentEventSystem", typeof(EventSystem));
        card = new GameObject("PinchHudCard", typeof(RectTransform), typeof(Canvas),
                              typeof(UnityEngine.UI.GraphicRaycaster), typeof(BoxCollider));
        var canvas = card.GetComponent<Canvas>();cardCanvas=canvas;
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = view;
        var rect = (RectTransform)card.transform;
        rect.sizeDelta = new Vector2(AeroUiTokens.PanelWidth, AeroUiTokens.PanelHeight);
        card.GetComponent<BoxCollider>().size = new Vector3(AeroUiTokens.PanelWidth, AeroUiTokens.PanelHeight, 3);
        rect.localScale = Vector3.one * 0.0015f;
        hudView = AeroHudView.Build(card);
        closeButton = hudView.CloseButton;
        follow = card.AddComponent<HudSoftFollow>();
        follow.Initialize(view.transform);
        closeButton.onClick.AddListener(CloseCard);
        card.SetActive(false);
    }

    void BuildEntryLabel()
    {
        foreach (var hotspot in UnityEngine.Object.FindObjectsByType<GazeHotspot>())
        {
            entry = hotspot;
            var label = new GameObject("HudEntryLabel", typeof(TextMesh));
            label.transform.SetParent(hotspot.transform, false);
            label.transform.localScale = Vector3.one / hotspot.transform.lossyScale.x;
            label.transform.position = hotspot.transform.position + Vector3.up * 0.65f;
            label.transform.rotation = Quaternion.LookRotation(label.transform.position - view.transform.position);
            var text = label.GetComponent<TextMesh>();
            text.text = "SPORTS HUD\n<size=40>POINT + PINCH</size>";
            text.fontSize = 64;
            text.characterSize = 0.012f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = Color.white;
        }
    }

}

// Tracking recovery while already pinching must not click. Release arms one press.
public struct PinchPressGate
{
    bool armed;
    public bool Step(bool valid, bool pressed)
    {
        if (!valid) { armed = false; return false; }
        if (!pressed) { armed = true; return false; }
        if (!armed) return false;
        armed = false;
        return true;
    }
}

// Lab thresholds use native continuous pinch strength; hysteresis avoids chatter.
public struct PinchStrengthLatch
{
    bool pressed;
    public bool Step(float strength, bool nativePressed)
    {
        if (nativePressed || strength >= 0.65f) pressed = true;
        else if (strength <= 0.35f) pressed = false;
        return pressed;
    }
}

// A valid joint sample is authoritative. A stale native flag must not hold a
// released finger forever. Switching sources requires a fresh release.
public struct PinchSourceLatch
{
    PinchStrengthLatch latch;
    bool known,joints;
    public bool Step(float nativeStrength,bool nativePressed,float jointStrength,out bool sourceChanged)
    {
        bool useJoints=!float.IsNaN(jointStrength)&&jointStrength>=0f;
        sourceChanged=known&&joints!=useJoints;
        if(sourceChanged)latch=default;
        known=true;joints=useJoints;
        return latch.Step(useJoints?jointStrength:nativeStrength,!useJoints&&nativePressed);
    }
}
