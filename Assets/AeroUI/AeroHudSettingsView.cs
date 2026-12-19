using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Left-side categories navigate only; the content region owns settings and actions.
public class AeroHudSettingsView : MonoBehaviour
{
    public enum SettingsTab { Display, Input, Layout, Reset }
    public SettingsTab CurrentTab { get; private set; }
    public bool LayoutPage => CurrentTab == SettingsTab.Layout;
    public bool ResetConfirmationOpen { get; private set; }
    public UnityEngine.UI.Button[] TabButtons, SkyOptions, CompactOptions, EntryOptions,
        HeightOptions, ModeOptions, DistanceOptions, SoundOptions, GlassModeOptions, RightShortcutButtons;
    TextMeshProUGUI rightShortcutCount;
    public AeroValueSlider HeightSlider { get; private set; }
    public AeroValueSlider DistanceSlider { get; private set; }
    public UnityEngine.UI.Button[] ShortcutOptions { get; private set; }
    public AeroValueSlider GlassTransparencySlider { get; private set; }
    public UnityEngine.UI.Button WidgetLibraryButton, HelpButton, ConfirmResetButton, CancelResetButton;
    public TextMeshProUGUI CurrentModeLabel { get; private set; }
    // Aliases keep older Editor helpers compilable; the height/distance controls are sliders.
    public UnityEngine.UI.Button LegacyButton, CompactButton, EntryButton, EditCardButton, EditSkyButton,
        ModeButton, DistanceButton, HeightButton, RecenterButton, ResetButton;

    PinchHudExperiment owner;
    RectTransform[] pages;
    RectTransform resetConfirmation;
    readonly List<Control> controls = new List<Control>();
    UnityEngine.UI.Button hoverLeft, hoverRight;

    sealed class Control
    {
        public UnityEngine.UI.Button Button;
        public UnityEngine.UI.Image Fill;
        public TextMeshProUGUI Label;
        public bool Selected, Navigation;
    }

    public static AeroHudSettingsView Build(Transform parent)
    {
        var root = AeroHudView.NewRect("SettingsContent", parent, Vector2.zero, new Vector2(760,430));
        var view = root.gameObject.AddComponent<AeroHudSettingsView>();
        view.pages = new[] {
            AeroHudView.NewRect("DisplaySettings",root,Vector2.zero,new Vector2(760,430)),
            AeroHudView.NewRect("InputSettings",root,Vector2.zero,new Vector2(760,430)),
            AeroHudView.NewRect("LayoutSettings",root,Vector2.zero,new Vector2(760,430)),
            AeroHudView.NewRect("ResetSettings",root,Vector2.zero,new Vector2(760,430))
        };
        // Navigation lives in its own left column. Plain text and a quiet neutral selection
        // distinguish category changes from the value controls on the right.
        var navigation=AeroHudView.NewRect("SettingsNavigation",root,new Vector2(-270,-20),new Vector2(148,302));
        view.TabButtons = new UnityEngine.UI.Button[view.pages.Length];
        string[] tabs = { "显示", "交互", "布局", "重置" };
        for(int i=0;i<tabs.Length;i++)
        {
            int index=i;
            var button=view.Button(navigation,"SettingsTab"+((SettingsTab)i),tabs[i],
                new Vector2(0,120-i*80),new Vector2(148,56),false,24,true);
            button.GetComponent<UnityEngine.UI.Image>().sprite=null;
            view.TabButtons[i]=button;
            button.onClick.AddListener(()=>view.SelectTab((SettingsTab)index));
        }

        // Move each complete content page without changing its internal control spacing.
        foreach(var page in view.pages)page.anchoredPosition=new Vector2(212,-20);

        var display=view.pages[0];
        view.Heading(display,"SkyHeading","天空地图",124);
        view.SkyOptions=view.Options(display,"SkyVisible",new[]{"关闭","开启"},124);
        view.SkyOptions[0].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetSkyVisible(false);view.Refresh();});
        view.SkyOptions[1].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetSkyVisible(true);view.Refresh();});
        view.Heading(display,"CompactHeading","组件",62);
        view.CompactOptions=view.Options(display,"CompactPlacement",new[]{"隐藏","左侧","右侧"},40);
        for(int i=0;i<3;i++)
        {
            int index=i;
            view.CompactOptions[i].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetCompactPlacement((AeroCompactHud.Placement)index);view.Refresh();});
        }
        foreach(var old in view.CompactOptions)old.gameObject.SetActive(false);
        display.Find("CompactHeading").GetComponent<TextMeshProUGUI>().text="天空位置";
        view.EditSkyButton=view.Button(display,"RecallSky","召回天空",new Vector2(-94,62),new Vector2(140,42));
        AeroUiIcons.Label(view.EditSkyButton,"globe","召回天空",22);
        view.EditSkyButton.onClick.AddListener(()=>{if(view.owner!=null)view.owner.RecenterSky();});
        view.LegacyButton=view.Button(display,"LegacySigns","多路标",new Vector2(62,62),new Vector2(140,42));
        view.LegacyButton.onClick.AddListener(()=>{view.owner.Sky.Route.ToggleLegacy();view.Refresh();});
        view.Heading(display,"GlassModeHeading","玻璃",2);
        view.GlassModeOptions=view.Options(display,"GlassMode",new[]{"自动","手动"},2);
        view.GlassModeOptions[0].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetGlassOpacityMode(AeroGlassOpacityMode.Auto);view.Refresh();});
        view.GlassModeOptions[1].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetGlassOpacityMode(AeroGlassOpacityMode.Manual);view.Refresh();});
        view.Text(display,"GlassTransparencyHeading","透明度",new Vector2(-344,-49),new Vector2(150,28),22,AeroUiTokens.Secondary);
        view.GlassTransparencySlider=AeroValueSlider.Build(display,"GlassTransparencySlider",new Vector2(-68,-68),
            new Vector2(400,40),.05f,.60f,.22f,.01f,value=>Mathf.RoundToInt(value*100)+"%",
            value=>{if(view.owner!=null)view.owner.SetGlassTransparency(value);view.Refresh();});

        view.Heading(display,"ShortcutHeading","快捷应用",-130);
        view.ShortcutOptions=view.Options(display,"ShortcutPriority",new[]{"视觉置顶","交互优先"},-130);
        view.ShortcutOptions[0].onClick.AddListener(()=>{
            var layout=view.owner.Layout;
            layout.SetShortcutPriority(!layout.ShortcutFront,layout.PreferShortcutInput);
            view.Refresh();
        });
        view.ShortcutOptions[1].onClick.AddListener(()=>{
            var layout=view.owner.Layout;
            if(layout.ShortcutFront)layout.SetShortcutPriority(true,!layout.PreferShortcutInput);
            view.Refresh();
        });

        var input=view.pages[1];
        view.Heading(input,"EntryHeading","打开方式",112);
        view.EntryOptions=new[]{
            view.Button(input,"HandEntryMode0","手背",new Vector2(-153,112),new Vector2(54,42),true,18),
            view.Button(input,"HandEntryMode1","快捷",new Vector2(-90,112),new Vector2(54,42),true,18),
            view.Button(input,"HandEntryMode2","前方",new Vector2(-27,112),new Vector2(54,42),true,18),
            view.Button(input,"HandEntryMode3","镜腿演示 4 键",new Vector2(71,112),new Vector2(124,42),true,18)
        };
        for(int i=0;i<view.EntryOptions.Length;i++)
        {
            int index=i;
            view.EntryOptions[i].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetHandEntryMode(index);view.Refresh();});
        }
        view.Text(input,"RightShortcutsHeading","右手快捷",new Vector2(-344,54),new Vector2(130,28),20,AeroUiTokens.Secondary);
        view.rightShortcutCount=view.Text(input,"RightShortcutsCount","4/6",new Vector2(-344,14),new Vector2(130,26),18,AeroUiTokens.Secondary);
        view.RightShortcutButtons=new UnityEngine.UI.Button[AeroHandToolsEntry.Specs.Length];
        for(int i=0;i<AeroHandToolsEntry.Specs.Length;i++)
        {
            var spec=AeroHandToolsEntry.Specs[i];
            string id=spec.Id;
            int col=i%4,row=i/4;
            var btn=view.Button(input,"RightShortcutOpt_"+id,spec.Label,
                new Vector2(-165+col*86,54-row*46),new Vector2(78,34),true,16);
            AeroUiIcons.Label(btn,spec.Icon,spec.Label,16,16);
            btn.onClick.AddListener(()=>{if(view.owner!=null)view.owner.ToggleRightShortcut(id);});
            view.RightShortcutButtons[i]=btn;
        }
        view.Text(input,"HeightHeading","手背高度",new Vector2(-344,-54),new Vector2(130,28),20,AeroUiTokens.Secondary);
        view.HeightSlider=AeroValueSlider.Build(input,"HandHeightSlider",new Vector2(-36,-62),new Vector2(328,40),
            .025f,.045f,.035f,.001f,value=>Mathf.RoundToInt(value*1000)+" mm",
            value=>{if(view.owner!=null)view.owner.SetHandHeight(value);view.Refresh();});
        view.HelpButton=view.Button(input,"InteractionHelp","操作帮助",new Vector2(-252,-124),new Vector2(184,40));
        AeroUiIcons.Label(view.HelpButton,"help","操作帮助",22,20);
        view.HelpButton.onClick.AddListener(()=>{if(view.owner!=null)view.owner.ShowHelp();});
        view.Text(input,"SoundHeading","提示音",new Vector2(-136,-124),new Vector2(88,30),20,AeroUiTokens.Secondary);
        view.SoundOptions=new[] {
            view.Button(input,"FeedbackSoundOff","关",new Vector2(4,-124),new Vector2(72,40),true),
            view.Button(input,"FeedbackSoundOn","开",new Vector2(96,-124),new Vector2(72,40),true)
        };
        view.SoundOptions[0].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetFeedbackSound(false);view.Refresh();});
        view.SoundOptions[1].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetFeedbackSound(true);view.Refresh();});

        var layout=view.pages[2];
        view.Heading(layout,"FollowHeading","跟随方式",84);
        view.ModeOptions=view.Options(layout,"FollowMode",new[]{"柔和","快速","固定"},84);
        for(int i=0;i<3;i++)
        {
            int index=i;
            view.ModeOptions[i].onClick.AddListener(()=>{if(view.owner!=null)view.owner.SetFollowMode((HudSoftFollow.FollowMode)index);view.Refresh();});
        }
        view.Heading(layout,"DistanceHeading","面前距离",18);
        view.DistanceSlider=AeroValueSlider.Build(layout,"PanelDistanceSlider",new Vector2(-106,-6),new Vector2(476,64),
            0.55f,2.2f,1.8f,.01f,value=>value.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" m",
            value=>{if(view.owner!=null)view.owner.SetPanelDistance(value);view.Refresh();});
        view.CurrentModeLabel=view.Text(layout,"CurrentDockState","",new Vector2(-344,-48),new Vector2(476,28),18,AeroUiTokens.Secondary);
        view.RecenterButton=view.Button(layout,"RecenterHud","移到面前",new Vector2(-228,-96),new Vector2(232,40));
        view.RecenterButton.onClick.AddListener(()=>{if(view.owner!=null)view.owner.Recenter();view.Refresh();});
        view.EditCardButton=view.Button(layout,"EditCard","编辑位置",new Vector2(16,-96),new Vector2(232,40));
        view.EditCardButton.onClick.AddListener(()=>{if(view.owner!=null)view.owner.Layout.BeginEdit(false);});

        var reset=view.pages[3];
        view.Text(reset,"ResetHeading","恢复默认设置",new Vector2(-344,100),new Vector2(476,44),26,AeroUiTokens.Ink);
        view.Text(reset,"ResetDetails","将恢复当前布局、手背入口与高度、右手快捷、\n玻璃透明度、快捷应用优先级和提示音。",new Vector2(-344,26),new Vector2(476,80),21,AeroUiTokens.Secondary);
        view.Text(reset,"ResetPreserved","保留已保存的档案、天空状态和路线进度。",new Vector2(-344,-44),new Vector2(476,40),21,AeroUiTokens.Mint);
        view.ResetButton=view.Button(reset,"ResetHudDefaults","恢复默认",new Vector2(-228,-116),new Vector2(232,52));
        view.ResetButton.onClick.AddListener(view.RequestReset);
        view.resetConfirmation=AeroHudView.NewRect("ResetHudConfirmation",root,new Vector2(106,-20),new Vector2(476,236));
        view.Text(view.resetConfirmation,"ResetTitle","恢复HUD默认设置？",new Vector2(-226,58),new Vector2(452,36),26,AeroUiTokens.Ink);
        view.Text(view.resetConfirmation,"ResetScope","当前布局与设置将复位。\n已保存的档案、天空状态和路线进度不变。",new Vector2(-226,0),new Vector2(452,72),18,AeroUiTokens.Secondary);
        view.CancelResetButton=view.Button(view.resetConfirmation,"CancelHudReset","取消",new Vector2(-120,-90),new Vector2(216,44));
        view.ConfirmResetButton=view.Button(view.resetConfirmation,"ConfirmHudReset","恢复默认",new Vector2(120,-90),new Vector2(216,44));
        view.CancelResetButton.onClick.AddListener(view.CancelReset);
        view.ConfirmResetButton.onClick.AddListener(()=>{if(view.owner!=null)view.owner.ResetViewOptions();view.CancelReset();});

        view.CompactButton=view.CompactOptions[0];view.EntryButton=view.EntryOptions[0];
        view.ModeButton=view.ModeOptions[0];view.DistanceButton=view.DistanceSlider.Button;view.HeightButton=view.HeightSlider.Button;
        view.HeightOptions=new[]{view.HeightButton};view.DistanceOptions=new[]{view.DistanceButton};
        AeroUiIcons.Label(view.RecenterButton,"crosshair","召回");
        AeroUiIcons.Label(view.EditCardButton,"grip-vertical","编辑布局");
        AeroUiIcons.Label(view.ResetButton,"rotate-ccw","恢复默认",24);
        AeroUiIcons.Label(view.TabButtons[3],"rotate-ccw","重置");
        AeroUiIcons.Label(view.CancelResetButton,"close","取消",24);
        AeroUiIcons.Label(view.ConfirmResetButton,"check","确认重置",24);
        AeroUiIcons.Label(view.TabButtons[0],"vr-headset","显示");AeroUiIcons.Label(view.TabButtons[1],"hand-open","交互");AeroUiIcons.Label(view.TabButtons[2],"grip-vertical","布局");
        view.SelectTab(SettingsTab.Display);
        return view;
    }

    UnityEngine.UI.Button Button(Transform parent,string name,string label,Vector2 position,Vector2 size,bool choice=false,float fontSize=22,bool navigation=false)
    {
        var button=AeroHudView.ActionButton(parent,name,label,position,size,new Vector3(size.x+8,size.y+8,8));
        var caption=button.GetComponentInChildren<TextMeshProUGUI>();
        caption.font=AeroUiFonts.Interface;caption.fontSize=fontSize;caption.characterSpacing=0;
        controls.Add(new Control {Button=button,Fill=button.GetComponent<UnityEngine.UI.Image>(),Label=caption,Navigation=navigation});
        return button;
    }
    UnityEngine.UI.Button[] Options(Transform parent,string name,string[] labels,float y)
    {
        var result=new UnityEngine.UI.Button[labels.Length];
        float width=labels.Length==2?140:88;
        for(int i=0;i<labels.Length;i++)
        {
            float x=labels.Length==2?-94+i*156:-120+i*104;
            result[i]=Button(parent,name+i,labels[i],new Vector2(x,y),new Vector2(width,44),true);
        }
        return result;
    }
    TextMeshProUGUI Text(Transform parent,string name,string label,Vector2 position,Vector2 size,float fontSize,Color tint)
        =>AeroHudView.Text(parent,name,label,position,size,fontSize,AeroUiFonts.Interface,tint,TextAlignmentOptions.Left,0,0);
    void Heading(Transform parent,string name,string label,float y)
        =>Text(parent,name,label,new Vector2(-344,y),new Vector2(156,32),22,AeroUiTokens.Secondary);

    public void Bind(PinchHudExperiment hud) { owner=hud;Refresh(); }
    public void SelectTab(SettingsTab tab)
    {
        CurrentTab=tab;ResetConfirmationOpen=false;ApplyVisibility();Refresh();
        if(owner!=null)owner.ClearPresses();Physics.SyncTransforms();
    }
    public void TogglePage() => SelectTab(LayoutPage?SettingsTab.Display:SettingsTab.Layout);
    public void RequestReset()
    {
        if(owner==null||CurrentTab!=SettingsTab.Reset)return;
        ResetConfirmationOpen=true;ApplyVisibility();owner.ClearPresses();Physics.SyncTransforms();
    }
    public void CancelReset()
    {
        ResetConfirmationOpen=false;ApplyVisibility();Refresh();
        if(owner!=null)owner.ClearPresses();Physics.SyncTransforms();
    }
    void ApplyVisibility()
    {
        if(pages==null)return;
        for(int i=0;i<pages.Length;i++)pages[i].gameObject.SetActive(!ResetConfirmationOpen&&i==(int)CurrentTab);
        if(resetConfirmation!=null)resetConfirmation.gameObject.SetActive(ResetConfirmationOpen);
    }
    void OnEnable() { if(pages!=null){ApplyVisibility();Refresh();} }
    void OnDisable() { ResetConfirmationOpen=false;if(CurrentTab==SettingsTab.Reset)CurrentTab=SettingsTab.Display; }
    void Select(UnityEngine.UI.Button[] options,int index)
    {
        for(int i=0;i<options.Length;i++)
            foreach(var control in controls)
                if(control.Button==options[i]){control.Selected=i==index;break;}
    }
    public void Refresh()
    {
        if(TabButtons==null)return;
        Select(TabButtons,(int)CurrentTab);
        if(owner!=null)
        {
            foreach(var control in controls)
                if(control.Button==LegacyButton)control.Selected=owner.Sky.Route.LegacySigns;
            ShortcutOptions[1].interactable=owner.Layout.ShortcutFront;
            foreach(var control in controls)
            {
                if(control.Button==ShortcutOptions[0])control.Selected=owner.Layout.ShortcutFront;
                if(control.Button==ShortcutOptions[1])control.Selected=owner.Layout.ShortcutInput;
            }
            Select(SkyOptions,owner.Sky.Visible?1:0);
            Select(CompactOptions,(int)owner.Compact.Side);
            Select(EntryOptions,!owner.HandEntry.EnabledForEntry?2:owner.HandEntry.TempleShortcuts?3:owner.HandEntry.ShortcutsEnabled?1:0);
            if(owner.ToolsEntry!=null&&RightShortcutButtons!=null)
            {
                for(int i=0;i<RightShortcutButtons.Length;i++)
                    foreach(var control in controls)
                        if(control.Button==RightShortcutButtons[i]){control.Selected=owner.ToolsEntry.IsPinned(AeroHandToolsEntry.Specs[i].Id);break;}
                if(rightShortcutCount!=null)rightShortcutCount.text=$"{owner.ToolsEntry.PinnedShortcuts.Count}/6";
            }
            HeightSlider.SetValueWithoutNotify(owner.HandEntry.HeightOffset);
            Select(SoundOptions,owner.FeedbackSoundEnabled?1:0);
            if(owner.GlassOpacity!=null)
            {
                Select(GlassModeOptions,owner.GlassOpacity.ReadabilityPresetActive?-1:(int)owner.GlassOpacity.Mode);
                RefreshGlassTransparency();
            }
            bool attached=owner.Layout.MainAnchor==AeroWindowAnchor.Hand||owner.Layout.MainAnchor==AeroWindowAnchor.View;
            Select(ModeOptions,attached?-1:(int)owner.Follow.Mode);
            foreach(var mode in ModeOptions)mode.interactable=!attached;
            DistanceSlider.SetValueWithoutNotify(owner.Follow.Distance);
            DistanceSlider.SetInteractable(!attached);
            CurrentModeLabel.text=owner.Layout.MainAnchor==AeroWindowAnchor.Hand?"随左手：用编辑中的远近调整。":
                owner.Layout.MainAnchor==AeroWindowAnchor.View?"随视野：用编辑中的远近调整。":"";
        }
        Paint();
    }

    void Update()
    {
        if(owner==null||owner.GlassOpacity==null||GlassTransparencySlider==null||CurrentTab!=SettingsTab.Display)return;
        RefreshGlassTransparency();
    }

    void RefreshGlassTransparency()
    {
        var glass = owner.GlassOpacity;
        GlassTransparencySlider.SetValueWithoutNotify(glass.EffectiveTransparency, glass.ReadabilityPresetActive || glass.Mode == AeroGlassOpacityMode.Auto);
    }
    public void SetHover(UnityEngine.UI.Button left,UnityEngine.UI.Button right)
    {
        if(hoverLeft==left&&hoverRight==right)return;
        hoverLeft=left;hoverRight=right;Paint();
    }
    void Paint()
    {
        foreach(var control in controls)
        {
            bool enabled=control.Button.IsInteractable();
            bool hover=enabled&&(control.Button==hoverLeft||control.Button==hoverRight);
            if(control.Navigation)
            {
                control.Fill.color=control.Selected?new Color(1f,1f,1f,.09f):hover?new Color(1f,1f,1f,.045f):Color.clear;
                control.Label.color=control.Selected?AeroUiTokens.Mint:AeroUiTokens.Secondary;
                AeroUiIcons.Tint(control.Button,control.Label.color);
                control.Label.fontStyle=control.Selected?FontStyles.Bold:FontStyles.Normal;
            }
            else
            {
                control.Fill.color=!enabled?new Color(.08f,.11f,.12f,.45f):hover?new Color(.20f,.28f,.27f,1f):
                    control.Selected?new Color(.20f,.31f,.28f,1f):AeroUiTokens.ButtonFill;
                var tint=!enabled?new Color(.55f,.64f,.62f,.65f):control.Selected?AeroUiTokens.Mint:AeroUiTokens.Ink;
                control.Label.color=tint;
                AeroUiIcons.Tint(control.Button,tint);
            }
        }
    }
}
