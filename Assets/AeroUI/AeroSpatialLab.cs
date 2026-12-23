using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TMPro;

public sealed class AeroSpatialLab : MonoBehaviour
{
    const float TimeoutSeconds = 30f;
    Camera eye;
    Material lens;
    RenderTexture panoramaLeft, panoramaRight, teleTargetLeft, teleTargetRight;
    RectTransform screen;
    public RectTransform Panel { get; private set; }
    public RectTransform CollapsedPill { get; private set; }
    public Button CollapseButton { get; private set; }
    public Button ExpandButton { get; private set; }
    public bool HasVisibleUi => (Panel != null && Panel.gameObject.activeSelf && !AeroWindowGenie.IsClosingOf(Panel)) || (CollapsedPill != null && CollapsedPill.gameObject.activeSelf);
    public bool Owns(Transform t) => t != null && ((Panel != null && t.IsChildOf(Panel)) || (CollapsedPill != null && t.IsChildOf(CollapsedPill)));
    public Button Tool { get; private set; }
    public int Selected { get; private set; } = -1;
    public bool EyepieceMode { get; private set; } = true;
    public Camera TeleCamera { get; private set; }
    public Camera TeleCameraRight { get; private set; }
    public bool AnyTeleCameraEnabled => (TeleCamera != null && TeleCamera.enabled) || (TeleCameraRight != null && TeleCameraRight.enabled);
    public AeroValueSlider Field;
    readonly Button[] eyeButtons = new Button[4];
    readonly Button[] formButtons = new Button[2];
    float remaining;
    PinchHudExperiment hud;
    public RectTransform Guide { get; private set; }
    TextMeshProUGUI bearing;
    RectTransform arrow;
    Button hoverLeft, hoverRight;
    bool aligned, zoomYielded;
    AeroTelephotoCamera zoom;
    int zoomStep;
    float nextSound;

    int lastAngle=int.MinValue;
    Vector2? lastPoint;

    public void UpdateGuide()
    {
        var route=hud.Sky.Route;
        var point=route.GuidancePoint;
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
        Panel = CanvasAt("LabControls",new Vector2(640,248),.0008f);
        Panel.localPosition=new Vector3(0,-.23f,.85f);
        Panel.localRotation=HudSoftFollow.ComputeFacing(Panel.localPosition,Vector3.zero,Quaternion.identity);
        Panel.gameObject.AddComponent<BoxCollider>().size=new Vector3(640,248,3);
        var back=AeroHudView.AddPanelImage(Panel,"Glass",Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero,Panel.sizeDelta,AeroUiTokens.ToolPanelFill);
        back.type=Image.Type.Sliced;
        back.pixelsPerUnitMultiplier=3;
        back.gameObject.AddComponent<AeroGlassSurface>().Initialize(back.color);
        AeroDemoCards.Label(Panel,"Warning","人眼视场",-298,92,154,36,24,AeroUiTokens.Ink);
        AeroDemoCards.Label(Panel,"Notice","仅限静止短时体验",-115,92,300,36,18,AeroUiTokens.Ink);
        CollapseButton=AeroDemoCards.Action(Panel,"Collapse","收起",new Vector2(232,92),new Vector2(42,40),Collapse);
        CollapseButton.GetComponentInChildren<TextMeshProUGUI>(true).fontSize=15;
        AeroUiIcons.Apply(CollapseButton,"chevron-down",22);
        exitButton=AeroDemoCards.Action(Panel,"Exit","退出",new Vector2(284,92),new Vector2(42,40),Hide);
        exitButton.GetComponentInChildren<TextMeshProUGUI>(true).fontSize=15;
        AeroUiIcons.Apply(exitButton,"close",22);
        for(int i=0;i<4;i++)
        {
            int side=i-1;
            eyeButtons[i]=AeroDemoCards.Action(Panel,"Eye"+i,new[]{"关闭","左眼","右眼","双眼"}[i],
                new Vector2(-216+i*144,34),new Vector2(128,44),()=>Choose(side));
        }
        AeroUiIcons.Label(eyeButtons[0],"eye-off","关闭",20,20);
        ShowSingleEyeControls(false);
        formButtons[0]=AeroDemoCards.Action(Panel,"Form0","全视野",new Vector2(-96,-22),new Vector2(176,42),()=>SetEyepiece(false));
        AeroUiIcons.Label(formButtons[0],"maximize","全视野",20,20);
        formButtons[1]=AeroDemoCards.Action(Panel,"Form1","目镜",new Vector2(96,-22),new Vector2(176,42),()=>SetEyepiece(true));
        AeroUiIcons.Label(formButtons[1],"eyepiece-field-of-view","目镜",20,20);
        Field=AeroValueSlider.Build(Panel,"Field",new Vector2(0,-84),new Vector2(480,40),30,180,45,1,
            x=>x<=90.5f?$"{x:0}° · {1f/Mathf.Tan(x*.5f*Mathf.Deg2Rad):0.0}×":$"{x:0}° 广角",
            v=>{if(Selected>=0)remaining=TimeoutSeconds;UpdateCollapsedLabel();Refresh();});
        Field.Preview=value=>{if(Selected>=0)remaining=TimeoutSeconds;Field.RefreshLabel();UpdateCollapsedLabel();Refresh();};
        CollapsedPill=CanvasAt("LabCollapsed",new Vector2(118,44),.0008f);
        CollapsedPill.localPosition=new Vector3(.26f,-.26f,.85f);
        CollapsedPill.localRotation=HudSoftFollow.ComputeFacing(CollapsedPill.localPosition,Vector3.zero,Quaternion.identity);
        ExpandButton=AeroDemoCards.Action(CollapsedPill,"ExpandLab","45°",Vector2.zero,new Vector2(118,44),Expand);
        AeroUiIcons.Label(ExpandButton,"sliders","45°",20,20);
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
        AeroWindowGenie.Cancel(Panel);
        UpdateCollapsedLabel();
        hud.Layout.CloseShortcut(Panel.GetComponent<Canvas>());
        Panel.gameObject.SetActive(false);
        CollapsedPill.gameObject.SetActive(true);
        hud.Layout.OpenShortcut(CollapsedPill.GetComponent<Canvas>());
        hud.ClearPresses();
        Physics.SyncTransforms();
    }

    public void Expand()
    {
        if(Panel==null || CollapsedPill==null)return;
        Transform origin=CollapsedPill.gameObject.activeSelf?CollapsedPill.transform:hud.ToolsEntry?.ShortcutOrigin("fov");
        AeroWindowGenie.Cancel(Panel);
        Panel.localPosition=new Vector3(0,-.23f,.85f);
        Panel.localRotation=HudSoftFollow.ComputeFacing(Panel.localPosition,Vector3.zero,Quaternion.identity);
        hud.Layout.CloseShortcut(CollapsedPill.GetComponent<Canvas>());
        CollapsedPill.gameObject.SetActive(false);
        Panel.gameObject.SetActive(true);
        hud.Layout.OpenShortcut(Panel.GetComponent<Canvas>());
        AeroWindowGenie.PlayOpenIf(Panel,origin);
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
        if(Panel.gameObject.activeSelf && !AeroWindowGenie.IsClosingOf(Panel)) Hide();
        else if(CollapsedPill!=null && CollapsedPill.gameObject.activeSelf) Expand();
        else Expand();
    }

    public void Hide()
    {
        Choose(-1);
        ReleaseResources();
        hud.Layout.CloseShortcut(Panel.GetComponent<Canvas>());
        hud.Layout.CloseShortcut(CollapsedPill.GetComponent<Canvas>());
        if(CollapsedPill)CollapsedPill.gameObject.SetActive(false);
        if(Panel.gameObject.activeSelf)
            AeroWindowGenie.PlayCloseIf(Panel,hud.ToolsEntry?.ShortcutOrigin("fov"),()=>
            {
                if(Panel)Panel.gameObject.SetActive(false);
                Physics.SyncTransforms();
            });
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

    public bool SingleEyeControls => eyeButtons[1].gameObject.activeSelf;
    public void ShowSingleEyeControls(bool show)
    {
        if (!show && (Selected==0 || Selected==1)) Choose(-1);
        for (int i=0;i<4;i++)
        {
            var button=eyeButtons[i];
            button.gameObject.SetActive(show || i==0 || i==3);
            var rect=(RectTransform)button.transform;
            rect.anchoredPosition=new Vector2(show ? -216+i*144 : (i==0?-96:96),34);
            float width=show?128:176;
            rect.sizeDelta=new Vector2(width,44);
            button.GetComponent<BoxCollider>().size=new Vector3(width,48,8);
        }
    }

    public void Choose(int side)
    {
        int prev=Selected;
        Selected=Mathf.Clamp(side,-1,2);
        if(Selected<0)
        {
            if(screen)screen.gameObject.SetActive(false);
            if(TeleCamera)TeleCamera.enabled=false;
            if(TeleCameraRight)TeleCameraRight.enabled=false;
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
            CapturePanoramas();
    }

    void GetEyeLocalOffsets(out Vector3 leftLocal, out Vector3 rightLocal)
    {
        if(eye!=null && eye.stereoEnabled)
        {
            Vector3 leftWS=eye.GetStereoViewMatrix(Camera.StereoscopicEye.Left).inverse.GetColumn(3);
            Vector3 rightWS=eye.GetStereoViewMatrix(Camera.StereoscopicEye.Right).inverse.GetColumn(3);
            leftLocal=eye.transform.InverseTransformPoint(leftWS);
            rightLocal=eye.transform.InverseTransformPoint(rightWS);
            float sepSq=(rightLocal-leftLocal).sqrMagnitude;
            if(sepSq>.0004f && sepSq<.02f) return;
        }
        float halfIpd=Mathf.Clamp(eye!=null?eye.stereoSeparation*.5f:.032f,.025f,.040f);
        leftLocal=new Vector3(-halfIpd,0f,0f);
        rightLocal=new Vector3(halfIpd,0f,0f);
    }

    Camera EnsureEyeTeleCamera(ref Camera cam, ref RenderTexture target, string camName, string rtName)
    {
        if(cam==null)
        {
            var go=new GameObject(camName);
            go.transform.SetParent(eye.transform,false);
            cam=go.AddComponent<Camera>();
            cam.enabled=false;
            cam.stereoTargetEye=StereoTargetEyeMask.None;
            cam.clearFlags=CameraClearFlags.Skybox;
            cam.cullingMask=LayerMask.GetMask(AeroTelephotoCamera.LandmarkLayer);
            cam.nearClipPlane=.25f;
            cam.farClipPlane=200f;
            cam.aspect=1f;
            cam.depth=eye.depth-2;
            cam.allowHDR=false;
            cam.allowMSAA=false;
            cam.useOcclusionCulling=false;
            var data=cam.GetUniversalAdditionalCameraData();
            data.allowXRRendering=false;
            data.renderShadows=false;
            data.renderPostProcessing=false;
        }
        if(target==null)
            target=new RenderTexture(1024,1024,16,RenderTextureFormat.ARGB32)
                { name=rtName, filterMode=FilterMode.Bilinear, antiAliasing=1, useMipMap=false };
        if(!target.IsCreated()) target.Create();
        cam.targetTexture=target;
        return cam;
    }

    bool CaptureEyePanorama(ref RenderTexture target, Vector3 localOffset, string shaderProp)
    {
        if(eye==null || lens==null) return false;
        if(target==null)
            target=new RenderTexture(1024,1024,16)
                { dimension=UnityEngine.Rendering.TextureDimension.Cube, filterMode=FilterMode.Bilinear };
        var capture=new GameObject("LabSkyCapture").AddComponent<Camera>();
        capture.transform.position=eye.transform.TransformPoint(localOffset);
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
        bool captured=capture.RenderToCubemap(target);
        Destroy(capture.gameObject);
        if(!captured) return false;
        lens.SetTexture(shaderProp,target);
        return true;
    }

    bool CapturePanoramas()
    {
        GetEyeLocalOffsets(out var leftLocal, out var rightLocal);
        bool needLeft=Selected==0 || Selected==2;
        bool needRight=Selected==1 || Selected==2;
        if(needLeft && !CaptureEyePanorama(ref panoramaLeft,leftLocal,"_SkyL")) return false;
        if(needRight && !CaptureEyePanorama(ref panoramaRight,rightLocal,"_SkyR")) return false;
        if(!needLeft && panoramaRight!=null) lens.SetTexture("_SkyL",panoramaRight);
        if(!needRight && panoramaLeft!=null) lens.SetTexture("_SkyR",panoramaLeft);
        return true;
    }

    void ReleaseResources()
    {
        if(TeleCamera!=null)
        {
            TeleCamera.enabled=false;
            TeleCamera.targetTexture=null;
        }
        if(TeleCameraRight!=null)
        {
            TeleCameraRight.enabled=false;
            TeleCameraRight.targetTexture=null;
        }
        if(lens!=null)
        {
            lens.SetTexture("_SkyL",null);
            lens.SetTexture("_SkyR",null);
            lens.SetTexture("_LiveTexL",null);
            lens.SetTexture("_LiveTexR",null);
        }
        ReleaseRT(ref teleTargetLeft);
        ReleaseRT(ref teleTargetRight);
        ReleaseRT(ref panoramaLeft);
        ReleaseRT(ref panoramaRight);
    }

    static void ReleaseRT(ref RenderTexture rt)
    {
        if(rt==null) return;
        rt.Release();
        Destroy(rt);
        rt=null;
    }

    void RefreshButtons()
    {
        for(int i=0;i<eyeButtons.Length;i++)
            PaintOption(eyeButtons[i],i-1==Selected,eyeButtons[i]==hoverLeft||eyeButtons[i]==hoverRight);
        PaintOption(formButtons[0],!EyepieceMode,formButtons[0]==hoverLeft||formButtons[0]==hoverRight);
        PaintOption(formButtons[1],EyepieceMode,formButtons[1]==hoverLeft||formButtons[1]==hoverRight);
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
        GetEyeLocalOffsets(out var leftLocal, out var rightLocal);
        float baseHalfTan=eye.stereoEnabled
            ?1f/Mathf.Max(.25f,eye.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left).m11)
            :Mathf.Tan(eye.fieldOfView*.5f*Mathf.Deg2Rad);
        float eyepieceTanR=baseHalfTan*.56f;
        float magnification=1f/Mathf.Max(.1f,Mathf.Tan(Mathf.Clamp(Field.Value,15f,90f)*.5f*Mathf.Deg2Rad));
        float halfIpd=Mathf.Max(.025f,(rightLocal-leftLocal).magnitude*.5f);
        bool useLive=Field.Value<=90.5f;
        bool needLeft=Selected==0 || Selected==2;
        bool needRight=Selected==1 || Selected==2;
        if(useLive)
        {
            float spanTan=EyepieceMode?eyepieceTanR*1.12f:Mathf.Max(baseHalfTan*1.32f,baseHalfTan*eye.aspect*1.08f);
            float teleHalfTan=Mathf.Clamp(spanTan/magnification,.04f,4.5f);
            float teleFov=Mathf.Clamp(2f*Mathf.Atan(teleHalfTan)*Mathf.Rad2Deg,4f,155f);
            if(needLeft)
            {
                var leftCam=EnsureEyeTeleCamera(ref _teleLeft,ref teleTargetLeft,"AeroLabTelephotoLeft","AeroLabTeleFrameLeft");
                TeleCamera=leftCam;
                leftCam.transform.localPosition=leftLocal;
                leftCam.transform.localRotation=Quaternion.identity;
                leftCam.fieldOfView=teleFov;
                leftCam.enabled=true;
            }
            else if(TeleCamera!=null) TeleCamera.enabled=false;
            if(needRight)
            {
                var rightCam=EnsureEyeTeleCamera(ref _teleRight,ref teleTargetRight,"AeroLabTelephotoRight","AeroLabTeleFrameRight");
                TeleCameraRight=rightCam;
                rightCam.transform.localPosition=rightLocal;
                rightCam.transform.localRotation=Quaternion.identity;
                rightCam.fieldOfView=teleFov;
                rightCam.enabled=true;
            }
            else if(TeleCameraRight!=null) TeleCameraRight.enabled=false;
            lens.SetFloat("_UseLive",1f);
            lens.SetFloat("_Magnification",magnification);
            lens.SetFloat("_TeleHalfTan",teleHalfTan);
            lens.SetTexture("_LiveTexL",needLeft?teleTargetLeft:teleTargetRight);
            lens.SetTexture("_LiveTexR",needRight?teleTargetRight:teleTargetLeft);
        }
        else
        {
            if(TeleCamera!=null)TeleCamera.enabled=false;
            if(TeleCameraRight!=null)TeleCameraRight.enabled=false;
            if((needLeft && panoramaLeft==null) || (needRight && panoramaRight==null))
            {
                if(!CapturePanoramas())
                {
                    Choose(-1);
                    return;
                }
            }
            lens.SetTexture("_SkyL",needLeft?panoramaLeft:panoramaRight);
            lens.SetTexture("_SkyR",needRight?panoramaRight:panoramaLeft);
            lens.SetFloat("_UseLive",0f);
        }
        lens.SetFloat("_TargetEye",Selected);
        lens.SetFloat("_Eyepiece",EyepieceMode?1f:0f);
        lens.SetFloat("_Degrees",Field.Value);
        lens.SetFloat("_BaseHalfTan",baseHalfTan);
        lens.SetFloat("_EyepieceTanR",eyepieceTanR);
        lens.SetFloat("_HalfIpd",halfIpd);
        lens.SetVector("_HeadPos",eye.transform.position);
        lens.SetMatrix("_Head",Matrix4x4.Rotate(eye.transform.rotation));
        lens.SetMatrix("_HeadInv",Matrix4x4.Rotate(Quaternion.Inverse(eye.transform.rotation)));
    }
    Camera _teleLeft, _teleRight;
    Button exitButton;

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
        if(TeleCameraRight!=null)Destroy(TeleCameraRight.gameObject);
        ReleaseResources();
        if(lens)Destroy(lens);
    }
#if UNITY_EDITOR
    public void Preview(int side)
    {
        if(TeleCamera!=null && TeleCamera.enabled)TeleCamera.Render();
        if(TeleCameraRight!=null && TeleCameraRight.enabled)TeleCameraRight.Render();
        lens.SetFloat("_PreviewEye",side);
    }
#endif
}
