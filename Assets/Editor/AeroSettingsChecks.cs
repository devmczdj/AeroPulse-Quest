using System;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Hands;

public static class AeroSettingsChecks
{
    static void Require(bool v,string m){if(!v)throw new InvalidOperationException(m);}
    public static void Run()
    {
        var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>();var c=Camera.main;var v=h.Follow.GetComponent<AeroHudView>();var s=v.SettingsView;
        c.transform.SetPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.identity);h.ResetViewOptions();h.OpenDataFromShortcut();h.HandEntry.enabled=false;
        AeroHandRayChecks.Set(MetaAimHand.left,false,false,Vector3.zero,Quaternion.identity);
        string savedLanguage = PlayerPrefs.GetString(AeroLoc.PrefsKey, "zh");
        AeroLoc.SetLanguage(AeroLanguage.Chinese);
        try
        {
        void Point(Transform target,bool pressed)
        {var p=c.transform.position+new Vector3(.25f,-.3f,.2f);AeroHandRayChecks.Frame(MetaAimHand.right,p,Quaternion.LookRotation(target.position-p),pressed,c.transform.parent);h.ProcessInput();}
        void Click(UnityEngine.UI.Button b){Point(b.transform,false);Point(b.transform,true);}
        void Fit(Transform root)
        {Canvas.ForceUpdateCanvases();foreach(var t in root.GetComponentsInChildren<TextMeshProUGUI>()){t.ForceMeshUpdate();Require(!t.isTextOverflowing,"Text overflow: "+t.name);foreach(char x in t.GetParsedText())Require(char.IsWhiteSpace(x)||t.font.HasCharacter(x,true),"Missing UI glyph in "+t.name+": "+x);}}
        void Preview(string name)
        {
            AeroHandRayChecks.Set(MetaAimHand.right,false,false,Vector3.zero,Quaternion.identity);
            h.ProcessInput();
            h.Feedback.Tick(true,true,true,true,.25f);
            v.GetComponent<CanvasGroup>().alpha=1f;
            AeroJourneyCapture.Save("Logs/Preview/settings-"+name+".png");
        }
        var title=v.transform.Find("Content/Wordmark");
        var initialTitle=title.localPosition;
        Click(v.MapButton);int route=v.Route.CurrentIndex;Click(v.SettingsButton);
        Require(v.IsSettingsOpen&&!v.MapButton.gameObject.activeInHierarchy&&!v.SkyButton.gameObject.activeInHierarchy,"Settings reused sky/map controls");
        bool sky=h.Sky.Visible;
        Require(s.TabButtons.Length==4&&v.SettingsButton.transform.localPosition.y>140,"Missing reset tab or header back button");
        var back=v.SettingsButton.GetComponent<BoxCollider>();
        var first=s.TabButtons[0].GetComponent<BoxCollider>();
        float LocalX(Transform t)=>v.transform.InverseTransformPoint(t.position).x;
        foreach(var tab in s.TabButtons)
        {
            var label=tab.GetComponentInChildren<TextMeshProUGUI>();
            Require(Mathf.Abs(LocalX(title)-LocalX(label.transform))<1,"Settings heading misaligned with "+tab.name);
            Require(LocalX(back.transform)<LocalX(tab.transform.Find("ActionIcon")),"Back arrow must sit left of tab icons");
        }
        Require(LocalX(back.transform)-back.size.x/2>=-AeroUiTokens.PanelWidth/2+24&&
            back.transform.localPosition.y-back.size.y/2>v.transform.InverseTransformPoint(first.transform.position).y+first.size.y/2,
            "Back hit area overlaps navigation or card edge");
        for(int i=0;i<s.TabButtons.Length;i++)
        {
            Click(s.TabButtons[i]);Require((int)s.CurrentTab==i&&h.Sky.Visible==sky&&v.Route.CurrentIndex==route,"Tab changed product state");
            foreach(var tab in s.TabButtons)Require(tab.gameObject.activeInHierarchy,"Navigation tab disappeared");Fit(s.transform);
            Require(s.ResetButton.gameObject.activeInHierarchy==(i==3),"Reset action outside its page");
            var activeTab = s.TabButtons[i].GetComponentInChildren<TextMeshProUGUI>();
            Require(activeTab.fontSize >= 24 && (activeTab.fontStyle & FontStyles.Bold) == 0,
                "Selected tab too small or using synthetic bold");
            Preview(s.CurrentTab.ToString());
        }
        Click(v.SettingsButton);Require(v.IsMapOpen&&v.Route.CurrentIndex==route&&title.localPosition==initialTitle,"Return lost route or title position");
        bool slideFlag=AeroHudView.InstantPageSlideForChecks;AeroHudView.InstantPageSlideForChecks=false;
        v.ShowMap(false);Require(v.PageSlideActive,"Data slide did not start");
        Require(!v.PauseButton.IsInteractable()&&v.CloseButton.IsInteractable()&&v.MapButton.IsInteractable(),"Sliding data page stayed interactable or blocked outer controls");
        Point(v.PauseButton.transform,false);Point(v.PauseButton.transform,true);Require(!v.SessionPaused,"Ray clicked sliding pause button");
        v.StepPageSlideForChecks(.3f);Require(!v.PageSlideActive&&!v.IsMapOpen&&GameObject.Find("HeartRate")!=null&&!v.MapView.gameObject.activeSelf&&v.PauseButton.IsInteractable(),"Data slide did not settle");
        v.ShowMap(true);Require(v.PageSlideActive,"Map slide did not start");
        Require(!v.PauseButton.IsInteractable(),"Outgoing data page stayed interactable during map slide");
        foreach(var mapBtn in v.MapView.GetComponentsInChildren<UnityEngine.UI.Button>(true))Require(!mapBtn.IsInteractable(),"Sliding map button stayed interactable: "+mapBtn.name);
        v.StepPageSlideForChecks(.3f);Require(!v.PageSlideActive&&v.IsMapOpen&&v.MapView.gameObject.activeSelf&&GameObject.Find("HeartRate")==null,"Map slide did not settle");
        v.ShowMap(false);Require(v.PageSlideActive,"Mid-slide disable setup failed");
        v.gameObject.SetActive(false);v.gameObject.SetActive(true);
        Require(!v.PageSlideActive&&!v.IsMapOpen&&GameObject.Find("HeartRate")!=null&&!v.MapView.gameObject.activeSelf,"Disabling card mid-slide did not settle pages");
        v.ShowMap(true);v.StepPageSlideForChecks(.3f);
        AeroHudView.InstantPageSlideForChecks=slideFlag;
        Click(v.SettingsButton);
        Click(s.TabButtons[0]);
        bool sky0=h.Sky.Visible;
        Click(s.SkyToggle.Button);Require(h.Sky.Visible!=sky0&&s.EditSkyButton.gameObject.activeInHierarchy&&s.EditSkyButton.IsInteractable()==h.Sky.Visible&&h.IsCardOpen,"Sky toggle did not switch");
        s.SkyToggle.StepForChecks(.03f);Require(s.SkyToggle.Blend>0f&&s.SkyToggle.Blend<1f,"Toggle animation did not step");
        s.SkyToggle.StepForChecks(.2f);Require(Mathf.Approximately(s.SkyToggle.Blend,s.SkyToggle.IsOn?1f:0f),"Toggle animation did not settle");
        Click(s.SkyToggle.Button);Require(h.Sky.Visible==sky0,"Sky toggle did not restore");
        if(!h.Sky.Visible)Click(s.SkyToggle.Button);
        Require(h.Sky.Visible&&s.EditSkyButton.gameObject.activeInHierarchy&&s.EditSkyButton.IsInteractable(),"Sky toggle on failed");
        Require(s.WidgetLibraryButton==null&&s.SkyToggle.Button.transform.parent.Find("WidgetLibrary")==null&&
            s.SkyToggle.Button.transform.parent.Find("CompactHeading")==null&&
            s.SkyToggle.Button.transform.parent.Find("CompactPlacement")==null,
            "Display page still duplicates the layout shortcut");
        void InsideCard(Transform target,string label)
        {
            var root=(RectTransform)s.transform;var rect=(RectTransform)target;
            Vector3[] corners=new Vector3[4];rect.GetWorldCorners(corners);
            foreach(var corner in corners)
            {
                Vector3 local=root.InverseTransformPoint(corner);
                Require(local.x>=root.rect.xMin+32&&local.x<=root.rect.xMax-32&&
                    local.y>=root.rect.yMin+8&&local.y<=root.rect.yMax-8,"Display control escaped card boundary: "+label);
            }
        }
        Canvas.ForceUpdateCanvases();
        foreach(var tab in s.TabButtons)InsideCard(tab.transform,"navigation tab");
        InsideCard(s.SkyToggle.Button.transform,"sky toggle");
        InsideCard(s.EditSkyButton.transform,"recall sky");
        foreach(var option in s.GlassModeOptions)InsideCard(option.transform,"glass mode");
        InsideCard(s.GlassTransparencySlider.transform,"glass slider");
        Require(!s.LegacyButton.gameObject.activeInHierarchy,"Demo signs leaked into display settings");
        InsideCard(s.ShortcutToggle.Button.transform,"shortcut priority");
        Require(h.Layout.ShortcutInput,"Reset did not enable shortcut priority");
        Click(s.ShortcutToggle.Button);
        Require(!h.Layout.ShortcutFront&&!h.Layout.ShortcutInput,"Shortcut priority stayed on");
        Click(s.ShortcutToggle.Button);
        Require(h.Layout.ShortcutInput,"Input not restored");

        v.GetComponent<CanvasGroup>().alpha=1f;
        AeroJourneyCapture.Save("Logs/Preview/0.26-display.png");
        Click(s.TabButtons[3]);Click(s.DebugButton);Fit(s.transform);Preview("Debug");
        Require(!h.ToolsEntry.Lab.SingleEyeControls,"Single eye controls visible by default");
        InsideCard(s.MonoToggle.Button.transform,"mono toggle");
        Click(s.MonoToggle.Button);Require(h.ToolsEntry.Lab.SingleEyeControls,"No single eye controls");
        Click(s.MonoToggle.Button);Require(!h.ToolsEntry.Lab.SingleEyeControls,"Single eye controls stayed visible");
        InsideCard(s.LegacyButton.transform,"legacy");
        Click(s.LegacyButton);Require(v.Route.LegacySigns&&s.LegacyToggle.IsOn,"Legacy signs not shown");
        v.Route.SetDestination(Vector2.one);
        Require(!v.Route.LegacySigns&&!s.LegacyToggle.IsOn,"Palm selection left stale debug action");
        Preview("DebugSync");
        Click(s.LegacyButton);Require(v.Route.LegacySigns && !v.Route.Destination.HasValue && s.LegacyToggle.IsOn,"Re-enable demo failed");
        Click(s.LegacyButton);Require(!v.Route.LegacySigns && !s.LegacyToggle.IsOn,"Legacy signs not hidden");
        Click(s.TabButtons[0]);
        Require(s.transform.Find("GlassModeHint")==null,"Transparency hint should be removed");
        Click(s.GlassModeOptions[1]);Require(h.GlassOpacity.Mode==AeroGlassOpacityMode.Manual,"Manual glass mode did not respond");
        var glassStrip=s.GlassModeOptions[0].GetComponentInParent<AeroSegmentedControl>();
        Require(glassStrip!=null&&glassStrip.Animating&&glassStrip.Thumb!=null,"Segmented thumb did not animate");
        glassStrip.StepForChecks(.2f);
        Require(!glassStrip.Animating&&Mathf.Abs(glassStrip.Thumb.anchoredPosition.x-glassStrip.TargetX)<.5f,"Segmented thumb did not settle");
        h.SetGlassTransparency(.34f);Require(Mathf.Approximately(h.GlassOpacity.EffectiveTransparency,.34f),"Manual glass slider value not applied");
        Click(s.GlassModeOptions[0]);Require(h.GlassOpacity.Mode==AeroGlassOpacityMode.Auto,"Automatic glass mode did not respond");
        Require(s.GlassTransparencySlider.BeginInteraction("check"),"Cannot start transparency drag");
        s.GlassTransparencySlider.SetFromWorldPoint(s.GlassTransparencySlider.Button.transform.TransformPoint(Vector3.right*40));
        s.GlassTransparencySlider.EndInteraction("check");
        Click(s.GlassModeOptions[0]);
        h.GlassOpacity.SetReadabilityPreset(0);s.Refresh();
        Click(s.TabButtons[2]);Require(s.LayoutPage&&!h.Layout.Editing,"Layout tab did not open layout settings");
        Require(s.Fading&&s.FadeAlpha<1f,"Tab fade did not start");
        s.StepFadeForChecks(.05f);
        Require(s.Fading&&s.FadeAlpha>.82f&&s.FadeAlpha<1f,"Tab fade did not step");
        Click(s.TabButtons[1]);
        Require(s.Fading&&s.FadeAlpha<1f,"Fade interrupt did not restart");
        s.StepFadeForChecks(.2f);
        Require(!s.Fading&&Mathf.Approximately(s.FadeAlpha,1f),"Tab fade did not settle");
        Click(s.TabButtons[2]);
        Require(s.LayoutPage,"Layout tab not restored after fade check");
        s.FinishMotionForChecks();
        Click(s.MotionButton);
        Require(s.RetreatToggle.Button.gameObject.activeInHierarchy && h.Layout.RetreatEnabled && h.Layout.CatchUp && s.RetreatToggle.IsOn,
            "Motion defaults missing");
        Fit(s.transform); Preview("Motion");
        Require(s.SpeedSlider.BeginInteraction("test"), "Cannot adjust retreat speed");
        s.SpeedSlider.SetFromWorldPoint(s.SpeedSlider.transform.TransformPoint(Vector3.right * 138));
        s.SpeedSlider.EndInteraction("test");
        Require(Mathf.Approximately(h.Layout.RetreatSpeed,2.5f),"Speed slider did not commit");
        h.Layout.ConfigureMotion(true,1.2f,true);
        Click(s.RetreatToggle.Button);
        Require(!h.Layout.RetreatEnabled && !s.SpeedSlider.Button.IsInteractable() && !s.RetreatToggle.IsOn, "Disable motion failed");
        Click(s.RetreatToggle.Button); Click(s.ReturnOptions[0]);
        Require(!h.Layout.CatchUp && s.RetreatToggle.IsOn, "Fade selection failed");
        Click(s.ReturnOptions[1]);
        Click(v.SettingsButton);
        Require(!s.SimulationToggle.Button.gameObject.activeInHierarchy,"Simulation leaked into motion page");
        Click(s.TabButtons[3]);Click(s.DebugButton);
        Require(s.SimulationToggle.Button.gameObject.activeInHierarchy,"Simulation missing from debug page");
        Click(s.SimulationToggle.Button);
        Require(h.Layout.SimulatingMotion && s.SimulationToggle.IsOn, "Missing simulated motion");
        Click(s.SimulationToggle.Button);
        Require(!h.Layout.SimulatingMotion,"Simulated motion did not stop");
        Click(v.SettingsButton);Click(s.TabButtons[2]);
        Require(s.ProfilesButton.gameObject.activeInHierarchy,"Motion back failed");
        Click(s.ProfilesButton);
        Require(h.Layout.Editing&&h.Widgets.IsOpen&&h.Widgets.ShowingProfiles,"Layouts shortcut did not open profile selection");
        h.Layout.EndEdit();Click(v.SettingsButton);Click(s.TabButtons[1]);
        float h0=h.HandEntry.HeightOffset;
        Require(s.HeightSlider.BeginInteraction("check"),"Cannot start height drag");
        s.HeightSlider.SetFromWorldPoint(s.HeightSlider.Button.transform.TransformPoint(Vector3.right*60));
        Require(Mathf.Abs(h.HandEntry.HeightOffset-h0)>.0005f,"Height slider did not preview live");
        s.HeightSlider.CancelInteraction();
        Require(Mathf.Abs(h.HandEntry.HeightOffset-h0)<.00001f,"Height preview did not restore");
        Require(!s.RightShortcutButtons[0].gameObject.activeInHierarchy,"Shortcut options leaked into input page");
        Click(s.EditShortcutsButton);
        Require(!s.HeightSlider.gameObject.activeInHierarchy&&s.DoneShortcutsButton.gameObject.activeInHierarchy,"Editor did not replace input");
        Fit(s.transform);Preview("Shortcuts");
        foreach(var item in s.RightShortcutButtons)InsideCard(item.transform,"shortcut");
        Click(s.RightShortcutButtons[4]);Require(h.ToolsEntry.IsPinned("zoom"),"Shortcut not added");
        Click(s.RightShortcutButtons[4]);Require(!h.ToolsEntry.IsPinned("zoom"),"Shortcut not removed");
        Click(v.SettingsButton);Require(s.EditShortcutsButton.gameObject.activeInHierarchy,"Editor back skipped input");
        Click(s.EditShortcutsButton);Click(s.DoneShortcutsButton);
        Require(s.EditShortcutsButton.gameObject.activeInHierarchy,"Done did not return to input");
        Require(s.EntryOptions.Length==2,"Unexpected entry mode");
        Click(s.TempleButton);Fit(s.transform);Preview("Bindings");
        Click(s.GestureButtons[0]);Fit(s.transform);Preview("Choices");
        Click(s.ChoiceButtons[1]);
        Require(new AeroTempleBindings(h)[0]==AeroTempleBindings.Action.Sky,"Key mapping not persisted");
        Click(s.GestureButtons[2]);Preview("Slide");Click(s.ChoiceButtons[4]);
        Require(h.Temple[2]==AeroTempleBindings.Action.Off,"Slide disable failed");
        Click(s.ResetBindingsButton);Click(s.CancelResetButton);
        Require(h.Temple[2]==AeroTempleBindings.Action.Off,"Cancelled reset changed keys");
        Click(s.ResetBindingsButton);Click(s.ConfirmResetButton);
        Require(h.Temple[0]==AeroTempleBindings.Action.Main&&h.Temple[2]==AeroTempleBindings.Action.Transparency,"Key reset failed");
        Click(v.SettingsButton);
        Click(s.EntryOptions[1]);Click(s.EntryOptions[1]);Require(!h.HandEntry.EnabledForEntry&&!h.Feedback.HandEntryEnabled,"Front entry state/help diverged");
        h.SetHandHeight(.045f);h.SetHandHeight(.045f);Require(Mathf.Approximately(h.HandEntry.HeightOffset,.045f),"Height selection cycled");
        Click(s.TabButtons[3]);Click(s.AboutButton);Fit(s.transform);Preview("About");Click(v.SettingsButton);
        bool sound0=h.Feedback.SoundEnabled;Click(s.SoundToggle.Button);Require(h.Feedback.SoundEnabled!=sound0,"Sound toggle not bound");Click(s.SoundToggle.Button);Require(h.Feedback.SoundEnabled==sound0,"Sound toggle did not restore");Click(s.HelpButton);Require(h.Feedback.Visible&&h.Feedback.Message.Contains("前方"),"Front help teaches hidden hand entry");
        Click(s.TabButtons[2]);Click(s.ModeOptions[2]);var fixedPosition=v.transform.position;c.transform.position+=new Vector3(.2f,0,0);
        h.SetPanelDistance(h.Follow.Distance);Require(Vector3.Distance(fixedPosition,v.transform.position)<.001f&&h.Layout.MainAnchor==AeroWindowAnchor.World,"Same distance silently recalled fixed window");
        Click(s.ModeOptions[1]);h.SetPanelDistance(2.2f);Require(h.Follow.Mode==HudSoftFollow.FollowMode.Quick&&Mathf.Approximately(h.Follow.Distance,2.2f),"Explicit follow/distance not applied");
        // Reset is scoped and cancellable; switching categories is also an explicit cancel.
        h.SetSkyVisible(false);route=v.Route.CurrentIndex;Click(s.TabButtons[3]);Click(s.ResetButton);Preview("ResetScopes");Click(s.ResetOptions[3]);Require(s.ResetConfirmationOpen,"Reset scope confirmation missing");Fit(s.transform);Preview("Confirm");
        Require(!s.ModeOptions[0].gameObject.activeInHierarchy,"Reset dialog leaks underlying input");Click(s.CancelResetButton);
        Require(h.Follow.Mode==HudSoftFollow.FollowMode.Quick&&!h.HandEntry.EnabledForEntry&&!h.Sky.Visible,"Cancel reset altered settings");
        Click(s.ResetOptions[3]);Click(s.TabButtons[0]);Require(!s.ResetConfirmationOpen&&h.Follow.Mode==HudSoftFollow.FollowMode.Quick,"Tab cancel unexpectedly reset");
        Click(s.TabButtons[3]);h.SetGlassTransparency(.42f);h.SetFeedbackSound(false);
        Click(s.ResetButton);Click(s.ResetOptions[0]);Click(s.ConfirmResetButton);
        Require(h.GlassOpacity.Mode==AeroGlassOpacityMode.Auto&&!h.HandEntry.EnabledForEntry&&!h.FeedbackSoundEnabled&&h.Follow.Mode==HudSoftFollow.FollowMode.Quick,"Display reset leaked");
        h.SetGlassTransparency(.42f);
        Click(s.ResetButton);Click(s.ResetOptions[1]);Click(s.ConfirmResetButton);
        Require(h.HandEntry.EnabledForEntry&&!h.FeedbackSoundEnabled&&h.Follow.Mode==HudSoftFollow.FollowMode.Quick&&h.GlassOpacity.Mode==AeroGlassOpacityMode.Manual,"Interaction reset leaked");
        h.SetHandEntryMode(2);
        Click(s.ResetButton);Click(s.ResetOptions[2]);Click(s.ConfirmResetButton);
        Require(!h.HandEntry.EnabledForEntry&&!h.FeedbackSoundEnabled&&h.Follow.Mode==HudSoftFollow.FollowMode.Soft&&h.GlassOpacity.Mode==AeroGlassOpacityMode.Manual,"Layout reset leaked");
        Click(s.ResetButton);Click(s.ResetOptions[3]);Click(s.ConfirmResetButton);
        Require(h.Follow.Mode==HudSoftFollow.FollowMode.Soft&&Mathf.Approximately(h.Follow.Distance,.65f)&&h.HandEntry.EnabledForEntry&&Mathf.Approximately(h.HandEntry.HeightOffset,.035f)&&h.FeedbackSoundEnabled&&h.Compact.Side==AeroCompactHud.Placement.Hidden&&h.GlassOpacity.Mode==AeroGlassOpacityMode.Auto,"Reset failed to restore declared scope");
        Require(!h.Sky.Visible&&v.Route.CurrentIndex==route,"HUD reset changed independent sky/route");
        // Place onto hand through actual ray. Hidden targets become visible only after hold threshold.
        Click(s.TabButtons[2]);var palm=c.transform.position+new Vector3(-.2f,-.3f,.5f);var rotation=Quaternion.Euler(-90,0,0);
        h.HandEntry.Sample(true,palm,rotation,false,Vector3.zero,.02f);Click(s.EditCardButton);var l=h.Layout;l.DeltaForChecks=.02f;
        Require(l.Editing&&!l.WorldZone.gameObject.activeInHierarchy&&!l.HandZone.gameObject.activeInHierarchy&&!v.MapButton.IsInteractable(),"Idle editor still exposes clutter/clicks");
        if(h.Widgets.IsOpen)l.ToggleTools();
        Point(l.CardHandle.transform,false);Point(l.CardHandle.transform,true);
        for(int i=0;i<8;i++)Point(l.CardHandle.transform,true);
        Require(l.DragActive&&!l.HandZone.gameObject.activeInHierarchy,"Old drop zones returned");
        l.CancelDrag("settings check");Click(l.HandButton);l.ToggleTools();Click(l.DoneButton);
        Require(l.MainAnchor==AeroWindowAnchor.Hand&&!l.WorldZone.gameObject.activeInHierarchy,"Hand placement/exit failed");
        Click(v.SettingsButton);Click(s.TabButtons[2]);Require(!s.ModeOptions[0].IsInteractable()&&s.CurrentModeLabel.text.Contains("随左手"),"Attached distance/status not reflected");
        var handPosition=v.transform.position;Require(!h.SetPanelDistance(1.4f)&&l.MainAnchor==AeroWindowAnchor.Hand&&Vector3.Distance(handPosition,v.transform.position)<.001f,"Disabled distance detaches window");
        Click(s.RecenterButton);Require(l.MainAnchor==AeroWindowAnchor.Follow&&s.ModeOptions[0].IsInteractable()&&s.CurrentModeLabel.text.Contains("远近"),"Recenter did not refresh actual mode");
        l.DeltaForChecks=0;h.ResetViewOptions();h.ShowSkyMap();v.ShowMap(false);h.RestoreMainVisibility(false);h.HandEntry.enabled=true;
        Debug.Log("[AeroPulse Settings016] PASS fixed tabs, actual-ray explicit/idempotent choices, return state, scoped reset/cancel, no hidden inputs, adaptive targets, attached distance guard and recenter status, Chinese glyphs/fit");
        }
        finally { AeroLoc.SetLanguage(savedLanguage == "en" ? AeroLanguage.English : AeroLanguage.Chinese); }
    }
    public static void Feedback()
    {
        bool hadPreference=PlayerPrefs.HasKey(AeroInteractionFeedback.SoundPreferenceKey);
        int stored=PlayerPrefs.GetInt(AeroInteractionFeedback.SoundPreferenceKey,1);
        PlayerPrefs.DeleteKey(AeroInteractionFeedback.SoundPreferenceKey);
        var camera=Camera.main;var f=AeroInteractionFeedback.Build(camera);
        try
        {
            Require(f.Visible&&f.SoundEnabled,"Intro/default sound invalid");
            Require(f.GetComponentsInChildren<Collider>(true).Length==0&&f.GetComponent<UnityEngine.UI.GraphicRaycaster>()==null,"Guidance blocks rays");
            // Let first help complete with healthy tracking, then inject a genuine loss.
            for(int i=0;i<9;i++)f.Tick(true,true,true,true,.25f);
            for(int i=0;i<5;i++)f.Tick(true,false,false,true,.25f);
            Require(f.Visible&&f.Message.Contains("追踪恢复"),"Lost tracking lacks recovery guidance");
            for(int i=0;i<2;i++)f.Tick(true,true,true,true,.25f);
            Require(f.Message.Contains("先松开"),"Recovery misses fresh-release instruction");
            f.HandEntryEnabled=false;f.ShowHelp();Require(f.Message.Contains("前方"),"Help ignores entry mode");
            f.Tick(false,true,true,false,.02f);Require(!f.Visible,"Unfocused guidance visible");
            f.Tick(false,true,true,true,.02f);Require(f.Visible,"Help preference lost through focus");
            var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>();v.gameObject.SetActive(true);
            var button=v.MapButton;var image=button.GetComponent<UnityEngine.UI.Image>();var before=image.color;f.Confirm(button);Require(image.color!=before,"No immediate confirmation flash");
            for(int i=0;i<10;i++)f.Tick(true,true,true,true,.02f);Require(image.color==before,"Confirmation flash did not restore selected/hover state");
            f.Notify("主卡已移到面前");Require(f.Visible&&f.Message.Contains("主卡"),"Action result feedback missing");
            foreach(var t in f.GetComponentsInChildren<TextMeshProUGUI>()){t.ForceMeshUpdate();Require(!t.isTextOverflowing,"Guidance overflow");foreach(char ch in t.GetParsedText())Require(char.IsWhiteSpace(ch)||t.font.HasCharacter(ch,true),"Missing guidance glyph");}
            v.gameObject.SetActive(false);
            Debug.Log("[AeroPulse Feedback016] PASS intro/help/loss/recovery/focus, entry-aware guidance, passive canvas, immediate confirmation and restore, action notices, Chinese text");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(f.gameObject);
            if(hadPreference)PlayerPrefs.SetInt(AeroInteractionFeedback.SoundPreferenceKey,stored);
            else PlayerPrefs.DeleteKey(AeroInteractionFeedback.SoundPreferenceKey);
            PlayerPrefs.Save();
        }
    }
}
