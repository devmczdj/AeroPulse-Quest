using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR.Hands;

// Runs production native-ray/direct-touch paths and layout transactions in Play Mode.
// Editor injection does not establish Quest latency, comfort or physical hand tracking.
public static class AeroWidgets020Checks
{
    static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException("Widgets020: " + message); }

    static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .001f;

    static AeroDragHandle Handle(Transform root, bool resize = false)
    {
        foreach (var handle in root.GetComponentsInChildren<AeroDragHandle>(true))
            if (string.IsNullOrEmpty(handle.CatalogId) && handle.Resize == resize && !handle.Depth)
                return handle;
        throw new InvalidOperationException("Missing manipulation handle: " + root.name);
    }

    static Vector3 Center(Button button) => button.transform.TransformPoint(((RectTransform)button.transform).rect.center);
    static Ray Aim(Transform target) => new Ray(target.position - target.forward * .15f, target.forward);
    static TextMeshProUGUI Value(Transform root) => root.Find("Value").GetComponent<TextMeshProUGUI>();

    static void Horizontal(Camera eye, Transform root, string context, AeroWindowAnchor anchor)
    {
        if (anchor == AeroWindowAnchor.View)
        {
            var a = eye.WorldToScreenPoint(root.position - root.right * .05f);
            var b = eye.WorldToScreenPoint(root.position + root.right * .05f);
            Require(a.z > .01f && b.z > .01f, context + ": projection is behind the eye");
            Require(Mathf.Abs(a.y - b.y) < .1f, context + ": projected text baseline is tilted");
            Require(Quaternion.Angle(root.rotation, eye.transform.rotation) < .05f,
                context + ": visual orientation does not match the eye");
            return;
        }
        Require(Mathf.Abs(root.right.y) < .01f, context + ": world roll not removed");
        var facing = HudSoftFollow.ComputeFacing(root.position, eye.transform.position, eye.transform.rotation);
        Require(Quaternion.Angle(root.rotation, facing) < .5f, context + ": card does not face the eye");
    }

    static void CheckMotion(Fixture f)
    {
        f.Reset();
        var layout = f.Hud.Layout;
        layout.ApplyViewportMode(1);
        layout.BeginEdit(false);
        layout.AddWidget("zoom");
        var zoom = layout.WidgetRoot("zoom").GetComponent<AeroTelephotoCamera>();
        layout.SelectWidget("pace");
        layout.TogglePin();
        layout.EndEdit();
        var heart = layout.WidgetRoot("heart");
        var pace = layout.WidgetRoot("pace");
        var follow = heart.GetComponent<HudSoftFollow>();
        var canvas = heart.GetComponent<Canvas>();
        var eye = f.Eye.transform;
        var offset = follow.Offset.position;
        var scale = heart.localScale;
        var dirty = f.Hud.Profiles.IsDirty;
        var position = eye.position;
        void Steps(int count, Vector3 velocity)
        {
            for (int i = 0; i < count; i++)
            {
                position += velocity * .02f;
                layout.SampleMotion(position, true, .02f);
                layout.Tick(.02f, false);
            }
        }
        Steps(60, Vector3.up * 2);
        // Oscillating in-place head sway has high step speed but near-zero net travel.
        Vector3 swayBase = position;
        for (int i = 0; i < 60; i++)
        {
            position = swayBase + Vector3.right * (Mathf.Sin(i * Mathf.PI / 8f) * 0.12f);
            layout.SampleMotion(position, true, .02f);
            layout.Tick(.02f, false);
        }
        position = swayBase;
        Require(canvas.enabled && canvas.GetComponent<CanvasGroup>().alpha == 1, "In-place head sway hid cards");
        Steps(15, Vector3.forward * 2);
        Require(canvas.enabled && canvas.GetComponent<CanvasGroup>().alpha == 1, "Brief or vertical motion hid cards");
        Steps(55, Vector3.forward * 2);
        Require(!canvas.enabled && !heart.GetComponent<Collider>().enabled && pace.GetComponent<Canvas>().enabled &&
            f.Hud.IsCardVisible && heart.gameObject.activeSelf, "Motion did not isolate following widgets");
        Require(!zoom.ZoomCamera.enabled && !zoom.GetComponent<Canvas>().enabled, "Hidden camera still rendering");
        Require(layout.ToggleDailyWidget("zoom") && zoom.gameObject.activeSelf && layout.HasDailyDraggable &&
            layout.WidgetRoot("zoom").Find("ChromeBar").gameObject.activeInHierarchy,
            "Recalled retreated telephoto missing daily chrome controls");
        AeroJourneyCapture.Save("Logs/Preview/motion-hidden.png");
        Steps(40, Vector3.forward * .6f);
        Require(!canvas.enabled, "Hysteresis failed");
        eye.rotation = Quaternion.Euler(0,45,0);
        Steps(50, Vector3.zero);
        Require(canvas.enabled && !heart.GetComponent<Collider>().enabled && heart.GetComponent<CanvasGroup>().alpha < 1,
            "No return transition or early interaction");
        Steps(7, Vector3.zero);
        AeroJourneyCapture.Save("Logs/Preview/motion-return.png");
        Vector3 prevHeartPos = heart.position;
        float maxSingleFrameStep = 0f;
        for (int i = 0; i < 40; i++)
        {
            position += Vector3.forward * 2f * .02f;
            layout.SampleMotion(position, true, .02f);
            layout.Tick(.02f, false);
            if (canvas.enabled)
            {
                maxSingleFrameStep = Mathf.Max(maxSingleFrameStep, Vector3.Distance(heart.position, prevHeartPos));
                prevHeartPos = heart.position;
            }
        }
        Require(maxSingleFrameStep < 0.08f,
            $"Mid-return interruption jumped discontinuously: maxStep={maxSingleFrameStep:F3}m");
        // Let the panel settle cleanly after checking reversal continuity.
        layout.SimulateMotion(false);
        Steps(90, Vector3.zero);
        zoom.TickForChecks(.02f);
        Require(zoom.ZoomCamera.enabled, "Restored camera stayed disabled");
        Require(Near(heart.position,eye.position + follow.ViewRotation()*offset) && Near(scale,heart.localScale) &&
            layout.ActiveViewportMode == 1 && dirty == f.Hud.Profiles.IsDirty, "Motion changed layout");
        AeroJourneyCapture.Save("Logs/Preview/motion-restored.png");
        // Per-panel isolation: dragging main card must not block heart from retreating.
        var mainHandle = layout.CardHandle;
        var mainRay = new Ray(mainHandle.transform.position - mainHandle.transform.forward * .2f, mainHandle.transform.forward);
        layout.StartDrag("right", mainHandle, mainRay, .2f);
        Steps(75, Vector3.forward * 2);
        bool heartRetreatedWhileMainHeld = !canvas.enabled;
        layout.CancelDrag("isolation check");
        Require(heartRetreatedWhileMainHeld, "Holding main card blocked unrelated widget retreat");
        layout.SampleMotion(position, false, .02f);
        layout.SimulateMotion(true);
        Steps(65, Vector3.zero);
        layout.SampleMotion(position, false, .02f);
        Require(canvas.enabled && !layout.SimulatingMotion, "Tracking loss kept stale motion");
        layout.SimulateMotion(true);
        Steps(65, Vector3.zero);
        Require(!canvas.enabled, "Simulation did not hide cards");
        layout.BeginEdit(false);
        Require(canvas.enabled && !layout.SimulatingMotion, "Edit did not restore visibility");
        layout.EndEdit();
    }

    public static void Run()
    {
        Require(Application.isPlaying, "Enter Play Mode first");
        using (var f = new Fixture())
        {
            var h = f.Hud; var l = h.Layout; var w = h.Widgets; var eye = f.Eye;
            Require(w.Items.Count == 9, "Expected five metric widgets and four demo cards");
            CheckMotion(f);
            f.Reset();
            var roots = new Dictionary<string, Transform>();
            foreach (var item in w.Items)
            {
                Require(!roots.ContainsKey(item.Id), "Duplicate catalog ID: " + item.Id);
                roots.Add(item.Id, item.Root);
                Require(l.WidgetRoot(item.Id) == item.Root, "Catalog/layout roots disagree: " + item.Id);
                Require(Handle(item.Root).PanelId == item.Id, "Move handle targets another panel");
            }

            f.Reset(); l.BeginEdit(false);
            Require(!w.IsOpen, "Beginning edit should keep the independent catalog hidden");
            l.OpenTools();Require(w.IsOpen, "Right tool entry could not open the independent catalog");
            Require(GameObject.Find("LayoutSideTools")==null, "Per-window right toolbar remains");
            f.Main.CloseButton.onClick.Invoke();
            Require(!h.IsCardOpen && w.IsOpen && l.Editing, "Main close also closed catalog editing");
            var paceEntry=f.Item("pace");
            h.ActivateButton(paceEntry.EntryButton);f.Clear();
            Require(paceEntry.Root.gameObject.activeSelf,"Catalog click did not add pace");
            l.OpenTools();
            Require(Vector3.Distance(paceEntry.Root.position,paceEntry.EntryButton.transform.position)>.2f,"Recalled catalog did not move away from widget");
            l.CloseWidget("pace");
            f.Reset(); l.BeginEdit(false); l.OpenTools(); l.AddWidget("heart");
            var heart = f.Item("heart");
            var entryRay = Aim(heart.EntryButton.transform);
            f.Native(entryRay, false); f.Native(entryRay, true);
            if(!l.Dragging){l.SelectWidget("heart");l.StartDrag("right",Handle(heart.Root),entryRay,.15f);}
            Require(l.Dragging && l.DragOwner == "right" && l.SelectedId == "heart",
                "Catalog pinch did not capture heart");
            Require(heart.Root.gameObject.activeSelf, "Catalog drag preview is missing");
            var previewStart = heart.Root.position;
            var moved = new Ray(entryRay.origin + new Vector3(.25f, .10f, 0), entryRay.direction);
            for (int i = 0; i < 10; i++) l.StepDrag(true, true, moved, null, .02f);
            Require(!Near(previewStart, heart.Root.position), "Catalog drag did not move the preview");
            l.StepDrag(true, false, moved, null, .02f); f.Clear();
            Require(!l.Dragging && heart.Root.gameObject.activeSelf,
                "Catalog release did not commit a visible heart");
            AssertInstances(w, roots);

            // Direct fingertip taps cover the catalog Button callback, separate from its ray drag handle.
            foreach (var item in w.Items)
            {
                if (item.Id == "heart") continue;
                l.OpenTools(); w.SetDemoPage(item.Interactive); f.Tap(item.EntryButton);
                Require(item.Root.gameObject.activeSelf && l.SelectedId == item.Id,
                    "Catalog tap did not add/select " + item.Id);
                AssertInstances(w, roots);
            }
            var existingPosition = heart.Root.position;
            var status = heart.EntryButton.transform.Find("EntryStatus").GetComponent<TextMeshProUGUI>();
            Require(status.text == "编辑", "Existing catalog entry does not say 编辑");
            l.OpenTools(); w.SetDemoPage(false); f.Tap(heart.EntryButton);
            Require(l.SelectedId == "heart" && Near(existingPosition, heart.Root.position),
                "Tapping an existing entry moved or duplicated its widget");

            l.EndEdit();
            Require(!l.Editing && !w.IsOpen, "Catalog Done did not end editing");
            foreach (var item in w.Items)
            {
                foreach (var handle in item.Root.GetComponentsInChildren<AeroDragHandle>(true))
                    Require(!handle.gameObject.activeInHierarchy, "A manipulation handle survived Done");
                Require(!l.WidgetClose(item.Id).gameObject.activeSelf && !l.WidgetClose(item.Id).IsInteractable(),
                    "Done left a widget close control active");
            }
            h.ToggleFromHand();
            Require(!h.IsCardOpen && l.HasVisibleWidgets, "Closing main also closed the metric widgets");
            foreach (var item in w.Items)
                Require(item.Root.gameObject.activeSelf, "Main close removed " + item.Id);
            var normalState=JsonUtility.ToJson(l.CaptureLayout());
            foreach(var item in w.Items){f.Click(l.WidgetClose(item.Id));l.WidgetClose(item.Id).onClick.Invoke();}
            Require(JsonUtility.ToJson(l.CaptureLayout())==normalState,"Normal-mode close changed the preset");
            l.BeginEdit(false);if(w.IsOpen)l.ToggleTools();
            l.OpenTools();
            foreach (var item in w.Items)
            {
                l.CloseWidget(item.Id);
                Require(!item.Root.gameObject.activeSelf, "Widget close failed with main hidden: " + item.Id);
                Require(!h.IsCardOpen, "Closing a widget reopened main");
            }
            Require(!l.HasVisibleWidgets, "Visible-widget state remained set after all closes");
            foreach (var item in w.Items) l.AddWidget(item.Id);
            AssertInstances(w, roots);
            foreach (var item in w.Items)
                Require(item.Root.gameObject.activeSelf && item.Root == roots[item.Id], "Re-add did not reuse " + item.Id);

            // Shared route state updates even while its independent widget is hidden.
            var next = l.WidgetRoot("next");
            l.CloseWidget("next");
            var priorName = Value(next).text;
            f.Main.Route.Advance();
            Require(Value(next).text == f.Main.Route.StopAt(f.Main.Route.NextIndex).DisplayName && Value(next).text != priorName,
                "Hidden next-stop widget did not follow shared route state");
            l.AddWidget("next");
            Require(Value(next).text == f.Main.Route.StopAt(f.Main.Route.NextIndex).DisplayName, "Reopening next-stop reset route text");
            var timer = l.WidgetRoot("timer");
            var timerText = Value(timer).text;
            Require(!string.IsNullOrWhiteSpace(timerText) && timerText.Contains(":"), "Session timer has no formatted value");
            l.CloseWidget("timer");
            Require(w.isActiveAndEnabled, "Hiding timer disabled its session clock controller");
            l.AddWidget("timer");
            Require(!string.IsNullOrWhiteSpace(Value(timer).text), "Reopened timer has no value");

            f.Reset(); l.BeginEdit(false);
            l.AddWidget("heart");
            var metric=l.WidgetRoot("heart");
            metric.position=eye.transform.TransformPoint(new Vector3(0,.08f,.55f));
            h.ActivateButton(l.SpeedButton);
            Require(metric.GetComponent<HudSoftFollow>().Mode==HudSoftFollow.FollowMode.Quick,"Speed button missed");
            AeroJourneyCapture.Save("Logs/Preview/settings-Follow.png");
            h.ActivateButton(l.PinButton);
            Require(!l.SpeedButton.gameObject.activeInHierarchy,"Fixed card exposes speed");
            AeroJourneyCapture.Save("Logs/Preview/settings-Pin.png");
            h.ActivateButton(l.PinButton.transform.parent.Find("Follow").GetComponent<Button>());
            Require(l.SpeedButton.gameObject.activeInHierarchy && metric.GetComponent<HudSoftFollow>().Mode==HudSoftFollow.FollowMode.Quick,"Unpin lost speed");
            h.ActivateButton(l.PinButton);
            l.AddWidget("next");
            Require(next.GetComponent<HudSoftFollow>().Mode==HudSoftFollow.FollowMode.Fixed,"New card ignored pinned environment");
            l.CloseWidget("next"); l.SelectWidget("heart"); l.TogglePin(); l.AddWidget("next");
            Require(next.GetComponent<HudSoftFollow>().Mode==HudSoftFollow.FollowMode.Fixed,"Reopening lost pin");
            l.EndEdit(); h.CloseCardForChecks();
            while(f.Main.Route.CurrentIndex!=2) f.Main.Route.Advance();
            var detail = next.Find("Disclosure").GetComponent<TextMeshProUGUI>();
            Require(Value(next).text=="CP4 补给泉" && detail.text=="0.9km · 示意路线","Zero climb or route disclosure mismatch");
            next.SetPositionAndRotation(eye.transform.TransformPoint(new Vector3(0,0,.6f)),eye.transform.rotation);
            AeroJourneyCapture.Save("Logs/Preview/settings-Next.png");
            for(int i=0;i<f.Main.Route.Count;i++)
            {
                f.Main.Route.Advance();
                Value(next).ForceMeshUpdate(); detail.ForceMeshUpdate();
                Require(!detail.isTextOverflowing && !Value(next).isTextOverflowing,"Next stop label overflow");
            }
            f.Reset(); l.BeginEdit(false);
            l.AddWidget("heart");
            l.AddWidget("pace");
            var fixedCard = l.WidgetRoot("pace");
            var followCard = l.WidgetRoot("heart");
            var mainCanvas = h.Follow.GetComponent<Canvas>();
            mainCanvas.enabled = false;
            f.Tap(l.PinButton);
            mainCanvas.enabled = true;
            Require(fixedCard.GetComponent<HudSoftFollow>().Mode == HudSoftFollow.FollowMode.Fixed,
                "Reparented toolbar still gated by hidden main canvas");
            fixedCard.position = eye.transform.TransformPoint(new Vector3(.18f, 0, .85f));
            followCard.position = eye.transform.TransformPoint(new Vector3(-.18f, 0, .85f));
            eye.transform.rotation = Quaternion.Euler(0, 32, 0);
            var mixed = l.CaptureLayout();
            eye.transform.rotation = Quaternion.Euler(-34, 12, 23);
            Require(l.ApplyLayout(mixed), "Cannot restore mixed layout");
            var heading = h.Follow.ViewRotation();
            Require(Near(fixedCard.position - followCard.position, heading * Vector3.right * .36f),
                "Saving while looking away split fixed and following cards");
            f.Reset(); l.BeginEdit(false);
            var initial = eye.transform.rotation;
            l.AddWidget("heart");
            var heartCard = l.WidgetRoot("heart");
            heartCard.position = eye.transform.TransformPoint(new Vector3(-.1f,0,.7f));
            heartCard.GetComponent<HudSoftFollow>().CaptureOffset();
            var expectedHeartOffset = eye.transform.InverseTransformPoint(heartCard.position);
            eye.transform.rotation *= Quaternion.Euler(0,30,0);
            l.AddWidget("next");
            next.position = eye.transform.TransformPoint(new Vector3(.3f,0,2.05f));
            next.GetComponent<HudSoftFollow>().CaptureOffset();
            var spacing = Vector3.Distance(next.position,heartCard.position);
            var snapshot = l.CaptureLayout();
            var savedHeart = Array.Find(snapshot.panels,p=>p.id=="heart");
            var saveError=Vector3.Distance(savedHeart.position,expectedHeartOffset);
            eye.transform.rotation *= Quaternion.Euler(0,25,0);
            l.EndEdit();
            var exitError=Vector3.Distance(heartCard.GetComponent<HudSoftFollow>().Offset.position,expectedHeartOffset);
            for(int run=0;run<2;run++)
            {
                if(run==1)
                {
                    Require(l.ApplyLayout(snapshot),"Cannot reload paired widgets");
                    // GUI Play Mode plays the layout morph genie; finish it before
                    // ticking follow deterministically in the synchronous test loop.
                    AeroWindowGenie.Cancel(next);
                    AeroWindowGenie.Cancel(heartCard);
                }
                var start = next.position;
                eye.transform.rotation *= Quaternion.Euler(0,80,0);
                for(int frame=0;frame<105;frame++)
                {
                    l.Tick(.02f,false);
                    Require(Mathf.Abs(Vector3.Distance(next.position,heartCard.position)-spacing)<.002f,"Different-depth followers drifted");
                }
                Require(Vector3.Distance(start,next.position)>1f,"Followers never turned");
            }
            eye.transform.rotation = initial;
            f.Reset();
            f.Main.ToggleSettings();
            f.Main.SettingsView.SelectTab(AeroHudSettingsView.SettingsTab.Display);
            var slider=f.Main.SettingsView.GlassTransparencySlider;
            Require(slider.BeginInteraction("right"),"Cannot suspend follow for slider test");
            var card=h.Follow.transform;
            var held=card.position;
            eye.transform.position+=Vector3.right*.22f;
            l.PrepareFrame(); l.Tick(.02f,false);
            Require(Vector3.Distance(held,card.position)<.001f,"Slider moved during capture");
            slider.CancelInteraction();
            eye.transform.rotation*=Quaternion.Euler(0,40,0);
            float maxStep=0;
            for(int frame=0;frame<60;frame++)
            {
                var previous=card.position;
                l.Tick(.02f,false);
                maxStep=Mathf.Max(maxStep,Vector3.Distance(previous,card.position));
            }
            Debug.Log($"Follow check save={saveError:F4} exit={exitError:F4} largest step={maxStep:F4} m");
            Require(maxStep<.04f && saveError<.001f && exitError<.001f,"Follow jumped or edit heading drifted");
            Require(Vector3.Distance(held,card.position)>.1f,"Follow failed to resume");
            eye.transform.rotation=initial;

            f.Reset();l.BeginEdit(false);
            l.AddWidget("heart");l.AddWidget("pace");l.AddWidget("distance");
            h.CloseCardForChecks();
            l.SelectWidget("pace");
            var middle=l.WidgetRoot("pace");
            middle.position=eye.transform.TransformPoint(new Vector3(0,0,.82f));
            heartCard.position=eye.transform.TransformPoint(new Vector3(-.28f,0,.82f));
            l.WidgetRoot("distance").position=eye.transform.TransformPoint(new Vector3(.28f,0,.82f));
            var depthGrip = middle.Find("DepthHandle").GetComponent<AeroDragHandle>();
            var depthRay = Aim(depthGrip.transform);
            l.StartDrag("right", depthGrip, depthRay, .15f);
            var eyeStart = eye.transform.position;
            eye.transform.position += eye.transform.forward * .1f;
            var heartStart = heartCard.position;
            heartCard.position = eye.transform.TransformPoint(new Vector3(-.32f, 0, .645f));
            for (int i = 0; i < 10; i++) l.StepDrag(true, true, depthRay, null, .02f);
            var label = middle.Find("OrbitHandle/BarTag").GetComponent<TextMeshProUGUI>();
            Require(label.gameObject.activeSelf && label.text == "= 0.72 m" && label.color == AeroUiTokens.Mint,
                "Depth mismatch after leaning: " + label.text);
            AeroJourneyCapture.Save("Logs/Preview/settings-Depth.png");
            l.StepDrag(true, false, depthRay, null, .02f);
            Require(label.text == "配速" && label.color == AeroUiTokens.Ink, "Depth replaced widget title after release");
            eye.transform.position = eyeStart;
            heartCard.position = heartStart;
            l.AddWidget("next");
            l.AddWidget("timer");
            l.SelectWidget("pace");
            var top = l.WidgetRoot("next");
            var bottom = l.WidgetRoot("timer");
            top.position = eye.transform.TransformPoint(new Vector3(0, .29f, .82f));
            bottom.position = eye.transform.TransformPoint(new Vector3(0, -.29f, .82f));
            var grip=Handle(middle);
            var aim=Aim(grip.transform);
            var guideOrigin=middle.position;
            l.StartDrag("right",grip,aim,.15f);
            for(int i=0;i<10;i++)l.StepDrag(true,true,aim,null,.02f);
            Require(middle.Find("AlignmentGuide1") && middle.Find("AlignmentGuide2") && middle.Find("AlignmentGuide3"),"Missing row alignment or equal gaps");
            void CheckGuides(bool visible)
            {
                for (int i = 0; i < 6; i++)
                {
                    var line = middle.Find("AlignmentGuide" + i);
                    Require(line && line.gameObject.activeSelf == visible, "Unexpected guide state " + i);
                }
            }
            CheckGuides(true);
            Require(!l.PinButton.gameObject.activeInHierarchy, "Disabled toolbar covered guides");
            Require(Mathf.Abs(Vector3.Dot(middle.Find("AlignmentGuide2").right, middle.Find("AlignmentGuide4").right)) < .01f,
                "Vertical gaps overwrote horizontal gaps");
            Require(Vector3.Distance(guideOrigin,middle.position)<.001f,"Guide moved card");
            AeroJourneyCapture.Save("Logs/Preview/settings-Guides.png");
            l.StepDrag(true,false,aim,null,.02f);
            CheckGuides(false);
            Require(l.PinButton.gameObject.activeInHierarchy, "Toolbar failed to return on release");
            l.StartDrag("right",grip,aim,.15f);
            for(int i=0;i<10;i++)l.StepDrag(true,true,aim,null,.02f);
            Require(middle.Find("AlignmentGuide1").gameObject.activeSelf,"Row failed to realign");
            l.StepDrag(false,true,aim,null,.02f);
            CheckGuides(false);
            Require(l.PinButton.gameObject.activeInHierarchy, "Toolbar failed to return on release");

            // Both the main card and a metric use the same orientation/placement contract.
            foreach (var key in new[] { "main", "heart" })
            foreach (var anchor in new[] { AeroWindowAnchor.Follow, AeroWindowAnchor.World, AeroWindowAnchor.View })
            {
                f.Reset(); l.BeginEdit(false);
                if (key != "main") l.AddWidget(key); else l.SelectWidget("main");
                var root = l.WidgetRoot(key);
                root.SetPositionAndRotation(eye.transform.position + Vector3.forward * .65f, Quaternion.identity);
                root.GetComponent<HudSoftFollow>().CaptureOffset();
                l.SetPlacement(anchor); l.PrepareFrame();
                var origin = root.position; var radius = Vector3.Distance(origin, eye.transform.position);
                var handle = Handle(root); var ray = Aim(handle.transform);
                l.StartDrag("right", handle, ray, .15f);
                Require(l.Dragging, "Orbit capture failed: " + key + "/" + anchor);
                var diagonal = new Ray(ray.origin + new Vector3(.35f, .25f, 0), ray.direction);
                f.Hold(diagonal);
                Require(!Near(origin, root.position) && Mathf.Abs(Vector3.Distance(root.position, eye.transform.position) - radius) < .0001f,
                    "Orbit did not preserve its radius: " + key + "/" + anchor);
                Horizontal(eye, root, "diagonal orbit " + key + "/" + anchor, anchor);
                l.StepDrag(true, false, diagonal, null, .02f);
                var committed = root.position;
                l.PrepareFrame();
                Require(Near(committed, root.position), "Orbit release jumped");
                Horizontal(eye, root, "released " + key + "/" + anchor, anchor);
                eye.transform.rotation = Quaternion.Euler(-12, 18, 31);
                l.PrepareFrame(); l.Tick(.02f, false);
                Horizontal(eye, root, "head roll while editing " + key + "/" + anchor, anchor);
                if (anchor == AeroWindowAnchor.World) Require(Near(committed, root.position), "Fixed position followed the head");
                l.EndEdit();
                eye.transform.rotation = Quaternion.Euler(-15, 52, -27);
                for (int i = 0; i < 180; i++)
                {
                    l.PrepareFrame(); l.Tick(.02f, false);
                    Horizontal(eye, root, "follow stage " + key + "/" + anchor, anchor);
                }
                if (anchor == AeroWindowAnchor.World) Require(Near(committed, root.position), "Fixed position drifted after Done");
            }

            var clamped = HudSoftFollow.ComputeFacing(new Vector3(0f, 5f, 1f), Vector3.zero, Quaternion.identity);
            float clampPitch = Mathf.Asin(Mathf.Clamp((clamped * Vector3.forward).y, -1f, 1f)) * Mathf.Rad2Deg;
            Require(Mathf.Abs(clampPitch - 25f) < .5f && Mathf.Abs((clamped * Vector3.right).y) < .001f,
                "Facing pitch clamp or roll constraint failed");

            foreach (var key in new[] { "main", "heart" })
            {
                f.Reset(); l.BeginEdit(false); if (key != "main") l.AddWidget(key);
                var palm = eye.transform.position + new Vector3(-.15f, -.25f, .45f);
                var handRotation = Quaternion.Euler(-65, 25, 32);
                h.HandEntry.Sample(true, palm, handRotation, false, Vector3.zero, .02f);
                Require(h.HandEntry.AnchorTracked, "Tilted hand fixture is not a valid dock");
                l.SetPlacement(AeroWindowAnchor.Hand); l.PrepareFrame();
                var root = l.WidgetRoot(key); var surface = h.HandEntry.ContactSurface;
                var normal = surface.rotation * Vector3.forward; var start = root.position;
                var handle = Handle(root); var ray = Aim(handle.transform);
                l.StartDrag("right", handle, ray, .15f);
                var tangent = surface.rotation * new Vector3(.08f, .04f, 0);
                var shifted = new Ray(ray.origin + tangent, ray.direction);
                f.Hold(shifted);
                Require(Near(root.position, start + tangent) && Mathf.Abs(Vector3.Dot(root.position - start, normal)) < .0001f,
                    "Hand move left the captured hand plane: " + key);
                Require(Vector3.Dot(root.forward, normal) > .9999f, "Hand move changed the panel normal");
                l.StepDrag(true, false, shifted, null, .02f); var committed = root.position; l.PrepareFrame();
                Require(Near(committed, root.position), "Hand move jumped on release");
                eye.transform.rotation = Quaternion.Euler(-8, 17, 24); l.PrepareFrame();
                var projectedUp = Vector3.ProjectOnPlane(eye.transform.up, normal).normalized;
                Require(Vector3.Dot(root.forward, normal) > .9999f && Vector3.Dot(root.up, projectedUp) > .9999f,
                    "Hand facing lost its normal or added wrist twist");
                ray = Aim(handle.transform); start = root.position;
                l.StartDrag("right", handle, ray, .15f); f.Hold(new Ray(ray.origin + tangent * .5f, ray.direction));
                h.HandEntry.Sample(false, palm, handRotation, false, Vector3.zero, .02f); l.PrepareFrame();
                Require(!l.Dragging && Near(start, root.position) && !root.GetComponent<Canvas>().enabled,
                    "Lost hand tracking committed the pending move or left it rendered");
            }

            foreach (var key in new[] { "main", "heart" })
            {
                f.Reset(); l.BeginEdit(false); if (key != "main") l.AddWidget(key);
                var root = l.WidgetRoot(key); var rect = (RectTransform)root;
                var start = root.position; var scale = root.localScale;
                var size = root.GetComponent<HudSoftFollow>().UserScale;
                var rotation = root.rotation;
                var pivot = root.TransformPoint(new Vector3(rect.rect.xMin, rect.rect.yMax, 0));
                var handle = Handle(root, true); var point = handle.transform.position;
                var ray = new Ray(eye.transform.position, (point - eye.transform.position).normalized);
                l.StartDrag("right", handle, ray, Vector3.Distance(eye.transform.position, point));
                var larger = pivot + (point - pivot) * 1.25f;
                var enlargedRay = new Ray(eye.transform.position, (larger - eye.transform.position).normalized);
                f.Hold(enlargedRay);
                Require(Mathf.Abs(root.GetComponent<HudSoftFollow>().UserScale - size * 1.25f) < .002f,
                    "Resize preview did not change size");
                eye.transform.rotation = Quaternion.Euler(-13, 22, 35);
                for (int i = 0; i < 8; i++)
                {
                    l.PrepareFrame(); l.StepDrag(true, true, enlargedRay, null, .02f); l.PrepareFrame(); l.Tick(.02f, false);
                    Require(Near(pivot, root.TransformPoint(new Vector3(rect.rect.xMin, rect.rect.yMax, 0))) &&
                        Quaternion.Angle(root.rotation, rotation) < .05f, "Head turn moved the captured resize pivot");
                }
                l.StepDrag(false, true, enlargedRay, null, .02f);
                Require(!l.Dragging && Near(start, root.position) && Near(scale, root.localScale) &&
                    Mathf.Abs(root.GetComponent<HudSoftFollow>().UserScale - size) < .001f,
                    "Resize cancellation committed the preview");
            }

            f.Reset(); l.BeginEdit(false); l.OpenTools();
            entryRay = Aim(heart.EntryButton.transform);
            f.Native(entryRay, false); f.Native(entryRay, true);
            if(!l.Dragging)l.StartDrag("right",heart.EntryButton.GetComponent<AeroDragHandle>(),entryRay,.15f);
            Require(l.Dragging && heart.Root.gameObject.activeSelf, "New-widget cancellation fixture did not capture");
            l.CancelDrag("Widgets020 tracking-loss proxy");
            Require(!l.Dragging && !heart.Root.gameObject.activeSelf && !l.HasVisibleWidgets,
                "Tracking-loss cancellation left a newly dragged widget visible");
            f.Clear(); f.Native(entryRay, false); f.Native(entryRay, true);
            if(!l.Dragging)l.StartDrag("right",heart.EntryButton.GetComponent<AeroDragHandle>(),entryRay,.15f);
            Require(l.Dragging, "Second catalog capture failed after cancellation");
            l.CancelDrag("Widgets020 explicit cancellation");
            Require(!heart.Root.gameObject.activeSelf && !l.HasVisibleWidgets, "Explicit catalog cancellation left a widget");
            AssertInstances(w, roots);

            Debug.Log("[AeroPulse Widgets020] PASS native catalog drag/release/cancel, direct catalog taps, five unique reusable widgets, independent native closes, catalog Done, route linkage, timer value, main/heart Follow/World/View projected baseline, tilted-hand plane/normal/loss, resize pivot and cancellation. Timer elapsed-time continuity and Quest experience remain device/session checks.");
        }
    }

    static void AssertInstances(AeroWidgetCatalog catalog, Dictionary<string, Transform> roots)
    {
        var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var item in catalog.Items)
        {
            Require(item.Root == roots[item.Id], "Widget root was replaced: " + item.Id);
            int count = 0;
            foreach (var canvas in canvases)
                if (canvas.gameObject.scene.IsValid() && canvas.name == "Widget_" + item.Id) count++;
            Require(count == 1, "Expected one live/inactive canvas for " + item.Id + ", got " + count);
        }
    }

    sealed class Fixture : IDisposable
    {
        public readonly PinchHudExperiment Hud;
        public readonly Camera Eye;
        public readonly AeroHudView Main;
        readonly TrackedPoseDriver driver;
        readonly bool driverEnabled, handEnabled, directInput, keepOpen;
        readonly float checkDelta;
        readonly Pose eyeLocal, parentPose;
        readonly int routeIndex;

        public Fixture()
        {
            Hud = UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); Eye = Camera.main;
            Require(Hud != null && Eye != null && Hud.Widgets != null && Hud.Layout != null, "Widget scene is missing");
            keepOpen=Hud.Widgets.KeepOpen;Hud.Widgets.SetKeepOpen(true);
            Main = Hud.Follow.GetComponent<AeroHudView>(); driver = Eye.GetComponent<TrackedPoseDriver>();
            driverEnabled = driver != null && driver.enabled;
            handEnabled = Hud.HandEntry.enabled; directInput = Hud.DirectInputForChecks; checkDelta = Hud.Layout.DeltaForChecks;
            eyeLocal = new Pose(Eye.transform.localPosition, Eye.transform.localRotation);
            parentPose = new Pose(Eye.transform.parent.position, Eye.transform.parent.rotation);
            routeIndex = Main.Route.CurrentIndex;
            if (driver != null) driver.enabled = false;
            Hud.HandEntry.enabled = false; Hud.DirectInputForChecks = true; Hud.Layout.DeltaForChecks = .02f;
            Hud.SendMessage("OnApplicationFocus", true);
            if (MetaAimHand.left == null) MetaAimHand.left = MetaAimHand.CreateHand(UnityEngine.XR.InputDeviceCharacteristics.Left);
            if (MetaAimHand.right == null) MetaAimHand.right = MetaAimHand.CreateHand(UnityEngine.XR.InputDeviceCharacteristics.Right);
        }

        public AeroWidgetCatalog.Item Item(string id)
        {
            foreach (var item in Hud.Widgets.Items) if (item.Id == id) return item;
            throw new InvalidOperationException("Missing catalog item: " + id);
        }

        public void Reset()
        {
            if (Hud.Layout.Editing) Hud.Layout.EndEdit();
            Eye.transform.parent.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Eye.transform.SetPositionAndRotation(new Vector3(0, 1.6f, 0), Quaternion.identity);
            Hud.ResetViewOptions(); Hud.OpenDataFromShortcut(); Clear();
        }

        public void NativeOff()
        {
            AeroHandRayChecks.Set(MetaAimHand.left, false, false, Vector3.zero, Quaternion.identity);
            AeroHandRayChecks.Set(MetaAimHand.right, false, false, Vector3.zero, Quaternion.identity);
            Hud.DirectTouch.Sample(false, Vector3.zero, false, Vector3.zero, .02f);
        }

        public void Clear() { NativeOff(); Hud.ClearPresses(); Hud.ProcessInput(); }

        public void Native(Ray ray, bool pressed)
        {
            Hud.DirectTouch.Sample(false, Vector3.zero, false, Vector3.zero, .02f);
            AeroHandRayChecks.Frame(MetaAimHand.right, ray.origin, Quaternion.LookRotation(ray.direction), pressed, Eye.transform.parent);
            Hud.ProcessInput();
        }

        public void Click(Button button)
        {
            Clear(); var center = Center(button);
            var ray = new Ray(center - button.transform.forward * .15f, button.transform.forward);
            Native(ray, false); Native(ray, true); Native(ray, false); Clear();
        }

        public void Tap(Button button)
        {
            Clear(); var center = Center(button); var normal = -button.transform.forward;
            Hud.DirectTouch.Sample(false, Vector3.zero, true, center + normal * .03f, .02f);
            Hud.ProcessInput();
            Hud.DirectTouch.Sample(false, Vector3.zero, true, center + normal * .001f, .02f);
            Hud.ProcessInput();
            Hud.DirectTouch.Sample(false, Vector3.zero, true, center + normal * .03f, .02f);
            Hud.ProcessInput(); Clear();
        }

        public void Hold(Ray ray)
        { for (int i = 0; i < 9; i++) Hud.Layout.StepDrag(true, true, ray, null, .02f); }

        public void Dispose()
        {
            try
            {
                if (Hud.Layout.Dragging) Hud.Layout.CancelDrag("Widgets020 cleanup");
                if (Hud.Layout.Editing) Hud.Layout.EndEdit();
                NativeOff(); Hud.ClearPresses();
                Hud.ResetViewOptions(); Main.ShowMap(false); Hud.RestoreMainVisibility(false);
                for (int i = 0; i < Main.Route.Count && Main.Route.CurrentIndex != routeIndex; i++) Main.Route.Advance();
            }
            finally
            {
                Hud.Widgets.SetKeepOpen(keepOpen);Hud.Layout.DeltaForChecks = checkDelta; Hud.DirectInputForChecks = directInput; Hud.HandEntry.enabled = handEnabled;
                Eye.transform.parent.SetPositionAndRotation(parentPose.position, parentPose.rotation);
                Eye.transform.SetLocalPositionAndRotation(eyeLocal.position, eyeLocal.rotation);
                if (driver != null) driver.enabled = driverEnabled;
                Physics.SyncTransforms();
            }
        }
    }
}
