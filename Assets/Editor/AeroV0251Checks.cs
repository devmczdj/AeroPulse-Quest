using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

public static class AeroV0251Checks
{
    static readonly string[] MixedCards = { "heart", "distance", "zoom", "temple" };

    static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("Aero v0.25.1: " + detail);
    }

    public static void Run()
    {
        Require(Application.isPlaying, "Enter Play Mode first");
        var hud = UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>();
        var camera = Camera.main;
        var eye = camera.transform;
        var driver = camera.GetComponent<TrackedPoseDriver>();
        driver.enabled = false;
        hud.HandEntry.enabled = false;
        hud.DirectInputForChecks = true;
        hud.SendMessage("OnApplicationFocus", true);
        eye.SetPositionAndRotation(new Vector3(0, 1.6f, 0), Quaternion.identity);
        camera.aspect = 1.6f;
        camera.fieldOfView = 60;
        hud.Sky.Hide();

        var route = hud.Sky.Route;
        var signs = UnityEngine.Object.FindObjectsByType<AeroTrailSign>(FindObjectsInactive.Exclude);
        int Visible() => System.Array.FindAll(signs, s => s.GetComponentInChildren<Canvas>().enabled).Length;
        var nextSign = signs.Single(s => s.name == "Trail Junction");
        var caption = nextSign.GetComponentInChildren<TMPro.TextMeshProUGUI>();
        var guide = hud.ToolsEntry.Lab;
        Require(Visible()==1 && !route.Destination.HasValue && route.GuidancePoint==route.StopAt(1).Position &&
            caption.text.Contains("CP2") && caption.text.Contains("1.8km"), "Missing next leg on cold start");
        eye.rotation=Quaternion.Euler(0,-90,0);
        guide.UpdateGuide();
        Require(guide.Guide.gameObject.activeSelf,"No next leg bearing");
        eye.rotation=Quaternion.LookRotation(nextSign.transform.position-eye.position);
        guide.UpdateGuide();
        Require(!guide.Guide.gameObject.activeSelf,"Next leg bearing obscures sign");
        Save("next-leg");
        eye.rotation=Quaternion.identity;
        for (int i = 0; i < route.Count; ++i)
            Require(route.Elevation(route.StopAt(i).Position) == route.StopAt(i).ElevationMeters, "Stop elevation");
        var point = route.Current.Position + Vector2.up * 100;
        Require(Mathf.Approximately(route.DistanceKm(point), .8f) && route.Elevation(point) > 1420 &&
            route.Elevation(point) < 2080, "Simulated terrain");
        route.SetDestination(point);
        Require(Visible() == 1 && route.GuidancePoint==point && caption.text.Contains("0.80km") && hud.Sky.DestinationMarker.gameObject.activeSelf, "Destination count");
        Save("destination");
        route.SetDestination(null);
        Require(Visible() == 1 && caption.text.Contains("CP2") && !hud.Sky.DestinationMarker.gameObject.activeSelf, "Destination not cleared");
        var palm = eye.position + Vector3.forward * .45f;
        var pose = Quaternion.Euler(90,0,0);
        hud.HandEntry.Sample(true,palm,pose,false,default,.1f);
        var map = hud.HandEntry.PalmMap;
        Require(!map.isActiveAndEnabled,"Palm threshold");
        hud.HandEntry.Sample(true,palm,pose,false,default,.11f);
        Require(map.isActiveAndEnabled && !hud.HandEntry.Visible,"Palm/back conflict");
        Physics.SyncTransforms();
        var clearBtn = map.transform.Find("ClearPoint").GetComponent<Button>();
        Require(!clearBtn.interactable, "Clear point should be disabled without destination");
        Require(map.PickedLabel.text.Contains("1.8km") && map.PickedLabel.text.Contains("1665m"),"No palm leg estimate");
        Save("palm-next");
        var spot = map.Board.TransformPoint(route.StopAt(2).Position);
        hud.DirectTouch.Sample(false,default,true,spot-Vector3.forward*.035f,.02f);
        hud.DirectTouch.Sample(false,default,true,spot+Vector3.forward*.002f,.02f);
        Require(route.Destination == route.StopAt(2).Position, "Palm touch");
        Require(clearBtn.interactable && map.PickedLabel != null &&
            map.PickedLabel.text.Contains("km") && map.PickedLabel.text.Contains("m"),
            "Compact palm map did not show distance and elevation");
        AeroJourneyCapture.Save("Logs/Preview/0.26-1b-palm.png");
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-5-palm-map.png");
        hud.ActivateButton(clearBtn);
        Require(!route.Destination.HasValue && Visible()==1 && !clearBtn.interactable,"Clear point");
        hud.HandEntry.Sample(false,palm,pose,false,default,.01f);
        hud.DirectTouch.Sample(false,default,false,default,.02f);
        Require(!map.isActiveAndEnabled,"Tracking lost");
        route.Advance();
        Require(caption.text.Contains("CP3") && route.GuidancePoint==route.StopAt(2).Position,"Next leg did not advance");
        for(int i=2;i<route.Count;i++)route.Advance();
        guide.UpdateGuide();
        Require(Visible()==0 && !guide.Guide.gameObject.activeSelf && !route.GuidancePoint.HasValue,"Guide after finish");
        route.Advance();
        Require(Visible()==1 && caption.text.Contains("CP2"),"Restart failed");
        route.ToggleLegacy();
        Require(!route.GuidancePoint.HasValue && Visible() == 3, "Legacy sign count");
        Save("landmarks");
        hud.OpenFromHand();
        var main = (RectTransform)hud.Follow.transform;
        CheckPlacement(hud, camera, MixedCards, main);
        hud.Layout.EndEdit();
        hud.CloseCardForChecks();
        hud.Feedback.gameObject.SetActive(false);
        var zoomRoot = hud.Layout.WidgetRoot("zoom");
        var zoom = zoomRoot.GetComponent<AeroTelephotoCamera>();
        var junction = GameObject.Find("Trail Junction").transform;
        eye.rotation = Quaternion.LookRotation(junction.position - eye.position);
        hud.Layout.PrepareFrame();
        zoom.TickForChecks(.02f);
        zoom.ZoomCamera.Render();
        Save("mixed-default");

        eye.rotation = Quaternion.identity;
        hud.Layout.PrepareFrame();
        CheckRay(hud, camera, zoomRoot);
        var four = CheckZoom(hud, camera, zoomRoot, zoom);
        var sign = GameObject.Find("Elevation Marker").transform;
        var savedZoomPos = zoomRoot.position;
        var savedZoomRot = zoomRoot.rotation;
        var signDir = (sign.position - eye.position).normalized;
        zoomRoot.SetPositionAndRotation(eye.position + signDir * .85f, Quaternion.LookRotation(signDir, Vector3.up));
        eye.rotation = Quaternion.LookRotation(signDir, Vector3.up);
        hud.Layout.PrepareFrame();
        var freeze = zoomRoot.Find("ZoomFreeze").GetComponent<Button>();
        var lockBtn = zoomRoot.Find("AimLock").GetComponent<Button>();
        Require(Mathf.Abs(((RectTransform)freeze.transform).anchoredPosition.y -
            ((RectTransform)lockBtn.transform).anchoredPosition.y) < 2f,
            "ZoomFreeze is not aligned with AimLock in the top header");
        freeze.onClick.Invoke();
        zoom.TickForChecks(.02f);
        zoom.ZoomCamera.Render();
        Require(zoom.ZoomCamera.targetTexture.width >= 900, "Dynamic telephoto RT width below 900");
        Save("zoom-live");
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-5-zoom-card.png");
        hud.Feedback.gameObject.SetActive(true);
        hud.Feedback.UpdateTooltip(freeze, .2f);
        hud.Feedback.UpdateTooltip(freeze, .2f);
        Require(!hud.Feedback.TooltipVisible, "Tooltip appeared before dwell delay");
        hud.Feedback.UpdateTooltip(freeze, .2f);
        hud.Feedback.UpdateTooltip(freeze, .2f);
        Require(hud.Feedback.TooltipVisible && hud.Feedback.TooltipText == "定格",
            "Icon hover tooltip did not show expected Chinese label");
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-7-zoom-tooltip.png");
        hud.Feedback.UpdateTooltip(null, .02f);
        Require(!hud.Feedback.TooltipVisible, "Tooltip did not hide on leave");
        hud.Feedback.gameObject.SetActive(false);
        freeze.onClick.Invoke();
        Require(zoom.Frozen, "Could not freeze an aimed landmark for capture");
        Save("zoom-frozen");
        zoomRoot.SetPositionAndRotation(savedZoomPos, savedZoomRot);
        var tools=hud.ToolsEntry;
        tools.SetPaused(false);
        var a=new Ray(eye.position,eye.forward-eye.right*.14f-eye.up*.09f);
        var b=new Ray(eye.position,eye.forward+eye.right*.16f+eye.up*.1f);
        tools.BeginBox();
        tools.StepBox(true,false,a);
        tools.StepBox(true,true,a);
        tools.StepBox(false,false,a);
        Require(!tools.Selecting && zoom.Frozen,"Lost tracking changed the zoom");
        tools.BeginBox();
        tools.StepBox(true,false,a);
        tools.StepBox(true,true,a);
        tools.StepBox(true,false,a);
        Require(!tools.Selecting && zoom.Frozen,"Tiny selection committed");
        tools.BeginBox();
        tools.StepBox(true,false,a);
        tools.StepBox(true,true,a);
        tools.StepBox(true,true,b);
        AeroJourneyCapture.Save("Logs/Preview/0.26-2b-box.png");
        using var scope=hud.Profiles.UseStoreForChecks(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json"));
        tools.StepBox(true,false,b);
        zoom.TickForChecks(.02f);
        Require(!tools.Selecting && zoom.Locked && !zoom.Frozen && zoom.Magnification>3,"Selection did not commit");
        Require(Quaternion.Angle(zoom.transform.rotation, HudSoftFollow.ComputeFacing(zoom.transform.position, eye.position, eye.rotation)) < .5f && Mathf.Abs(zoom.transform.right.y) < .01f, "Box-selected zoom card does not face eye center");
        zoom.ZoomCamera.Render();
        CheckOverlap(hud,zoom,eye);
        CheckDaily(hud,zoom,eye);
        hud.Layout.OpenSelection(eye.forward,new Vector2(380,200),3);
        zoom.TickForChecks(.02f);
        if(Visible()==0)route.ToggleLegacy();
        var lab=tools.Lab;
        lab.Toggle();
        Require(Quaternion.Angle(lab.Panel.localRotation, HudSoftFollow.ComputeFacing(lab.Panel.localPosition, Vector3.zero, Quaternion.identity)) < .5f && Quaternion.Angle(lab.CollapsedPill.localRotation, HudSoftFollow.ComputeFacing(lab.CollapsedPill.localPosition, Vector3.zero, Quaternion.identity)) < .5f, "Spatial lab panels do not face eye center");
        var labRay=GameObject.Find("RightHandRay").GetComponent<LineRenderer>();
        var labHeader=lab.Panel.TransformPoint(new Vector3(-150f,92f,0f));
        Physics.SyncTransforms();
        AeroHandRayChecks.Frame(MetaAimHand.right,eye.position,Quaternion.LookRotation(labHeader-eye.position),false,eye.parent);
        hud.ProcessInput();
        Require(labRay.enabled && Vector3.Distance(labRay.GetPosition(1),labHeader)<.05f,
            "LabControls backdrop did not stop hand ray");
        AeroHandRayChecks.Set(MetaAimHand.right,false,false,Vector3.zero,Quaternion.identity);
        foreach(var label in lab.Panel.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true)
            .Append(lab.Tool.GetComponentInChildren<TMPro.TextMeshProUGUI>(true)))
        {
            label.ForceMeshUpdate();
            Require(!label.isTextOverflowing,"Spatial lab text overflows: "+label.name);
        }
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-5-lab-controls.png");
        float original=camera.fieldOfView;
        lab.ShowSingleEyeControls(true);
        lab.SetEyepiece(false);
        foreach(int side in new[]{0,1})
        {
            lab.Field.SetValueWithoutNotify(side==0?30:180);
            lab.Choose(side);
            Require(eye.Find("MonoLens").localPosition.z>=25f,"Mono lens blocks near hands or UI");
            if(side==0) Require(lab.TeleCamera!=null && lab.TeleCamera.enabled,"Live telephoto inactive at 30 deg");
            else Require(lab.TeleCamera==null || !lab.TeleCamera.enabled,"Live telephoto remained active at 180 deg");
            lab.Preview(side);
            AeroJourneyCapture.Save($"Logs/Preview/0.26-3a-eye{side}.png");
            AeroJourneyCapture.Save($"Docs/11_Releases/0.26-3a-eye{side}.png");
            lab.Preview(1-side);
            AeroJourneyCapture.Save($"Logs/Preview/opposite{side}.png");
            Require(lab.Selected==side && camera.fieldOfView==original,"Main projection changed");
        }
        zoomRoot.gameObject.SetActive(false);
        lab.SetEyepiece(true);
        lab.Field.SetValueWithoutNotify(40);
        lab.Choose(0);
        Require(lab.EyepieceMode && lab.TeleCamera!=null && lab.TeleCamera.enabled,"Monocular eyepiece inactive");
        lab.Preview(0);
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-3a-monocular-eyepiece.png");
        lab.Choose(1);
        Require(lab.Selected==1 && (lab.TeleCamera==null || !lab.TeleCamera.enabled) &&
            lab.TeleCameraRight!=null && lab.TeleCameraRight.enabled, "Right monocular eyepiece inactive");
        lab.ShowSingleEyeControls(false);
        Require(lab.Selected==-1,"Disabling monocular lab kept a single eye active");
        lab.Choose(2);
        Require(lab.Selected==2 && lab.TeleCamera!=null && lab.TeleCamera.enabled &&
            lab.TeleCameraRight!=null && lab.TeleCameraRight.enabled,"Binocular eyepiece inactive");
        Require(lab.TeleCamera.transform.localPosition.x < -.02f &&
            lab.TeleCameraRight.transform.localPosition.x > .02f,"Missing opposite IPD eye offsets");
        var prevEyeRot=eye.rotation;
        eye.rotation=Quaternion.LookRotation(GameObject.Find("Elevation Marker").transform.position-eye.position);
        lab.Preview(0);
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-3a-binocular-eyepiece.png");
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-6-bino-left.png");
        lab.Preview(1);
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-6-bino-right.png");
        Require(StereoDisparity(lab.TeleCamera.targetTexture,lab.TeleCameraRight.targetTexture)>0,
            "Binocular left and right eyes rendered identical frames");
        eye.rotation=prevEyeRot;
        zoomRoot.gameObject.SetActive(true);
        hud.Layout.OpenSelection(eye.forward,new Vector2(380,200),3);
        zoom.TickForChecks(.02f);
        Require(lab.Field.BeginInteraction("test"),"Field slider capture");
        lab.Field.SetFromWorldPoint(lab.Field.transform.position);
        lab.Field.EndInteraction("test");
        Require(lab.Selected==2,"Field interaction cleared binocular selection");
        lab.CollapseButton.onClick.Invoke();
        Require(lab.CollapsedPill.gameObject.activeSelf && !lab.Panel.gameObject.activeSelf && lab.Selected==2,
            "Lab collapse did not keep eyepiece active");
        lab.ExpandButton.onClick.Invoke();
        Require(lab.Panel.gameObject.activeSelf && !lab.CollapsedPill.gameObject.activeSelf,
            "Lab expand did not restore controls");
        lab.Hide();
        Require(!eye.Find("MonoLens").gameObject.activeSelf && !lab.AnyTeleCameraEnabled,"Lab hide kept lens active");
        CheckRightDock(hud, tools, eye);
        foreach(var id in new[]{"heart","distance","temple"})hud.Widgets.SetItemVisible(id,false);
        zoomRoot.position=eye.position+eye.forward*1.5f;
        hud.Layout.UpdateWidgetOcclusion();
        Require(!zoom.ZoomSlider.gameObject.activeSelf,"Far detail");
        zoomRoot.position=eye.position+eye.forward*.62f;
        hud.Layout.UpdateWidgetOcclusion();
        Require(zoom.ZoomSlider.gameObject.activeSelf,"Near detail");
        Physics.SyncTransforms();
        var aimControl=zoomRoot.Find("AimLock");
        hud.DirectTouch.Sample(false,default,true,aimControl.position-aimControl.forward*.018f,.04f);
        Require(aimControl.Find("NearGlow") && aimControl.Find("NearGlow").localPosition.z<0,"Near feedback");
        zoom.TickForChecks(.02f);
        zoom.ZoomCamera.Render();
        AeroJourneyCapture.Save("Logs/Preview/0.26-3b-detail.png");
        Require(!eye.Find("MonoLens").gameObject.activeSelf,"Lens remained enabled");
        eye.rotation=Quaternion.identity;
        route.SetDestination(route.StopAt(4).Position);
        lab.UpdateGuide();
        Require(lab.Guide.gameObject.activeSelf,"Missing edge guide");
        AeroJourneyCapture.Save("Logs/Preview/0.26-3b-bearing.png");
        eye.rotation=Quaternion.LookRotation(GameObject.Find("Trail Junction").transform.position-eye.position);
        lab.UpdateGuide();
        Require(!lab.Guide.gameObject.activeSelf,"Guide obscures target");
        eye.rotation=Quaternion.identity;
        Require(lab.Panel.Find("SkyFade")==null && lab.Panel.Find("Motion")==null,"Removed lab toggles still present");
        Require(hud.Feedback.GetComponentInChildren<AudioSource>().spatialBlend==1,"Spatial sound");
        Debug.Log($"[AeroPulse V0251] PASS default layouts, aim rays and fresh-frame gate; 4× projected ratio {four:F2}");
    }

    static void CheckPlacement(PinchHudExperiment hud, Camera eye, string[] keys, RectTransform main)
    {
        foreach (var order in new[] { keys.Reverse().ToArray(), keys })
        {
            hud.Layout.ResetAll();
            hud.Layout.BeginEdit(false);
            var previous = new[] { (Rect: main, Pose: main.position) }.ToList();
            foreach (var key in order)
            {
                hud.Layout.AddWidget(key);
                var widget = (RectTransform)hud.Layout.WidgetRoot(key);
                Require(widget.gameObject.activeSelf, "Could not place " + key);
                Rect bounds = Bounds(eye, widget);
                Require(bounds.xMin >= .02f && bounds.xMax <= .98f &&
                    bounds.yMin >= .04f && bounds.yMax <= .98f, "Default placement outside the safe area: " + key);
                foreach (var item in previous)
                {
                    Require(item.Rect.position == item.Pose, "Adding " + key + " moved " + item.Rect.name);
                    Require(!bounds.Overlaps(Bounds(eye, item.Rect)), key + " overlaps " + item.Rect.name);
                }
                previous.Add((widget, widget.position));
            }

            var zoom = Bounds(eye, (RectTransform)hud.Layout.WidgetRoot("zoom"));
            Require(zoom.xMin >= .51f && zoom.yMin >= .53f, "Zoom occupies the footfall area");
            if (order != keys)
            {
                var heart = hud.Layout.WidgetRoot("heart");
                hud.Layout.CloseWidget("heart");
                hud.Layout.RecallWidget("heart");
                var recalled = Bounds(eye, (RectTransform)heart);
                Require(previous.Where(p => p.Rect != heart).All(p => !recalled.Overlaps(Bounds(eye, p.Rect))),
                    "Recall collided with another visible component");
            }
            hud.Layout.EndEdit();
        }
    }

    static Rect Bounds(Camera eye, RectTransform rect)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        var projected = corners.Select(p => eye.WorldToViewportPoint(p)).ToArray();
        return Rect.MinMaxRect(projected.Min(p => p.x), projected.Min(p => p.y),
            projected.Max(p => p.x), projected.Max(p => p.y));
    }

    static void CheckRay(PinchHudExperiment hud, Camera eye, Transform zoom)
    {
        var button = zoom.Find("ZoomFour").GetComponent<Button>();
        Vector3 origin = eye.transform.position;
        Quaternion aim = Quaternion.LookRotation(button.transform.position - origin);
        if (MetaAimHand.right == null) MetaAimHand.right = MetaAimHand.CreateHand(InputDeviceCharacteristics.Right);
        var hand = MetaAimHand.right;
        var line = GameObject.Find("RightHandRay").GetComponent<LineRenderer>();
        var camera = zoom.GetComponent<AeroTelephotoCamera>().ZoomCamera;

        Require(!hud.IsCardOpen && !hud.Compact.FallbackVisible && hud.Layout.HasVisibleInteractiveWidgets, "HUD did not start hidden");
        AeroHandRayChecks.Frame(hand, origin, aim, false, eye.transform.parent);
        hud.ProcessInput();
        Require(line.enabled && Vector3.Distance(line.GetPosition(1), button.transform.position) < .04f,
            "Hand ray is hidden or does not stop at the demo button");
        AeroHandRayChecks.Frame(hand, origin, aim, true, eye.transform.parent);
        hud.ProcessInput();
        Require(camera.fieldOfView == 15 && !hud.IsCardOpen, "Visible hand ray did not operate the zoom card");

        AeroHandRayChecks.Set(hand, false, false, Vector3.zero, Quaternion.identity);
        var two = zoom.Find("ZoomTwo");
        aim = Quaternion.LookRotation(two.position - origin);
        var space = eye.transform.parent;
        var localOrigin = space.InverseTransformPoint(origin);
        var localAim = Quaternion.Inverse(space.rotation) * aim;
        bool pressed = false;
        hud.ControllerPoseForChecks = left => left ? null : (localOrigin, localAim, pressed);
        hud.ProcessInput();
        Require(line.enabled, "Controller ray stayed hidden");
        pressed = true;
        hud.ProcessInput();
        Require(camera.fieldOfView == 30 && !hud.IsCardOpen, "Controller ray did not operate the zoom card");
        hud.ControllerPoseForChecks = null;
        hud.Widgets.SetItemVisible("zoom", false);
        hud.Widgets.SetItemVisible("temple", false);
        AeroHandRayChecks.Frame(hand, origin, aim, false, space);
        hud.ProcessInput();
        Require(!line.enabled, "Read-only metric cards kept the ray visible");
        AeroHandRayChecks.Set(hand, false, false, Vector3.zero, Quaternion.identity);
        hud.Widgets.SetItemVisible("zoom", true);
    }

    static void CheckOverlap(PinchHudExperiment hud,AeroTelephotoCamera zoom,Transform eye)
    {
        var layout=hud.Layout;
        var main=hud.Follow.transform;
        var view=main.GetComponent<AeroHudView>();
        var target=view.MapButton.transform;
        var group=main.GetComponent<CanvasGroup>();
        float alpha=group.alpha;
        var pose=new Pose(main.position,main.rotation);
        bool open=main.gameObject.activeSelf,front=layout.ShortcutFront,input=layout.PreferShortcutInput;
        main.gameObject.SetActive(true);
        try
        {
            var ray=new Ray(eye.position,zoom.PanSurface.transform.position-eye.position);
            main.rotation=zoom.transform.rotation;
            main.position+=ray.GetPoint(.38f)-target.position;
            Physics.SyncTransforms();
            bool Hits(Transform root)=>layout.Raycast(ray,4,out var hit)&&hit.transform.IsChildOf(root);
            var canvas=zoom.GetComponent<Canvas>();
            layout.SetShortcutPriority(true,true);
            Require(canvas.sortingOrder>main.GetComponent<Canvas>().sortingOrder&&Hits(zoom.transform)&&
                layout.CoveredByTools(target,target.position)&&!layout.CoveredByTools(zoom.PanSurface.transform,zoom.PanSurface.transform.position),
                "Near HUD intercepted foreground shortcut");
            Require(!layout.CoveredByTools(target,target.position+eye.right),"Uncovered area blocked");
            group.alpha=1;
            AeroJourneyCapture.Save("Logs/Preview/shortcut-overlap.png");
            var touch=hud.DirectTouch;
            void Poke(Transform surface)
            {
                touch.Sample(false,default,true,surface.position-surface.forward*.035f,.02f);
                touch.Sample(false,default,true,surface.position+surface.forward*.002f,.02f);
            }
            touch.Sample(false,default,false,default,.02f);
            Require(view.MapButton.isActiveAndEnabled,"Main button unavailable during overlap test");
            Poke(target);
            Require(touch.PressedButtonThisSample==null&&!view.IsMapOpen,"Touch leaked into main HUD");
            Poke(zoom.PanSurface.transform);
            Require(zoom.Panning,"Finger failed to reach foreground viewfinder");
            touch.Sample(false,default,false,default,.02f);
            var lab=hud.ToolsEntry.Lab;
            lab.Expand();
            Require(lab.Panel.GetComponent<Canvas>().sortingOrder>canvas.sortingOrder,"Latest app not raised");
            lab.Choose(0);
            lab.Collapse();
            lab.Expand();
            lab.Hide();
            zoom.TickForChecks(.02f);
            zoom.ZoomCamera.Render();
            Require(zoom.CanPan&&canvas.sortingOrder>0&&Hits(zoom.transform),"Closed app still intercepts input");
            layout.SetShortcutPriority(true,false);
            Require(canvas.sortingOrder>0&&Hits(main)&&!layout.CoveredByTools(target,target.position),"Visual-only priority captured input");
            layout.SetShortcutPriority(false,true);
            Require(canvas.sortingOrder==0&&!layout.ShortcutInput&&Hits(main),"Ordinary depth not restored");
        }
        finally
        {
            layout.SetShortcutPriority(front,input);
            group.alpha=alpha;
            main.SetPositionAndRotation(pose.position,pose.rotation);
            main.gameObject.SetActive(open);
            Physics.SyncTransforms();
        }
    }

    static void CheckDaily(PinchHudExperiment hud,AeroTelephotoCamera zoom,Transform eye)
    {
        var layout=hud.Layout;
        var root=zoom.transform;
        var close=layout.WidgetClose("zoom");
        var chromeBar=root.Find("ChromeBar");
        var orbitHandle=root.Find("OrbitHandle");
        var depthHandle=root.Find("DepthHandle");
        var resizeHandle=root.Find("ResizeHandle");
        var barTag=orbitHandle.Find("BarTag").GetComponent<TMPro.TextMeshProUGUI>();
        Require(!layout.Editing && layout.HasDailyDraggable && !hud.Profiles.IsDirty &&
                root.GetComponent<Collider>().enabled && !root.GetComponent<Button>().interactable,
                "Selection exposed body or dirtied profile");
        var rightLine=GameObject.Find("RightHandRay").GetComponent<LineRenderer>();
        var rightTip=rightLine.transform.Find("RightHandRayTip").GetComponent<Renderer>();
        Require(rightLine.sharedMaterial.renderQueue>=3500 && rightTip.sharedMaterial.renderQueue>=3500 &&
                rightLine.sortingOrder>=300 && rightTip.sortingOrder>=300,
                "Hand ray render order must stay above UI canvases");
        var resizeIcon=resizeHandle.Find("Icon").GetComponent<Image>();
        var resizeImage=resizeHandle.GetComponent<Image>();
        Require(!layout.TransientChromeExpanded && !layout.TransientResizeVisible && chromeBar.gameObject.activeInHierarchy &&
                orbitHandle.gameObject.activeInHierarchy && orbitHandle.GetComponent<Collider>().enabled &&
                resizeHandle.gameObject.activeInHierarchy && resizeHandle.GetComponent<Collider>().enabled &&
                !resizeIcon.enabled && !resizeImage.enabled && resizeImage.color.a==0f &&
                !depthHandle.gameObject.activeInHierarchy && !close.gameObject.activeInHierarchy && !barTag.enabled,
                "Daily transient chrome should start collapsed with hidden corner resize sensor");
        Require(orbitHandle.GetComponent<Image>().type == Image.Type.Sliced &&
            depthHandle.GetComponent<Image>().type == Image.Type.Sliced &&
            chromeBar.GetComponent<Image>().type == Image.Type.Sliced,
            "Chrome bar and handles should use smooth 9-sliced corners");
        Require(!layout.WidgetClose("heart").gameObject.activeInHierarchy &&
            !layout.CanDragHandle(layout.WidgetRoot("heart").Find("OrbitHandle").GetComponent<AeroDragHandle>()),"Metric unlocked");
        zoom.ZoomCamera.Render();
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-11-chrome-idle.png");

        void Aim(Vector3 origin,Vector3 direction,bool pressed)
        {
            AeroHandRayChecks.Frame(MetaAimHand.right,origin,Quaternion.LookRotation(direction),pressed,eye.parent);
            hud.ProcessInput();
        }
        layout.DeltaForChecks=.05f;
        Physics.SyncTransforms();
        Aim(eye.position,resizeHandle.TransformPoint(new Vector3(16f,-16f,0f))-eye.position,false);
        Require(layout.TransientResizeVisible && !layout.TransientChromeExpanded && resizeIcon.enabled && resizeImage.enabled,
            "Hovering bottom-right corner zone did not reveal resize handle independently");
        layout.UpdateTransientChrome(null,null,null,null,.2f);
        layout.UpdateTransientChrome(null,null,null,null,.2f);
        Require(layout.TransientResizeVisible && resizeIcon.enabled && resizeImage.enabled,
            "Resize handle disappeared before 0.5s hysteresis");
        layout.UpdateTransientChrome(null,null,null,null,.2f);
        Require(!layout.TransientResizeVisible && !resizeIcon.enabled && !resizeImage.enabled && resizeImage.color.a==0f,
            "Resize handle did not hide after 0.5s hysteresis");
        Aim(eye.position,root.position-eye.position,false);
        Require(rightLine.enabled && Vector3.Distance(rightLine.GetPosition(1),root.position)<.05f,
            "Zoom backdrop did not stop hand ray");
        var rayBlock = new MaterialPropertyBlock();
        rightLine.GetPropertyBlock(rayBlock);
        Require(rightLine.startWidth <= 0.0025f && rightLine.endWidth <= 0.0012f &&
                rightLine.textureMode == LineTextureMode.Stretch &&
                rightTip.transform.localScale.x <= 0.016f &&
                rayBlock.GetFloat("_RayLength") > .05f &&
                Mathf.Abs(rayBlock.GetFloat("_Fade") - .24f) < .01f,
                "Hand ray should fade over fixed distance with a compact cursor dot");
        Require(rightLine.sharedMaterial.shader.name == "AeroPulse/HandRay" && rightLine.sharedMaterial.shader.isSupported &&
                rightTip.GetComponent<Renderer>().sharedMaterial != rightLine.sharedMaterial,
                "Hand ray shader unsupported or cursor dot shares ray-fade material");
        Aim(eye.position,root.position-eye.position,true);
        Aim(eye.position,root.position-eye.position,false);
        Require(!layout.Editing && !hud.Profiles.IsDirty,
            "Clicking zoom backdrop entered edit mode or dirtied profile");
        var vf=(RectTransform)root.Find("ZoomViewfinder");
        var vfCenter=vf.TransformPoint(vf.rect.center);
        Aim(eye.position,vfCenter-eye.position,false);
        Aim(eye.position,vfCenter-eye.position,true);
        Require(zoom.Panning, "Ray pinch on locked viewfinder did not start panning");
        var panTarget=vfCenter+root.right*.06f-root.up*.03f;
        Aim(eye.position,panTarget-eye.position,true);
        Aim(eye.position,panTarget-eye.position,false);
        Require(!zoom.Panning && zoom.PanAngles.x<-1f && zoom.PanAngles.y>.5f &&
            !layout.Editing && !hud.Profiles.IsDirty,
            $"Ray pan failed angles={zoom.PanAngles}");
        Aim(eye.position,vfCenter-eye.position,false);
        Aim(eye.position,vfCenter-eye.position,true);
        var farTarget=vfCenter+root.right*2.5f-root.up*2.0f;
        Aim(eye.position,farTarget-eye.position,true);
        Aim(eye.position,farTarget-eye.position,false);
        Require(Mathf.Abs(zoom.PanAngles.x)<=AeroTelephotoCamera.SensorHorizontalFov*.5f+.01f &&
            Mathf.Abs(zoom.PanAngles.y)<=AeroTelephotoCamera.SensorVerticalFov*.5f+.01f &&
            Mathf.Abs(zoom.PanAngles.x)>15f,
            $"Pan did not clamp to 60x40 sensor cone: {zoom.PanAngles}");
        float maxPanAt3x=Mathf.Abs(zoom.PanAngles.x);
        zoom.SetMagnification(1f);
        zoom.TickForChecks(.02f);
        Require(Mathf.Abs(zoom.PanAngles.x)<maxPanAt3x-.5f,
            $"Zooming out to 1x did not tighten sensor pan clamp: {zoom.PanAngles.x} vs {maxPanAt3x}");
        zoom.SetMagnification(3.1f);
        zoom.TickForChecks(.02f);
        zoom.ZoomCamera.Render();
        AeroHandRayChecks.Set(MetaAimHand.right,false,false,Vector3.zero,Quaternion.identity);
        float prevX=zoom.PanAngles.x;
        hud.DirectTouch.Sample(false,default,false,default,.02f);
        hud.DirectTouch.Sample(false,default,true,vfCenter-vf.forward*.035f,.02f);
        hud.DirectTouch.Sample(false,default,true,vfCenter+vf.forward*.002f,.02f);
        hud.DirectTouch.Sample(false,default,true,vfCenter+vf.forward*.002f-vf.right*.04f,.02f);
        Require(zoom.Panning && zoom.PanAngles.x>prevX+.5f,
            $"Near direct-finger pan did not shift right: {zoom.PanAngles.x} vs {prevX}");
        hud.DirectTouch.Sample(false,default,true,vfCenter-vf.forward*.045f,.02f);
        hud.DirectTouch.Sample(false,default,false,default,.02f);
        Require(!zoom.Panning,"Near direct-finger pan did not release");
        var lockBtn=root.Find("AimLock").GetComponent<Button>();
        lockBtn.onClick.Invoke();
        Require(!zoom.Locked && zoom.PanAngles==Vector2.zero && !zoom.CanPan,
            "Unlocking telephoto did not reset pan state");
        lockBtn.onClick.Invoke();
        zoom.TickForChecks(.02f);
        zoom.ZoomCamera.Render();
        Aim(eye.position,orbitHandle.TransformPoint(new Vector3(-124f,0f,0f))-eye.position,false);
        Require(layout.TransientChromeExpanded && barTag.enabled, "Hovering expanded bar left wing did not expand chrome bar");
        Aim(eye.position,orbitHandle.position-eye.position,false);
        Require(layout.TransientChromeExpanded && barTag.enabled, "Hovering grab bar did not keep chrome bar expanded");
        foreach(var name in new[]{"ChromeBar","OrbitHandle","DepthHandle","ResizeHandle","CloseWidget_zoom"})
        {
            var control=root.Find(name);
            Require(control.gameObject.activeInHierarchy,name+" unavailable when expanded");
            if(name!="ChromeBar")Require(control.GetComponent<Collider>().enabled,name+" collider disabled when expanded");
        }
        Require(!depthHandle.Find("Caption").GetComponent<TMPro.TextMeshProUGUI>().enabled,
            "Depth handle should be icon-only");
        hud.Feedback.gameObject.SetActive(true);
        hud.Feedback.UpdateTooltip(orbitHandle.GetComponent<AeroDragHandle>(), .25f);
        hud.Feedback.UpdateTooltip(orbitHandle.GetComponent<AeroDragHandle>(), .25f);
        hud.Feedback.UpdateTooltip(orbitHandle.GetComponent<AeroDragHandle>(), .25f);
        Require(!hud.Feedback.TooltipVisible, "Visible bar tag should not trigger redundant tooltip");
        hud.Feedback.UpdateTooltip(depthHandle.GetComponent<AeroDragHandle>(), .25f);
        hud.Feedback.UpdateTooltip(depthHandle.GetComponent<AeroDragHandle>(), .25f);
        hud.Feedback.UpdateTooltip(depthHandle.GetComponent<AeroDragHandle>(), .25f);
        Require(hud.Feedback.TooltipVisible && hud.Feedback.TooltipText == "远近",
            "Depth handle tooltip did not show expected text");
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-11-chrome-expanded.png");
        AeroJourneyCapture.Save("Docs/11_Releases/0.26.1-daily.png");
        AeroJourneyCapture.Save("Docs/11_Releases/0.26-10-handles.png");
        hud.Feedback.ClearTooltip();
        hud.Feedback.gameObject.SetActive(false);

        void Drag(string name,Vector3 delta)
        {
            var handle=root.Find(name).GetComponent<AeroDragHandle>();
            var origin=eye.position;
            var ray=new Ray(origin,handle.transform.position-origin);
            Physics.SyncTransforms();
            Aim(origin,ray.direction,false);
            Aim(origin,ray.direction,true);
            Require(layout.Dragging,"Daily drag refused "+name);
            ray.origin+=delta;
            for(int j=0;j<5;j++)Aim(ray.origin,ray.direction,true);
            Aim(ray.origin,ray.direction,false);
            Require(!layout.Editing && !layout.Dragging && !hud.Profiles.IsDirty,"Drag entered edit or dirtied profile");
        }
        var start=root.position;
        Drag("OrbitHandle",root.right*.04f);
        Require(Vector3.Distance(start,root.position)>.02f,"Orbit unchanged");
        float depth=Vector3.Distance(root.position,eye.position);
        Drag("DepthHandle",(eye.position-root.position).normalized*.06f);
        Require(Vector3.Distance(root.position,eye.position)<depth-.04f,"Depth unchanged");
        var size=zoom.FrameSize;
        Drag("ResizeHandle",root.TransformVector(38,-25,0));
        Require(Vector2.Distance(zoom.FrameSize,size+new Vector2(38,25))<1,"Ray resize jumped");
        size=zoom.FrameSize;
        var corner=root.Find("ResizeHandle").position-root.forward*.007f;
        void Pinch(Vector3 center,float gap)
        {
            var offset=root.right*gap*.5f;
            hud.Near.Sample(false,default,default,true,center-offset,center+offset,.02f);
        }
        Pinch(corner,.06f);
        Pinch(corner,.01f);
        Require(layout.NearDragging,"Near pinch refused");
        corner+=root.TransformVector(21,-16,0);
        Pinch(corner,.01f);
        Pinch(corner,.06f);
        Require(!layout.Dragging && Vector2.Distance(zoom.FrameSize,size+new Vector2(21,16))<1,"Near resize jumped");
        hud.DirectTouch.Sample(false,default,false,default,.02f);
        hud.Near.Sample(false,default,default,false,default,default,.02f);
        layout.UpdateTransientChrome(null,null,null,null,.2f);
        layout.UpdateTransientChrome(null,null,null,null,.2f);
        Require(layout.TransientChromeExpanded,"Chrome bar collapsed before 0.5s hysteresis");
        layout.UpdateTransientChrome(null,null,null,null,.2f);
        Require(!layout.TransientChromeExpanded && !layout.TransientResizeVisible &&
            !depthHandle.gameObject.activeInHierarchy && !resizeIcon.enabled &&
            !close.gameObject.activeInHierarchy,
            "Chrome bar did not collapse after 0.5s");
        string[] metricIds = { "heart", "pace", "distance", "next", "timer" };
        bool[] metricWasOpen = new bool[metricIds.Length];
        for (int i = 0; i < metricIds.Length; i++)
        {
            var mRoot = (RectTransform)layout.WidgetRoot(metricIds[i]);
            metricWasOpen[i] = mRoot.gameObject.activeSelf;
            mRoot.gameObject.SetActive(true);
        }
        hud.Widgets.Refresh();
        for (int i = 0; i < metricIds.Length; i++)
        {
            string id = metricIds[i];
            var mRoot = (RectTransform)layout.WidgetRoot(id);
            Require(mRoot.sizeDelta.x >= 219.5f && mRoot.sizeDelta.x < 360f &&
                ((RectTransform)mRoot.Find("Backing")).sizeDelta == mRoot.sizeDelta,
                $"Widget_{id} size outside standard range: {mRoot.sizeDelta}");
            if (id != "next")
                Require(Mathf.Abs(mRoot.sizeDelta.x - 220f) < 1f,
                    $"Widget_{id} did not use uniform 220px standard width: {mRoot.sizeDelta}");
            float minRightMargin = float.MaxValue;
            foreach (var name in new[] { "Title", "Value", "Disclosure" })
            {
                var t = mRoot.Find(name).GetComponent<TMPro.TextMeshProUGUI>();
                t.ForceMeshUpdate();
                float leftMargin = t.rectTransform.anchoredPosition.x + mRoot.rect.width * .5f;
                float rightMargin = mRoot.rect.width * .5f - (t.rectTransform.anchoredPosition.x + t.preferredWidth);
                minRightMargin = Mathf.Min(minRightMargin, rightMargin);
                Require(leftMargin >= 19f && leftMargin <= 21f && rightMargin >= 19f,
                    $"Widget_{id} {name} margin uneven/clipped: left={leftMargin:F1} right={rightMargin:F1}");
            }
            if (mRoot.sizeDelta.x > 220.5f)
                Require(Mathf.Abs(minRightMargin - 20f) <= 3f,
                    $"Widget_{id} expanded widest line right margin not symmetric: {minRightMargin:F1}");
            mRoot.gameObject.SetActive(metricWasOpen[i]);
        }
        Physics.SyncTransforms();
        Require(zoom.TopCloseButton!=null && zoom.TopCloseButton.gameObject.activeInHierarchy,
            "Telephoto top-right close button missing in daily mode");
        var topCloseRect=(RectTransform)zoom.TopCloseButton.transform;
        Require(topCloseRect.anchoredPosition.x+topCloseRect.rect.width*.5f<=((RectTransform)root).rect.xMax+1f,
            "Telephoto top-right close button clipped past right edge");
        Aim(eye.position,orbitHandle.TransformPoint(new Vector3(0f,30f,0f))-eye.position,false);
        Require(layout.TransientChromeExpanded && close.gameObject.activeInHierarchy,
            "Chrome bar did not re-expand near upper edge of capture zone");
        layout.DeltaForChecks=0;
        var direction=close.transform.position-eye.position;
        Aim(eye.position,direction,false);
        Aim(eye.position,direction,true);
        AeroHandRayChecks.Set(MetaAimHand.right,false,false,default,Quaternion.identity);
        AeroWindowGenie.Cancel(root);
        Require(!root.gameObject.activeSelf,"Close leaked zoom root");
        Require(!zoom.ZoomCamera.enabled,"Close leaked zoom camera");
        Require(!layout.CanDragHandle(orbitHandle.GetComponent<AeroDragHandle>()),"Close left drag handle interactive");
        Require(!hud.Profiles.IsDirty,"Close dirtied layout profile");
        Require(!layout.WidgetClose("heart").gameObject.activeInHierarchy,"Close leaked heart close button");
        layout.OpenSelection(eye.forward,new Vector2(380,200),3);
        zoom.TopCloseButton.onClick.Invoke();
        AeroWindowGenie.Cancel(root);
        Require(!root.gameObject.activeSelf,"Top-right close left zoom root");
        Require(!zoom.ZoomCamera.enabled,"Top-right close left zoom camera enabled");
        Require(!layout.CanDragHandle(orbitHandle.GetComponent<AeroDragHandle>()),"Top-right close left drag handle interactive");
        Require(!hud.Profiles.IsDirty,"Top-right close dirtied layout profile");
    }

    static float CheckZoom(PinchHudExperiment hud, Camera eye, Transform root, AeroTelephotoCamera zoom)
    {
        var camera = zoom.ZoomCamera;
        var freeze = root.Find("ZoomFreeze").GetComponent<Button>();
        var viewfinder = root.Find("ZoomViewfinder").GetComponent<RawImage>();
        var four = root.Find("ZoomFour").GetComponent<Button>();
        var two = root.Find("ZoomTwo").GetComponent<Button>();
        var sign = eye.transform.position + zoom.AimDirection * 40f;
        var rightAxis = Vector3.Cross(eye.transform.up, zoom.AimDirection).normalized;
        var left = sign - rightAxis * .25f;
        var right = sign + rightAxis * .25f;
        var leftEdge = viewfinder.rectTransform.TransformPoint(new Vector3(viewfinder.rectTransform.rect.xMin, 0, 0));
        var rightEdge = viewfinder.rectTransform.TransformPoint(new Vector3(viewfinder.rectTransform.rect.xMax, 0, 0));
        float viewHalfTan = Mathf.Tan(Vector3.Angle(leftEdge - eye.transform.position, rightEdge - eye.transform.position) * .5f * Mathf.Deg2Rad);
        float signHalfTan = Mathf.Tan(Vector3.Angle(left - eye.transform.position, right - eye.transform.position) * .5f * Mathf.Deg2Rad);
        float Ratio() => (camera.WorldToViewportPoint(right).x - camera.WorldToViewportPoint(left).x) * viewHalfTan / signHalfTan;
        void Waiting(string transition)
        {
            Require(!freeze.interactable && !viewfinder.enabled, transition + " exposed an old image");
            freeze.onClick.Invoke();
            Require(!zoom.Frozen, transition + " permitted a stale capture");
        }

        void Stale()
        {
            Require(viewfinder.enabled && !root.Find("ZoomWaiting").gameObject.activeSelf &&
                !freeze.interactable,"Live update flashed or allowed stale capture");
            freeze.onClick.Invoke();
            Require(!zoom.Frozen,"Stale frame frozen");
            camera.Render();
            Require(freeze.interactable,"Fresh frame did not rearm freeze");
        }
        zoom.TickForChecks(.02f);
        Waiting("Cold reopen");
        camera.Render();
        var slider=zoom.ZoomSlider;
        var track=(RectTransform)slider.Button.transform;
        var rail=(RectTransform)track.Find("Rail");
        var readout=(RectTransform)slider.transform.Find("Value");
        foreach(var size in new[]{new Vector2(420,290),new Vector2(660,420),new Vector2(900,660),new Vector2(420,290)})
        {
            zoom.Resize(size);
            var center=root.InverseTransformPoint(track.position);
            float y=30f-size.y*.5f;
            var hit=track.GetComponent<BoxCollider>().size;
            Require(Mathf.Abs(rail.rect.width-(size.x-236f))<.01f && hit.x==rail.rect.width+20 && hit.y==44,
                "Zoom track and hit area did not stretch together");
            Require(Mathf.Abs(center.y-y)<.01f && Mathf.Abs(root.InverseTransformPoint(readout.position).y-y)<.01f &&
                Mathf.Abs(two.transform.localPosition.y-y)<.01f && Mathf.Abs(four.transform.localPosition.y-y)<.01f &&
                center.x-hit.x*.5f>four.transform.localPosition.x+22 && center.x+hit.x*.5f<root.InverseTransformPoint(readout.position).x,
                "Zoom controls misaligned or overlapping");
            Require(slider.BeginInteraction("edges"),"Zoom rail not interactive");
            foreach(float side in new[]{-1f,1f})
            {
                slider.SetFromWorldPoint(rail.TransformPoint(Vector3.right*(side*rail.rect.width*.5f)));
                Require(Mathf.Approximately(zoom.Magnification,side<0?1f:6f),"Zoom endpoint mismatch");
            }
            slider.EndInteraction("edges");
            zoom.SetMagnification(3.2f);
            var previewRotation=eye.transform.rotation;
            try
            {
                eye.transform.rotation=Quaternion.LookRotation(root.position-eye.transform.position);
                camera.Render();
                AeroJourneyCapture.Save($"Logs/Preview/rc14/zoom-{size.x}.png");
            }
            finally { eye.transform.rotation=previewRotation; }
        }
        zoom.Resize(new Vector2(460,340));
        Stale();
        Require(Mathf.Abs(camera.aspect-406f/210)<.001f,"Aspect");
        Require(Mathf.Abs((float)camera.targetTexture.width/camera.targetTexture.height - camera.aspect) < .05f,
            "Dynamic RT aspect mismatch after resize");
        Require(slider.BeginInteraction("test"),"Slider capture");
        slider.SetFromWorldPoint(slider.Button.transform.position);
        zoom.TickForChecks(.02f);
        Stale();
        slider.EndInteraction("test");
        Require(Mathf.Abs(zoom.Magnification-3.5f)<.01f,"Continuous zoom");
        camera.Render();
        var savedAim = eye.transform.rotation;
        eye.transform.rotation = Quaternion.LookRotation(GameObject.Find("Trail Junction").transform.position-eye.transform.position);
        zoom.TickForChecks(.02f);
        camera.Render();
        AeroJourneyCapture.Save("Logs/Preview/0.26-2a-frame.png");
        eye.transform.rotation = savedAim;
        zoom.Resize(default);
        Stale();
        two.onClick.Invoke();
        zoom.TickForChecks(.02f);
        Stale();
        camera.Render();
        Require(freeze.interactable && Mathf.Abs(Ratio() - 2) < .03f, $"2× projected ratio {Ratio():F2}");

        four.onClick.Invoke();
        Stale();
        camera.Render();
        float ratio = Ratio();
        Require(freeze.interactable && Mathf.Abs(ratio - 4) < .05f, $"4× projected ratio {ratio:F2}");
        var lockButton=root.Find("AimLock").GetComponent<Button>();
        var elevPos = GameObject.Find("Elevation Marker").transform.position;
        var junctionPos = GameObject.Find("Trail Junction").transform.position;
        var origPos = root.position;
        var origRot = root.rotation;
        root.SetPositionAndRotation(eye.transform.position + (elevPos - eye.transform.position).normalized * .85f,
            Quaternion.LookRotation(elevPos - eye.transform.position, Vector3.up));
        zoom.TickForChecks(.02f);
        Require(Vector3.Angle(camera.transform.forward, (elevPos - eye.transform.position).normalized) < 1f,
            "Telephoto did not aim through the window toward Elevation Marker");
        root.SetPositionAndRotation(eye.transform.position + (junctionPos - eye.transform.position).normalized * .85f,
            Quaternion.LookRotation(junctionPos - eye.transform.position, Vector3.up));
        zoom.TickForChecks(.02f);
        Require(Vector3.Angle(camera.transform.forward, (junctionPos - eye.transform.position).normalized) < 1f,
            "Moving telescope did not shift magnification target to Trail Junction");
        lockButton.onClick.Invoke();
        Stale();
        root.SetPositionAndRotation(origPos, origRot);
        zoom.TickForChecks(.02f);
        Require(Vector3.Angle(camera.transform.forward, (junctionPos - eye.transform.position).normalized) < 1f,
            "Locked telescope did not stay aimed at Trail Junction");
        lockButton.onClick.Invoke();
        Stale();
        var priorProjection = camera.projectionMatrix;
        freeze.onClick.Invoke();
        Require(zoom.Frozen && !camera.enabled && viewfinder.enabled, "Freeze did not retain the rendered image");
        eye.transform.rotation = Quaternion.Euler(0, 37, 0);
        zoom.TickForChecks(.41f);
        Waiting("Turning to resume");
        eye.transform.rotation = Quaternion.identity;
        zoom.TickForChecks(.02f);
        camera.Render();

        freeze.onClick.Invoke();
        Require(camera.projectionMatrix == priorProjection, "Returning to the same view changed calibration");
        freeze.onClick.Invoke();
        Waiting("Manual resume");
        camera.Render();
        hud.Layout.SetPaused(true);
        Require(!camera.enabled && !freeze.interactable, "Paused canvas retained a live or armed camera");
        hud.Layout.SetPaused(false);
        zoom.TickForChecks(.02f);
        Waiting("Reopening a paused canvas");
        camera.Render();
        freeze.onClick.Invoke();
        hud.Widgets.SetItemVisible("zoom", false);
        Require(!camera.enabled && !zoom.Frozen, "Hiding retained frozen state or left the camera running");
        hud.Widgets.SetItemVisible("zoom", true);
        zoom.TickForChecks(.02f);
        Waiting("Reopening a hidden card");
        camera.Render();
        freeze.onClick.Invoke();
        Require(zoom.Frozen && !camera.enabled, "Fresh frame could not be frozen after reopening");
        return ratio;
    }

    static void CheckRightDock(PinchHudExperiment hud, AeroHandToolsEntry tools, Transform eye)
    {
        bool hadPref = PlayerPrefs.HasKey(AeroHandToolsEntry.ShortcutsPreferenceKey);
        string savedPref = PlayerPrefs.GetString(AeroHandToolsEntry.ShortcutsPreferenceKey, "");
        bool oldSky = hud.Sky.Visible;
        bool oldCard = hud.IsCardOpen;
        bool oldElev = hud.Layout.WidgetRoot("elevation").gameObject.activeSelf;
        bool dirtyBefore = hud.Profiles.IsDirty;
        if (MetaAimHand.left == null) MetaAimHand.left = MetaAimHand.CreateHand(InputDeviceCharacteristics.Left);
        if (MetaAimHand.right == null) MetaAimHand.right = MetaAimHand.CreateHand(InputDeviceCharacteristics.Right);
        var leftLine = GameObject.Find("LeftHandRay").GetComponent<LineRenderer>();
        var rightLine = GameObject.Find("RightHandRay").GetComponent<LineRenderer>();
        var palm = eye.position + eye.forward * .48f + eye.right * .16f - eye.up * .12f;
        try
        {
            tools.ResetShortcuts();
            tools.Sample(true, palm, Quaternion.Euler(-90, 0, 0), false, default, .02f);
            Require(tools.HasDailyShortcuts && !tools.Visible && !tools.Button.IsInteractable(),
                "Right dock not active in daily mode or exposed edit button");
            Require(tools.PinnedShortcuts.Count == 4 && tools.IsPinned("box") && tools.IsPinned("fov") &&
                tools.IsPinned("hud") && tools.IsPinned("sky"), "Unexpected default right-dock shortcuts");
            bool oldZoomVis = hud.Layout.WidgetRoot("zoom").gameObject.activeSelf;
            hud.Widgets.SetItemVisible("zoom", false);
            hud.Widgets.SetItemVisible("temple", false);
            if (hud.IsCardOpen) hud.CloseCardForChecks();
            AeroHandRayChecks.Frame(MetaAimHand.left, eye.position, Quaternion.LookRotation(tools.Root.position - eye.position), false, eye.parent);
            AeroHandRayChecks.Frame(MetaAimHand.right, eye.position, Quaternion.LookRotation(eye.forward), false, eye.parent);
            hud.ProcessInput();
            Require(leftLine.enabled, "Left hand ray disabled with daily right dock visible");
            Require(!rightLine.enabled, "Right hand ray enabled for daily right dock only");
            AeroHandRayChecks.Set(MetaAimHand.left, false, false, Vector3.zero, Quaternion.identity);
            AeroHandRayChecks.Set(MetaAimHand.right, false, false, Vector3.zero, Quaternion.identity);
            hud.Widgets.SetItemVisible("zoom", oldZoomVis);

            tools.DockButton("sky").onClick.Invoke();
            Require(hud.Sky.Visible != oldSky, "Sky dock shortcut failed to toggle sky");
            tools.DockButton("sky").onClick.Invoke();
            Require(hud.Sky.Visible == oldSky, "Sky dock shortcut failed to restore sky");

            tools.DockButton("hud").onClick.Invoke();
            Require(hud.IsCardOpen != oldCard, "HUD dock shortcut failed to toggle main HUD");
            tools.DockButton("hud").onClick.Invoke();
            Require(hud.IsCardOpen == oldCard, "HUD dock shortcut failed to restore main HUD");

            Require(tools.Root.Find("RightDockEditor") == null && tools.Root.Find("RightDock/EditDock") == null,
                "On-hand right dock editor should be removed");
            var savedRot = eye.rotation;
            eye.rotation = Quaternion.LookRotation(tools.Root.position - eye.position);
            AeroJourneyCapture.Save("Docs/11_Releases/0.26-5-right-dock.png");
            eye.rotation = savedRot;

            var view = hud.Follow.GetComponent<AeroHudView>();
            bool wasCard = hud.IsCardOpen;
            if (!wasCard) hud.OpenFromHand();
            bool wasSettings = view.IsSettingsOpen;
            if (!wasSettings) view.ToggleSettings();
            view.SettingsView.SelectTab(AeroHudSettingsView.SettingsTab.Input);
            view.GetComponent<CanvasGroup>().alpha = 1f;
            view.transform.SetPositionAndRotation(eye.position + eye.forward * .62f, eye.rotation);
            view.transform.localScale = Vector3.one * .00075f;
            AeroJourneyCapture.Save("Docs/11_Releases/0.26-8-settings-input.png");

            view.SettingsView.EditShortcutsButton.onClick.Invoke();
            var optElev = view.SettingsView.RightShortcutButtons.Single(b => b.name == "RightShortcutOpt_elevation");
            var optSky = view.SettingsView.RightShortcutButtons.Single(b => b.name == "RightShortcutOpt_sky");
            optElev.onClick.Invoke();
            optSky.onClick.Invoke();
            Require(tools.IsPinned("elevation") && !tools.IsPinned("sky"), "Settings shortcut toggle failed");
            tools.ReloadShortcutsForChecks();
            Require(tools.IsPinned("elevation") && !tools.IsPinned("sky"), "Dock shortcuts did not persist");
            view.SettingsView.DoneShortcutsButton.onClick.Invoke();
            if (!wasSettings) view.ToggleSettings();
            if (view.IsMapOpen) view.ShowMap(false);
            view.GetComponent<CanvasGroup>().alpha = 1f;
            view.transform.SetPositionAndRotation(eye.position + eye.forward * .62f, eye.rotation);
            view.transform.localScale = Vector3.one * .00075f;
            view.RefreshHub();
            Require(!view.SkyButton.gameObject.activeInHierarchy, "Sky button should be removed from main card");
            Require(view.transform.Find("MainClose") != null && view.SettingsButton.transform.localPosition.x < view.CloseButton.transform.localPosition.x,
                "Main card top-right controls should be [Settings][Close]");
            Require(view.transform.Find("DataSource").GetComponent<TMPro.TextMeshProUGUI>().color.a <= 0.25f,
                "DataSource watermark should be ultra-low opacity");
            Require(view.PrevPageButton != null && view.transform.Find("PageDot0") != null && view.transform.Find("PageDot1") != null,
                "Main card 2-page pager controls missing");
            var hubZoom = hud.Layout.WidgetRoot("zoom").gameObject;
            bool hubZoomWas = hubZoom.activeSelf;
            hubZoom.SetActive(false);
            AeroJourneyCapture.Save("Logs/Preview/0.26-main-page1.png");
            view.ShowMap(true);
            AeroJourneyCapture.Save("Logs/Preview/0.26-main-page2.png");
            view.ShowMap(false);
            hubZoom.SetActive(hubZoomWas);
            bool dirtyBeforePreset = hud.Profiles.IsDirty;
            string[] allWidgets = { "heart", "pace", "distance", "next", "timer", "zoom", "elevation", "fusion", "temple" };
            bool[] savedWidgets = new bool[allWidgets.Length];
            for (int i = 0; i < allWidgets.Length; i++) savedWidgets[i] = hud.Layout.WidgetRoot(allWidgets[i]).gameObject.activeSelf;
            view.PresetCards[0].onClick.Invoke();
            Require(hud.Layout.ActiveViewportMode == 0 && hud.Layout.WidgetRoot("heart").gameObject.activeSelf &&
                hud.Layout.WidgetRoot("next").gameObject.activeSelf &&
                !hud.Layout.WidgetRoot("elevation").gameObject.activeSelf &&
                hud.Profiles.IsDirty == dirtyBeforePreset, "Viewport preset 0 failed or dirtied profile");
            view.PresetCards[1].onClick.Invoke();
            Require(hud.Layout.ActiveViewportMode == 1 && hud.Layout.WidgetRoot("elevation").gameObject.activeSelf &&
                hud.Profiles.IsDirty == dirtyBeforePreset, "Viewport preset 1 failed");
            view.PresetCards[2].onClick.Invoke();
            foreach (var id in allWidgets) AeroWindowGenie.Cancel(hud.Layout.WidgetRoot(id));
            var clearCaption = view.PresetCards[2].transform.Find("PresetCaption").GetComponent<TMPro.TextMeshProUGUI>();
            Require(hud.Layout.ActiveViewportMode == 2 && hud.Layout.CanRestoreClearedView &&
                clearCaption.text == "恢复视野" &&
                !hud.Layout.WidgetRoot("heart").gameObject.activeSelf &&
                !hud.Layout.WidgetRoot("next").gameObject.activeSelf &&
                hud.Profiles.IsDirty == dirtyBeforePreset, "Viewport preset 2 failed");
            view.PresetCards[2].onClick.Invoke();
            foreach (var id in allWidgets) AeroWindowGenie.Cancel(hud.Layout.WidgetRoot(id));
            Require(hud.Layout.ActiveViewportMode == 1 && !hud.Layout.CanRestoreClearedView &&
                clearCaption.text == "清空视野" &&
                hud.Layout.WidgetRoot("heart").gameObject.activeSelf &&
                hud.Layout.WidgetRoot("pace").gameObject.activeSelf &&
                hud.Layout.WidgetRoot("distance").gameObject.activeSelf &&
                hud.Layout.WidgetRoot("next").gameObject.activeSelf &&
                hud.Layout.WidgetRoot("elevation").gameObject.activeSelf &&
                hud.Profiles.IsDirty == dirtyBeforePreset, "Reversible clear-view restore failed");
            var beforeFlight = hud.Layout.CaptureLayout();
            var shifted = AeroLayoutProfileStore.Clone(beforeFlight);
            foreach (var panel in shifted.panels)
                if (panel.id == "heart") panel.position += new Vector3(0.18f, 0.05f, 0f);
            bool oldForceGenie = AeroWindowGenie.ForceAnimateForChecks;
            try
            {
                AeroWindowGenie.ForceAnimateForChecks = true;
                Require(hud.Layout.ApplyLayout(shifted), "Failed to apply shifted layout for flight check");
                var heartRoot = hud.Layout.WidgetRoot("heart");
                Require(AeroWindowGenie.IsPlayingOf(heartRoot), "Profile layout switch did not animate shifted widget");
                heartRoot.GetComponent<AeroWindowGenie>().StepForChecks(0.30f);
                Require(!AeroWindowGenie.IsPlayingOf(heartRoot), "Profile layout flight did not settle");
            }
            finally
            {
                AeroWindowGenie.ForceAnimateForChecks = oldForceGenie;
                hud.Layout.ApplyLayout(beforeFlight);
            }
            Require(!view.SessionPaused && view.SessionLap == 1 && view.SessionMarks == 0,
                "Unexpected initial session state");
            view.PauseButton.onClick.Invoke();
            Require(view.SessionPaused, "Session pause failed");
            view.LapButton.onClick.Invoke();
            view.MarkButton.onClick.Invoke();
            Require(view.SessionLap == 2 && view.SessionMarks == 1, "Session lap/mark failed");
            var timerCard = hud.Layout.WidgetRoot("timer");
            var timerDisc = timerCard.Find("Disclosure").GetComponent<TMPro.TextMeshProUGUI>();
            var timerDot = timerCard.Find("TimerDot").GetComponent<Image>();
            Require(timerDisc.text.Contains("已暂停") && timerDisc.text.Contains("第 2 段") &&
                timerDot.color == AeroUiTokens.Amber, "Timer widget did not mirror paused session state");
            view.PauseButton.onClick.Invoke();
            Require(!view.SessionPaused, "Session resume failed");
            Require(timerDot.color == AeroUiTokens.Mint, "Timer dot did not restore mint on resume");
            Require(hud.Layout.WidgetRoot("heart").Find("HeartGauge/RingFill") != null &&
                hud.Layout.WidgetRoot("pace").Find("PaceBar/CurrentDot") != null &&
                hud.Layout.WidgetRoot("distance").Find("DistanceBar/Fill") != null,
                "Basic metric widget micro-gauges missing");
            view.ShowMap(true);
            view.MapView.StartNavButton.onClick.Invoke();
            Require(view.Navigating && hud.Sky.Visible && hud.Layout.WidgetRoot("next").gameObject.activeSelf && !hud.IsCardOpen,
                "Start navigation did not enable sky/next widget and close main card");
            bool oldForceTelem = AeroHudView.ForceTelemetryTickForChecks;
            try
            {
                AeroHudView.ForceTelemetryTickForChecks = true;
                view.TickSession(10f);
                Require(view.SessionElapsed >= 10f && view.SimulatedDistanceKm > 3.22f,
                    "Live telemetry did not advance elapsed time and distance");
                Require(Mathf.Abs(view.SimulatedHeartRate - 142f) > 0.2f,
                    "Live heart rate breathing did not vary");
            }
            finally
            {
                AeroHudView.ForceTelemetryTickForChecks = oldForceTelem;
                view.StopSession();
            }
            Require(!view.Navigating && !view.SessionPaused && view.SessionElapsed == 0f &&
                view.SessionLap == 1 && Mathf.Approximately(view.SimulatedDistanceKm, 3.20f) &&
                Mathf.Approximately(view.SimulatedHeartRate, 142f),
                "StopSession did not reset session and telemetry cleanly");
            view.ShowMap(false);
            hud.SetSkyVisible(oldSky);
            for (int i = 0; i < allWidgets.Length; i++) hud.Widgets.SetItemVisible(allWidgets[i], savedWidgets[i]);
            bool wasCardPalm = hud.IsCardOpen;
            if (!wasCardPalm) hud.OpenFromHand();
            var screen = hud.Follow.transform;
            var originalScale = screen.localScale;
            var originalPosition = screen.position;
            var originalAnchor = hud.Layout.MainAnchor;
            var bar = screen.Find("OrbitHandle").GetComponent<AeroDragHandle>();
            Require(hud.Layout.CanDragHandle(bar), "Main daily grip missing");
            foreach (var arrow in new[] {view.MapButton, view.PrevPageButton})
                Require(Mathf.Abs(arrow.transform.localPosition.x) == 416 && arrow.GetComponent<Image>().sprite == AeroUiSprites.Dot,
                    "Pager should sit outside the card");
            hud.Layout.UpdateTransientChrome(bar,null,null,null,.2f);
            Require(screen.Find("DepthHandle").gameObject.activeInHierarchy, "Main depth handle missing");
            var mainBarClose = screen.Find("MainBarClose");
            Require(mainBarClose != null && mainBarClose.gameObject.activeInHierarchy &&
                mainBarClose.GetComponent<UnityEngine.UI.Button>().IsInteractable(),
                "Main bottom-bar close missing when expanded");
            screen.GetComponent<CanvasGroup>().alpha = 1f;
            hubZoom.SetActive(false);
            AeroJourneyCapture.Save("Logs/Preview/main45.png");
            hubZoom.SetActive(hubZoomWas);
            bool dirtyAtDrag = hud.Profiles.IsDirty;
            var gripRay = new Ray(bar.transform.position - screen.forward * .15f, screen.forward);
            hud.Layout.StartDrag("right",bar,gripRay,.15f);
            var movedRay = new Ray(gripRay.origin + eye.right * .06f, gripRay.direction);
            for (int i = 0; i < 10; i++) hud.Layout.StepDrag(true,true,movedRay,null,.02f);
            hud.Layout.StepDrag(true,false,movedRay,null,.02f);
            Require(Vector3.Distance(screen.position,originalPosition) > .01f && !hud.Layout.Editing &&
                hud.Profiles.IsDirty == dirtyAtDrag, "Main daily drag failed or dirtied layout");
            originalPosition = screen.position;
            for (int i = 0; i < 3; i++) hud.Layout.UpdateTransientChrome(null,null,null,null,.25f);
            Require(!screen.Find("DepthHandle").gameObject.activeSelf &&
                !screen.Find("MainBarClose").gameObject.activeSelf, "Main grip failed to collapse");
            var palmHandPos = eye.position + eye.forward * .45f;
            var palmUp = eye.rotation * Quaternion.Euler(90f, 0f, 0f);
            var palmAway = eye.rotation;
            hud.HandEntry.Sample(true, palmHandPos, palmUp, false, default, .25f);
            hud.Layout.PrepareFrame();
            view.PalmDockButton.onClick.Invoke();
            AeroWindowGenie.Cancel(screen);
            hud.HandEntry.Sample(true, palmHandPos, palmUp, false, default, .25f);
            hud.Layout.PrepareFrame();
            Require(!bar.gameObject.activeInHierarchy && hud.MainInPalm && !hud.HandEntry.PalmMap.isActiveAndEnabled &&
                hud.Follow.GetComponent<Canvas>().enabled && hud.Follow.transform.localScale.x < 0.0005f,
                "Palm dock did not shrink main card onto left palm or suppress PalmMap");
            hud.HandEntry.Sample(true, palmHandPos, palmAway, false, default, .1f);
            hud.Layout.PrepareFrame();
            Require(!hud.Follow.GetComponent<Canvas>().enabled, "Main card stayed visible when palm turned away");
            hud.RecallMainFromHand();
            AeroWindowGenie.Cancel(screen);
            Require(!hud.MainInPalm && hud.Follow.GetComponent<Canvas>().enabled &&
                screen.localScale == originalScale && Vector3.Distance(screen.position, originalPosition)<.001f && hud.Layout.MainAnchor == originalAnchor,
                "RecallMainFromHand did not undock main card back to big screen");
            var initialEye = eye.rotation;
            var force = AeroWindowGenie.ForceAnimateForChecks;
            try
            {
                AeroWindowGenie.ForceAnimateForChecks = true;
                hud.HandEntry.Sample(true, palmHandPos, palmUp, false, default, .25f);
                view.PalmDockButton.onClick.Invoke();
                var flight = screen.GetComponent<AeroWindowGenie>();
                flight.StepForChecks(.08f);
                hud.Layout.PrepareFrame();
                Require(flight.IsPlaying && Vector3.Distance(screen.position,originalPosition) > .01f &&
                    Vector3.Distance(screen.position,hud.HandEntry.PalmPose.position) > .01f, "Palm animation snapped");
                flight.StepForChecks(.25f);
                eye.rotation *= Quaternion.Euler(0,100,0);
                hud.RecallMainFromHand();
                flight.StepForChecks(.1f);
                Require(flight.IsPlaying && screen.localScale != originalScale, "Return animation snapped");
                flight.StepForChecks(.2f);
                Require(Vector3.Angle(screen.position-eye.position,eye.forward)<.1f &&
                    Mathf.Abs(Vector3.Distance(screen.position,eye.position)-Vector3.Distance(originalPosition,eye.position))<.001f &&
                    screen.localScale == originalScale, "Turned recall lost distance or size");
            }
            finally
            {
                AeroWindowGenie.ForceAnimateForChecks = force;
                eye.rotation = initialEye;
            }
            screen.position = originalPosition;
            view.PalmDockButton.onClick.Invoke();
            AeroWindowGenie.Cancel(screen);
            hud.CloseCardForChecks();
            AeroWindowGenie.Cancel(screen);
            Require(!hud.MainInPalm && screen.localScale == originalScale && Vector3.Distance(screen.position, originalPosition)<.001f && hud.Layout.MainAnchor == originalAnchor,
                "Closing palm-docked main card did not reset palm state");
            hud.HandEntry.Sample(false, palmHandPos, palmAway, false, default, .02f);
            if (wasCardPalm) hud.OpenFromHand();
            if (!wasCard) hud.CloseCardForChecks();
            hud.Layout.PrepareFrame();

            tools.DockButton("elevation").onClick.Invoke();
            Require(hud.Layout.WidgetRoot("elevation").gameObject.activeSelf && hud.Profiles.IsDirty == dirtyBefore,
                "Elevation dock shortcut failed to open cleanly");
            tools.DockButton("elevation").onClick.Invoke();
            AeroWindowGenie.Cancel(hud.Layout.WidgetRoot("elevation"));
            Require(!hud.Layout.WidgetRoot("elevation").gameObject.activeSelf && hud.Profiles.IsDirty == dirtyBefore,
                "Elevation dock shortcut failed to close cleanly");

            string quickPath=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
            using (hud.Profiles.UseStoreForChecks(quickPath))
            {
                var profiles = hud.Profiles;
                var snapshot = hud.Layout.CaptureLayout();
                Require(tools.TogglePin("profiles"), "Cannot pin profiles");
                tools.ReloadShortcutsForChecks();
                Require(tools.IsPinned("profiles"), "Lost profile shortcut after reload");
                var key = tools.DockButton("profiles").transform;
                Require(key.Find("ProfileHold") == null, "Legacy ProfileHold ring should be removed");
                tools.DockButton("profiles").onClick.Invoke();
                Require(!hud.Layout.Editing && profiles.QuickOpen && profiles.Picking,
                    "Empty profile list did not open quick picker directly");
                hud.ActivateButton(profiles.ActiveModalRoot.Find("ManageProfiles").GetComponent<UnityEngine.UI.Button>());
                Require(hud.Layout.Editing && !profiles.ModalOpen, "Manage button did not enter editor");
                hud.Layout.EndEdit();
                var heart = Array.Find(snapshot.panels, p => p.id == "heart");
                heart.visible = true;
                Require(profiles.Store.TryAdd("A", snapshot, out var a), "Cannot save A");
                var other = AeroLayoutProfileStore.Clone(snapshot);
                Array.Find(other.panels, p => p.id == "heart").visible = false;
                Require(profiles.Store.TryAdd("B", other, out var b), "Cannot save B");

                void Touch(Vector3 tip) => hud.DirectTouch.Sample(true, tip, false, default, .1f);
                var press = key.position + key.forward * .002f;
                Touch(key.position - key.forward * .035f);
                Touch(press);
                Require(profiles.QuickOpen && profiles.Picking && !hud.Layout.Editing,
                    "Single direct touch did not open quick profile picker immediately");
                Touch(key.position - key.forward * .035f);
                Touch(press);
                Require(!profiles.QuickOpen && !profiles.ModalOpen,
                    "Second direct touch did not close quick profile picker");
                hud.DirectTouch.Sample(false, default, false, default, .02f);

                void Aim(Vector3 point, bool pressed)
                {
                    AeroHandRayChecks.Frame(MetaAimHand.left, eye.position, Quaternion.LookRotation(point - eye.position), pressed, eye.parent);
                    hud.ProcessInput();
                }
                Aim(key.position, false);
                Aim(key.position, true);
                Require(profiles.QuickOpen && profiles.Picking,
                    "Single ray pinch did not open quick profile picker immediately");
                AeroHandRayChecks.Set(MetaAimHand.left, false, false, Vector3.zero, Quaternion.identity);
                hud.ProcessInput();
                hud.ActivateButton(profiles.ActiveModalRoot.Find("DismissPicker").GetComponent<UnityEngine.UI.Button>());

                hud.Layout.OpenSelection(Camera.main.transform.forward, new Vector2(380, 200), 3);
                var oldPos = hud.Widgets.CatalogRoot.position;
                hud.Widgets.CatalogRoot.position = Camera.main.transform.position - Camera.main.transform.forward;
                profiles.OpenPicker();
                Require(Camera.main.WorldToViewportPoint(profiles.ActiveModalRoot.position).z > 0, "Picker behind user");
                hud.ActivateButton(profiles.ActiveModalRoot.Find("DismissPicker").GetComponent<UnityEngine.UI.Button>());
                Require(hud.Layout.HasDailyDraggable && !profiles.ModalOpen, "Picker cancel lost temporary zoom");
                hud.Widgets.CatalogRoot.position = oldPos;

                profiles.OpenPicker();
                AeroJourneyCapture.Save("Logs/Preview/settings-Picker.png");
                Require(!profiles.ActiveModalRoot.Find("ProfileRow1").GetComponent<UnityEngine.UI.Button>().interactable,
                    "Active row B should not be interactable");
                var choice = profiles.ActiveModalRoot.Find("ProfileRow0");
                var rayToChoice = new Ray(Camera.main.transform.position, choice.position - Camera.main.transform.position);
                Require(hud.Layout.Raycast(rayToChoice, 3f, out var choiceHit) && choiceHit.transform == choice,
                    "Picker blocked by scene");
                hud.ActivateButton(choiceHit.collider.GetComponent<UnityEngine.UI.Button>());
                Require(!hud.Layout.Editing && !profiles.QuickOpen && profiles.Store.Data.activeId == a.id &&
                    hud.Layout.WidgetRoot("heart").gameObject.activeSelf,
                    "Picker failed to switch B->A and return");

                tools.DockButton("profiles").onClick.Invoke();
                Require(profiles.QuickOpen && profiles.Picking, "Dock failed to reopen picker after switch");
                hud.ActivateButton(profiles.ActiveModalRoot.Find("ProfileRow1").GetComponent<UnityEngine.UI.Button>());
                Require(!hud.Layout.Editing && !profiles.QuickOpen && profiles.Store.Data.activeId == b.id &&
                    !hud.Layout.WidgetRoot("heart").gameObject.activeSelf,
                    "Repeat picker switch A->B failed");

                profiles.MarkChanged();
                tools.DockButton("profiles").onClick.Invoke();
                Require(profiles.QuickOpen && profiles.Picking, "Dirty layout failed to open picker");
                Require(!profiles.ActiveModalRoot.Find("ProfileRow1").GetComponent<UnityEngine.UI.Button>().interactable,
                    "Active row B should stay disabled while dirty");
                hud.ActivateButton(profiles.ActiveModalRoot.Find("ProfileRow0").GetComponent<UnityEngine.UI.Button>());
                Require(profiles.ModalOpen && !profiles.Picking && profiles.Store.Data.activeId == b.id,
                    "Dirty layout did not open confirm modal");
                AeroJourneyCapture.Save("Logs/Preview/settings-QuickConfirm.png");
                profiles.ResolveSwitch(false, true);
                Require(!hud.Layout.Editing && profiles.IsDirty && profiles.Store.Data.activeId == b.id,
                    "Cancel leaked editing");

                profiles.OpenPicker();
                hud.ActivateButton(profiles.ActiveModalRoot.Find("ProfileRow0").GetComponent<UnityEngine.UI.Button>());
                profiles.ResolveSwitch(true);
                Require(!hud.Layout.Editing && !profiles.IsDirty && profiles.Store.Data.activeId == a.id &&
                    hud.Layout.WidgetRoot("heart").gameObject.activeSelf, "Save and switch did not apply A");

                profiles.MarkChanged();
                profiles.OpenPicker();
                hud.ActivateButton(profiles.ActiveModalRoot.Find("ProfileRow1").GetComponent<UnityEngine.UI.Button>());
                profiles.ResolveSwitch(false);
                Require(!hud.Layout.Editing && profiles.Store.Data.activeId == b.id &&
                    !hud.Layout.WidgetRoot("heart").gameObject.activeSelf, "Discard failed to restore B");

                hud.OpenLayoutProfiles(); profiles.MarkChanged(); profiles.RequestActivate(a.id); profiles.ResolveSwitch(false, true);
                Require(hud.Layout.Editing, "Manual edit closed unexpectedly");
                hud.Layout.EndEdit();

                Directory.CreateDirectory(quickPath + ".tmp");
                try
                {
                    profiles.OpenPicker();
                    hud.ActivateButton(profiles.ActiveModalRoot.Find("ProfileRow0").GetComponent<UnityEngine.UI.Button>());
                    if (profiles.ModalOpen && !profiles.Picking) profiles.ResolveSwitch(false);
                    Require(!string.IsNullOrEmpty(profiles.Store.LastError) && profiles.Store.Data.activeId == b.id &&
                        !hud.Layout.WidgetRoot("heart").gameObject.activeSelf && !hud.Layout.Editing,
                        "Failed write lost active layout");
                    profiles.EndEditing();
                }
                finally { Directory.Delete(quickPath + ".tmp"); }
            }
            var elevRoot = hud.Layout.WidgetRoot("elevation");
            var elevAnchor = tools.ShortcutOrigin("elevation");
            Require(elevAnchor != null, "Missing elevation wrist origin for genie check");
            bool prevElev = elevRoot.gameObject.activeSelf;
            AeroWindowGenie.Cancel(elevRoot);
            if (prevElev) hud.Widgets.SetItemVisible("elevation", false);
            var origElevScale = elevRoot.localScale;
            var origElevPos = elevRoot.localPosition;
            bool oldForce = AeroWindowGenie.ForceAnimateForChecks;
            try
            {
                AeroWindowGenie.ForceAnimateForChecks = true;
                elevRoot.gameObject.SetActive(true);
                AeroWindowGenie.PlayOpenIf(elevRoot, elevAnchor);
                var genie = elevRoot.GetComponent<AeroWindowGenie>();
                Require(genie != null && genie.IsPlaying && !genie.IsClosing, "Genie open did not start");
                Require(Vector3.Distance(elevRoot.position, elevAnchor.position) < 0.01f,
                    "Genie open did not emit from wrist anchor");
                genie.StepForChecks(0.11f);
                Require(genie.IsPlaying, "Genie open finished too early");
                float openSx = elevRoot.localScale.x / origElevScale.x;
                float openSy = elevRoot.localScale.y / origElevScale.y;
                Require(openSx < openSy, $"Genie open lacked non-uniform stretch: sx={openSx:F2} sy={openSy:F2}");
                genie.StepForChecks(0.15f);
                Require(!genie.IsPlaying && Vector3.Distance(elevRoot.localScale, origElevScale) < 0.0001f &&
                    elevRoot.GetComponent<CanvasGroup>().alpha > 0.99f, "Genie open did not snap to exact rest pose");

                bool closeDone = false;
                AeroWindowGenie.PlayCloseIf(elevRoot, elevAnchor, () => { closeDone = true; elevRoot.gameObject.SetActive(false); });
                Require(genie.IsPlaying && genie.IsClosing, "Genie close did not start");
                var elevCol = elevRoot.GetComponent<BoxCollider>();
                Require(elevCol == null || !elevCol.enabled, "Genie close did not disable collider immediately");
                genie.StepForChecks(0.08f);
                float closeSx = elevRoot.localScale.x / origElevScale.x;
                float closeSy = elevRoot.localScale.y / origElevScale.y;
                Require(closeSx < closeSy, $"Genie close did not pinch narrow: sx={closeSx:F2} sy={closeSy:F2}");
                genie.StepForChecks(0.12f);
                Require(closeDone && !genie.IsPlaying && !elevRoot.gameObject.activeSelf &&
                    Vector3.Distance(elevRoot.localScale, origElevScale) < 0.0001f &&
                    elevRoot.GetComponent<CanvasGroup>().alpha > 0.99f &&
                    (elevCol == null || elevCol.enabled), "Genie close did not restore state and complete");

                elevRoot.gameObject.SetActive(true);
                AeroWindowGenie.PlayOpenIf(elevRoot, elevAnchor);
                genie.CancelImmediate();
                Require(!genie.IsPlaying && Vector3.Distance(elevRoot.localScale, origElevScale) < 0.0001f &&
                    elevRoot.GetComponent<CanvasGroup>().alpha > 0.99f, "CancelImmediate mid-open left stale state");

                bool cancelCloseDone = false;
                AeroWindowGenie.PlayCloseIf(elevRoot, elevAnchor, () => { cancelCloseDone = true; elevRoot.gameObject.SetActive(false); });
                genie.CancelImmediate();
                Require(cancelCloseDone && !genie.IsPlaying && !elevRoot.gameObject.activeSelf &&
                    Vector3.Distance(elevRoot.localScale, origElevScale) < 0.0001f &&
                    (elevCol == null || elevCol.enabled), "CancelImmediate mid-close failed");

                elevRoot.gameObject.SetActive(true);
                bool fallbackCloseDone = false;
                var startElevWorld = elevRoot.position;
                AeroWindowGenie.PlayCloseIf(elevRoot, null, () => { fallbackCloseDone = true; elevRoot.gameObject.SetActive(false); });
                Require(genie.IsPlaying && genie.IsClosing, "Hand-lowered fallback close did not animate");
                genie.StepForChecks(0.08f);
                Require(Vector3.Distance(elevRoot.position, startElevWorld) > 0.005f,
                    "Hand-lowered fallback close did not drift away");
                genie.StepForChecks(0.12f);
                Require(fallbackCloseDone && !elevRoot.gameObject.activeSelf && !genie.IsPlaying,
                    "Hand-lowered fallback close did not complete");

                var zoomRoot = hud.Layout.WidgetRoot("zoom");
                bool prevZoom = zoomRoot.gameObject.activeSelf;
                try
                {
                    hud.Layout.OpenSelection(eye.forward, new Vector2(360, 220), 3f,
                        eye.position + eye.forward * 1.2f, new Vector2(0.36f, 0.22f));
                    var zGenie = zoomRoot.GetComponent<AeroWindowGenie>();
                    Require(zGenie != null && zGenie.IsPlaying && !zGenie.IsClosing,
                        "Box-select morph open did not start");
                    float startDist = Vector3.Distance(zoomRoot.position, eye.position);
                    Require(startDist > 1.1f, $"Box-select morph did not start at selection frame: {startDist:F2}");
                    zGenie.StepForChecks(0.14f);
                    float midDist = Vector3.Distance(zoomRoot.position, eye.position);
                    Require(midDist < 1.15f && midDist > 0.66f,
                        $"Box-select morph mid-step distance unexpected: {midDist:F2}");
                    zGenie.StepForChecks(0.20f);
                    float endDist = Vector3.Distance(zoomRoot.position, eye.position);
                    Require(!zGenie.IsPlaying && Mathf.Abs(endDist - 0.62f) < 0.03f &&
                        zoomRoot.GetComponent<CanvasGroup>().alpha > 0.99f,
                        $"Box-select morph did not settle at 0.62m: {endDist:F2}");
                    var zoomRestScale = zoomRoot.localScale;
                    hud.Layout.CloseWidget("zoom");
                    Require(zGenie.IsPlaying && zGenie.IsClosing, "Box-select recede close did not start");
                    zGenie.StepForChecks(0.10f);
                    float recedeDist = Vector3.Distance(zoomRoot.position, eye.position);
                    Require(recedeDist > 0.66f && zoomRoot.localScale.x < zoomRestScale.x,
                        $"Box-select recede close did not push back and shrink: dist={recedeDist:F2}");
                    zGenie.StepForChecks(0.15f);
                    Require(!zGenie.IsPlaying && !zoomRoot.gameObject.activeSelf &&
                        Vector3.Distance(zoomRoot.localScale, zoomRestScale) < 0.0001f,
                        "Box-select recede close did not restore and deactivate");
                }
                finally
                {
                    AeroWindowGenie.Cancel(zoomRoot);
                    hud.Widgets.SetItemVisible("zoom", prevZoom);
                }
            }
            finally
            {
                AeroWindowGenie.ForceAnimateForChecks = oldForce;
                AeroWindowGenie.Cancel(elevRoot);
                elevRoot.localPosition = origElevPos;
                elevRoot.localScale = origElevScale;
                hud.Widgets.SetItemVisible("elevation", prevElev);
            }
            foreach (var label in tools.Root.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true))
            {
                label.ForceMeshUpdate();
                Require(!label.isTextOverflowing, "Right dock text overflows: " + label.name);
                foreach (char ch in label.text)
                    if (ch >= '\u3400' && ch <= '\u9fff')
                        Require(AeroUiFonts.Interface.HasCharacter(ch), "Static font lacks " + ch + " in " + label.name);
            }
        }
        finally
        {
            hud.Widgets.SetItemVisible("elevation", oldElev);
            tools.ResetShortcuts();
            if (hadPref) PlayerPrefs.SetString(AeroHandToolsEntry.ShortcutsPreferenceKey, savedPref);
            else PlayerPrefs.DeleteKey(AeroHandToolsEntry.ShortcutsPreferenceKey);
            PlayerPrefs.Save();
            tools.ReloadShortcutsForChecks();
            tools.Sample(false, Vector3.zero, Quaternion.identity, false, Vector3.zero, .02f);
            AeroHandRayChecks.Set(MetaAimHand.left, false, false, Vector3.zero, Quaternion.identity);
            AeroHandRayChecks.Set(MetaAimHand.right, false, false, Vector3.zero, Quaternion.identity);
        }
    }

    static int StereoDisparity(RenderTexture left, RenderTexture right)
    {
        var prev = RenderTexture.active;
        var texL = new Texture2D(256, 256, TextureFormat.RGB24, false);
        var texR = new Texture2D(256, 256, TextureFormat.RGB24, false);
        try
        {
            RenderTexture.active = left;
            texL.ReadPixels(new Rect((left.width - 256) / 2, (left.height - 256) / 2, 256, 256), 0, 0);
            texL.Apply();
            RenderTexture.active = right;
            texR.ReadPixels(new Rect((right.width - 256) / 2, (right.height - 256) / 2, 256, 256), 0, 0);
            texR.Apply();
            var pxL = texL.GetPixels32();
            var pxR = texR.GetPixels32();
            int diff = 0;
            for (int i = 0; i < pxL.Length; i++)
                if (Mathf.Abs(pxL[i].r - pxR[i].r) + Mathf.Abs(pxL[i].g - pxR[i].g) + Mathf.Abs(pxL[i].b - pxR[i].b) > 12)
                    diff++;
            return diff;
        }
        finally
        {
            RenderTexture.active = prev;
            UnityEngine.Object.DestroyImmediate(texL);
            UnityEngine.Object.DestroyImmediate(texR);
        }
    }

    static void Save(string name) => AeroJourneyCapture.Save(Path.Combine("Logs", "Preview", "0.26-" + name + ".png"));
}
