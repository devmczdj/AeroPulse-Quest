using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TMPro;

public sealed class AeroSpatialLab : MonoBehaviour
{
    const float TimeoutSeconds = 30f;
    Camera eye;
    Material lens;
    RenderTexture panorama, teleTarget;
    RectTransform screen;
    public RectTransform Panel { get; private set; }
    public RectTransform CollapsedPill { get; private set; }
    public Button CollapseButton { get; private set; }
    public Button ExpandButton { get; private set; }
    public bool HasVisibleUi => (Panel != null && Panel.gameObject.activeSelf) || (CollapsedPill != null && CollapsedPill.gameObject.activeSelf);
    public bool Owns(Transform t) => t != null && ((Panel != null && t.IsChildOf(Panel)) || (CollapsedPill != null && t.IsChildOf(CollapsedPill)));
    public Button Tool { get; private set; }
    public int Selected { get; private set; } = -1;
    public bool EyepieceMode { get; private set; } = true;
    public Camera TeleCamera { get; private set; }
    public AeroValueSlider Field;
    readonly Button[] eyeButtons = new Button[4];
    readonly Button[] formButtons = new Button[2];
    float remaining;
    PinchHudExperiment hud;
    public RectTransform Guide { get; private set; }
    TextMeshProUGUI bearing;
    RectTransform arrow;
    public bool Moving { get; private set; }
    Button movement, fadeButton, exitButton;
    Button hoverLeft, hoverRight;
    bool aligned, zoomYielded;
    AeroTelephotoCamera zoom;
    int zoomStep;
    float nextSound;

    public void SetMoving(bool moving)
    {
        Moving=moving;
        movement.GetComponentInChildren<TextMeshProUGUI>(true).text=moving?"模拟行进":"静止";
        AeroUiIcons.Label(movement,"steps",moving?"模拟行进":"静止",20,20);
        hud.ToolsEntry.CancelBox();
        Choose(-1);
        zoom.SetMoving(moving);
        hud.Layout.UpdateWidgetOcclusion();
        if(moving)
        {
            Panel.gameObject.SetActive(false);
            if(CollapsedPill)CollapsedPill.gameObject.SetActive(false);
            hud.Feedback.Notify("模拟行进 · 已暂停放大");
        }
        RefreshButtons();
        hud.ClearPresses();
    }

    int lastAngle=int.MinValue;
    Vector2? lastPoint;

    public void UpdateGuide()
    {
        var route=hud.Sky.Route;
        var point=route.Destination;
        if(!point.HasValue || point.Value==route.Current.Position)
        {
            aligned=false;
            Guide.gameObject.SetActive(false);
            return;
        }
        var delta=point.Value-route.Current.Position;
        var dir=new Vector3(delta.x,0,delta.y).normalized;
        var local=eye.transform.InverseTransformDirection(dir);
        var viewport=eye.WorldToViewportPoint(eye.transform.position+dir*40);
        float error=Vector3.Angle(dir,eye.transform.forward);
        if(error>9 || lastPoint!=point)aligned=false;
        if(!aligned && error<4)
        {
            hud.Feedback.Cue(eye.transform.position+dir,1.5f);
            aligned=true;
        }
        bool off=viewport.z<=0 || viewport.x<0 || viewport.x>1 || viewport.y<0 || viewport.y>1;
        Guide.gameObject.SetActive(off);
        if(!off){lastPoint=point;lastAngle=int.MinValue;return;}
        float angle=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
        int degrees=Mathf.RoundToInt(angle);
        if(lastAngle!=degrees || lastPoint!=point)
        {
            bearing.text=route.PlaceName(point.Value)+" · "+Mathf.Abs(degrees)+"°";
            lastAngle=degrees;
            lastPoint=point;
        }
        bool vertical=viewport.z>0 && viewport.x>=0 && viewport.x<=1;
        var pos=vertical?new Vector3(.5f,local.y>0?.87f:.13f,.85f):new Vector3(angle<0?.14f:.86f,.5f,.85f);
        Guide.position=eye.ViewportToWorldPoint(pos);
        arrow.localRotation=Quaternion.Euler(0,0,vertical?(local.y>0?90:-90):(angle<0?180:0));
    }

    public void Build(Camera camera, Transform hand)
    {
        eye = camera;
        hud=GetComponent<PinchHudExperiment>();
        zoom=hud.Layout.WidgetRoot("zoom").GetComponent<AeroTelephotoCamera>();
        Guide=CanvasAt("EdgeBearing",new Vector2(252,48),.00068f);
        AeroHudView.AddPanelImage(Guide,"Fill",AeroUiSprites.Pill,Vector2.zero,Guide.sizeDelta,AeroUiTokens.ToolPanelFill);
        arrow=AeroHudView.AddPanelImage(Guide,"Arrow",AeroUiIcons.Get("arrow-right"),new Vector2(-98,0),Vector2.one*26,AeroUiTokens.Mint).rectTransform;
        bearing=AeroDemoCards.Label(Guide,"Bearing","",16,0,194,38,21,AeroUiTokens.Ink,true);
        Guide.gameObject.SetActive(false);
        Tool = AeroDemoCards.Action(hand,"MonoTool","视场",Vector2.zero,new Vector2(52,46),Toggle);
        Tool.GetComponentInChildren<TextMeshProUGUI>(true).fontSize=15;
        AeroUiIcons.Apply(Tool,"binoculars",24);
        Panel = CanvasAt("LabControls",new Vector2(640,308),.0008f);
        Panel.GetComponent<Canvas>().sortingOrder=20;
        Panel.localPosition=new Vector3(0,-.25f,.85f);
        var back=AeroHudView.AddPanelImage(Panel,"Glass",Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero,Panel.sizeDelta,AeroUiTokens.ToolPanelFill);
        back.type=Image.Type.Sliced;
        back.pixelsPerUnitMultiplier=3;
        back.gameObject.AddComponent<AeroGlassSurface>().Initialize(back.color);
        AeroDemoCards.Label(Panel,"Warning","人眼视场实验 · 单/双筒目镜，仅限静止短时体验",-298,122,496,36,20,AeroUiTokens.Ink);
        CollapseButton=AeroDemoCards.Action(Panel,"Collapse","收起",new Vector2(232,122),new Vector2(42,40),Collapse);
        CollapseButton.GetComponentInChildren<TextMeshProUGUI>(true).fontSize=15;
        AeroUiIcons.Apply(CollapseButton,"chevron-down",22);
        exitButton=AeroDemoCards.Action(Panel,"Exit","退出",new Vector2(284,122),new Vector2(42,40),Hide);
        exitButton.GetComponentInChildren<TextMeshProUGUI>(true).fontSize=15;
        AeroUiIcons.Apply(exitButton,"close",22);
        for(int i=0;i<4;i++)
        {
            int side=i-1;
            eyeButtons[i]=AeroDemoCards.Action(Panel,"Eye"+i,new[]{"关闭","左眼","右眼","双眼"}[i],
                new Vector2(-216+i*144,64),new Vector2(128,44),()=>Choose(side));
        }
        AeroUiIcons.Label(eyeButtons[0],"eye-off","关闭",20,20);
        formButtons[0]=AeroDemoCards.Action(Panel,"Form0","全视野",new Vector2(-96,8),new Vector2(176,42),()=>SetEyepiece(false));
        AeroUiIcons.Label(formButtons[0],"maximize","全视野",20,20);
        formButtons[1]=AeroDemoCards.Action(Panel,"Form1","目镜",new Vector2(96,8),new Vector2(176,42),()=>SetEyepiece(true));
        AeroUiIcons.Label(formButtons[1],"eyepiece-field-of-view","目镜",20,20);
        Field=AeroValueSlider.Build(Panel,"Field",new Vector2(0,-58),new Vector2(480,40),30,180,60,1,
            x=>x.ToString("0")+"°",v=>{if(Selected>=0)remaining=TimeoutSeconds;UpdateCollapsedLabel();Refresh();});
        fadeButton=AeroDemoCards.Action(Panel,"SkyFade","抬头渐显",new Vector2(-112,-118),new Vector2(188,42),
            ()=>{hud.Sky.FadeOnLookUp=!hud.Sky.FadeOnLookUp;RefreshButtons();});
        AeroUiIcons.Label(fadeButton,"globe","抬头渐显",20,20);
        movement=AeroDemoCards.Action(Panel,"Motion","静止",new Vector2(112,-118),new Vector2(188,42),()=>SetMoving(!Moving));
        AeroUiIcons.Label(movement,"steps","静止",20,20);
        CollapsedPill=CanvasAt("LabCollapsed",new Vector2(118,44),.0008f);
        CollapsedPill.GetComponent<Canvas>().sortingOrder=20;
        CollapsedPill.localPosition=new Vector3(.26f,-.26f,.85f);
        ExpandButton=AeroDemoCards.Action(CollapsedPill,"ExpandLab","60°",Vector2.zero,new Vector2(118,44),Expand);
        AeroUiIcons.Label(ExpandButton,"sliders","60°",20,20);
        CollapsedPill.gameObject.SetActive(false);
        hud.Sky.Route.Changed+=OnRouteChanged;
        RefreshButtons();
        Panel.gameObject.SetActive(false);
    }

    RectTransform CanvasAt(string id,Vector2 size,float scale)
    {
        var root=AeroHudView.NewRect(id,eye.transform,Vector2.zero,size);
        var canvas=root.gameObject.AddComponent<Canvas>();
        canvas.renderMode=RenderMode.WorldSpace;
        canvas.worldCamera=eye;
        root.localScale=Vector3.one*scale;
        root.localPosition=Vector3.forward*.85f;
        return root;
    }

    void UpdateCollapsedLabel()
    {
        if(ExpandButton==null || Field==null)return;
        AeroUiIcons.Label(ExpandButton,"sliders",Field.Value.ToString("0")+"°",20,20);
    }

    public void Collapse()
    {
        if(Panel==null || CollapsedPill==null)return;
        UpdateCollapsedLabel();
        Panel.gameObject.SetActive(false);
        CollapsedPill.gameObject.SetActive(true);
        hud.ClearPresses();
        Physics.SyncTransforms();
    }

    public void Expand()
    {
        if(Panel==null || CollapsedPill==null)return;
        CollapsedPill.gameObject.SetActive(false);
        Panel.gameObject.SetActive(true);
        RefreshButtons();
        hud.ClearPresses();
        Physics.SyncTransforms();
    }

    public void SetHover(Button left,Button right)
    {
        if(hoverLeft==left && hoverRight==right)return;
        hoverLeft=left;hoverRight=right;
        RefreshButtons();
    }

    public void Toggle()
    {
        if(Panel.gameObject.activeSelf) Hide();
        else if(CollapsedPill!=null && CollapsedPill.gameObject.activeSelf) Expand();
        else Panel.gameObject.SetActive(true);
    }

    public void Hide()
    {
        Choose(-1);
        ReleaseResources();
        Panel.gameObject.SetActive(false);
        if(CollapsedPill)CollapsedPill.gameObject.SetActive(false);
    }

    public void SetEyepiece(bool value)
    {
        EyepieceMode=value;
        if(Selected>=0)
        {
            remaining=TimeoutSeconds;
            Refresh();
        }
        RefreshButtons();
    }

    public void Choose(int side)
    {
        if(Moving && side>=0){hud.Feedback.Notify("先切回静止");return;}
        int prev=Selected;
        Selected=Mathf.Clamp(side,-1,2);
        if(Selected<0)
        {
            if(screen)screen.gameObject.SetActive(false);
            if(TeleCamera)TeleCamera.enabled=false;
            if(prev>=0 && zoomYielded)
            {
                zoomYielded=false;
                if(zoom!=null && !zoom.gameObject.activeSelf)zoom.gameObject.SetActive(true);
            }
            RefreshButtons();
            return;
        }
        if(prev<0 && zoom!=null && zoom.gameObject.activeSelf)
        {
            zoomYielded=true;
            zoom.gameObject.SetActive(false);
        }
        if(!screen)
        {
            screen=CanvasAt("MonoLens",Vector2.one*240,1);
            screen.localPosition=Vector3.forward*30f;
            screen.GetComponent<Canvas>().sortingOrder=-200;
            lens=new Material(Resources.Load<Shader>("AeroMono"));
            var image=screen.gameObject.AddComponent<Image>();
            image.material=lens;
            image.raycastTarget=false;
        }
        remaining=TimeoutSeconds;
        screen.gameObject.SetActive(true);
        RefreshButtons();
        Refresh();
    }

    void OnRouteChanged()
    {
        if(Selected>=0 && Field!=null && Field.Value>90.5f && screen && screen.gameObject.activeSelf)
            CapturePanorama();
    }

    void EnsureTeleCamera()
    {
        if(TeleCamera==null)
        {
            var go=new GameObject("AeroLabTelephoto");
            go.transform.SetParent(eye.transform,false);
            TeleCamera=go.AddComponent<Camera>();
            TeleCamera.enabled=false;
            TeleCamera.stereoTargetEye=StereoTargetEyeMask.None;
            TeleCamera.clearFlags=CameraClearFlags.Skybox;
            TeleCamera.cullingMask=LayerMask.GetMask(AeroTelephotoCamera.LandmarkLayer);
            TeleCamera.nearClipPlane=.25f;
            TeleCamera.farClipPlane=200f;
            TeleCamera.aspect=1f;
            TeleCamera.depth=eye.depth-2;
            TeleCamera.allowHDR=false;
            TeleCamera.allowMSAA=false;
            TeleCamera.useOcclusionCulling=false;
            var data=TeleCamera.GetUniversalAdditionalCameraData();
            data.allowXRRendering=false;
            data.renderShadows=false;
            data.renderPostProcessing=false;
        }
        if(teleTarget==null)
            teleTarget=new RenderTexture(1280,1280,16,RenderTextureFormat.ARGB32)
                { name="AeroLabTeleFrame", filterMode=FilterMode.Bilinear, antiAliasing=1, useMipMap=false };
        if(!teleTarget.IsCreated()) teleTarget.Create();
        TeleCamera.targetTexture=teleTarget;
    }

    bool CapturePanorama()
    {
        if(eye==null || lens==null) return false;
        if(panorama==null)
            panorama=new RenderTexture(2048,2048,16)
                { dimension=UnityEngine.Rendering.TextureDimension.Cube, filterMode=FilterMode.Bilinear };
        var capture=new GameObject("LabSkyCapture").AddComponent<Camera>();
        capture.transform.position=eye.transform.position;
        capture.enabled=false;
        capture.stereoTargetEye=StereoTargetEyeMask.None;
        capture.cullingMask=LayerMask.GetMask(AeroTelephotoCamera.LandmarkLayer);
        capture.clearFlags=CameraClearFlags.Skybox;
        capture.nearClipPlane=.25f;
        capture.farClipPlane=200f;
        capture.allowHDR=false;
        capture.allowMSAA=false;
        capture.useOcclusionCulling=false;
        var data=capture.GetUniversalAdditionalCameraData();
        data.allowXRRendering=false;
        data.renderShadows=false;
        data.renderPostProcessing=false;
        bool captured=capture.RenderToCubemap(panorama);
        Destroy(capture.gameObject);
        if(!captured) return false;
        lens.SetTexture("_Sky",panorama);
        return true;
    }

    void ReleaseResources()
    {
        if(TeleCamera!=null)
        {
            TeleCamera.enabled=false;
            TeleCamera.targetTexture=null;
        }
        if(lens!=null)
        {
            lens.SetTexture("_Sky",null);
            lens.SetTexture("_LiveTex",null);
        }
        if(teleTarget!=null)
        {
            teleTarget.Release();
            Destroy(teleTarget);
            teleTarget=null;
        }
        if(panorama!=null)
        {
            panorama.Release();
            Destroy(panorama);
            panorama=null;
        }
    }

    void RefreshButtons()
    {
        for(int i=0;i<eyeButtons.Length;i++)
            PaintOption(eyeButtons[i],i-1==Selected,eyeButtons[i]==hoverLeft||eyeButtons[i]==hoverRight);
        PaintOption(formButtons[0],!EyepieceMode,formButtons[0]==hoverLeft||formButtons[0]==hoverRight);
        PaintOption(formButtons[1],EyepieceMode,formButtons[1]==hoverLeft||formButtons[1]==hoverRight);
        if(fadeButton!=null)
            PaintOption(fadeButton,hud!=null && hud.Sky!=null && hud.Sky.FadeOnLookUp,fadeButton==hoverLeft||fadeButton==hoverRight);
        if(movement!=null)
        {
            bool hover=movement==hoverLeft||movement==hoverRight;
            movement.GetComponent<Image>().color=hover?AeroUiTokens.ButtonHover:Moving?new Color(.34f,.24f,.10f,1f):AeroUiTokens.ButtonFill;
            var tint=Moving?AeroUiTokens.Amber:AeroUiTokens.Ink;
            var label=movement.GetComponentInChildren<TextMeshProUGUI>(true);
            if(label)label.color=tint;
            AeroUiIcons.Tint(movement,tint);
        }
        if(CollapseButton!=null)
            CollapseButton.GetComponent<Image>().color=CollapseButton==hoverLeft||CollapseButton==hoverRight?AeroUiTokens.ButtonHover:AeroUiTokens.ButtonFill;
        if(exitButton!=null)
            exitButton.GetComponent<Image>().color=exitButton==hoverLeft||exitButton==hoverRight?AeroUiTokens.ButtonHover:AeroUiTokens.ButtonFill;
        if(ExpandButton!=null)
            ExpandButton.GetComponent<Image>().color=ExpandButton==hoverLeft||ExpandButton==hoverRight?AeroUiTokens.ButtonHover:new Color(.20f,.31f,.28f,1f);
    }

    static void PaintOption(Button button,bool active,bool hover)
    {
        if(button==null)return;
        button.GetComponent<Image>().color=hover?AeroUiTokens.ButtonHover:active?new Color(.20f,.31f,.28f,1f):AeroUiTokens.ButtonFill;
        var tint=active?AeroUiTokens.Mint:AeroUiTokens.Ink;
        button.GetComponentInChildren<TextMeshProUGUI>(true).color=tint;
        AeroUiIcons.Tint(button,tint);
    }

    void Refresh()
    {
        if(Selected<0 || lens==null || eye==null)return;
        bool useLive=Field.Value<=90.5f;
        if(useLive)
        {
            EnsureTeleCamera();
            float invAspect=1f/Mathf.Max(.25f,eye.aspect);
            float teleSpan=EyepieceMode?Mathf.Min(1f,invAspect)*.72f:Mathf.Max(1f,invAspect)*1.08f;
            float halfRad=Field.Value*.5f*Mathf.Deg2Rad;
            TeleCamera.fieldOfView=Mathf.Clamp(2f*Mathf.Atan(teleSpan*Mathf.Tan(halfRad))*Mathf.Rad2Deg,5f,155f);
            TeleCamera.enabled=true;
            lens.SetFloat("_UseLive",1f);
            lens.SetFloat("_TeleSpan",teleSpan);
            lens.SetTexture("_LiveTex",teleTarget);
        }
        else
        {
            if(TeleCamera!=null)TeleCamera.enabled=false;
            if(panorama==null && !CapturePanorama())
            {
                Choose(-1);
                return;
            }
            lens.SetFloat("_UseLive",0f);
        }
        lens.SetFloat("_TargetEye",Selected);
        lens.SetFloat("_Eyepiece",EyepieceMode?1f:0f);
        lens.SetFloat("_Degrees",Field.Value);
        lens.SetMatrix("_Head",Matrix4x4.Rotate(eye.transform.rotation));
    }

    void LateUpdate()
    {
        UpdateGuide();
        int step=Mathf.RoundToInt(zoom.ZoomSlider.Value*2);
        if(step!=zoomStep && zoom.ZoomSlider.Interacting && Time.unscaledTime>=nextSound)
        {
            hud.Feedback.Cue(zoom.transform.position,.8f+step*.04f);
            nextSound=Time.unscaledTime+.08f;
        }
        zoomStep=step;
        if(Selected<0)return;
        if(Field!=null && Field.Interacting) remaining=TimeoutSeconds;
        else remaining-=Time.unscaledDeltaTime;
        if(remaining<=0)Choose(-1);
        else Refresh();
    }

    void OnApplicationFocus(bool focus){if(!focus && Panel)Hide();}
    void OnDestroy()
    {
        if(hud!=null && hud.Sky!=null && hud.Sky.Route!=null)hud.Sky.Route.Changed-=OnRouteChanged;
        if(TeleCamera!=null)Destroy(TeleCamera.gameObject);
        ReleaseResources();
        if(lens)Destroy(lens);
    }
#if UNITY_EDITOR
    public void Preview(int side)
    {
        if(TeleCamera!=null && TeleCamera.enabled)TeleCamera.Render();
        lens.SetFloat("_PreviewEye",side);
    }
#endif
}
