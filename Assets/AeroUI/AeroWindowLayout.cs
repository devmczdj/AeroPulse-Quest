using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Placement owns the reference frame; a manipulation only edits its pose/size.
public class AeroWindowLayout : MonoBehaviour
{
    Quaternion editHeading;
    public bool Editing {get;private set;}
    public int LayerMask {get;private set;} = 7;
    bool LayerEnabled(AeroEditLayer layer)=>(LayerMask&(1<<(int)layer))!=0;
    bool toolsRequested,toolsBeforeDrag;
    public bool Dragging=>dragOwner!=null;
    public bool NearDragging=>Dragging&&nearDragging;
    public bool DragActive=>Dragging&&holdTime>=.15f;
    public string DragOwner=>dragOwner;
    public bool SelectedCompact=>selected!=main;
    public string SelectedId=>selected.Key;
    public bool HasVisibleWidgets { get {foreach(var p in panels)if(p.Key!="main"&&p.Key!="legacy"&&p.Root.gameObject.activeSelf&&p.Canvas.enabled)return true;return false;} }
    public bool HasVisibleInteractiveWidgets
    {
        get
        {
            foreach(var panel in panels)
                if(panel.Interactive&&panel.Canvas.isActiveAndEnabled)return true;
            return false;
        }
    }
    public bool SurfacesAvailable {get{if(owner==null||owner.Widgets==null||owner.Widgets.CatalogRoot==null||panels==null)return false;foreach(var p in panels)if(p.Root==null||p.Canvas==null)return false;return true;}}
    const string FrontKey="AeroPulse.ShortcutFront", InputKey="AeroPulse.ShortcutInput";
    public bool ShortcutFront {get;private set;}
    public bool PreferShortcutInput {get;private set;}
    public bool ShortcutInput=>ShortcutFront&&PreferShortcutInput;
    readonly List<Canvas> shortcuts=new List<Canvas>(4);

    public void SetShortcutPriority(bool front,bool input)
    {
        ShortcutFront=front;
        PreferShortcutInput=input;
        PlayerPrefs.SetInt(FrontKey,front?1:0);
        PlayerPrefs.SetInt(InputKey,input?1:0);
        PlayerPrefs.Save();
        RefreshShortcutOrder();
    }

    public void OpenShortcut(Canvas canvas)
    {
        if(Editing)return;
        shortcuts.Remove(canvas);
        shortcuts.Add(canvas);
        RefreshShortcutOrder();
    }

    public void FocusShortcut(Transform target)
    {
        if(Editing)return;
        for(int i=shortcuts.Count-2;i>=0;i--)
            if(target.IsChildOf(shortcuts[i].transform)){OpenShortcut(shortcuts[i]);return;}
    }

    public void CloseShortcut(Canvas canvas)
    {
        if(!shortcuts.Remove(canvas))return;
        canvas.sortingOrder=0;
        RefreshShortcutOrder();
    }

    void RefreshShortcutOrder()
    {
        // The optics lab temporarily hides the telescope without closing it.
        for(int i=0;i<shortcuts.Count;i++)
            shortcuts[i].sortingOrder=ShortcutFront?10+i:0;
    }

    int ShortcutRank(Transform target)
    {
        if(!ShortcutInput||Editing)return 0;
        for(int i=shortcuts.Count-1;i>=0;i--)
            if(target.IsChildOf(shortcuts[i].transform))return i+1;
        return 0;
    }

    bool transientZoom,zoomFromSelection;
    const float CollapseDelay=.5f;
    struct ChromeState
    {
        public bool Expanded, Corner;
        public float CollapseTimer, ResizeTimer, Blend;
        public bool ShowResize => Expanded || Corner;
        public void Reset() => this = default;
    }
    public bool TransientChromeExpanded => FindPanel("zoom").Chrome.Expanded;
    public bool TransientResizeVisible => FindPanel("zoom").Chrome.ShowResize;
    bool DailyChrome(Panel p) => p == main ? !Editing && !MainInPalm : IsTransientZoom(p);
    public bool IsHandleHidden(AeroDragHandle h) => h && h.Resize && !Editing &&
        (h == main.Resize ? !main.Chrome.ShowResize : h.PanelId == "zoom" && transientZoom && !TransientResizeVisible);
    float BarWidth(Panel p)=>Mathf.Clamp(((RectTransform)p.Root).rect.width*.72f,240f,300f);
    bool IsTransientZoom(Panel p) => transientZoom && !Editing && p != null && p.Telephoto && p.Root.gameObject.activeSelf;
    public bool HasDailyDraggable => !Editing && ((!MainInPalm && main.Root.gameObject.activeSelf) ||
        (transientZoom && IsTransientZoom(FindPanel("zoom"))));
    public bool CanDragHandle(AeroDragHandle handle)
    {
        if (!handle || handle.Sky) return false;
        if (Editing) return true;
        if (handle.CatalogMove || !string.IsNullOrEmpty(handle.CatalogId)) return false;
        var panel = FindPanel(handle.PanelId);
        return panel != null && DailyChrome(panel) && panel.Root.gameObject.activeSelf && !AeroWindowGenie.IsPlayingOf(panel.Root) && (handle == panel.Move || handle == panel.Depth || handle == panel.Resize);
    }

    public bool MainInPalm { get; private set; }
    Snapshot beforePalm;
    Vector3 palmEye;
    const float PalmMainScale = .00038f;

    public void DockMainToPalm()
    {
        if (Editing || Dragging || main == null || MainInPalm) return;
        var root = main.Root;
        AeroWindowGenie.Cancel(root);
        beforePalm = Capture(main);
        palmEye = eye.transform.position;
        MainInPalm = true;
        main.Chrome.Reset();
        SetEditUI(false);
        var hand = owner.HandEntry;
        var target = hand.PalmFacing || hand.AnchorTracked ? hand.PalmPose :
            new Pose(eye.transform.TransformPoint(new Vector3(-.18f,-.2f,.42f)), eye.transform.rotation);
        var startRotation = root.localRotation;
        root.SetPositionAndRotation(target.position, target.rotation);
        root.localScale = Vector3.one * PalmMainScale;
        AeroWindowGenie.PlayMorphFromWorldIf(root, beforePalm.World.position, beforePalm.Scale, .26f, startRotation);
        SetRendering(main, !paused && (hand.PalmFacing || AeroWindowGenie.IsPlayingOf(root)));
        owner.RefreshSettings("主卡已放入掌心 · 翻掌查看，长按左手背召回");
        Physics.SyncTransforms();
    }

    public void UndockMainFromPalm(bool animate = true)
    {
        if (!MainInPalm || main == null) return;
        var root = main.Root;
        var start = root.position;
        var scale = root.localScale;
        var rotation = root.localRotation;
        AeroWindowGenie.Cancel(root);
        MainInPalm = false;
        Restore(main, beforePalm);
        var offset = root.position - eye.transform.position;
        if (IsEnvironment(main))
        {
            if (Vector3.Angle(eye.transform.forward, offset) > 65f || offset.magnitude < .35f)
                root.position = eye.transform.position + eye.transform.forward * Vector3.Distance(beforePalm.World.position, palmEye);
            main.Follow.CaptureOffset();
        }
        else if (main.Anchor == AeroWindowAnchor.View || owner.HandEntry.AnchorTracked) ApplyAttached(main);
        SetEditUI(false);
        if (animate) AeroWindowGenie.PlayMorphFromWorldIf(root, start, scale, .28f, rotation);
        owner.RefreshSettings("主卡已回到面前");
        Physics.SyncTransforms();
    }

    void CancelAllGenies(){if(panels==null)return;foreach(var p in panels)AeroWindowGenie.Cancel(p.Root);}

    // Scene teardown may destroy independent canvases before the owner is disabled.
    public void AbandonForTeardown(){MainInPalm=false;CancelAllGenies();ClearGuides();shortcuts.Clear();transientZoom=zoomFromSelection=false;dragOwner=null;nearDragging=false;creating=false;Editing=false;}
    public Transform WidgetRoot(string key)=>FindPanel(key)?.Root;
    public Button WidgetClose(string key)=>FindPanel(key)?.Close;
    public AeroWindowAnchor MainAnchor=>main.Anchor;
    public AeroWindowAnchor CompactAnchor=>small.Anchor;
    public bool HasSkyPlacement=>false;
    public AeroWindowAnchor SkyAnchor=>AeroWindowAnchor.World;
    // Old Editor helpers remain compilable; these zones never enter the new UI.
    public AeroDockZone WorldZone,ViewZone,HandZone;
    public AeroDragHandle CardHandle,SkyHandle,ResizeHandle,CompactHandle,CompactResizeHandle,DepthHandle,CompactDepthHandle;
    public Button DoneButton,UndoButton,ResetButton,PinButton,EnvironmentButton,HandButton,ViewButton,SelectMainButton,SelectCompactButton,SpeedButton;
    public string MainLabel=>main.Anchor==AeroWindowAnchor.Hand?"HAND DOCK":main.Anchor==AeroWindowAnchor.View?"VIEW DOCK":main.Follow.ModeLabel;
    public float MainScale=>main.Follow.UserScale;
    public float CompactScale=>small.Follow.UserScale;
    public bool NeedsRecall {get{if(!Editing)return main.Root.gameObject.activeSelf&&NeedsRecallFor(main);foreach(var p in panels)if(ActiveInScope(p)&&NeedsRecallFor(p))return true;return false;}}
#if UNITY_EDITOR
    public float DeltaForChecks;
#endif
    sealed class Panel
    {
        public ChromeState Chrome;
        public string Key,Title;public Button Close,Body;public bool Placed,Interactive;public Transform Root;public HudSoftFollow Follow;public AeroWindowAnchor Anchor;
        public Pose Local;public bool Pinned,Tracked=true;public HudSoftFollow.FollowMode Speed=HudSoftFollow.FollowMode.Soft;
        public Pose[] Saved=new Pose[4];public bool[] HasSaved=new bool[4];
        public Canvas Canvas;public Collider[] Colliders;public AeroDragHandle Move,Resize,Depth;
        public RectTransform ChromeBar;public Image ChromeBarImage;public TextMeshProUGUI BarTag;
        public Button BarClose;
        public CanvasGroup MetricOpacity;
        public float Retreat, ReturnDelay, MotionStartRetreat;
        public Vector3 Departure, ReturnOrigin;
        public bool Hidden, WasMovingFast, MidReturnBlend;
        public AeroTelephotoCamera Telephoto;
        public Transform[] Detail;
        public bool Reduced;
        public Snapshot Undo;public bool HasUndo;
    }
    Vector3 resizeStart;
    sealed class Snapshot
    {
        public Vector2 Frame;
        public Pose World,Local,Offset;public Vector3 Scale;public AeroWindowAnchor Anchor;
        public float Distance,Size;public HudSoftFollow.FollowMode Mode,Speed;public bool Pinned,Placed;
        public Pose[] Saved;public bool[] HasSaved;
    }
    PinchHudExperiment owner;Camera eye;Panel main,small,selected;Panel[] panels;
    RectTransform environmentOptions;
    Button followButton;
    RectTransform toolbar;
    Collider[] toolbarColliders;
    readonly List<Button> buttons=new List<Button>();
    string dragOwner;float holdTime,startProjection,startRadius,minRadius,maxRadius;
    public bool ResizingCatalog => catalogMoving && resizing;
    bool resizing,depthMoving,handPlane,creating,wasVisible,paused,catalogMoving;Pose catalogMoveBefore;Vector3 catalogMoveHit;Vector3 catalogMoveScale;Plane catalogMovePlane;Vector3 catalogMoveCenter;float catalogMoveRadius;Vector3 catalogMoveStartOrigin;Snapshot catalogBefore;Pose catalogSpawn;Panel creatingPanel;float handHeight;Vector3 handNormal;Vector3 pivot,diagonal,orbitCenter,radial,startOrigin,orbitHit;Plane resizePlane,orbitPlane;Snapshot before;
    readonly RaycastHit[] hits=new RaycastHit[64];
    Button hoverLeft,hoverRight;
    bool nearDragging,suppressChanges;
    Vector3 nearDirection;
    void Changed(){if(!suppressChanges&&owner.Profiles!=null)owner.Profiles.MarkChanged();}
    bool NeedsRecallFor(Panel p)=>p.Anchor==AeroWindowAnchor.Hand&&!owner.HandEntry.AnchorTracked||Vector3.Angle(eye.transform.forward,p.Root.position-eye.transform.position)>70;
    public void Initialize(PinchHudExperiment hud,Camera camera,Transform detail,Transform sky)
    {
        owner=hud;eye=camera;
        RetreatEnabled = PlayerPrefs.GetInt(RetreatKey, 1) != 0;
        CatchUp = PlayerPrefs.GetInt(RetreatKey + ".Chase", 1) != 0;
        RetreatSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(RetreatKey + ".Speed", 1.2f), .6f, 2.5f);
        ShortcutFront=PreferShortcutInput=PlayerPrefs.GetInt(FrontKey,1)!=0 && PlayerPrefs.GetInt(InputKey,1)!=0;
        main=MakePanel(detail,owner.Follow,AeroWindowAnchor.Follow,false);
        var compact=owner.Compact.transform;compact.SetParent(null,true);
        var f=compact.gameObject.AddComponent<HudSoftFollow>();f.Initialize(eye.transform);f.ConfigureScale(.0009f/1.05f,1.05f);
        small=MakePanel(compact,f,AeroWindowAnchor.View,true);small.Local=new Pose(new Vector3(-.42f,-.14f,1.05f),Quaternion.identity);
        main.Key="main";main.Title="主面板";main.Placed=true;small.Key="legacy";small.Title="旧小窗";
        var all=new List<Panel>{main,small};
        foreach(var item in owner.Widgets.Items)
        {
            var follow=item.Root.gameObject.AddComponent<HudSoftFollow>();follow.Initialize(eye.transform);follow.ConfigureScale(.00075f/.85f,.85f);
            var panel=MakePanel(item.Root,follow,AeroWindowAnchor.Follow,false);panel.Key=item.Id;panel.Title=item.Title;panel.Interactive=item.Interactive;panel.Telephoto=item.Root.GetComponent<AeroTelephotoCamera>();
            var secondary=new List<Transform>();
            foreach(Transform child in item.Root)
                if(child.name.StartsWith("TempleHint") || child.name=="FusionSignalCaption" ||
                   child.name=="FusionSignal" || child.name=="FusionCruise" || child.name=="FusionClimb" ||
                   child.name=="ElevationAdvance" || child.name=="ElevationNext" ||
                   child.name=="ZoomTwo" || child.name=="ZoomFour" || child.name=="ZoomSlider")
                    secondary.Add(child);
            panel.Detail=secondary.ToArray();
            panel.MetricOpacity = item.Root.gameObject.AddComponent<CanvasGroup>();
            var size=((RectTransform)item.Root).sizeDelta;
            panel.Close=AeroHudView.ActionButton(item.Root,"CloseWidget_"+item.Id,"关闭",new Vector2(size.x*.5f-24f,size.y*.5f-24f),new Vector2(40,40),new Vector3(48,48,8));AeroUiIcons.Apply(panel.Close,"close",28);
            string key=item.Id;panel.Close.onClick.AddListener(()=>CloseWidget(key));
            if(panel.Telephoto!=null&&panel.Telephoto.TopCloseButton!=null)panel.Telephoto.TopCloseButton.onClick.AddListener(()=>CloseWidget(key));
            all.Add(panel);
        }
        panels=all.ToArray();
        foreach(var panel in panels){panel.Move.PanelId=panel.Depth.PanelId=panel.Resize.PanelId=panel.Key;if(panel.BarTag!=null)panel.BarTag.text=panel.Title;}
        main.Close=main.Root.GetComponent<AeroHudView>().CloseButton;
        var mainClose=(RectTransform)main.Close.transform;mainClose.anchoredPosition=new Vector2(330,172);mainClose.sizeDelta=new Vector2(44,44);main.Close.GetComponent<BoxCollider>().size=new Vector3(52,52,8);AeroUiIcons.Apply(main.Close,"close",24);
        float mainBarY=-((RectTransform)main.Root).rect.height*.5f-36f;
        var mainBarClose=AeroHudView.ActionButton(main.Root,"MainBarClose","关闭",new Vector2(BarWidth(main)*.5f-26f,mainBarY),new Vector2(40f,36f),new Vector3(46f,56f,8f));
        AeroUiIcons.Apply(mainBarClose,"close",20);
        mainBarClose.GetComponent<Image>().color=Color.clear;
        mainBarClose.onClick.AddListener(()=>main.Close.onClick.Invoke());
        mainBarClose.gameObject.SetActive(false);
        main.BarClose=mainBarClose;main.Colliders=null;
        owner.Widgets.Requested=AddWidget;owner.Widgets.Finished=EndEdit;
        owner.Widgets.Hidden=HideTools;
        owner.Widgets.WidgetCloseRequested=CloseWidget;
        owner.Widgets.WidgetRecallRequested=RecallWidget;
        owner.Widgets.WidgetResized=SyncPanelFrame;
        owner.Widgets.LayerRequested=ToggleLayer;owner.Widgets.RecallRequested=RecallCatalog;
owner.Compact.PlacementChanged=CompactPreset;selected=main;CardHandle=main.Move;ResizeHandle=main.Resize;CompactHandle=small.Move;CompactResizeHandle=small.Resize;DepthHandle=main.Depth;CompactDepthHandle=small.Depth;
        WorldZone=LegacyZone(AeroWindowAnchor.World);ViewZone=LegacyZone(AeroWindowAnchor.View);HandZone=LegacyZone(AeroWindowAnchor.Hand);
        toolbar=AeroHudView.NewRect("PlacementChoices",detail,Vector2.zero,new Vector2(432,72));
        Backing(toolbar,new Vector2(432,72),Vector2.zero);
        EnvironmentButton=Button(toolbar,"PlaceEnvironment","环境","cube",-144,0,136,()=>SetPlacement(AeroWindowAnchor.Follow));
        HandButton=Button(toolbar,"PlaceHand","手部","hand-open",0,0,136,()=>SetPlacement(AeroWindowAnchor.Hand));
        ViewButton=Button(toolbar,"PlaceView","面前","vr-headset",144,0,136,()=>SetPlacement(AeroWindowAnchor.View));
        environmentOptions=AeroHudView.NewRect("EnvironmentOptions",toolbar,new Vector2(0,-74),new Vector2(432,68));
        Backing(environmentOptions,new Vector2(432,68),Vector2.zero);
        PinButton=Button(environmentOptions,"WorldPin","固定","pushpin",-144,0,136,()=>{if(selected.Anchor==AeroWindowAnchor.Follow)TogglePin();});
        followButton=Button(environmentOptions,"Follow","跟随","crosshair",0,0,136,()=>{if(selected.Anchor==AeroWindowAnchor.World)TogglePin();});
        SpeedButton=Button(environmentOptions,"FollowSpeed","柔和","fast-forward",144,0,136,ToggleSpeed);
        toolbarColliders=toolbar.GetComponentsInChildren<Collider>(true);
        DoneButton=owner.Widgets.DoneButton;
        // Retired sidebar controls remain absent; Done belongs to the shared catalog.
        main.Follow.SnapToView();ApplyAttached(small);SetEditUI(false);
    }
    Panel MakePanel(Transform t,HudSoftFollow f,AeroWindowAnchor anchor,bool compact)
    {
        var p=new Panel{Root=t,Follow=f,Anchor=anchor,Canvas=t.GetComponent<Canvas>()};
        var rect=(RectTransform)t;var size=rect.rect.size;
        p.Body=t.gameObject.AddComponent<Button>();p.Body.transition=Selectable.Transition.None;
        var bodyCollider=t.GetComponent<BoxCollider>();if(bodyCollider==null)bodyCollider=t.gameObject.AddComponent<BoxCollider>();
        bodyCollider.size=new Vector3(size.x,size.y,3);p.Body.onClick.AddListener(()=>SelectWidget(p.Key));
        float barW=BarWidth(p),barY=-size.y*.5f-36f;
        var barImg=AeroHudView.AddPanelImage(t,"ChromeBar",Resources.Load<Sprite>("JetStyle/RoundedRect"),new Vector2(0,barY),new Vector2(barW,44f),new Color(.04f,.07f,.08f,.92f));
        barImg.type=Image.Type.Sliced;barImg.pixelsPerUnitMultiplier=3f;barImg.raycastTarget=false;barImg.gameObject.SetActive(false);
        p.ChromeBar=barImg.rectTransform;p.ChromeBarImage=barImg;
        p.Move=Handle(t,"OrbitHandle",new Vector2(0,barY),new Vector2(barW-104f,38f),null,compact,false,null);
        p.Move.GetComponent<Image>().color=Color.clear;
        p.BarTag=AeroHudView.Text(p.Move.transform,"BarTag","",Vector2.zero,new Vector2(barW-112f,34f),19,AeroUiFonts.Interface,AeroUiTokens.Ink,TextAlignmentOptions.Center,0,0,true);
        p.BarTag.raycastTarget=false;
        p.Depth=Handle(t,"DepthHandle",new Vector2(-barW*.5f+26f,barY),new Vector2(40f,36f),"crosshair",compact,false,"远近");
        p.Depth.Depth=true;p.Depth.GetComponent<Image>().color=Color.clear;
        p.Depth.GetComponent<BoxCollider>().size=new Vector3(48f,56f,8f);
        ((RectTransform)p.Depth.transform.Find("Icon")).sizeDelta=new Vector2(20,20);
        p.Resize=Handle(t,"ResizeHandle",new Vector2(size.x*.5f+26f,-size.y*.5f-26f),new Vector2(44f,44f),"move-diagonal",compact,true,"缩放");
        p.Resize.GetComponent<Image>().pixelsPerUnitMultiplier=3f;
        ((RectTransform)p.Resize.transform.Find("Icon")).sizeDelta=new Vector2(22,22);
        return p;
    }
    AeroDragHandle Handle(Transform parent,string name,Vector2 position,Vector2 size,string icon,bool compact,bool resize,string caption)
    {
        var image=AeroHudView.AddPanelImage(parent,name,Resources.Load<Sprite>("JetStyle/RoundedRect"),position,size,AeroUiTokens.ButtonFill);
        image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=4f;
        image.gameObject.AddComponent<BoxCollider>().size=new Vector3(size.x+8,size.y+8,8);
        if(!string.IsNullOrEmpty(icon))
            AeroHudView.AddPanelImage(image.transform,"Icon",AeroUiIcons.Get(icon),Vector2.zero,new Vector2(28,28),AeroUiTokens.Ink);
        if(!string.IsNullOrEmpty(caption))
        {
            var label=AeroHudView.Text(image.transform,"Caption",caption,Vector2.zero,new Vector2(64,30),18,AeroUiFonts.Interface,AeroUiTokens.Ink,TextAlignmentOptions.Center,0,0,true);
            label.enabled=false;
        }
        var h=image.gameObject.AddComponent<AeroDragHandle>();h.Compact=compact;h.Resize=resize;h.gameObject.SetActive(false);return h;
    }
    AeroDockZone LegacyZone(AeroWindowAnchor anchor){var go=new GameObject("Legacy"+anchor);var z=go.AddComponent<AeroDockZone>();z.Anchor=anchor;go.SetActive(false);return z;}
    void Backing(Transform parent,Vector2 size,Vector2 position)
    {
        var image=AeroHudView.AddPanelImage(parent,"Backing",Resources.Load<Sprite>("JetStyle/RoundedRect"),position,size,new Color(.04f,.07f,.08f,.96f));
        image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=8;
        image.gameObject.AddComponent<AeroGlassSurface>().Initialize(image.color);
    }
    Button Button(Transform parent,string name,string label,string icon,float x,float y,float width,UnityEngine.Events.UnityAction action)
    {
        var b=AeroHudView.ActionButton(parent,name,label,new Vector2(x,y),new Vector2(width,48),new Vector3(width+4,52,8));AeroUiIcons.Label(b,icon,label);b.onClick.AddListener(action);buttons.Add(b);return b;
    }
    void Caption(Button button,string value){var text=button.GetComponentInChildren<TextMeshProUGUI>(true);if(text.text!=value)text.text=value;}
    static AeroEditLayer LayerOf(Panel p)=>p.Anchor==AeroWindowAnchor.Hand?AeroEditLayer.Hand:p.Anchor==AeroWindowAnchor.View?AeroEditLayer.View:AeroEditLayer.Environment;
    bool ActiveInScope(Panel p)=>p.Root.gameObject.activeSelf&&(!Editing||p==main||p==small||LayerEnabled(LayerOf(p)));
    void EnsureSelection()
    {
        if(selected!=null&&ActiveInScope(selected))return;
        foreach(var p in panels)if(p!=small&&ActiveInScope(p)){selected=p;return;}
        selected=main;
    }
    void RefreshTools(bool reposition=false)=>owner.Widgets.SetOpen(Editing&&toolsRequested&&!paused&&!Dragging,reposition);
    void HideTools(){if(!Editing||Dragging)return;toolsRequested=false;RefreshTools();owner.ClearPresses();}
    public void ToggleTools(){if(!Editing)return;if(owner.Profiles!=null&&owner.Profiles.ModalOpen||Dragging)return;if(owner.Widgets.IsOpen){toolsRequested=false;RefreshTools();owner.ClearPresses();}else OpenTools();}
    public void OpenTools()
    {
        if(!Editing||owner.Profiles!=null&&owner.Profiles.ModalOpen||Dragging)return;
        toolsRequested=true;RefreshTools(true);SetEditUI(true);
        if(owner.Compact!=null)owner.Compact.SetFallbackVisible(false);
        owner.ClearPresses();
    }
    public void BeginEdit(bool isSky)
    {
        if(isSky){owner.RecenterSky();return;}if(Dragging)CancelDrag("");
        ResetMotion();
        UndockMainFromPalm(false);
        CancelAllGenies();
        if(!Editing&&owner.IsCardOpen){owner.ShowDetailForLayout();selected=main;}
        main.Chrome.Reset(); ResetTransientChrome();transientZoom=zoomFromSelection=false;
        bool entered=!Editing;
        if(entered)editHeading=main.Follow.ViewRotation();
        Editing=true;ClearShortcuts();toolsRequested=false;EnsureSelection();SetEditUI(true);RefreshTools(true);owner.ClearPresses();
        if(owner.Widgets!=null)owner.Widgets.SetOpen(false);
        if(entered&&owner.Widgets!=null)owner.Widgets.SetKeepOpen(false);
        if(entered&&owner.Feedback!=null)owner.Feedback.Notify("组件工具已收起\n左手手背轻触设置，右手抬起后打开",6f);
    }
    public void EndEdit()
    {
        CancelAllGenies();
        ResetTransientChrome();
        transientZoom=zoomFromSelection=false;
        if(Dragging)CancelDrag("");
        // Looking at the Done button must not redefine the layout heading.
        if(Editing)
            foreach(var p in panels)
                if(p.Anchor==AeroWindowAnchor.Follow && p.Root.gameObject.activeSelf)Remember(p,editHeading);
        Editing=false;
        toolsRequested=false;
        if(owner.Profiles!=null)owner.Profiles.EndEditing();
        RefreshTools();SetEditUI(false);owner.ClearPresses();owner.RefreshSettings();
    }
    void ToggleLayer(AeroEditLayer layer){if(!Editing)return;SetLayerMask(LayerMask^(1<<(int)layer));}
    public void SetLayerMask(int mask)
    {
        if(!Editing||owner.Profiles!=null&&owner.Profiles.ModalOpen)return;
        if(Dragging)CancelDrag("");LayerMask=Mathf.Clamp(mask,0,7);Panel keep=selected;if(keep!=null&&keep!=main&&keep!=small&&!LayerEnabled(LayerOf(keep)))keep=null;if(keep==null)EnsureSelection();else selected=keep;SetEditUI(Editing);owner.Widgets.SetEditingView(LayerMask);foreach(var p in panels)SetRendering(p,!paused&&(p.Anchor!=AeroWindowAnchor.Hand||owner.HandEntry.AnchorTracked));owner.ClearPresses();
    }
    void RecallCatalog(){if(owner.Widgets!=null)owner.Widgets.RecallPlacement();}
    public void ToolActionCompleted()
    {if(!Editing||owner.Profiles!=null&&owner.Profiles.ModalOpen)return;if(!owner.Widgets.KeepOpen)toolsRequested=false;RefreshTools();owner.ClearPresses();}
    Panel FindPanel(string key){foreach(var p in panels)if(p.Key==key)return p;return null;}
    public void SelectPanel(bool compact){if(compact)AddWidget("heart");else SelectWidget("main");}
    public void SelectWidget(string key)
    {if(!Editing||Dragging)return;var p=FindPanel(key);if(p==null||!p.Root.gameObject.activeSelf)return;selected=p;SetEditUI(Editing);owner.ClearPresses();}
    public void AddWidget(string key)=>AddWidget(key,false);
    bool AddWidget(string key,bool fromDrag)
    {
        if(!Editing||Dragging)return false;var p=FindPanel(key);if(p==null||p==main||p==small)return false;
        bool newlyShown=!p.Root.gameObject.activeSelf;
        if(newlyShown&&LayerMask==0){owner.Feedback.Notify("先打开一层再添加组件");return false;}
        var source=selected!=null&&selected.Root.gameObject.activeSelf&&LayerEnabled(LayerOf(selected))?LayerOf(selected):
            LayerEnabled(AeroEditLayer.Environment)?AeroEditLayer.Environment:LayerEnabled(AeroEditLayer.Hand)?AeroEditLayer.Hand:AeroEditLayer.View;
        var target=newlyShown?(source==AeroEditLayer.Hand?AeroWindowAnchor.Hand:source==AeroEditLayer.View?AeroWindowAnchor.View:AeroWindowAnchor.Follow):p.Anchor;
        bool inherit=newlyShown&&!p.Placed&&source==AeroEditLayer.Environment
            &&selected!=null&&selected.Root.gameObject.activeSelf&&IsEnvironment(selected);
        if(inherit)target=selected.Anchor;
        else if(newlyShown&&p.Placed&&source==AeroEditLayer.Environment&&p.Pinned)target=AeroWindowAnchor.World;
        if(target==AeroWindowAnchor.Hand&&!owner.HandEntry.AnchorTracked){owner.Feedback.Notify("先抬起左手");return false;}
        bool needsPlacement=!p.Placed||NeedsRecallFor(p)||p.Anchor!=target;
        Vector3 position=default;
        if(needsPlacement&&!TryWidgetPosition(p,target,out position))return NoFreeWidgetSpace();
        if(inherit)p.Speed=selected.Speed;
        p.Anchor=target;
        if(newlyShown){p.Pinned=target==AeroWindowAnchor.World;p.Follow.SetMode(p.Pinned?HudSoftFollow.FollowMode.Fixed:p.Speed);}
        if(needsPlacement)PlaceWidget(p,position);
        owner.Widgets.SetItemVisible(key,true);selected=p;SetEditUI(true);owner.ClearPresses();
        if((newlyShown||needsPlacement)&&!fromDrag)Changed();
        if(newlyShown&&!fromDrag)ToolActionCompleted();else RefreshTools();
        return true;
    }

    bool NoFreeWidgetSpace()
    {
        owner.Feedback.Notify("请先关闭一个组件");
        return false;
    }

    void PlaceWidget(Panel panel,Vector3 position)
    {
        panel.Root.SetPositionAndRotation(position,FacingAt(panel,position));
        Remember(panel);
        panel.Placed=true;
    }

    Vector3 PreferredWidgetPosition(Panel panel)
    {
        switch(panel.Key)
        {
            case "zoom": return new Vector3(.35f,.30f,.9f);
            case "elevation": return new Vector3(-.32f,.15f,.9f);
            case "fusion": return new Vector3(-.32f,-.09f,.9f);
            case "temple": return new Vector3(.35f,-.09f,.9f);
        }
        int index=System.Array.IndexOf(panels,panel)-2;
        return new Vector3(index%2==0?.30f:.62f,.24f-(index/2)*.25f,.9f);
    }

    static readonly float[] PlacementDepths={.9f,1.15f,1.45f,1.8f,2.2f};
    static readonly int[] HandPlacementColumns={0,1,-1,2,-2};
    const float PlacementGap=.018f;
    readonly List<Rect> occupied=new List<Rect>();
    readonly List<float> placementX=new List<float>(),placementY=new List<float>();

    bool TryWidgetPosition(Panel panel,AeroWindowAnchor anchor,out Vector3 position)
    {
        occupied.Clear();
        foreach(var other in panels)
        {
            if(other==panel||!other.Root.gameObject.activeInHierarchy||
                other.Anchor==AeroWindowAnchor.Hand&&!owner.HandEntry.AnchorTracked)continue;
            if(TryViewportBounds((RectTransform)other.Root,out var bounds))
                occupied.Add(Rect.MinMaxRect(bounds.xMin-PlacementGap,bounds.yMin-PlacementGap,
                    bounds.xMax+PlacementGap,bounds.yMax+PlacementGap));
        }

        var rect=(RectTransform)panel.Root;
        var size=Vector2.Scale(rect.rect.size,rect.lossyScale);
        if(anchor==AeroWindowAnchor.Hand)
            return TryHandWidgetPosition(panel,size,out position);

        var preferred=eye.WorldToViewportPoint(eye.transform.TransformPoint(PreferredWidgetPosition(panel)));
        // The zoom card stays above the footfall area even when other cards occupy its preferred slot.
        var area=panel.Telephoto!=null?Rect.MinMaxRect(.52f,.54f,.97f,.97f):Rect.MinMaxRect(.03f,.05f,.97f,.97f);
        foreach(float depth in PlacementDepths)
        {
            var center=eye.ViewportToWorldPoint(new Vector3(.5f,.5f,depth));
            var corner=eye.WorldToViewportPoint(center+eye.transform.rotation*new Vector3(size.x*.5f,size.y*.5f,0));
            var half=new Vector2(corner.x-.5f,corner.y-.5f);
            if(TryFreeViewportCenter(preferred,area,half,out var slot))
            {
                position=eye.ViewportToWorldPoint(new Vector3(slot.x,slot.y,depth));
                return true;
            }
        }
        position=default;
        return false;
    }

    bool TryFreeViewportCenter(Vector2 preferred,Rect area,Vector2 half,out Vector2 best)
    {
        best=default;
        var min=area.min+half;
        var max=area.max-half;
        if(min.x>max.x||min.y>max.y)return false;

        placementX.Clear();placementY.Clear();
        placementX.Add(Mathf.Clamp(preferred.x,min.x,max.x));
        placementY.Add(Mathf.Clamp(preferred.y,min.y,max.y));
        // A closest free center lies on the preferred axis or a boundary of an obstacle.
        foreach(var obstacle in occupied)
        {
            placementX.Add(Mathf.Clamp(obstacle.xMin-half.x-.0001f,min.x,max.x));
            placementX.Add(Mathf.Clamp(obstacle.xMax+half.x+.0001f,min.x,max.x));
            placementY.Add(Mathf.Clamp(obstacle.yMin-half.y-.0001f,min.y,max.y));
            placementY.Add(Mathf.Clamp(obstacle.yMax+half.y+.0001f,min.y,max.y));
        }

        float bestDistance=float.PositiveInfinity;
        foreach(float x in placementX)
        foreach(float y in placementY)
        {
            var offset=new Vector2((x-preferred.x)*eye.aspect,y-preferred.y);
            float distance=offset.sqrMagnitude;
            if(distance>=bestDistance||OverlapsOccupied(new Rect(x-half.x,y-half.y,2*half.x,2*half.y)))continue;
            bestDistance=distance;
            best=new Vector2(x,y);
        }
        return !float.IsPositiveInfinity(bestDistance);
    }

    bool TryHandWidgetPosition(Panel panel,Vector2 size,out Vector3 position)
    {
        var contact=owner.HandEntry.ContactSurface;
        var rotation=HandFacing(contact.rotation*Vector3.forward);
        for(int row=0;row<3;row++)
        foreach(int column in HandPlacementColumns)
        {
            var offset=new Vector3(column*(size.x+.025f),.18f+row*.12f,-.12f);
            position=contact.position+contact.rotation*offset;
            if(TryViewportBounds(position,rotation,size,out var bounds)&&!OverlapsOccupied(bounds))return true;
        }
        position=default;
        return false;
    }

    bool OverlapsOccupied(Rect bounds)
    {
        foreach(var obstacle in occupied)
            if(obstacle.Overlaps(bounds))return true;
        return false;
    }

    void CloseZoomAnimated(Panel p,Action finish)
    {
        if(zoomFromSelection)
        {
            zoomFromSelection=false;
            Vector3 sight=p.Root.position-eye.transform.position;
            Vector3 dir=sight.sqrMagnitude>.0001f?sight.normalized:eye.transform.forward;
            Vector3 recedeWorld=eye.transform.position+dir*Mathf.Max(1.2f,sight.magnitude+.48f);
            AeroWindowGenie.PlayRecedeCloseIf(p.Root,recedeWorld,.58f,finish,AeroWindowGenie.RecedeCloseDuration);
            return;
        }
        AeroWindowGenie.PlayCloseIf(p.Root,owner.ToolsEntry?.ShortcutOrigin(p.Key),finish);
    }

    public void CloseWidget(string key)
    {
        var p=FindPanel(key);if(p==null)return;
        bool temporary=IsTransientZoom(p);
        if(!Editing && !temporary)return;
        if(Dragging&&selected==p)CancelDrag("");
        if(temporary)
        {
            CloseShortcut(p.Canvas);transientZoom=false;ResetTransientChrome();
            CloseZoomAnimated(p,()=>
            {
                owner.Widgets.SetItemVisible(key,false);
                EnsureSelection();SetEditUI(Editing);owner.Widgets.Refresh();Physics.SyncTransforms();
            });
            owner.ClearPresses();return;
        }
        if(p==main){main.Close.onClick.Invoke();return;}
        owner.Widgets.SetItemVisible(key,false);
        if(selected==p){EnsureSelection();SetEditUI(Editing);}
        owner.ClearPresses();owner.Widgets.Refresh();Changed();
    }
    public void OpenSelection(Vector3 aim,Vector2 extent,float power)=>OpenSelection(aim,extent,power,null,default);

    public void OpenSelection(Vector3 aim,Vector2 extent,float power,Vector3? boxWorldCenter,Vector2 boxWorldSize)
    {
        var panel=FindPanel("zoom");
        if (panel.Retreat > 0) FinishMotion(panel);
        AeroWindowGenie.Cancel(panel.Root);
        owner.Widgets.SetItemVisible("zoom",true);
        panel.Anchor=AeroWindowAnchor.View;
        panel.Pinned=false;
        panel.Follow.SetMode(panel.Speed);
        panel.Telephoto.Resize(extent+new Vector2(54,130));
        panel.Telephoto.Lock(aim,power);
        PlaceWidget(panel,eye.transform.position+aim.normalized*(Editing ? .95f : .62f));
        ResetTransientChrome();
        transientZoom=!Editing;
        zoomFromSelection=!Editing;
        OpenShortcut(panel.Canvas);
        SetEditUI(Editing);
        if(!Editing)
        {
            Vector3 fromWorld=boxWorldCenter??(eye.transform.position+aim.normalized*1.2f);
            Vector3 rest=panel.Root.localScale;
            var rect=((RectTransform)panel.Root).rect;
            Vector3 fromScale=boxWorldSize.x>0.01f && boxWorldSize.y>0.01f && rect.width>1f && rect.height>1f
                ? new Vector3(
                    Mathf.Clamp(boxWorldSize.x/rect.width,rest.x*.45f,rest.x*2.2f),
                    Mathf.Clamp(boxWorldSize.y/rect.height,rest.y*.45f,rest.y*2.2f),
                    rest.z)
                : new Vector3(rest.x*.72f,rest.y*.72f,rest.z);
            AeroWindowGenie.PlayMorphFromWorldIf(panel.Root,fromWorld,fromScale);
        }
        if(Editing)Changed();
    }

    public void RecallWidget(string key)
    {
        if(!Editing||Dragging)return;
        var p=FindPanel(key);if(p==null||p==main||p==small)return;
        if(!TryWidgetPosition(p,AeroWindowAnchor.View,out var position)){NoFreeWidgetSpace();return;}
        int viewMask=LayerMask|(1<<(int)AeroEditLayer.View);
        if(viewMask!=LayerMask)SetLayerMask(viewMask);
        if(!p.Root.gameObject.activeSelf)owner.Widgets.SetItemVisible(key,true);
        p.Anchor=AeroWindowAnchor.View;p.Pinned=false;p.Follow.SetMode(p.Speed);
        PlaceWidget(p,position);
        selected=p;SetRendering(p,true);SetEditUI(true);owner.ClearPresses();Changed();
        owner.Widgets.Refresh();Physics.SyncTransforms();
    }
    public void MainHidden()
    {
        if (Dragging && selected == main) CancelDrag("");
        UndockMainFromPalm(false);
        main.Chrome.Reset();
        if (!Editing) SetEditUI(false);
        if(!Editing)return;EnsureSelection();SetEditUI(true);
    }
    public void SetPaused(bool value)
    {paused=value;if(value)ResetMotion();RefreshTools();foreach(var p in panels)SetRendering(p,!value&&(p.Anchor!=AeroWindowAnchor.Hand||owner.HandEntry.AnchorTracked));}
    void ResetTransientChrome(){FindPanel("zoom").Chrome.Reset();}
    void SyncPanelFrame(Transform root)
    {
        if(root==null||panels==null)return;
        foreach(var p in panels)
        {
            if(p.Root!=root)continue;
            var size=((RectTransform)p.Root).rect.size;
            var bodyCollider=p.Root.GetComponent<BoxCollider>();
            if(bodyCollider!=null)bodyCollider.size=new Vector3(size.x,size.y,3f);
            float barW=BarWidth(p),barY=-size.y*.5f-36f;
            if(p.ChromeBar!=null)p.ChromeBar.anchoredPosition=new Vector2(0,barY);
            if(p.Move!=null)((RectTransform)p.Move.transform).anchoredPosition=new Vector2(0,barY);
            if(p.Depth!=null)((RectTransform)p.Depth.transform).anchoredPosition=new Vector2(-barW*.5f+26f,barY);
            if(p.Resize!=null)((RectTransform)p.Resize.transform).anchoredPosition=new Vector2(size.x*.5f+26f,-size.y*.5f-26f);
            if(p.Close!=null)DockClose(p,DockedClose(p));
            return;
        }
    }
    void SetTransientResizeVisual(Panel p,bool visible,bool isTransient)
    {
        if(p.Resize==null)return;
        p.Resize.gameObject.SetActive(true);
        var col=p.Resize.GetComponent<BoxCollider>();
        if(col!=null)col.size=isTransient?new Vector3(88f,88f,8f):new Vector3(52f,52f,8f);
        var icon=p.Resize.transform.Find("Icon")?.GetComponent<Image>();
        if(icon!=null)icon.enabled=visible;
        var img=p.Resize.GetComponent<Image>();
        if(img!=null)
        {
            img.enabled=visible;
            if(!visible)img.color=Color.clear;
            else if(p.Resize!=owner.Near?.HoverLeft&&p.Resize!=owner.Near?.HoverRight)
                img.color=AeroUiTokens.ButtonFill;
        }
    }
    bool DockedClose(Panel p)=>p!=main&&p!=small&&(IsTransientZoom(p)||(Editing&&p==selected));
    void DockClose(Panel p,bool docked)
    {
        if(p==main||p==small||p.Close==null)return;
        var rt=(RectTransform)p.Close.transform;
        var col=p.Close.GetComponent<BoxCollider>();
        var img=p.Close.GetComponent<Image>();
        if(docked)
        {
            float barW=BarWidth(p),barY=-((RectTransform)p.Root).rect.height*.5f-36f;
            rt.anchoredPosition=new Vector2(barW*.5f-26f,barY);
            rt.sizeDelta=new Vector2(40f,36f);
            col.size=new Vector3(46f,56f,8f);
            AeroUiIcons.Apply(p.Close,"close",20);
            if(p.Close!=hoverLeft&&p.Close!=hoverRight)img.color=Color.clear;
        }
        else
        {
            var size=((RectTransform)p.Root).rect.size;
            rt.anchoredPosition=new Vector2(size.x*.5f-24f,size.y*.5f-24f);
            rt.sizeDelta=new Vector2(40f,40f);
            col.size=new Vector3(48f,48f,8f);
            AeroUiIcons.Apply(p.Close,"close",28);
            if(p.Close!=hoverLeft&&p.Close!=hoverRight)img.color=AeroUiTokens.ButtonFill;
        }
    }
    void LerpChromeVisual(Panel p,float t)
    {
        p.ChromeBar.sizeDelta=Vector2.Lerp(new Vector2(76f,6f),new Vector2(BarWidth(p),44f),t);
        p.ChromeBarImage.color=Color.Lerp(new Color(1f,1f,1f,.84f),new Color(.04f,.07f,.08f,.92f),t);
    }
    void ApplyChromeControls(Panel p,bool expanded)
    {
        float barW=BarWidth(p);
        p.Move.gameObject.SetActive(true);
        ((RectTransform)p.Move.transform).sizeDelta=expanded?new Vector2(barW-104f,38f):new Vector2(110f,38f);
        p.Move.GetComponent<BoxCollider>().size=expanded?new Vector3(barW-100f,56f,8f):new Vector3(barW+32f,72f,8f);
        if(p.BarTag!=null)p.BarTag.enabled=expanded;
        p.Depth.gameObject.SetActive(expanded);
        if(DailyChrome(p))SetTransientResizeVisual(p,expanded||p.Chrome.Corner,true);
        else SetTransientResizeVisual(p,true,false);
        if(p!=main&&p!=small&&p.Close!=null)
        {
            DockClose(p,true);
            p.Close.interactable=expanded;
            p.Close.gameObject.SetActive(expanded);
        }
        if(p==main&&p.BarClose!=null)
        {
            p.BarClose.interactable=expanded;
            p.BarClose.gameObject.SetActive(expanded);
        }
    }
    bool IsBarTarget(Panel p,AeroDragHandle h)=>h!=null&&(h==p.Move||h==p.Depth);
    public void UpdateTransientChrome(AeroDragHandle rayL,AeroDragHandle rayR,Button btnL,Button btnR,float dt)
    {
        if (Editing) return;
        if (!MainInPalm && main.Root.gameObject.activeSelf) UpdateChrome(main,rayL,rayR,btnL,btnR,dt);
        if (transientZoom) UpdateChrome(FindPanel("zoom"),rayL,rayR,btnL,btnR,dt);
    }
    void UpdateChrome(Panel p,AeroDragHandle rayL,AeroDragHandle rayR,Button btnL,Button btnR,float dt)
    {
        if (!p.Root.gameObject.activeSelf || !p.ChromeBar) return;
        ref var state = ref p.Chrome;
        var nearL=owner.Near!=null?owner.Near.HoverLeft:null;
        var nearR=owner.Near!=null?owner.Near.HoverRight:null;
        bool barHovered=(Dragging&&selected==p&&!resizing)||IsBarTarget(p,nearL)||IsBarTarget(p,nearR)||IsBarTarget(p,rayL)||IsBarTarget(p,rayR)||p!=main&&(btnL==p.Close||btnR==p.Close)||p==main&&p.BarClose!=null&&(btnL==p.BarClose||btnR==p.BarClose);
        bool cornerHovered=(Dragging&&selected==p&&resizing)||nearL==p.Resize||nearR==p.Resize||rayL==p.Resize||rayR==p.Resize;
        bool prevExpanded=state.Expanded;
        bool prevResize=state.ShowResize;
        float clampedDt=Mathf.Clamp(dt,0f,.25f);
        if(barHovered){state.Expanded=true;state.CollapseTimer=CollapseDelay;}
        else if(state.Expanded)
        {
            state.CollapseTimer-=clampedDt;
            if(state.CollapseTimer<=0f)state.Expanded=false;
        }
        if(cornerHovered){state.Corner=true;state.ResizeTimer=CollapseDelay;}
        else if(state.Corner)
        {
            state.ResizeTimer-=clampedDt;
            if(state.ResizeTimer<=0f)state.Corner=false;
        }
        float target=state.Expanded?1f:0f;
        float step=Mathf.Clamp01(dt*10f);
#if UNITY_EDITOR
        if(DeltaForChecks>0f)step=1f;
#endif
        if(prevExpanded!=state.Expanded)
        {
            ApplyChromeControls(p,state.Expanded);
            Physics.SyncTransforms();
        }
        else if(prevResize!=state.ShowResize)
        {
            SetTransientResizeVisual(p,state.ShowResize,true);
        }
        if(!Mathf.Approximately(state.Blend,target))
        {
            state.Blend=Mathf.MoveTowards(state.Blend,target,step);
            LerpChromeVisual(p,state.Blend);
        }
        if(p==main&&p.BarClose!=null&&p.BarClose.gameObject.activeInHierarchy)
        {
            bool barCloseHover=btnL==p.BarClose||btnR==p.BarClose;
            p.BarClose.GetComponent<Image>().color=barCloseHover?AeroUiTokens.ButtonHover:Color.clear;
            AeroUiIcons.Tint(p.BarClose,barCloseHover?AeroUiTokens.Mint:AeroUiTokens.Ink);
        }
    }
    void SetEditUI(bool visible)
    {
        foreach(var p in panels)
        {
            if(p.Telephoto!=null)p.Telephoto.SetEditing(visible);
            SetRendering(p,!paused&&(p.Anchor!=AeroWindowAnchor.Hand||owner.HandEntry.AnchorTracked));
            bool isTransient=DailyChrome(p);
            bool edit=isTransient||(visible&&p==selected&&ActiveInScope(p)&&p.Key!="legacy");
            p.Canvas.sortingOrder=visible&&edit?10:0;
            p.Body.interactable=visible&&p.Key!="legacy";
            if(p.ChromeBar!=null)p.ChromeBar.gameObject.SetActive(edit);
            if(edit)
            {
                bool expanded=!isTransient||p.Chrome.Expanded;
                ApplyChromeControls(p,expanded);
                LerpChromeVisual(p,isTransient?p.Chrome.Blend:1f);
            }
            else
            {
                p.Move.gameObject.SetActive(false);p.Depth.gameObject.SetActive(false);p.Resize.gameObject.SetActive(false);
                if(p.BarClose!=null)p.BarClose.gameObject.SetActive(false);
                if(p.BarTag!=null)p.BarTag.enabled=false;
            }
            var depthCaption=p.Depth.GetComponentInChildren<TextMeshProUGUI>(true);
            if(depthCaption!=null)depthCaption.text=p.Anchor==AeroWindowAnchor.Hand?"离手":"远近";
        }
        toolbar.SetParent(selected.Root,false);toolbar.anchoredPosition=new Vector2(0,-((RectTransform)selected.Root).rect.height*.5f-106f);
        SetToolbarRendering(!paused&&selected.Canvas.enabled);
        main.Root.GetComponent<AeroHudView>().SetLayoutEditing(visible);var group=main.Close.GetComponent<CanvasGroup>();if(group!=null)group.alpha=1;
        foreach (var p in panels)
        {
            if (p.Close != null && !IsTransientZoom(p))
            {
                if (p != main && p != small && !(visible && p == selected)) DockClose(p, false);
                bool showClose = p == main || visible;
                p.Close.interactable = showClose;
                p.Close.gameObject.SetActive(showClose);
            }
            SetRendering(p,!paused&&(p.Anchor!=AeroWindowAnchor.Hand||owner.HandEntry.AnchorTracked));
        }
        if(!Editing)RefreshShortcutOrder();
        owner.Widgets.SetEditingView(LayerMask);if(owner.ToolsEntry!=null)owner.ToolsEntry.RefreshAvailability();RefreshEditor();Physics.SyncTransforms();
    }
    static bool IsEnvironment(Panel p)=>p.Anchor==AeroWindowAnchor.Follow||p.Anchor==AeroWindowAnchor.World;
    void RefreshEditor()
    {
        if (toolbar == null) return;
        // The disabled placement controls otherwise cover the lower spacing guide.
        bool showToolbar = Editing && !Dragging && ActiveInScope(selected);
        if (toolbar.gameObject.activeSelf != showToolbar) toolbar.gameObject.SetActive(showToolbar);
        HandButton.interactable=Editing&&!Dragging&&owner.HandEntry.AnchorTracked;
        EnvironmentButton.interactable=ViewButton.interactable=Editing&&!Dragging;
        bool environment=IsEnvironment(selected);
        if(environmentOptions.gameObject.activeSelf!=environment)environmentOptions.gameObject.SetActive(environment);
        if(environment)
        {
            bool pinned=selected.Anchor==AeroWindowAnchor.World;
            if(SpeedButton.gameObject.activeSelf==pinned)
            {
                SpeedButton.gameObject.SetActive(!pinned);
                ((RectTransform)PinButton.transform).anchoredPosition=new Vector2(pinned?-84:-144,0);
                ((RectTransform)followButton.transform).anchoredPosition=new Vector2(pinned?84:0,0);
            }
            Caption(SpeedButton,selected.Speed==HudSoftFollow.FollowMode.Quick?"快速":"柔和");
            PinButton.interactable=followButton.interactable=SpeedButton.interactable=Editing&&!Dragging;
        }
        foreach(var b in buttons)
        {
            bool active=b==PinButton&&selected.Anchor==AeroWindowAnchor.World||b==followButton&&selected.Anchor==AeroWindowAnchor.Follow||b==EnvironmentButton&&IsEnvironment(selected)||b==HandButton&&selected.Anchor==AeroWindowAnchor.Hand||b==ViewButton&&selected.Anchor==AeroWindowAnchor.View;
            b.GetComponent<Image>().color=!b.interactable?new Color(.08f,.11f,.12f,.5f):b==hoverLeft||b==hoverRight?AeroUiTokens.ButtonHover:active?new Color(.2f,.31f,.28f,1):AeroUiTokens.ButtonFill;
        }
    }
    Quaternion Facing(Panel p)=>FacingAt(p,p.Root.position);
    Quaternion FacingAt(Panel p,Vector3 position)
    {
        if(p.Anchor==AeroWindowAnchor.Hand)
        {
            var n=Dragging&&p==selected?handNormal:owner.HandEntry.ContactSurface.rotation*Vector3.forward;
            return HandFacing(n);
        }
        return HudSoftFollow.ComputeFacing(position,eye.transform.position,eye.transform.rotation);
    }
    Quaternion HandFacing(Vector3 normal)
    {
        var up=Vector3.ProjectOnPlane(eye.transform.up,normal);
        if(up.sqrMagnitude<.0001f)up=Vector3.ProjectOnPlane(owner.HandEntry.ContactSurface.rotation*Vector3.up,normal);
        return Quaternion.LookRotation(normal,up.normalized);
    }
    void Face(Panel p){if(p.Anchor==AeroWindowAnchor.World)return;p.Root.rotation=Facing(p);}
    Pose Reference(Panel p)=>p.Anchor==AeroWindowAnchor.Hand?owner.HandEntry.ContactSurface:new Pose(eye.transform.position,eye.transform.rotation);
    static Pose ToLocal(Pose basis,Transform t)=>new Pose(Quaternion.Inverse(basis.rotation)*(t.position-basis.position),Quaternion.Inverse(basis.rotation)*t.rotation);
    void ApplyAttached(Panel p){var basis=Reference(p);var pos=basis.position+basis.rotation*p.Local.position;p.Root.SetPositionAndRotation(pos,FacingAt(p,pos));}
    void Remember(Panel p,Quaternion? heading=null){p.Follow.CaptureOffset(heading??p.Follow.ViewRotation());if(p.Anchor==AeroWindowAnchor.Hand||p.Anchor==AeroWindowAnchor.View)p.Local=ToLocal(Reference(p),p.Root);p.Saved[(int)p.Anchor]=p.Anchor==AeroWindowAnchor.World?new Pose(p.Root.position,p.Root.rotation):p.Anchor==AeroWindowAnchor.Follow?p.Follow.Offset:p.Local;p.HasSaved[(int)p.Anchor]=true;}
    Snapshot Capture(Panel p)=>new Snapshot{Frame=p.Telephoto?p.Telephoto.FrameSize:default,World=new Pose(p.Root.position,p.Root.rotation),Local=p.Local,Offset=p.Follow.Offset,Scale=p.Root.localScale,Anchor=p.Anchor,Distance=p.Follow.Distance,Size=p.Follow.UserScale,Mode=p.Follow.Mode,Speed=p.Speed,Pinned=p.Pinned,Placed=p.Placed,Saved=(Pose[])p.Saved.Clone(),HasSaved=(bool[])p.HasSaved.Clone()};
    void Restore(Panel p,Snapshot s){if(p.Telephoto)p.Telephoto.Resize(s.Frame);p.Anchor=s.Anchor;p.Local=s.Local;p.Pinned=s.Pinned;p.Placed=s.Placed;p.Speed=s.Speed;p.Saved=(Pose[])s.Saved.Clone();p.HasSaved=(bool[])s.HasSaved.Clone();p.Follow.RestoreOptions(s.Distance,s.Size,s.Offset,s.Mode,s.Scale.x);p.Root.SetPositionAndRotation(s.World.position,s.World.rotation);p.Root.localScale=s.Scale;p.Follow.SyncView();SetRendering(p,p.Anchor!=AeroWindowAnchor.Hand||owner.HandEntry.AnchorTracked);Face(p);}
    void SaveUndo(Panel p){p.Undo=Capture(p);p.HasUndo=true;}
    public void SetPlacement(AeroWindowAnchor mode)
    {
        if(!Editing||Dragging||!ActiveInScope(selected)||AeroValueSlider.Active!=null||AeroTelephotoCamera.ActivePan!=null)return;
        if(mode==AeroWindowAnchor.Hand&&!owner.HandEntry.AnchorTracked)return;
        if(mode==AeroWindowAnchor.Follow)mode=selected.Pinned?AeroWindowAnchor.World:AeroWindowAnchor.Follow;
        if(selected.Anchor==mode)return;SaveUndo(selected);Remember(selected);selected.Anchor=mode;
        selected.Follow.SetMode(mode==AeroWindowAnchor.World?HudSoftFollow.FollowMode.Fixed:selected.Speed);
        if(mode==AeroWindowAnchor.Hand||mode==AeroWindowAnchor.View)
        {
            selected.Local=selected.HasSaved[(int)mode]?selected.Saved[(int)mode]:mode==AeroWindowAnchor.Hand?new Pose(new Vector3(0,.18f,-.12f),Quaternion.identity):ToLocal(Reference(selected),selected.Root);
            ApplyAttached(selected);
        }
        else if(selected.HasSaved[(int)mode])
        {
            var saved=selected.Saved[(int)mode];
            if(mode==AeroWindowAnchor.World)selected.Root.SetPositionAndRotation(saved.position,saved.rotation);
            else{selected.Follow.RestoreOptions(selected.Follow.Distance,selected.Follow.UserScale,saved,selected.Speed);selected.Follow.ApplyOffset();}
        }
        else if(mode==AeroWindowAnchor.Follow)selected.Follow.CaptureOffset();
        selected.Follow.CaptureOffset();SetRendering(selected,true);Face(selected);SetEditUI(Editing);owner.ClearPresses();RefreshEditor();owner.RefreshSettings();Physics.SyncTransforms();Changed();
    }
    public void TogglePin()
    {
        if(!Editing||!IsEnvironment(selected)||Dragging)return;SaveUndo(selected);Remember(selected);
        selected.Pinned=selected.Anchor!=AeroWindowAnchor.World;selected.Anchor=selected.Pinned?AeroWindowAnchor.World:AeroWindowAnchor.Follow;
        selected.Follow.SetMode(selected.Pinned?HudSoftFollow.FollowMode.Fixed:selected.Speed);
        if(!selected.Pinned)selected.Follow.CaptureOffset();owner.ClearPresses();RefreshEditor();owner.RefreshSettings();Changed();
    }
    public void ToggleSpeed(){if(!Editing||Dragging||selected.Anchor!=AeroWindowAnchor.Follow)return;SaveUndo(selected);selected.Speed=selected.Speed==HudSoftFollow.FollowMode.Soft?HudSoftFollow.FollowMode.Quick:HudSoftFollow.FollowMode.Soft;selected.Follow.SetMode(selected.Speed);owner.ClearPresses();RefreshEditor();owner.RefreshSettings();Changed();}
    // Near joints project onto the same frozen manipulation plane as far rays.
    // The virtual projection is internal geometry; it never redirects the visible ray.
    public bool StartNearDrag(string hand,AeroDragHandle handle,Vector3 point)
    {
        if(Dragging||handle==null||!handle.isActiveAndEnabled||!string.IsNullOrEmpty(handle.CatalogId))return false;
        var p=FindPanel(handle.PanelId);if(p==null)return false;
        var direction=handle.Resize?p.Root.forward:p.Anchor==AeroWindowAnchor.Hand
            ?owner.HandEntry.ContactSurface.rotation*Vector3.forward:(p.Root.position-eye.transform.position).normalized;
        if(direction.sqrMagnitude<.5f)return false;
        StartDrag(hand,handle,new Ray(point-direction,direction),1);
        if(!Dragging||dragOwner!=hand)return false;
        nearDirection=direction;nearDragging=true;holdTime=.15f;return true;
    }
    public void StepNearDrag(bool valid,bool pressed,Vector3 point,float dt)
    {if(NearDragging)StepDrag(valid,pressed,new Ray(point-nearDirection,nearDirection),null,dt);}
    public void StartDrag(string hand,AeroDragHandle handle,Ray ray,float distance)
    {
        if(!CanDragHandle(handle)||Dragging||AeroValueSlider.Active!=null||AeroTelephotoCamera.ActivePan!=null||owner.Profiles!=null&&owner.Profiles.ModalOpen)return;
        FocusShortcut(handle.transform);
        if(handle.CatalogMove)
        {
            var root=owner.Widgets.CatalogRoot;
            catalogMoveBefore=new Pose(root.position,root.rotation);
            catalogMoveScale=root.localScale;
            catalogMoveCenter=eye.transform.position;
            catalogMoveRadius=Mathf.Max(.35f,Vector3.Distance(root.position,catalogMoveCenter));
            catalogMoveStartOrigin=ray.origin;
            Vector3 radial=(root.position-catalogMoveCenter).normalized;
            catalogMovePlane=new Plane(handle.Depth?radial:root.forward,root.position);
            if(!catalogMovePlane.Raycast(ray,out float catalogHit)||catalogHit<=0)return;
            if(handle.Resize)
            {
                var catalogRect=(RectTransform)root;
                Vector3 catalogCorner=root.TransformPoint(new Vector3(catalogRect.rect.xMax,catalogRect.rect.yMin,0));
                pivot=root.TransformPoint(new Vector3(catalogRect.rect.xMin,catalogRect.rect.yMax,0));
                diagonal=(catalogCorner-pivot).normalized;
                resizePlane=new Plane(root.forward,root.position);
                if(!resizePlane.Raycast(ray,out float d))return;
                resizeStart=ray.GetPoint(d);startProjection=Vector3.Dot(ray.GetPoint(d)-pivot,diagonal);
                if(startProjection<=.001f)return;
            }
            catalogMoveHit=ray.GetPoint(catalogHit);catalogMoving=true;resizing=handle.Resize;depthMoving=handle.Depth;dragOwner=hand;holdTime=.15f;return;
        }
        nearDragging=false;toolsBeforeDrag=toolsRequested;
        if(!string.IsNullOrEmpty(handle.CatalogId))
        {
            var target=FindPanel(handle.CatalogId);if(target==null)return;
            catalogBefore=Capture(target);wasVisible=target.Root.gameObject.activeSelf;creatingPanel=target;
            suppressChanges=true;bool added;try{added=AddWidget(handle.CatalogId,true);}finally{suppressChanges=false;}if(!added)return;catalogSpawn=new Pose(selected.Root.position,selected.Root.rotation);if(!catalogBefore.Placed&&selected.Anchor!=AeroWindowAnchor.Hand){var drop=ray.GetPoint(distance);selected.Root.SetPositionAndRotation(drop,FacingAt(selected,drop));}
            owner.Widgets.SetOpen(false);creating=true;handle=selected.Move;
        }
        else if(handle.PanelId!=selected.Key)
        {var p=FindPanel(handle.PanelId);if(p==null||!p.Root.gameObject.activeSelf)return;selected=p;SetEditUI(Editing);}
        AeroWindowGenie.Cancel(selected.Root);
        if(selected.Anchor==AeroWindowAnchor.Hand&&!owner.HandEntry.AnchorTracked)return;
        before=Capture(selected);resizing=handle.Resize;depthMoving=handle.Depth;dragOwner=hand;holdTime=0;
        orbitCenter=eye.transform.position;startRadius=Vector3.Distance(selected.Root.position,orbitCenter);
        if(startRadius<.01f){CancelDrag("Invalid drag radius");return;}
        radial=(selected.Root.position-orbitCenter)/startRadius;startOrigin=ray.origin;
        minRadius=Mathf.Min(.55f,startRadius);maxRadius=Mathf.Max(2.2f,startRadius);
        handPlane=selected.Anchor==AeroWindowAnchor.Hand;handNormal=owner.HandEntry.ContactSurface.rotation*Vector3.forward;
        handHeight=Vector3.Dot(selected.Root.position-owner.HandEntry.ContactSurface.position,-handNormal);
        orbitPlane=new Plane(handPlane?handNormal:radial,selected.Root.position);
        if(!resizing&&!depthMoving){if(!orbitPlane.Raycast(ray,out float hit)||hit<=0||hit>5){CancelDrag("Invalid drag plane");return;}orbitHit=ray.GetPoint(hit);}
        var rect=(RectTransform)selected.Root;Vector3 corner=selected.Root.TransformPoint(new Vector3(rect.rect.xMax,rect.rect.yMin,0));
        pivot=selected.Root.TransformPoint(new Vector3(rect.rect.xMin,rect.rect.yMax,0));diagonal=(corner-pivot).normalized;resizePlane=new Plane(selected.Root.forward,selected.Root.position);
        if(resizing){if(!resizePlane.Raycast(ray,out float d)){CancelDrag("Invalid resize plane");return;}resizeStart=ray.GetPoint(d);startProjection=Vector3.Dot(resizeStart-pivot,diagonal);if(startProjection<=.001f){CancelDrag("Invalid resize projection");return;}}
        if(creating)holdTime=.15f;owner.Widgets.SetOpen(false);RefreshEditor();
    }
    public void StepDrag(bool valid,bool pressed,Ray ray,AeroDockZone unused,float dt)
    {
        if(!Dragging)return;
        if(catalogMoving)
        {
            if(!valid){CancelDrag("");return;}
            if(!pressed){catalogMoving=false;resizing=false;depthMoving=false;dragOwner=null;owner.Widgets.FixPlacement();owner.Widgets.SetOpen(true,false);RefreshEditor();owner.ClearPresses();return;}
            if(catalogMovePlane.Raycast(ray,out float hit)&&hit>0)
            {
                if(resizing)
                {
                    if(resizePlane.Raycast(ray,out float d)&&d>0)
                    {
                        float ratio=Mathf.Clamp(Vector3.Dot(ray.GetPoint(d)-pivot,diagonal)/startProjection,.8f,1.5f);
                        owner.Widgets.SetCatalogScale(catalogMoveScale.x * ratio);
                    }
                }
                else if(depthMoving)
                {
                    Vector3 radial=(catalogMoveBefore.position-catalogMoveCenter).normalized;
                    float radius=Mathf.Clamp(catalogMoveRadius+Vector3.Dot(ray.origin-catalogMoveStartOrigin,radial),.55f,2.2f);
                    owner.Widgets.CatalogRoot.position=catalogMoveCenter+radial*radius;
                }
                else
                {
                    Vector3 candidate=catalogMoveBefore.position+ray.GetPoint(hit)-catalogMoveHit;
                    Vector3 direction=(candidate-catalogMoveCenter).normalized;
                    if(direction.sqrMagnitude>.5f)owner.Widgets.CatalogRoot.position=catalogMoveCenter+direction*catalogMoveRadius;
                }
            }
            return;
        }
        if(!valid||selected.Anchor==AeroWindowAnchor.Hand&&!owner.HandEntry.AnchorTracked){CancelDrag("");return;}
        if(!pressed)
        {
            ClearGuides();
            if(holdTime<.15f){CancelDrag("");return;}
            if(creating&&!catalogBefore.Placed&&Vector3.Distance(selected.Root.position,before.World.position)<.02f)selected.Root.SetPositionAndRotation(catalogSpawn.position,catalogSpawn.rotation);
            if(catalogMoving){catalogMoving=false;owner.Widgets.FixPlacement();owner.Widgets.SetOpen(true,false);dragOwner=null;RefreshEditor();owner.ClearPresses();return;}
            RestoreBarTitle();
            if(!Editing)
            {
                Remember(selected);
                dragOwner=null;
                nearDragging=false;
                Face(selected);

                owner.ClearPresses();
                return;
            }
            bool addedNew=creating&&!wasVisible;selected.Undo=creating?catalogBefore:before;selected.HasUndo=true;Remember(selected);dragOwner=null;nearDragging=false;creating=false;Face(selected);toolsRequested=toolsBeforeDrag;RefreshEditor();owner.ClearPresses();owner.RefreshSettings();Changed();if(addedNew)ToolActionCompleted();else RefreshTools();return;
        }
#if UNITY_EDITOR
        if(DeltaForChecks>0)dt=DeltaForChecks;
#endif
        holdTime+=Mathf.Clamp(dt,0,.05f);if(holdTime<.15f)return;
        if(resizing)
        {
            if(!resizePlane.Raycast(ray,out float d)||d<0||d>5)return;
            if(selected.Telephoto)
            {
                var delta=selected.Root.InverseTransformVector(ray.GetPoint(d)-resizeStart);
                selected.Telephoto.Resize(before.Frame+new Vector2(delta.x,-delta.y));
                var bounds=((RectTransform)selected.Root).rect;
                selected.Root.position+=pivot-selected.Root.TransformPoint(new Vector3(bounds.xMin,bounds.yMax,0));
                return;
            }
            float ratio=Vector3.Dot(ray.GetPoint(d)-pivot,diagonal)/startProjection;
            float size=Mathf.Clamp(before.Size*ratio,HudSoftFollow.MinScale,HudSoftFollow.MaxScale);
            selected.Follow.SetUserScale(size);selected.Root.localScale=before.Scale*(size/before.Size);
            var rect=(RectTransform)selected.Root;selected.Root.position+=pivot-selected.Root.TransformPoint(new Vector3(rect.rect.xMin,rect.rect.yMax,0));
            selected.BarTag.color=AeroUiTokens.Ink;selected.BarTag.text=Mathf.RoundToInt(size*100)+"%";
        }
        else if(depthMoving)
        {
            float radius=Mathf.Clamp(startRadius+Vector3.Dot(ray.origin-startOrigin,radial),minRadius,maxRadius);
            if(handPlane)
            {
                float height=Mathf.Clamp(handHeight+Vector3.Dot(ray.origin-startOrigin,-handNormal),Mathf.Min(.03f,handHeight),Mathf.Max(.35f,handHeight));
                var targetPos=before.World.position-handNormal*(height-handHeight);
                selected.Root.SetPositionAndRotation(targetPos,FacingAt(selected,targetPos));radius=height;
            }
            else
            {
                var targetPos=orbitCenter+radial*radius;
                selected.Root.SetPositionAndRotation(targetPos,FacingAt(selected,targetPos));
            }
            if (!handPlane) radius = Vector3.Distance(eye.transform.position, selected.Root.position);
            selected.BarTag.color = AeroUiTokens.Ink;
            selected.BarTag.text=radius.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" m";
        }
        else
        {
            if(!orbitPlane.Raycast(ray,out float distance)||distance<=0||distance>5)return;
            var candidate=before.World.position+ray.GetPoint(distance)-orbitHit;var direction=(candidate-orbitCenter).normalized;
            if(direction.sqrMagnitude<.5f)return;
            if(handPlane)
            {
                var targetPos=before.World.position+Vector3.ProjectOnPlane(ray.GetPoint(distance)-orbitHit,handNormal);
                selected.Root.SetPositionAndRotation(targetPos,FacingAt(selected,targetPos));
            }
            else
            {
                var targetPos=orbitCenter+direction*startRadius;
                selected.Root.SetPositionAndRotation(targetPos,FacingAt(selected,targetPos));
            }
        }
        ShowGuides();
        Physics.SyncTransforms();
    }
    void RestoreBarTitle()
    {
        if (!depthMoving && !resizing) return;
        selected.BarTag.text = selected.Title;
        selected.BarTag.color = AeroUiTokens.Ink;
    }

    public void CancelDrag(string reason)
    {
        ClearGuides();
        if (!Dragging) return;
        if (!SurfacesAvailable) { AbandonForTeardown(); return; }
        if (catalogMoving)
        {
            var root = owner.Widgets.CatalogRoot;
            root.SetPositionAndRotation(catalogMoveBefore.position, catalogMoveBefore.rotation);
            root.localScale = catalogMoveScale;
            catalogMoving = resizing = depthMoving = false;
            dragOwner = null;
            RefreshTools();
            owner.ClearPresses();
            return;
        }
        RestoreBarTitle();
        dragOwner=null;nearDragging=false;Restore(selected,creating?catalogBefore:before);if(creating&&!wasVisible)owner.Widgets.SetItemVisible(creatingPanel.Key,false);creating=false;toolsRequested=toolsBeforeDrag;RefreshTools();SetEditUI(Editing);
    }
    public void Undo(){if(!Editing)return;if(Dragging)CancelDrag("");if(!selected.HasUndo)return;Restore(selected,selected.Undo);selected.HasUndo=false;owner.ClearPresses();RefreshEditor();owner.RefreshSettings();Physics.SyncTransforms();Changed();}
    public void ResetSelected(){if(!Editing)return;if(Dragging)CancelDrag("");SaveUndo(selected);ResetPanel(selected);SetEditUI(Editing);owner.ClearPresses();owner.RefreshSettings();Changed();}
    void ResetPanel(Panel p){if(p.Telephoto)p.Telephoto.Resize(default);p.Pinned=false;p.Speed=HudSoftFollow.FollowMode.Soft;p.HasSaved=new bool[4];p.Follow.SetUserScale(1);if(p==main){p.Anchor=AeroWindowAnchor.Follow;p.Follow.ResetOptions();}else if(p==small){p.Anchor=AeroWindowAnchor.View;p.Follow.ConfigureScale(.0009f/1.05f,1.05f);p.Follow.SetUserScale(1);p.Local=new Pose(new Vector3(owner.Compact.Side==AeroCompactHud.Placement.Right?.42f:-.42f,-.14f,1.05f),Quaternion.identity);ApplyAttached(p);}else{p.Anchor=AeroWindowAnchor.Follow;p.Follow.ConfigureScale(.00075f/.85f,.85f);p.Follow.SetUserScale(1);p.Follow.SetMode(HudSoftFollow.FollowMode.Soft);p.Follow.SnapToView();}SetRendering(p,true);}
    void ClearShortcuts()
    {
        foreach(var canvas in shortcuts)canvas.sortingOrder=0;
        shortcuts.Clear();
    }

    public int ActiveViewportMode { get; private set; } = -1;
    string[] preClearVisible;
    int preClearMode = -1;
    public bool CanRestoreClearedView => ActiveViewportMode == 2 && preClearVisible != null && preClearVisible.Length > 0;

    public void ApplyViewportMode(int mode)
    {
        if (Editing || Dragging) return;
        mode = Mathf.Clamp(mode, 0, 2);
        string[] keep;
        bool restored = false;
        if (mode == 2 && CanRestoreClearedView)
        {
            keep = preClearVisible;
            ActiveViewportMode = preClearMode;
            preClearVisible = null;
            preClearMode = -1;
            restored = true;
        }
        else if (mode == 2)
        {
            var shown = new List<string>(panels.Length);
            foreach (var p in panels)
                if (p != main && p != small && p.Root.gameObject.activeSelf && !AeroWindowGenie.IsClosingOf(p.Root))
                    shown.Add(p.Key);
            preClearVisible = shown.Count > 0 ? shown.ToArray() : null;
            preClearMode = ActiveViewportMode;
            ActiveViewportMode = 2;
            keep = Array.Empty<string>();
        }
        else
        {
            preClearVisible = null;
            preClearMode = -1;
            ActiveViewportMode = mode;
            keep = mode == 0 ? new[] { "heart", "next" }
                : new[] { "heart", "pace", "distance", "next", "elevation" };
        }
        foreach (var p in panels)
        {
            if (p == main || p == small) continue;
            bool want = Array.IndexOf(keep, p.Key) >= 0;
            bool isOn = p.Root.gameObject.activeSelf && !AeroWindowGenie.IsClosingOf(p.Root);
            if (want == isOn) continue;
            if (p.Retreat > 0) FinishMotion(p);
            if (want)
            {
                AeroWindowGenie.Cancel(p.Root);
                bool needsPlace = !p.Placed || NeedsRecallFor(p) || (p.Anchor == AeroWindowAnchor.Hand && !owner.HandEntry.AnchorTracked);
                if (needsPlace)
                {
                    if (!TryWidgetPosition(p, AeroWindowAnchor.Follow, out var pos))
                        pos = eye.transform.TransformPoint(PreferredWidgetPosition(p));
                    p.Anchor = AeroWindowAnchor.Follow;
                    p.Pinned = false;
                    p.Follow.SetMode(p.Speed);
                    PlaceWidget(p, pos);
                }
                owner.Widgets.SetItemVisible(p.Key, true);
                SetRendering(p, !paused);
                AeroWindowGenie.PlayMorphFromWorldIf(p.Root, p.Root.position + eye.transform.forward * 0.06f, p.Root.localScale * 0.92f, 0.18f);
            }
            else
            {
                if (p.Key == "zoom") { transientZoom = zoomFromSelection = false; ResetTransientChrome(); }
                CloseShortcut(p.Canvas);
                string key = p.Key;
                AeroWindowGenie.PlayRecedeCloseIf(p.Root, p.Root.position + eye.transform.forward * 0.06f, 0.90f, () =>
                {
                    owner.Widgets.SetItemVisible(key, false);
                    SetEditUI(false);
                    Physics.SyncTransforms();
                }, 0.16f);
            }
        }
        SetEditUI(false);
        owner.ClearPresses();
        Physics.SyncTransforms();
        if (restored && owner.Feedback != null) owner.Feedback.Notify("已恢复视野组件");
    }

    public void EnsureWidgetVisibleForNav(string key)
    {
        var p = FindPanel(key);
        if (p == null || p == main || p == small || Editing || Dragging) return;
        if (AeroWindowGenie.IsClosingOf(p.Root)) AeroWindowGenie.Cancel(p.Root);
        if (p.Root.gameObject.activeSelf) return;
        bool needsPlace = !p.Placed || NeedsRecallFor(p) || (p.Anchor == AeroWindowAnchor.Hand && !owner.HandEntry.AnchorTracked);
        if (needsPlace)
        {
            if (!TryWidgetPosition(p, AeroWindowAnchor.Follow, out var pos))
                pos = eye.transform.TransformPoint(PreferredWidgetPosition(p));
            p.Anchor = AeroWindowAnchor.Follow;
            p.Pinned = false;
            p.Follow.SetMode(p.Speed);
            PlaceWidget(p, pos);
        }
        owner.Widgets.SetItemVisible(key, true);
        SetRendering(p, !paused);
        AeroWindowGenie.PlayMorphFromWorldIf(p.Root, p.Root.position + eye.transform.forward * 0.06f, p.Root.localScale * 0.92f, 0.18f);
        SetEditUI(false);
        Physics.SyncTransforms();
    }

    public void ResetAll(){ResetMotion();UndockMainFromPalm(false);preClearVisible=null;preClearMode=-1;ActiveViewportMode=-1;CancelAllGenies();ClearShortcuts();transientZoom=zoomFromSelection=false;if(Dragging)CancelDrag("");LayerMask=7;selected=main;ResetPanel(main);ResetPanel(small);foreach(var p in panels){p.HasUndo=false;if(p!=main&&p!=small){ResetPanel(p);p.Placed=false;}}owner.Widgets.ResetWidgets();RefreshShortcutOrder();if(Editing)SetEditUI(true);Physics.SyncTransforms();Changed();}
    void SetRendering(Panel p,bool show)
    {
        show &= !p.Hidden;
        show&=!Editing||LayerEnabled(LayerOf(p))||p==main;p.Canvas.enabled=show;if(p.Telephoto!=null)p.Telephoto.SetCanvasVisible(show);
        if(p.Colliders==null)p.Colliders=p.Root.GetComponentsInChildren<Collider>(true);
        foreach(var c in p.Colliders)
            if(c!=null&&!c.transform.IsChildOf(toolbar))
            {
                if(p.Telephoto!=null&&p.Telephoto.PanSurface!=null&&c.gameObject==p.Telephoto.PanSurface.gameObject)
                    c.enabled=show&&p.Retreat==0&&p.Telephoto.CanPan;
                else
                    c.enabled=show&&p.Retreat==0&&(Editing||p==main||p==small||
                        IsTransientZoom(p)&&(c.GetComponent<AeroDragHandle>()||c.gameObject==p.Close.gameObject)||
                        p.Interactive&&(c.gameObject==p.Root.gameObject||c.TryGetComponent<Button>(out var button)&&button!=p.Body&&button!=p.Close));
            }
        if(p==selected)SetToolbarRendering(show);
    }
    void SetToolbarRendering(bool enabled)
    {if(toolbarColliders!=null)foreach(var collider in toolbarColliders)collider.enabled=enabled&&Editing;}
    public void PrepareFrame()
    {
        if(owner==null||paused)return;
        owner.Widgets.SetHandAvailable(owner.HandEntry.AnchorTracked);
        foreach(var p in panels)
        {
            if (p.Retreat > 0) continue;
            if(p.Anchor==AeroWindowAnchor.Hand)
            {
                bool tracked=owner.HandEntry.AnchorTracked;
                if(p.Tracked!=tracked)
                {
                    p.Tracked=tracked;SetRendering(p,tracked);
                    // A hand anchor only invalidates input belonging to that visible panel.
                    bool relevant=ActiveInScope(p)&&
                        (Dragging?p==selected:AeroValueSlider.Active!=null?AeroValueSlider.Active.transform.IsChildOf(p.Root):AeroTelephotoCamera.ActivePan!=null?AeroTelephotoCamera.ActivePan.transform.IsChildOf(p.Root):true);
                    if(relevant){owner.ClearPresses();if(Dragging&&p==selected)CancelDrag("");if(!tracked&&owner.Feedback!=null&&(owner.Profiles==null||!owner.Profiles.ModalOpen))owner.Feedback.Notify("请抬起左手，恢复手部组件");}
                }
            }
            if(p==main&&MainInPalm)
            {
                if (AeroWindowGenie.IsPlayingOf(main.Root)) continue;
                bool palmFacing=owner.HandEntry!=null&&owner.HandEntry.PalmFacing;
                if(main.Canvas.enabled!=(!paused&&palmFacing))SetRendering(main,!paused&&palmFacing);
                if(palmFacing)
                {
                    main.Root.SetPositionAndRotation(owner.HandEntry.PalmPose.position,owner.HandEntry.PalmPose.rotation);
                    main.Root.localScale=Vector3.one*PalmMainScale;
                }
                continue;
            }
            if(AeroWindowGenie.IsPlayingOf(p.Root))continue;
            if((Dragging&&p==selected)||AeroValueSlider.Active!=null||AeroTelephotoCamera.ActivePan!=null){if(Dragging&&p==selected&&!resizing)Face(p);continue;}
            if((p.Anchor==AeroWindowAnchor.Hand&&owner.HandEntry.AnchorTracked)||p.Anchor==AeroWindowAnchor.View)ApplyAttached(p);
            Face(p);
        }
        if(Editing)RefreshEditor();
    }
    const string RetreatKey = "AeroPulse.MotionRetreat";
    public bool RetreatEnabled { get; private set; } = true;
    public bool CatchUp { get; private set; } = true;
    public float RetreatSpeed { get; private set; } = 1.2f;
    public bool SimulatingMotion { get; private set; }
    bool movingFast, sampledHead;
    Vector3 previousHead;
    float filteredSpeed, sustained, motionClock;
    readonly Vector3[] headSamples = new Vector3[16];
    readonly float[] headTimes = new float[16];
    int headCount, headWrite;

    public void ConfigureMotion(bool enabled, float threshold, bool chase, bool persist = true)
    {
        RetreatEnabled = enabled;
        RetreatSpeed = Mathf.Clamp(threshold, .6f, 2.5f);
        CatchUp = chase;
        if (!persist) return;
        PlayerPrefs.SetInt(RetreatKey, enabled ? 1 : 0);
        PlayerPrefs.SetFloat(RetreatKey + ".Speed", RetreatSpeed);
        PlayerPrefs.SetInt(RetreatKey + ".Chase", chase ? 1 : 0);
        PlayerPrefs.Save();
        if (!enabled) ResetMotion();
    }

    public void SimulateMotion(bool moving)
    {
        SimulatingMotion = moving && RetreatEnabled;
        sampledHead = false;
        sustained = motionClock = 0;
        headCount = headWrite = 0;
    }

    void ResetMotion()
    {
        SimulatingMotion = movingFast = sampledHead = false;
        sustained = filteredSpeed = motionClock = 0;
        headCount = headWrite = 0;
        foreach (var p in panels)
            if (p.Retreat > 0) FinishMotion(p);
    }

    void FinishMotion(Panel p)
    {
        p.Retreat = p.ReturnDelay = p.MotionStartRetreat = 0;
        p.Hidden = p.WasMovingFast = p.MidReturnBlend = false;
        p.MetricOpacity.alpha = 1;
        p.Follow.ResumeAtView();
        SetRendering(p, !paused);
        if (!paused) owner.Widgets.RefreshReadouts();
    }

    public void SampleMotion(Vector3 head, bool tracked, float dt)
    {
        if (!RetreatEnabled || Editing || paused) return;
        if (!tracked || dt <= 0 || dt > .25f) { ResetMotion(); return; }
        head.y = 0;
        float stepSpeed = sampledHead ? Vector3.Distance(head, previousHead) / dt : 0;
        previousHead = head;
        sampledHead = true;
        // Ignore tracking-origin jumps. Simulated speed never feeds session data.
        if (stepSpeed > 12f || float.IsNaN(stepSpeed)) { ResetMotion(); return; }
        motionClock += dt;
        headSamples[headWrite] = head;
        headTimes[headWrite] = motionClock;
        headWrite = (headWrite + 1) % headSamples.Length;
        if (headCount < headSamples.Length) headCount++;
        float netSpeed = stepSpeed;
        float bestSpan = 0f;
        Vector3 oldest = head;
        for (int i = 0; i < headCount; i++)
        {
            int idx = (headWrite - 1 - i + headSamples.Length) % headSamples.Length;
            float span = motionClock - headTimes[idx];
            if (span > 0.32f) break;
            if (span >= 0.06f && span >= bestSpan) { bestSpan = span; oldest = headSamples[idx]; }
        }
        if (bestSpan >= 0.06f) netSpeed = Vector3.Distance(head, oldest) / bestSpan;
        float effectiveSpeed = Mathf.Min(stepSpeed, netSpeed);
        filteredSpeed = Mathf.Lerp(filteredSpeed, SimulatingMotion ? 3f : effectiveSpeed, 1f - Mathf.Exp(-dt / .14f));
        bool crossing = movingFast ? filteredSpeed <= .3f : filteredSpeed >= RetreatSpeed;
        sustained = crossing ? sustained + dt : 0f;
        if (sustained < (movingFast ? .6f : .4f)) return;
        movingFast = !movingFast;
        sustained = 0;
        if (!movingFast)
        {
            float delay = 0;
            foreach (var p in panels)
                if (p.Retreat > 0) { p.ReturnDelay = delay; delay += .06f; }
        }
    }

    bool IsPanelBusy(Panel p) =>
        (Dragging && selected == p) ||
        (AeroValueSlider.Active != null && AeroValueSlider.Active.transform.IsChildOf(p.Root)) ||
        (AeroTelephotoCamera.ActivePan != null && AeroTelephotoCamera.ActivePan.transform.IsChildOf(p.Root)) ||
        (owner != null && owner.IsPanelInteracting(p.Root));

    bool AnimateMotion(Panel p, float dt, bool busy)
    {
        if (p.Retreat == 0 && (!movingFast || busy || !p.MetricOpacity || !p.Root.gameObject.activeSelf ||
            p.Follow.Mode == HudSoftFollow.FollowMode.Fixed || IsTransientZoom(p) || shortcuts.Contains(p.Canvas))) return false;
        if (!p.Root.gameObject.activeSelf) { FinishMotion(p); return false; }
        if (movingFast && p.Hidden) return true;
        if (!movingFast && p.ReturnDelay > 0) { p.ReturnDelay -= dt; return true; }
        bool start = p.Retreat == 0;
        if (start || movingFast != p.WasMovingFast)
        {
            if (movingFast)
            {
                p.Departure = p.Root.position;
                p.MotionStartRetreat = p.Retreat;
                p.MidReturnBlend = false;
            }
            else if (!p.Hidden && p.Retreat > 0)
            {
                p.ReturnOrigin = p.Root.position;
                p.MotionStartRetreat = p.Retreat;
                p.MidReturnBlend = true;
            }
            else p.MidReturnBlend = false;
            p.WasMovingFast = movingFast;
        }
        p.Retreat = Mathf.MoveTowards(p.Retreat, movingFast ? 1 : 0, dt / (movingFast ? .35f : .65f));
        if (p.Retreat <= 0) { FinishMotion(p); return true; }
        bool hide = p.Retreat >= 1;
        if (start || hide != p.Hidden)
        {
            p.Hidden = hide;
            SetRendering(p, !paused);
        }
        if (p.Hidden) return true;
        float t = Mathf.SmoothStep(0, 1, p.Retreat);
        var restOffset = p.Follow.Offset.position;
        var edgeOffset = restOffset;
        // Approach from the edge of the view without crossing the eye plane.
        if (CatchUp)
        {
            edgeOffset.x += (edgeOffset.x < 0 ? -1 : 1) * edgeOffset.magnitude * 1.2f * t;
            edgeOffset.z += .25f * t;
        }
        Vector3 restTarget = eye.transform.position + p.Follow.ViewRotation() * restOffset;
        Vector3 edgeTarget = eye.transform.position + p.Follow.ViewRotation() * edgeOffset;
        Vector3 target;
        if (movingFast)
        {
            float seg = Mathf.Clamp01((p.Retreat - p.MotionStartRetreat) / Mathf.Max(0.001f, 1f - p.MotionStartRetreat));
            float e = Mathf.SmoothStep(0, 1, seg);
            target = CatchUp ? Vector3.Lerp(p.Departure, edgeTarget, e) : p.Departure;
        }
        else if (p.MidReturnBlend)
        {
            float seg = Mathf.Clamp01((p.MotionStartRetreat - p.Retreat) / Mathf.Max(0.001f, p.MotionStartRetreat));
            target = Vector3.Lerp(p.ReturnOrigin, restTarget, Mathf.SmoothStep(0, 1, seg));
        }
        else target = edgeTarget;
        p.Root.SetPositionAndRotation(target, HudSoftFollow.ComputeFacing(target, eye.transform.position, eye.transform.rotation));
        p.MetricOpacity.alpha = 1 - t;
        return true;
    }

    public void Tick(float dt,bool interacting)
    {
        bool held=Dragging||AeroValueSlider.Active!=null||AeroTelephotoCamera.ActivePan!=null;
        foreach(var p in panels)
        {
            if(p.Anchor==AeroWindowAnchor.World)
            {
                if(AeroWindowGenie.IsPlayingOf(p.Root)||(p==main&&MainInPalm)||held||IsPanelBusy(p))continue;
                p.Root.rotation=Quaternion.RotateTowards(p.Root.rotation,FacingAt(p,p.Root.position),90f*Mathf.Clamp(dt,0,.05f));
                continue;
            }
            if(p.Anchor!=AeroWindowAnchor.Follow||AeroWindowGenie.IsPlayingOf(p.Root)||(p==main&&MainInPalm))continue;
            if (!Editing && AnimateMotion(p, dt, IsPanelBusy(p))) continue;
            if(Editing)p.Follow.SyncView();
            else if(held)p.Follow.SuspendMotion();
            else p.Follow.Tick(dt,interacting);
        }
    }
    public bool Raycast(Ray ray,float distance,out RaycastHit hit,Transform ignoreRoot=null)
    {
        bool quick=owner.Profiles!=null && owner.Profiles.QuickOpen;
        if(!quick&&(!ShortcutInput||shortcuts.Count==0)&&!Editing&&!Dragging&&ignoreRoot==null&&(owner.ToolsEntry==null||!owner.ToolsEntry.Visible))return Physics.Raycast(ray,out hit,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        int count=Physics.RaycastNonAlloc(ray,hits,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);hit=default;float nearest=distance+1;bool found=false;int bestPriority=-1;
        for(int i=0;i<count;i++)
        {
            var t=hits[i].transform;
            if(quick && (!t.TryGetComponent<Button>(out var choice)||!choice.IsInteractable()||!owner.Profiles.AllowButton(choice)))continue;
            if(ignoreRoot!=null&&t.IsChildOf(ignoreRoot)||!CanInteract(t))continue;
            if(Dragging&&t.IsChildOf(selected.Root))continue;
            bool tools=owner.Widgets.IsOpen&&t.IsChildOf(owner.Widgets.CatalogRoot);
            bool entry=owner.ToolsEntry!=null&&owner.ToolsEntry.Visible&&t.IsChildOf(owner.ToolsEntry.Root);
            if(Editing&&!Dragging)
            {
                var handle=t.GetComponent<AeroDragHandle>();var button=t.GetComponent<Button>();
                bool backdrop=tools&&(t==owner.Widgets.CatalogRoot||t==owner.Widgets.LayerControls);
                if(owner.Profiles!=null&&owner.Profiles.ModalOpen&&!backdrop&&(button==null||!owner.Profiles.AllowButton(button)))continue;
                bool control=backdrop||handle!=null&&(handle.CatalogMove||!string.IsNullOrEmpty(handle.CatalogId)||FindPanel(handle.PanelId)!=null)||
                    (button!=null&&button.IsInteractable()&&(ToolbarButton(button)||button==owner.Compact.OpenButton));
                if(!control)continue;
            }
            // Match visual overlay ordering while retaining the real ray/collider hit.
            bool quickModal=quick&&owner.Profiles.ActiveModalRoot!=null&&t.IsChildOf(owner.Profiles.ActiveModalRoot);
            int priority=quickModal?120:entry?110:tools?100:ShortcutRank(t);
            if(!quick&&!entry&&!Editing&&priority<shortcuts.Count&&ShortcutInput&&CoveredByTools(t,hits[i].point))continue;
            if(priority>bestPriority||priority==bestPriority&&hits[i].distance<nearest)
            {bestPriority=priority;nearest=hits[i].distance;hit=hits[i];found=true;}
        }
        return found;
    }
    static bool Covers(RectTransform rect,Ray sight)
    {
        if(!rect.gameObject.activeInHierarchy)return false;
        var plane=new Plane(rect.forward,rect.position);
        return plane.Raycast(sight,out float d)&&rect.rect.Contains((Vector2)rect.InverseTransformPoint(sight.GetPoint(d)));
    }

    public bool CoveredByTools(Transform target,Vector3 point)
    {
        if(owner.Profiles!=null && owner.Profiles.QuickOpen)return false;
        // A fingertip can reach a physically nearer, visually covered button first.
        if(!Editing&&ShortcutInput&&shortcuts.Count>0)
        {
            if(owner.ToolsEntry!=null&&target.IsChildOf(owner.ToolsEntry.Root))return false;
            var sight=new Ray(eye.transform.position,point-eye.transform.position);
            int rank=ShortcutRank(target);
            for(int i=shortcuts.Count-1;i>=rank;i--)
            {
                var canvas=shortcuts[i];
                if(!canvas.isActiveAndEnabled)continue;
                if(Covers((RectTransform)canvas.transform,sight))return true;
                var zoom=canvas.GetComponent<AeroTelephotoCamera>();
                if(zoom!=null)
                {
                    var p=FindPanel("zoom");
                    if(Covers(p.ChromeBar,sight)||Covers((RectTransform)p.Resize.transform,sight)||
                        Covers((RectTransform)p.Move.transform,sight)||Covers((RectTransform)p.Depth.transform,sight))return true;
                }
            }
        }
        var catalog=owner.Widgets;
        if(!catalog.IsOpen||target.IsChildOf(catalog.CatalogRoot)||!Owns(target)||
            owner.ToolsEntry!=null&&target.IsChildOf(owner.ToolsEntry.Root))return false;
        var direction=point-eye.transform.position;
        if(direction.sqrMagnitude<.000001f||Vector3.Dot(eye.transform.forward,direction)<=0)return false;
        var ray=new Ray(eye.transform.position,direction.normalized);var plane=new Plane(catalog.CatalogRoot.forward,catalog.CatalogRoot.position);
        if(!plane.Raycast(ray,out float distance)||distance<=0)return false;
        Vector3 projected=ray.GetPoint(distance);var body=(RectTransform)catalog.CatalogRoot;
        return body.rect.Contains((Vector2)body.InverseTransformPoint(projected))||
            catalog.LayerControls.gameObject.activeInHierarchy&&((RectTransform)catalog.LayerControls).rect.Contains((Vector2)catalog.LayerControls.InverseTransformPoint(projected));
    }

    // Project peer bounds once per drag sample. Guides never write to the dragged pose.
    readonly RectTransform[] guides=new RectTransform[6];
    readonly List<Rect> guidePeers = new List<Rect>(10);
    void ClearGuides()
    {
        foreach(var line in guides)if(line && line.gameObject.activeSelf)line.gameObject.SetActive(false);
    }

    void DrawGuide(int index,Vector2 a,Vector2 b)
    {
        var root=(RectTransform)selected.Root;
        var line=guides[index];
        if(!line)
        {
            var image=AeroHudView.AddPanelImage(root,"AlignmentGuide"+index,AeroUiSprites.White,Vector2.zero,Vector2.one,AeroUiTokens.Mint);
            image.raycastTarget=false;
            line=guides[index]=image.rectTransform;
        }
        if (line.parent != root) line.SetParent(root, false);
        if (line.GetSiblingIndex() > selected.ChromeBar.GetSiblingIndex())
            line.SetSiblingIndex(selected.ChromeBar.GetSiblingIndex());
        var plane=new Plane(root.forward,root.position);
        var first=eye.ViewportPointToRay(a);
        var last=eye.ViewportPointToRay(b);
        if(!plane.Raycast(first,out float da)||!plane.Raycast(last,out float db)){line.gameObject.SetActive(false);return;}
        Vector2 start=root.InverseTransformPoint(first.GetPoint(da));
        Vector2 end=root.InverseTransformPoint(last.GetPoint(db));
        var delta=end-start;
        line.localPosition=(start+end)*.5f;
        line.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
        line.sizeDelta=new Vector2(delta.magnitude,3);
        if(!line.gameObject.activeSelf)line.gameObject.SetActive(true);
    }

    void ShowGuides()
    {
        if(!Editing || !TryViewportBounds((RectTransform)selected.Root,out var box)){ClearGuides();return;}
        int used=0;
        bool sameDepth=false;
        float radius=Vector3.Distance(eye.transform.position,selected.Root.position);
        guidePeers.Clear();
        foreach (var peer in panels)
        {
            if (peer == selected || peer == small || !peer.Canvas.enabled || !ActiveInScope(peer) ||
                LayerOf(peer) != LayerOf(selected) || !TryViewportBounds((RectTransform)peer.Root, out var bounds) ||
                !bounds.Overlaps(new Rect(0, 0, 1, 1))) continue;
            guidePeers.Add(bounds);
            if (depthMoving && Mathf.Abs(Vector3.Distance(eye.transform.position, peer.Root.position) - radius) < .015f)
                sameDepth = true;
        }
        for(int axis=0;axis<2;axis++)
        {
            int cross=1-axis;
            float best=.006f,coordinate=0,low=0,high=0;
            float beforeEdge=-1,afterEdge=2;
            foreach (var other in guidePeers)
            {
                for(int edge=-1;edge<=1;edge++)
                {
                    float pos=box.center[axis]+edge*box.size[axis]*.5f;
                    float error=Mathf.Abs(pos-other.center[axis]-edge*other.size[axis]*.5f);
                    // Prefer a matching outside edge to drawing through a row of readings.
                    if(edge==0)error+=.0005f;
                    if(error>=best)continue;
                    best=error;
                    coordinate=pos+edge*.004f;
                    low=Mathf.Min(box.min[cross],other.min[cross])-.012f;
                    high=Mathf.Max(box.max[cross],other.max[cross])+.012f;
                }
                if(other.max[cross]<box.min[cross]||other.min[cross]>box.max[cross])continue;
                if(other.max[axis]<box.min[axis])beforeEdge=Mathf.Max(beforeEdge,other.max[axis]);
                if(other.min[axis]>box.max[axis])afterEdge=Mathf.Min(afterEdge,other.min[axis]);
            }
            Vector2 along=axis==0?Vector2.right:Vector2.up;
            Vector2 across=axis==0?Vector2.up:Vector2.right;
            if(high>low)
            {
                DrawGuide(axis,along*coordinate+across*low,along*coordinate+across*high);
                used|=1<<axis;
            }
            if(beforeEdge>=0 && afterEdge<=1 && Mathf.Abs(box.min[axis]-beforeEdge-afterEdge+box.max[axis])<.008f)
            {
                var mid=across*(box.center[cross]+box.size[cross]*.28f);
                int gap = 2 + axis * 2;
                used |= 3 << gap;
                DrawGuide(gap,mid+along*beforeEdge,mid+along*box.min[axis]);
                DrawGuide(gap+1,mid+along*box.max[axis],mid+along*afterEdge);
            }
        }
        for(int i=0;i<guides.Length;i++)
            if((used&(1<<i))==0 && guides[i] && guides[i].gameObject.activeSelf)guides[i].gameObject.SetActive(false);
        if (depthMoving && sameDepth && !handPlane)
        {
            selected.BarTag.color = AeroUiTokens.Mint;
            selected.BarTag.text = "= " + selected.BarTag.text;
        }
    }

    readonly Vector3[] projectionCorners = new Vector3[4];

    public void UpdateWidgetOcclusion()
    {
        if (owner == null || panels == null || owner.Widgets == null) return;
        var catalog = owner.Widgets;
        Rect catalogBounds = default;
        bool show = catalog.IsOpen && TryViewportBounds((RectTransform)catalog.CatalogRoot, out catalogBounds);
        foreach (var panel in panels)
        {
            if (panel.MetricOpacity == null || panel.Retreat > 0) continue;
            float distance=Vector3.Distance(eye.transform.position,panel.Root.position);
            bool reduce = !Editing && distance > (panel.Reduced ? .7f : 1.3f);
            if(reduce!=panel.Reduced)
            {
                panel.Reduced=reduce;
                foreach(var control in panel.Detail)control.gameObject.SetActive(!reduce);
            }
            bool overlaps = show && panel.Canvas.isActiveAndEnabled &&
                TryViewportBounds((RectTransform)panel.Root, out var widgetBounds) &&
                catalogBounds.Overlaps(widgetBounds);
            float alpha = overlaps ? .12f : 1f;
            if (panel.MetricOpacity.alpha != alpha) panel.MetricOpacity.alpha = alpha;
        }
    }

    bool TryViewportBounds(RectTransform target, out Rect bounds)
    {
        target.GetWorldCorners(projectionCorners);
        return TryProjectedCorners(out bounds);
    }

    bool TryViewportBounds(Vector3 center,Quaternion rotation,Vector2 size,out Rect bounds)
    {
        for(int i=0;i<4;i++)
            projectionCorners[i]=center+rotation*new Vector3(
                ((i&1)==0?-.5f:.5f)*size.x,((i&2)==0?-.5f:.5f)*size.y,0);
        return TryProjectedCorners(out bounds);
    }

    bool TryProjectedCorners(out Rect bounds)
    {
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        foreach (Vector3 corner in projectionCorners)
        {
            Vector3 projected = eye.WorldToViewportPoint(corner);
            if (projected.z < eye.nearClipPlane) { bounds = default; return false; }
            min = Vector2.Min(min, projected);
            max = Vector2.Max(max, projected);
        }
        bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        return true;
    }
    public void ReleaseToFollow(){main.Anchor=AeroWindowAnchor.Follow;main.Pinned=false;main.Follow.SetMode(main.Speed);main.Follow.CaptureOffset();main.HasUndo=false;SetRendering(main,true);}
    public void SetAnchorFromFollowMode(){main.Anchor=main.Follow.Mode==HudSoftFollow.FollowMode.Fixed?AeroWindowAnchor.World:AeroWindowAnchor.Follow;main.Pinned=main.Anchor==AeroWindowAnchor.World;if(!main.Pinned)main.Speed=main.Follow.Mode;main.Follow.CaptureOffset();main.HasUndo=false;SetRendering(main,true);}
    public void PlaceOpenedCard(){PrepareFrame();main.Follow.SyncView();}
    public void RecalledSky(){}
    public void InvalidateMainUndo(){main.HasUndo=false;}
    public void CompactPreset(AeroCompactHud.Placement side){if(side==AeroCompactHud.Placement.Hidden)return;small.HasUndo=false;small.Anchor=AeroWindowAnchor.View;small.Local=new Pose(new Vector3(side==AeroCompactHud.Placement.Right?.42f:-.42f,-.14f,1.05f),Quaternion.identity);ApplyAttached(small);SetRendering(small,true);}
    public void Recall()
    {
        if(MainInPalm)UndockMainFromPalm(false);
        bool editWidgets=Editing;if(Editing)EndEdit();ReleaseToFollow();main.Follow.SetDistance(Mathf.Clamp(main.Follow.Distance,.65f,2.2f));main.Follow.SnapToView();
        foreach(var p in panels)
        {
            if(!editWidgets||p==main||p==small||!p.Root.gameObject.activeSelf||!NeedsRecallFor(p)||
                !TryWidgetPosition(p,AeroWindowAnchor.Follow,out var position))continue;
            p.Anchor=AeroWindowAnchor.Follow;p.Pinned=false;p.Follow.SetMode(p.Speed);
            PlaceWidget(p,position);p.HasUndo=false;SetRendering(p,true);
        }
        Changed();
    }

    public AeroLayoutState CaptureLayout()
    {
        var states=new List<AeroPanelState>(panels.Length-1);
        foreach(var p in panels)
        {
            if(p==small)continue;
            Vector3 position = p.Local.position;
            if (p.Anchor == AeroWindowAnchor.World)
                position = p.Follow.OffsetFrom(Editing ? editHeading : p.Follow.ViewRotation());
            else if (p.Anchor == AeroWindowAnchor.Follow)
                position = Editing && p.Root.gameObject.activeSelf ? p.Follow.OffsetFrom(editHeading) : p.Follow.Offset.position;
            bool docked = p == main && MainInPalm;
            if (docked && p.Anchor == AeroWindowAnchor.World)
                position = Quaternion.Inverse(p.Follow.ViewRotation()) * (beforePalm.World.position - eye.transform.position);
            states.Add(new AeroPanelState{frame=p.Telephoto?p.Telephoto.FrameSize:default,id=p.Key,visible=p==main?owner.PreferredMainVisibility:p.Root.gameObject.activeSelf,placed=p.Placed,
                anchor=(int)p.Anchor,position=position,physicalScale=docked?beforePalm.Scale.x:p.Root.localScale.x,userScale=p.Follow.UserScale,
                followMode=(int)p.Follow.Mode,speed=(int)p.Speed,pinned=p.Pinned});
        }
        return new AeroLayoutState{panels=states.ToArray()};
    }
    public bool ApplyLayout(AeroLayoutState state)
    {
        if(!AeroLayoutProfileStore.ValidateState(state,out _))return false;
        UndockMainFromPalm(false);
        ResetMotion();
        preClearVisible = null;
        preClearMode = -1;
        ActiveViewportMode=-1;
        CancelAllGenies();
        bool[] prevVisible = new bool[panels.Length];
        Vector3[] prevPos = new Vector3[panels.Length];
        Quaternion[] prevRot = new Quaternion[panels.Length];
        Vector3[] prevScale = new Vector3[panels.Length];
        for (int i = 0; i < panels.Length; i++)
        {
            var prev = panels[i];
            prevVisible[i] = prev.Root.gameObject.activeInHierarchy && prev.Canvas != null && prev.Canvas.enabled;
            prevPos[i] = prev.Root.position;
            prevRot[i] = prev.Root.rotation;
            prevScale[i] = prev.Root.localScale;
        }
        main.Chrome.Reset(); ResetTransientChrome();transientZoom=zoomFromSelection=false;
        ClearShortcuts();
        state=AeroLayoutProfileStore.ExpandLegacy(state);
        if(Editing)editHeading=main.Follow.ViewRotation();
        if(Dragging)CancelDrag("");owner.ClearPresses();
        suppressChanges=true;
        try
        {
            foreach(var saved in state.panels)
            {
                var p=FindPanel(saved.id);if(p.Telephoto)p.Telephoto.Resize(saved.frame);p.Anchor=(AeroWindowAnchor)saved.anchor;p.Pinned=saved.pinned;
                p.Speed=(HudSoftFollow.FollowMode)saved.speed;p.Placed=saved.placed;p.HasUndo=false;
                p.HasSaved=new bool[4];p.Saved=new Pose[4];
                p.Local=new Pose(saved.position,Quaternion.identity);
                var offset=new Pose(saved.position,Quaternion.identity);
                p.Follow.RestoreOptions(Mathf.Max(.01f,saved.position.magnitude),saved.userScale,offset,
                    (HudSoftFollow.FollowMode)saved.followMode,saved.physicalScale);
                // Both environment modes share the same roll-free basis on load.
                if (IsEnvironment(p)) p.Follow.ApplyOffset();
                else ApplyAttached(p);
                p.Root.localScale=Vector3.one*saved.physicalScale;
                if (p == main)
                {
                    owner.MainVisibilityPreference = saved.visible;
                    owner.RestoreMainVisibility(saved.visible);
                }
                // Defer catalog repaint and physics synchronization until all panels are restored.
                else p.Root.gameObject.SetActive(saved.visible);
                p.Tracked=p.Anchor!=AeroWindowAnchor.Hand||owner.HandEntry.AnchorTracked;
                SetRendering(p,!paused&&p.Tracked);Face(p);
                p.Saved[(int)p.Anchor]=p.Anchor==AeroWindowAnchor.World?new Pose(p.Root.position,p.Root.rotation)
                    :p.Anchor==AeroWindowAnchor.Follow?p.Follow.Offset:p.Local;p.HasSaved[(int)p.Anchor]=true;
            }
            selected=main;foreach(var p in panels)if(p!=small&&p.Root.gameObject.activeSelf){selected=p;break;}
            EnsureSelection();SetEditUI(Editing);owner.Widgets.Refresh();owner.RefreshSettings();Physics.SyncTransforms();
            if (!Editing)
            {
                for (int i = 0; i < panels.Length; i++)
                {
                    var p = panels[i];
                    if (p == small || !p.Root.gameObject.activeInHierarchy || p.Canvas == null || !p.Canvas.enabled) continue;
                    if (prevVisible[i])
                    {
                        if (Vector3.Distance(prevPos[i], p.Root.position) > 0.01f ||
                            Mathf.Abs(prevScale[i].x - p.Root.localScale.x) > 0.00005f)
                            AeroWindowGenie.PlayMorphFromWorldIf(p.Root, prevPos[i], prevScale[i], 0.24f, prevRot[i]);
                    }
                    else
                    {
                        AeroWindowGenie.PlayMorphFromWorldIf(p.Root, p.Root.position + eye.transform.forward * 0.06f, p.Root.localScale * 0.90f, 0.20f);
                    }
                }
            }
            return true;
        }
        finally{suppressChanges=false;}
    }
    public bool ToggleDailyWidget(string key)
    {
        var p = FindPanel(key);
        if (p == null || p == main || p == small || Editing || Dragging) return false;
        if (p.Retreat > 0)
        {
            FinishMotion(p);
            OpenShortcut(p.Canvas);
            if (p.Key == "zoom") { ResetTransientChrome(); transientZoom = true; zoomFromSelection = false; }
            SetEditUI(false);
            AeroWindowGenie.PlayOpenIf(p.Root, owner.ToolsEntry?.ShortcutOrigin(key));
            owner.ClearPresses();
            Physics.SyncTransforms();
            return true;
        }
        if (AeroWindowGenie.IsClosingOf(p.Root)) AeroWindowGenie.Cancel(p.Root);
        if (p.Root.gameObject.activeSelf)
        {
            if (p.Key == "zoom") { transientZoom = false; ResetTransientChrome(); }
            CloseShortcut(p.Canvas);
            Action finish = () =>
            {
                owner.Widgets.SetItemVisible(key, false);
                SetEditUI(false);
                Physics.SyncTransforms();
            };
            if (p.Key == "zoom") CloseZoomAnimated(p, finish);
            else AeroWindowGenie.PlayCloseIf(p.Root, owner.ToolsEntry?.ShortcutOrigin(key), finish);
            owner.ClearPresses();
            return false;
        }
        bool needsPlace = !p.Placed || NeedsRecallFor(p) || (p.Anchor == AeroWindowAnchor.Hand && !owner.HandEntry.AnchorTracked);
        if (needsPlace)
        {
            if (!TryWidgetPosition(p, AeroWindowAnchor.Follow, out var pos))
                pos = eye.transform.TransformPoint(PreferredWidgetPosition(p));
            p.Anchor = AeroWindowAnchor.Follow;
            p.Pinned = false;
            p.Follow.SetMode(p.Speed);
            PlaceWidget(p, pos);
        }
        owner.Widgets.SetItemVisible(key, true);
        OpenShortcut(p.Canvas);
        SetRendering(p, !paused);
        if (p.Key == "zoom") { ResetTransientChrome(); transientZoom = true; zoomFromSelection = false; }
        SetEditUI(false);
        AeroWindowGenie.PlayOpenIf(p.Root, owner.ToolsEntry?.ShortcutOrigin(key));
        owner.ClearPresses();
        Physics.SyncTransforms();
        return true;
    }

    public bool CanInteract(Transform t)
    {
        if(owner.ToolsEntry!=null&&t.IsChildOf(owner.ToolsEntry.Root))return Editing ? t==owner.ToolsEntry.Button.transform : owner.ToolsEntry.IsDailyControl(t);
        if(t.IsChildOf(owner.Widgets.CatalogRoot))return Editing;
        foreach(var p in panels)if(t.IsChildOf(p.Root))return p.Canvas.enabled && p.Retreat == 0;
        return true;
    }
    public bool IsOwnPanel(Transform t)
    {
        if(t==null)return false;
        foreach(var p in panels)if(t.IsChildOf(p.Root))return true;
        return false;
    }
    public bool ToolbarButton(Button b)
    {
        if(b==null)return false;
        if(owner.ToolsEntry!=null&&b==owner.ToolsEntry.Button)return true;
        if(b.transform.IsChildOf(owner.Widgets.CatalogRoot))return true;
        if(b.transform.IsChildOf(owner.Widgets.LayerControls))return true;
        if(b.transform.IsChildOf(toolbar))return true;
        foreach(var p in panels)if(p.Canvas.enabled&&(b==p.Close||b==p.Body||p.Interactive&&b.transform.IsChildOf(p.Root)))return true;return false;
    }
    public bool Owns(Transform t)
    {if(owner.ToolsEntry!=null&&t.IsChildOf(owner.ToolsEntry.Root)||t.IsChildOf(owner.Widgets.CatalogRoot))return true;foreach(var p in panels)if(t.IsChildOf(p.Root))return true;return false;}
    public void SetHover(Button left,Button right)
    {
        if(hoverLeft==left&&hoverRight==right)return;hoverLeft=left;hoverRight=right;if(Editing)RefreshEditor();
        foreach(var p in panels)if(p.Close!=null)p.Close.GetComponent<Image>().color=p.Close==left||p.Close==right?AeroUiTokens.ButtonHover:DockedClose(p)?Color.clear:AeroUiTokens.ButtonFill;
        foreach(var item in owner.Widgets.Items)item.EntryButton.GetComponent<Image>().color=item.EntryButton==left||item.EntryButton==right?AeroUiTokens.ButtonHover:item.Id==selected.Key?new Color(.2f,.31f,.28f,1):AeroUiTokens.ButtonFill;
    }
    void OnDestroy(){foreach(var z in new[]{WorldZone,ViewZone,HandZone})if(z!=null)Destroy(z.gameObject);}
}
