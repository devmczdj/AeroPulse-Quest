using UnityEngine;
using TMPro;

// The demonstration card simulates one temple. Binding IDs are persisted independently of layout profiles.
public sealed class AeroTempleBindings
{
    public enum Action { Off, Main, Sky, Recall, Zoom, Field, Profiles, Transparency, Distance, Size, Power }
    public static readonly string[] Gestures={"单击","双击","前后滑动","长按"};
    static readonly string[] Names={"不执行","主卡开关","天空地图","召回主卡","望远镜","视场调节","布局档案","透明度","主卡远近","主卡大小","望远镜倍率"};
    static readonly Action[] Defaults={Action.Main,Action.Sky,Action.Transparency,Action.Recall};
    static readonly Action[] Taps={Action.Main,Action.Sky,Action.Recall,Action.Zoom,Action.Field,Action.Profiles,Action.Off};
    static readonly Action[] Slides={Action.Transparency,Action.Distance,Action.Size,Action.Power,Action.Off};
    readonly Action[] bindings=new Action[4];
    readonly PinchHudExperiment hud;
    readonly TextMeshProUGUI[] labels=new TextMeshProUGUI[4];
    AeroValueSlider slider;
    const string Key="AeroPulse.Temple.";

    public AeroTempleBindings(PinchHudExperiment owner)
    {
        hud=owner;
        for(int i=0;i<bindings.Length;i++)
        {
            var value=(Action)PlayerPrefs.GetInt(Key+i,(int)Defaults[i]);
            bindings[i]=System.Array.IndexOf(Options(i),value)>=0?value:Defaults[i];
        }
    }

    public static Action[] Options(int gesture)=>gesture==2?Slides:Taps;
    public static string Name(Action action)=>Names[(int)action];
    public Action this[int gesture]=>bindings[gesture];
    public void Assign(int gesture,Action action)
    {
        if(System.Array.IndexOf(Options(gesture),action)<0)return;
        bindings[gesture]=action;
        PlayerPrefs.SetInt(Key+gesture,(int)action);
        PlayerPrefs.Save();
        Refresh();
    }
    public void Reset()
    {
        for(int i=0;i<bindings.Length;i++){bindings[i]=Defaults[i];PlayerPrefs.DeleteKey(Key+i);}
        PlayerPrefs.Save();
        Refresh();
    }
    public void Build(RectTransform root)
    {
        AeroDemoCards.Label(root,"TempleTitle","镜腿手势演示",-188,83,360,36,22,AeroUiTokens.Ink);
        for(int i=0;i<4;i++)
        {
            if(i==2)continue;
            int index=i;
            var button=AeroDemoCards.Action(root,"TempleGesture"+i,"",new Vector2((i==3?1:i-1)*130,27),
                new Vector2(120,66),()=>Run(index));
            labels[i]=button.GetComponentInChildren<TextMeshProUGUI>();
            labels[i].fontSize=18;
        }
        labels[2]=AeroDemoCards.Label(root,"TempleSlide","",-188,-37,264,32,19,AeroUiTokens.Secondary);
        slider=AeroValueSlider.Build(root,"TempleSlider",new Vector2(0,-62),new Vector2(376,40),
            0,1,.5f,.01f,Format,CommitSlide);
        slider.BeforeCapture=SyncSlider;
        slider.Preview=value=>{
            if(bindings[2]==Action.Transparency&&hud.GlassOpacity)
                hud.GlassOpacity.PreviewTransparency(value.HasValue?Mathf.Lerp(.05f,.6f,value.Value):null);
        };
        Refresh();
    }
    public void Refresh()
    {
        if(!slider)return;
        for(int i=0;i<4;i++)labels[i].text=Gestures[i]+(i==2?" · ":"\n")+Name(bindings[i]);
        slider.SetInteractable(bindings[2]!=Action.Off);
        SyncSlider();
        slider.RefreshLabel();
    }
    AeroTelephotoCamera zoom;
    AeroTelephotoCamera Zoom=>zoom?zoom:zoom=hud.Layout.WidgetRoot("zoom").GetComponent<AeroTelephotoCamera>();
    public void SyncSlider()
    {
        if(!slider||!slider.isActiveAndEnabled||slider.Interacting||!hud.GlassOpacity)return;
        float t=bindings[2] switch {
            Action.Transparency=>Mathf.InverseLerp(.05f,.6f,hud.GlassOpacity.EffectiveTransparency),
            Action.Distance=>Mathf.InverseLerp(.55f,2.2f,hud.Follow.Distance),
            Action.Size=>Mathf.InverseLerp(HudSoftFollow.MinScale,HudSoftFollow.MaxScale,hud.Follow.UserScale),
            Action.Power=>Mathf.InverseLerp(1,6,Zoom.Magnification),
            _=>0
        };
        slider.SetValueWithoutNotify(t);
    }
    string Format(float t)=>bindings[2] switch {
        Action.Transparency=>Mathf.RoundToInt(Mathf.Lerp(5,60,t))+"%",
        Action.Distance=>Mathf.Lerp(.55f,2.2f,t).ToString("0.00")+" m",
        Action.Size=>Mathf.RoundToInt(Mathf.Lerp(HudSoftFollow.MinScale,HudSoftFollow.MaxScale,t)*100)+"%",
        Action.Power=>Mathf.Lerp(1,6,t).ToString("0.0")+"×",
        _=>""
    };
    void CommitSlide(float t)
    {
        switch(bindings[2])
        {
            case Action.Transparency: hud.SetGlassTransparency(Mathf.Lerp(.05f,.6f,t));break;
            case Action.Distance: hud.SetPanelDistance(Mathf.Lerp(.55f,2.2f,t));break;
            case Action.Size:
                hud.Layout.InvalidateMainUndo();
                hud.Follow.SetUserScale(Mathf.Lerp(HudSoftFollow.MinScale,HudSoftFollow.MaxScale,t));
                hud.Profiles.MarkChanged();break;
            case Action.Power:
                if(!Zoom.isActiveAndEnabled||Zoom.Frozen){hud.Feedback.Notify("请先打开实时望远镜");break;}
                Zoom.SetMagnification(Mathf.Round(Mathf.Lerp(1,6,t)*10)/10);break;
        }
    }
    public void Run(int gesture)
    {
        if(hud.Layout.Editing||hud.Layout.Dragging||hud.Profiles.ModalOpen)return;
        switch(bindings[gesture])
        {
            case Action.Main:hud.ToggleFromHand();break;
            case Action.Sky:hud.ToggleSkyMap();break;
            case Action.Recall:hud.RecallMainFromHand();break;
            case Action.Zoom:hud.ToggleDailyWidget("zoom");break;
            case Action.Field:hud.ToolsEntry.Lab.Toggle();break;
            case Action.Profiles:hud.OpenLayoutProfiles();break;
        }
    }
}
