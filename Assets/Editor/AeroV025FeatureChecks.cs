using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class AeroV025FeatureChecks
{
    static readonly string[] DemoIds = { "zoom", "elevation", "fusion", "temple" };

    static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("Aero v0.25.0: " + detail);
    }

    public static void Run()
    {
        Require(Application.isPlaying, "Enter Play Mode first");
        var hud = UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>();
        var eye = Camera.main;
        var pose = new Pose(eye.transform.position, eye.transform.rotation);
        var driver = eye.GetComponent<TrackedPoseDriver>();
        bool driven = driver.enabled, hand = hud.HandEntry.enabled, direct = hud.DirectInputForChecks;
        var initialLayout = hud.Layout.CaptureLayout();
        var glass = hud.GlassOpacity;
        var glassMode = glass.Mode;
        float manual=glass.ManualTransparency;
        var keys=new AeroTempleBindings(hud);
        bool hadPreset = glass.ReadabilityPresetActive;
        int oldPreset = glass.ReadabilityPreset;
        bool skyVisible = hud.Sky.Visible;
        int startingStop = hud.Sky.Route.CurrentIndex;
        int entryMode = !hud.HandEntry.EnabledForEntry ? 2 : hud.HandEntry.ShortcutsEnabled ? 1 : 0;
        string temp = Path.Combine(Path.GetTempPath(), "aero-v025-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            driver.enabled = false;
            hud.HandEntry.enabled = false;
            hud.DirectInputForChecks = true;
            eye.transform.SetPositionAndRotation(new Vector3(0, 1.6f, 0), Quaternion.identity);
            TestMigration(hud, temp);
            TestSky(hud, eye);
            var initialCamera = hud.Layout.WidgetRoot("zoom").GetComponent<AeroTelephotoCamera>().ZoomCamera;
            Require(!initialCamera.enabled && initialCamera.targetTexture == null, "Hidden zoom allocated or rendered a frame");
            if (!hud.Sky.Route.LegacySigns) hud.Sky.Route.ToggleLegacy();
            ShowDemos(hud);
            TestZoom(hud, eye);
            hud.Temple.Reset();
            TestCards(hud, eye, Path.Combine(temp, "test-layout.json"));
            Debug.Log("[AeroPulse V025] PASS migration, passive heading, zoom isolation and safety, card states, near touch and ray input");
        }
        finally
        {
            if (hud.Layout.Editing) hud.Layout.EndEdit();
            eye.transform.SetPositionAndRotation(pose.position, pose.rotation);
            while (hud.Sky.Route.CurrentIndex != startingStop) hud.Sky.Route.Advance();
            hud.SetSkyVisible(skyVisible);
            for(int i=0;i<4;i++)hud.Temple.Assign(i,keys[i]);
            glass.SetManualTransparency(manual);
            glass.SetMode(glassMode);
            if(hadPreset)glass.SetReadabilityPreset(oldPreset);
            hud.SetHandEntryMode(entryMode);
            hud.Layout.ApplyLayout(initialLayout);
            hud.HandEntry.enabled = hand;
            hud.DirectInputForChecks = direct;
            driver.enabled = driven;
            Directory.Delete(temp, true);
        }
    }

    static void TestMigration(PinchHudExperiment hud, string directory)
    {
        string file = Path.Combine(directory, "profiles.json");
        string id = Guid.NewGuid().ToString("N");
        var state = hud.Layout.CaptureLayout();
        var oldPanels = state.panels.Where(p => !DemoIds.Contains(p.id)).ToArray();
        oldPanels[1].position = new Vector3(.25f, .19f, .85f);
        oldPanels[1].visible = oldPanels[1].placed = true;
        state.panels = oldPanels;
        var legacy = new AeroLayoutProfileCollection
        {
            schemaVersion = 1, activeId = id,
            profiles = new[] { new AeroLayoutProfile { id = id, name = "Legacy", layout = state } }
        };
        string json = JsonUtility.ToJson(legacy);
        File.WriteAllText(file, json);
        var store = new AeroLayoutProfileStore(file);
        Require(store.Load() && store.Data.schemaVersion == 2 && store.Data.activeId == id, "Legacy v1 migration failed");
        var upgraded = store.Find(id).layout;
        Require(upgraded.panels.Length == 10 && File.ReadAllText(file) == json, "Migrating a read rewrote existing data");
        foreach (string key in DemoIds)
        {
            var panel = upgraded.panels.Single(p => p.id == key);
            Require(!panel.visible && !panel.placed && panel.physicalScale > 0 && panel.userScale == 1, "Invalid default " + key);
        }
        Require(hud.Layout.ApplyLayout(upgraded), "Migrated layout does not apply");
        var restored = hud.Layout.CaptureLayout().panels.Single(p => p.id == "heart");
        Require(restored.visible && restored.placed && Vector3.Distance(restored.position, oldPanels[1].position) < .001f,
            "Migrating changed the previous heart placement");
        Require(store.Save() && File.ReadAllText(file + ".bak") == json && new AeroLayoutProfileStore(file).Load(),
            "Migration did not retain the last v1 file as backup");
    }

    static void TestSky(PinchHudExperiment hud, Camera eye)
    {
        var sky = hud.Sky;
        sky.Show();
        Require(sky.GetComponentsInChildren<Button>(true).Length == 0 &&
            sky.GetComponentsInChildren<Collider>(true).Length == 0 &&
            sky.GetComponentsInChildren<GraphicRaycaster>(true).Length == 0 &&
            sky.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget), "Sky layer intercepts interaction");
        while (sky.Route.CurrentIndex != 1) sky.Route.Advance();
        sky.Recall();
        eye.transform.rotation = Quaternion.Euler(0, 38, 0);
        sky.Tick(.02f);
        var heading = sky.HeadingLabel.text;
        Require(heading == "航向 038° NE · 距 CP3 1.4 km" && Mathf.Abs(sky.Heading) < .01f, "Heading changed the sky pose or lacks route data");
        eye.transform.rotation = Quaternion.Euler(0, 38.2f, 0);
        sky.Tick(.02f);
        Require(ReferenceEquals(heading, sky.HeadingLabel.text), "Sub-degree reading rebuilt the heading");
        eye.transform.rotation = Quaternion.identity;
        sky.Recall();
    }

    static void ShowDemos(PinchHudExperiment hud)
    {
        hud.Layout.BeginEdit(false);
        hud.Layout.OpenTools();
        hud.Widgets.DemoPageButton.onClick.Invoke();
        Require(hud.Widgets.Items.Count == 9 && hud.Widgets.ShowingDemos &&
            hud.Widgets.Items.Count(i => i.EntryButton.gameObject.activeInHierarchy) == 4, "Demo catalog pagination");
        hud.Widgets.BasicPageButton.onClick.Invoke();
        Require(hud.Widgets.Items.Count(i => i.EntryButton.gameObject.activeInHierarchy) == 5, "Basic catalog pagination");
        hud.Widgets.DemoPageButton.onClick.Invoke();
        foreach (string id in DemoIds) hud.Layout.AddWidget(id);
        hud.Layout.EndEdit();
        hud.CloseCardForChecks();
    }

    static void TestZoom(PinchHudExperiment hud, Camera eye)
    {
        var root = hud.Layout.WidgetRoot("zoom");
        var zoom = root.GetComponent<AeroTelephotoCamera>();
        var camera = zoom.ZoomCamera;
        int layer = LayerMask.NameToLayer(AeroTelephotoCamera.LandmarkLayer);
        var signs = UnityEngine.Object.FindObjectsByType<AeroTrailSign>(FindObjectsInactive.Exclude);
        Require(layer >= 8 && camera.cullingMask == 1 << layer &&
            (camera.cullingMask & (1 << hud.Follow.gameObject.layer)) == 0 &&
            eye.cullingMask == -1 && camera.stereoTargetEye == StereoTargetEyeMask.None &&
            camera.clearFlags == CameraClearFlags.Skybox, "Secondary camera is not isolated or mono");
        Require(signs.Length == 3 && signs.All(sign =>
        {
            float distance = Vector3.Distance(sign.transform.position, eye.transform.position);
            return distance >= 35 && distance <= 60 && sign.GetComponentsInChildren<Transform>().All(t => t.gameObject.layer == layer);
        }), "Invalid test sign distance or layer");
        var rounded = Resources.Load<Sprite>("JetStyle/RoundedRect");
        foreach (var sign in signs)
        {
            var face = sign.transform.Find("SignFace");
            var backing = face.Find("SignBacking").GetComponent<Image>();
            Require(sign.GetComponentsInChildren<MeshRenderer>(true).Length == 0 && !face.Find("SignStripe"),
                "Unexpected solid or stripe on " + sign.name);
            Require(face.GetComponent<Canvas>().worldCamera == eye && rounded && backing.sprite == rounded &&
                backing.type == Image.Type.Sliced && backing.GetComponent<AeroGlassSurface>(), "Invalid glass on " + sign.name);
        }
        Require(eye.transform.InverseTransformPoint(root.position).y > .2f &&
            eye.transform.InverseTransformPoint(root.position).x > .2f, "Zoom default placement blocks the footfall area");
        zoom.TickForChecks(.02f);
        Require(camera.enabled && camera.fieldOfView == 30 && camera.targetTexture.width >= 512 &&
            camera.targetTexture.height >= 320 &&
            Mathf.Abs((float)camera.targetTexture.width / camera.targetTexture.height - camera.aspect) < .06f &&
            camera.targetTexture.antiAliasing == 1, "Live camera settings");
        Poke(hud, Button(root, "ZoomFour"));
        Require(camera.fieldOfView == 15, "Direct touch did not switch to 4×");
        camera.Render();
        Require(Button(root, "ZoomFreeze").interactable, "Live camera did not produce a frame");
        Poke(hud, Button(root, "ZoomFreeze"));
        Require(zoom.Frozen && !camera.enabled && Label(root, "ZoomStatus").text.StartsWith("FROZEN · "), "Freeze did not stop the camera");
        eye.transform.rotation = Quaternion.Euler(0, 36, 0);
        zoom.TickForChecks(.3f);
        Require(zoom.Frozen, "Freeze ended before the turn threshold duration");
        eye.transform.rotation = Quaternion.Euler(0, 34, 0);
        zoom.TickForChecks(.02f);
        eye.transform.rotation = Quaternion.Euler(0, 36, 0);
        zoom.TickForChecks(.2f);
        Require(zoom.Frozen, "Separated head turns accumulated");
        zoom.TickForChecks(.21f);
        Require(!zoom.Frozen && camera.enabled, "Sustained turn did not restore live view");
        eye.transform.rotation = Quaternion.identity;
        hud.Layout.SetPaused(true);
        Require(!camera.enabled, "Hidden canvas left the zoom camera running");
        hud.Layout.SetPaused(false);
        zoom.TickForChecks(.02f);
        Require(camera.enabled, "Zoom did not resume with the visible canvas");
        hud.Widgets.SetItemVisible("zoom", false);
        Require(!camera.enabled, "Hidden card left the zoom camera running");
    }

    static void TestCards(PinchHudExperiment hud, Camera eye, string file)
    {
        var elevation = hud.Layout.WidgetRoot("elevation");
        var map = hud.Follow.GetComponent<AeroHudView>().MapView;
        Poke(hud, Button(elevation, "ElevationAdvance"));
        Require(hud.Sky.Route.CurrentIndex == 2 && map.CurrentLabel.text == "LOOKOUT" &&
            hud.Sky.HeadingLabel.text.Contains("CP4") && Label(elevation, "ElevationNext").text.Contains("CP4 补给泉"),
            "Elevation did not advance the shared route");

        var fusion = hud.Layout.WidgetRoot("fusion");
        var climb = Button(fusion, "FusionClimb");
        var origin = eye.transform.position;
        Physics.SyncTransforms();
        Require(hud.Layout.Raycast(new Ray(origin, (climb.transform.position - origin).normalized), 2, out var hit) &&
            hit.collider.gameObject == climb.gameObject, "Fusion control is not ray reachable");
        hud.ActivateButton(climb);
        Require(fusion.Find("FusionSignalBars").gameObject.activeInHierarchy && Label(fusion, "FusionPulse").text.Contains("142") &&
            Label(fusion, "FusionStatus").text == "已滤除摆臂噪声", "Climb mode did not show correction");
        Poke(hud, Button(fusion, "FusionCruise"));
        Require(Label(fusion, "FusionStatus").text == "STA+PPG 一致", "Cruise mode did not restore agreement");

        using (hud.Profiles.UseStoreForChecks(file))
        {
            Require(hud.Profiles.Store.TryAdd("Before", hud.Layout.CaptureLayout(), out _), hud.Profiles.Store.LastError);
            string saved = File.ReadAllText(file);
            var temple = hud.Layout.WidgetRoot("temple");
            var sky = hud.Sky.transform.rotation;
            Poke(hud, Button(temple, "TempleGesture0"));
            Require(hud.IsCardOpen&&hud.Sky.Visible,"Single tap did not open the HUD");
            Poke(hud, Button(temple, "TempleGesture0"));
            Require(!hud.IsCardOpen&&hud.Sky.Visible&&hud.Sky.transform.rotation==sky&&
                elevation.gameObject.activeSelf&&fusion.gameObject.activeSelf,"Toggle affected independent surfaces");
            Poke(hud, Button(temple, "TempleGesture1"));
            Require(!hud.Sky.Visible&&!hud.IsCardOpen,"Double tap must toggle sky independently");
            Poke(hud, Button(temple, "TempleGesture1"));
            hud.GlassOpacity.SetReadabilityPreset(1);
            var slide=temple.GetComponentInChildren<AeroValueSlider>();
            Require(slide.BeginInteraction("check"),"Temple slider unavailable");
            slide.SetFromWorldPoint(slide.Button.transform.position);
            Require(Mathf.Abs(hud.GlassOpacity.EffectiveTransparency-.325f)<.01f&&hud.GlassOpacity.ReadabilityPresetActive,"Slider did not preview before release");
            slide.EndInteraction("check");
            Require(!hud.GlassOpacity.ReadabilityPresetActive,"Slide did not commit manual opacity");
            Require(Mathf.Abs(hud.GlassOpacity.EffectiveTransparency-.325f)<.01f,"Temple transparency failed");
            hud.Temple.Assign(0,AeroTempleBindings.Action.Sky);
            Poke(hud,Button(temple,"TempleGesture0"));
            Require(!hud.Sky.Visible&&!hud.IsCardOpen,"Assigned action did not replace main toggle");
            hud.Temple.Assign(0,AeroTempleBindings.Action.Off);
            Poke(hud,Button(temple,"TempleGesture0"));
            Require(!hud.Sky.Visible&&!hud.IsCardOpen,"Disabled gesture still executed");
            hud.Temple.Reset();
            hud.ShowSkyMap();
            hud.Feedback.Tick(true,true,true,true,.25f);
            var pose=new Pose(temple.position,temple.rotation);
            temple.SetPositionAndRotation(eye.transform.position+eye.transform.forward*.56f,eye.transform.rotation);
            AeroJourneyCapture.Save("Logs/Preview/settings-Temple.png");
            temple.SetPositionAndRotation(pose.position,pose.rotation);
            Physics.SyncTransforms();
            Poke(hud,Button(temple,"TempleGesture3"));
            Require(hud.IsCardOpen&&Mathf.Abs(hud.GlassOpacity.EffectiveTransparency-.325f)<.01f&&
                File.ReadAllText(file)==saved,"Recall changed opacity or saved layout");
            foreach(PinchHudExperiment.ResetScope scope in Enum.GetValues(typeof(PinchHudExperiment.ResetScope)))
            {
                hud.ResetSettings(scope);
                Require(File.ReadAllText(file)==saved,"Reset rewrote stored profile: "+scope);
            }
        }

        foreach (var root in DemoIds.Select(hud.Layout.WidgetRoot).Append(hud.HandEntry.ShortcutRoot).Append(hud.Sky.transform))
            foreach (var label in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                CheckFont(label);
        foreach (var sign in UnityEngine.Object.FindObjectsByType<AeroTrailSign>(FindObjectsInactive.Exclude))
            CheckFont(Label(sign.transform, "SignFace/SignCaption"));
    }

    static void CheckFont(TextMeshProUGUI label)
    {
        foreach (char glyph in label.text)
            if (glyph >= '\u3400' && glyph <= '\u9fff' || glyph == '×' || glyph == '°' || glyph == '（' || glyph == '）')
                Require(AeroUiFonts.Interface.HasCharacter(glyph), "Static font lacks " + glyph + " in " + label.name);
    }

    static TextMeshProUGUI Label(Transform root, string name) => root.Find(name).GetComponent<TextMeshProUGUI>();
    static Button Button(Transform root, string name) => root.Find(name).GetComponent<Button>();

    static void Poke(PinchHudExperiment hud, Button button)
    {
        var rect = (RectTransform)button.transform;
        var center = rect.TransformPoint(rect.rect.center);
        Require(button.GetComponent<BoxCollider>().enabled, "Disabled direct-touch collider: " + button.name);
        hud.DirectTouch.Sample(false, default, false, default, .02f);
        hud.DirectTouch.Sample(false, default, true, center - rect.forward * .045f, .02f);
        hud.DirectTouch.Sample(false, default, true, center + rect.forward * .005f, .02f);
        Require(hud.DirectTouch.PressedButtonThisSample == button, "Direct touch missed " + button.name);
        hud.DirectTouch.Sample(false, default, false, default, .02f);
    }

    internal static void Capture()
    {
        var hud = UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>();
        var eye = Camera.main;
        eye.GetComponent<TrackedPoseDriver>().enabled = false;
        eye.transform.SetPositionAndRotation(new Vector3(0, 1.6f, 0), Quaternion.identity);
        hud.Feedback.gameObject.SetActive(false);
        hud.Sky.Recall();
        hud.Sky.Route.Advance();
        ShowDemos(hud);
        var zoom = hud.Layout.WidgetRoot("zoom").GetComponent<AeroTelephotoCamera>();
        eye.fieldOfView = 66;
        eye.transform.rotation = Quaternion.Euler(-10, 0, 0);
        zoom.TickForChecks(.02f);
        zoom.ZoomCamera.Render();
        Save("outdoor-overview");
        foreach (string id in DemoIds)
        {
            var root = hud.Layout.WidgetRoot(id);
            eye.transform.rotation = Quaternion.identity;
            if (id == "elevation")
            {
                hud.Sky.Show();
                eye.transform.rotation = Quaternion.Euler(-21, 0, 0);
                eye.fieldOfView = 54;
            }
            else
            {
                hud.Sky.Hide();
                eye.fieldOfView = 43;
            }
            foreach (string other in DemoIds) hud.Widgets.SetItemVisible(other, id == other);
            float y = id == "zoom" ? .145f : id == "elevation" ? -.075f : -.126f;
            float z = id == "elevation" ? .56f : .68f;
            root.SetPositionAndRotation(eye.transform.TransformPoint(new Vector3(0, y, z)), eye.transform.rotation);
            if (id == "zoom")
            {
                Button(root, "ZoomFour").onClick.Invoke();
                zoom.TickForChecks(.02f);
                zoom.ZoomCamera.Render();
                Button(root, "ZoomFreeze").onClick.Invoke();
            }
            Save(id);
            if (id == "fusion")
            {
                Button(root, "FusionClimb").onClick.Invoke();
                Save("fusion-climb");
            }
        }
        hud.Widgets.ResetWidgets();
        eye.fieldOfView = 61;
        eye.transform.rotation = Quaternion.Euler(0, 40, 0);
        hud.Layout.BeginEdit(false);
        hud.Layout.OpenTools();
        hud.Widgets.SetDemoPage(true);
        Save("catalog");
        hud.Layout.EndEdit();
        hud.OpenFromHand();
        hud.Recenter();
        var view = hud.Follow.GetComponent<AeroHudView>();
        view.ShowMap(false);
        if (!view.IsSettingsOpen) view.ToggleSettings();
        view.SettingsView.SelectTab(AeroHudSettingsView.SettingsTab.Input);
        view.SettingsView.EntryOptions[0].onClick.Invoke();
        view.transform.SetPositionAndRotation(eye.transform.TransformPoint(new Vector3(0, 0, .62f)), eye.transform.rotation);
        view.transform.localScale = Vector3.one * .00075f;
        view.GetComponent<CanvasGroup>().alpha = 1;
        Require(hud.IsCardVisible && view.IsSettingsOpen, "Interaction settings did not open for capture");
        var card = (RectTransform)view.transform;
        var corners = new Vector3[4];
        foreach (var button in view.SettingsView.EntryOptions)
        {
            ((RectTransform)button.transform).GetWorldCorners(corners);
            Require(corners.All(p => Mathf.Abs(card.InverseTransformPoint(p).x) <= card.rect.width / 2 - 32),
                "Entry option escapes the settings margin: " + button.name);
            var text = button.GetComponentInChildren<TextMeshProUGUI>();
            Require(text.GetPreferredValues().x <= text.rectTransform.rect.width,
                "Entry option caption exceeds its button: " + button.name + " (" + text.GetPreferredValues().x + "/" + text.rectTransform.rect.width + ")");
        }
        Save("interaction-settings");
    }

    static void Save(string name) => AeroJourneyCapture.Save(Path.Combine("Docs", "11_Releases", "0.25.0-" + name + ".png"));
}

[InitializeOnLoad]
public static class AeroV025PlayModeRun
{
    const string ActiveKey = "AeroV025PlayModeRun.Active";
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    static readonly Action[] Checks =
    {
        AeroFinalChecks.Cold, AeroHandRayChecks.Run, AeroHandBackChecks.Run, AeroSkyChecks.Run,
        AeroEditMode024Checks.Run, AeroGlassOpacity026Checks.Run, AeroCatalog023Checks.Run,
        AeroFinalChecks.RepeatedJourney, AeroProfileStore021Checks.Run, AeroLayoutPersistence021Checks.Run,
        AeroWidgets020Checks.Run, AeroShortcutChecks.Run, AeroSettingsChecks.Run, AeroTouchChecks.Run,
        AeroV025FeatureChecks.Run, AeroV0251Checks.Run, AeroLocalizationChecks.Run
    };
    static int index, failures, readyFrame;
    static string savedLanguage;
    static double started;

    static AeroV025PlayModeRun()
    {
        if (SessionState.GetBool(ActiveKey, false)) EditorApplication.update += Tick;
    }

    public static void Run()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Run from Edit Mode");
        EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool(ActiveKey, true);
        savedLanguage = PlayerPrefs.GetString(AeroLoc.PrefsKey, "zh");
        AeroHudView.InstantPageSlideForChecks = true;
        index = failures = readyFrame = 0;
        started = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        if (!SessionState.GetBool(ActiveKey, false)) return;
        if (started == 0) started = EditorApplication.timeSinceStartup;
        if (EditorApplication.timeSinceStartup - started > 90)
        {
            Debug.LogError("[AeroPulse V025] Play Mode run timed out");
            Finish(1);
            return;
        }
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
        var hud = UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>();
        if (hud == null || hud.Widgets == null) return;
        hud.DirectInputForChecks = true;
        AeroHudView.InstantPageSlideForChecks = true;
        if (Time.frameCount < readyFrame) return;
        if (index == 0) AeroLoc.SetLanguage(AeroLanguage.Chinese);
        var check = Checks[index++];
        string name = check.Method.DeclaringType.Name + "." + check.Method.Name;
        try
        {
            check();
            Debug.Log("[AeroPulse V025 RUN] PASS " + name);
        }
        catch (Exception e)
        {
            failures++;
            Debug.LogError("[AeroPulse V025 RUN] FAIL " + name + "\n" + e);
        }
        if (index == Checks.Length) Finish(failures == 0 ? 0 : 1);
        else
        {
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            readyFrame = Time.frameCount + 3;
        }
    }

    static void Finish(int exitCode)
    {
        SessionState.SetBool(ActiveKey, false);
        AeroHudView.InstantPageSlideForChecks = false;
        AeroLoc.SetLanguage(savedLanguage == "en" ? AeroLanguage.English : AeroLanguage.Chinese);
        EditorApplication.update -= Tick;
        EditorApplication.isPlaying = false;
        if (Application.isBatchMode) EditorApplication.Exit(exitCode);
    }
}
