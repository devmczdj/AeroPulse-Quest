using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TMPro;

public sealed class AeroSpatialLab : MonoBehaviour
{
    const float TimeoutSeconds = 30f;
    Camera eye;
    Material lens;
    RenderTexture panorama;
    RectTransform screen;
    public RectTransform Panel { get; private set; }
    public Button Tool { get; private set; }
    public int Selected { get; private set; } = -1;
    public AeroValueSlider Field;
    readonly Button[] eyeButtons = new Button[3];
    float remaining;
    PinchHudExperiment hud;
    public RectTransform Guide { get; private set; }
    TextMeshProUGUI bearing;
    RectTransform arrow;
    public bool Moving { get; private set; }
    Button movement;
    bool aligned;
    AeroTelephotoCamera zoom;
    int zoomStep;
    float nextSound;

    public void SetMoving(bool moving)
    {
        Moving=moving;
        movement.GetComponentInChildren<TextMeshProUGUI>().text=moving?"模拟行进":"静止";
        hud.ToolsEntry.CancelBox();
        Choose(-1);
        zoom.SetMoving(moving);
        hud.Layout.UpdateWidgetOcclusion();
        if(moving)
        {
            Panel.gameObject.SetActive(false);
            hud.Feedback.Notify("模拟行进 · 已暂停放大");
        }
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
        Tool = AeroDemoCards.Action(hand,"MonoTool","单眼视场",new Vector2(0,-54),new Vector2(134,44),Toggle);
        Panel = CanvasAt("LabControls",new Vector2(640,260),.0008f);
        Panel.localPosition=new Vector3(0,-.25f,.85f);
        var back=AeroHudView.AddPanelImage(Panel,"Glass",Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero,Panel.sizeDelta,AeroUiTokens.ToolPanelFill);
        back.type=Image.Type.Sliced;
        back.pixelsPerUnitMultiplier=3;
        back.gameObject.AddComponent<AeroGlassSurface>().Initialize(back.color);
        AeroDemoCards.Label(Panel,"Warning","单眼视场实验 · 易引发双眼竞争，仅限静止短时体验",0,98,620,40,22,AeroUiTokens.Ink,true);
        for(int i=0;i<3;i++)
        {
            int side=i-1;
            eyeButtons[i]=AeroDemoCards.Action(Panel,"Eye"+i,new[]{"关闭","左眼","右眼"}[i],new Vector2((i-1)*156,42),
                new Vector2(140,44),()=>Choose(side));
        }
        Field=AeroValueSlider.Build(Panel,"Field",new Vector2(0,-34),new Vector2(440,40),30,180,90,1,
            x=>x.ToString("0")+"°",v=>{if(Selected>=0)remaining=TimeoutSeconds;Refresh();});
        movement=AeroDemoCards.Action(Panel,"Motion","静止",new Vector2(0,-94),new Vector2(144,40),()=>SetMoving(!Moving));
        var fade=AeroDemoCards.Action(Panel,"SkyFade","抬头渐显",new Vector2(-164,-94),new Vector2(144,40),
            ()=>hud.Sky.FadeOnLookUp=!hud.Sky.FadeOnLookUp);
        fade.onClick.AddListener(()=>fade.GetComponent<Image>().color=hud.Sky.FadeOnLookUp?AeroUiTokens.ButtonHover:AeroUiTokens.ButtonFill);
        AeroDemoCards.Action(Panel,"Exit","退出",new Vector2(164,-94),new Vector2(110,40),Hide);
        hud.Sky.Route.Changed+=OnRouteChanged;
        RefreshEyeButtons();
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

    public void Toggle()
    {
        if(Panel.gameObject.activeSelf) Hide();
        else Panel.gameObject.SetActive(true);
    }

    public void Hide()
    {
        Choose(-1);
        ReleasePanorama();
        Panel.gameObject.SetActive(false);
    }

    public void Choose(int side)
    {
        if(Moving && side>=0){hud.Feedback.Notify("先切回静止");return;}
        Selected=side;
        if(side<0)
        {
            if(screen)screen.gameObject.SetActive(false);
            RefreshEyeButtons();
            return;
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
        if(!CapturePanorama())
        {
            Selected=-1;
            screen.gameObject.SetActive(false);
            ReleasePanorama();
            RefreshEyeButtons();
            return;
        }
        remaining=TimeoutSeconds;
        screen.gameObject.SetActive(true);
        lens.SetFloat("_TargetEye",side);
        RefreshEyeButtons();
        Refresh();
    }

    void OnRouteChanged()
    {
        if(Selected>=0 && screen && screen.gameObject.activeSelf) CapturePanorama();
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

    void ReleasePanorama()
    {
        if(lens!=null)lens.SetTexture("_Sky",null);
        if(panorama!=null)
        {
            panorama.Release();
            Destroy(panorama);
            panorama=null;
        }
    }

    void RefreshEyeButtons()
    {
        for(int i=0;i<eyeButtons.Length;i++)
        {
            if(eyeButtons[i]==null)continue;
            bool active=i-1==Selected;
            eyeButtons[i].GetComponent<Image>().color=active?AeroUiTokens.ButtonHover:AeroUiTokens.ButtonFill;
            eyeButtons[i].GetComponentInChildren<TextMeshProUGUI>().color=active?AeroUiTokens.Mint:AeroUiTokens.Ink;
        }
    }

    void Refresh()
    {
        if(Selected<0)return;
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
        ReleasePanorama();
        if(lens)Destroy(lens);
    }
#if UNITY_EDITOR
    public void Preview(int side) => lens.SetFloat("_PreviewEye",side);
#endif
}
