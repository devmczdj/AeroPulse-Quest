using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// A directional view of the virtual scene. The target retains the last rendered frame while frozen.
public sealed class AeroTelephotoCamera : MonoBehaviour
{
    const float ViewfinderWidth = 366f, ViewfinderHeight = 160f;
    public const string LandmarkLayer = "AeroLandmarks";
    public Camera ZoomCamera { get; private set; }
    public bool Frozen { get; private set; }

    public const float SensorHorizontalFov = 60f, SensorVerticalFov = 40f;
    public static AeroTelephotoCamera ActivePan { get; private set; }
    public Button PanSurface { get; private set; }
    public Button TopCloseButton { get; private set; }
    public bool Panning => panOwner != null;
    public string PanOwner => panOwner;
    public Vector2 PanAngles => panAngles;
    public bool CanPan => Locked && !Frozen && hasFrame && !panEditingBlocked && isActiveAndEnabled && canvas != null && canvas.enabled;

    Camera eye;
    Canvas canvas;
    RenderTexture target;
    RawImage viewfinder;
    Button freeze, two, four;
    TextMeshProUGUI caption, status, waiting, lockCaption;
    RectTransform frozenFrame;
    Image timestampBacking, frameTint;
    BoxCollider panCollider;
    bool hasFrame, frameFresh, panEditingBlocked, panAtEdge;
    Quaternion lockedAnchor;
    Vector2 panAngles, panStartLocal, panStartAngles;
    float effectiveVFov = 30f;
    string panOwner;
    Plane panPlane;
    public float Magnification { get; private set; }
    public AeroValueSlider ZoomSlider { get; private set; }
    public Vector2 FrameSize => ((RectTransform)transform).sizeDelta;
    public Vector3 AimDirection
    {
        get
        {
            if (eye == null) return Vector3.forward;
            if (Locked) return lockedRotation * Vector3.forward;
            Vector3 dir = viewfinder.rectTransform.position - eye.transform.position;
            return dir.sqrMagnitude > .0001f ? dir.normalized : eye.transform.forward;
        }
    }

    public void Resize(Vector2 size)
    {
        if (size == Vector2.zero) size = new Vector2(420,290);
        size.x = Mathf.Clamp(size.x,420,900);
        size.y = Mathf.Clamp(size.y,290,660);
        if (FrameSize == size) return;
        if (Frozen) Resume();
        var delta = (size - FrameSize) * .5f;
        ((RectTransform)transform).sizeDelta = size;
        GetComponent<BoxCollider>().size = new Vector3(size.x,size.y,3);
        foreach (RectTransform part in transform)
        {
            switch (part.name)
            {
                case "Backing": part.sizeDelta = size; break;
                case "ZoomViewfinder": case "ZoomFrozenFrame": part.sizeDelta += delta * 2; break;
                case "ZoomTitle": case "ZoomDisclosure": part.anchoredPosition += new Vector2(-delta.x,delta.y); break;
                case "ZoomFreeze": case "AimLock": case "ZoomTopClose": part.anchoredPosition += delta; break;
                case "ResizeHandle": part.anchoredPosition += new Vector2(delta.x,-delta.y); break;
                case "ZoomWaiting": break;
                default: part.anchoredPosition -= Vector2.up * delta.y; break;
            }
        }
        frozenFrame.GetChild(0).GetComponent<RectTransform>().sizeDelta = frozenFrame.sizeDelta;
        if (panCollider != null)
            panCollider.size = new Vector3(viewfinder.rectTransform.sizeDelta.x, viewfinder.rectTransform.sizeDelta.y, 8f);
        var aperture = viewfinder.rectTransform.sizeDelta;
        ZoomCamera.aspect = aperture.x / aperture.y;
        if (target != null) EnsureTarget();
        MarkFrameStale();
        CalibrateProjection();
    }

    float turnedFor;
    Button hoverLeft, hoverRight;

    public void SetHover(Button left, Button right)
    {
        if (hoverLeft == left && hoverRight == right) return;
        hoverLeft = left;
        hoverRight = right;
        if (canvas != null) RefreshState();
    }

    void EnsureTarget()
    {
        var aperture = viewfinder.rectTransform.sizeDelta;
        float aspect = Mathf.Max(.25f, aperture.x / Mathf.Max(1f, aperture.y));
        int w = aspect >= 1f ? 1024 : Mathf.Clamp(Mathf.RoundToInt(1024f * aspect), 256, 1024);
        int h = aspect >= 1f ? Mathf.Clamp(Mathf.RoundToInt(1024f / aspect), 256, 1024) : 1024;
        w = (w + 3) & ~3;
        h = (h + 3) & ~3;
        if (target != null && target.width == w && target.height == h) return;
        var next = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32)
            { name = "AeroTelephotoFrame", antiAliasing = 1, useMipMap = false, filterMode = FilterMode.Bilinear };
        if (!next.Create())
        {
            Destroy(next);
            return;
        }
        if (target != null)
        {
            if (target.IsCreated()) Graphics.Blit(target, next);
            target.Release();
            Destroy(target);
        }
        target = next;
        ZoomCamera.targetTexture = target;
        viewfinder.texture = target;
    }

    internal static void Build(RectTransform root, Camera camera)
    {
        var view = root.gameObject.AddComponent<AeroTelephotoCamera>();
        view.eye = camera;
        view.canvas = root.GetComponent<Canvas>();
        view.Create();
    }

    public bool Locked { get; private set; }
    Quaternion lockedRotation, freezeHead;
    Button lockButton;
    public void Lock(Vector3 aim,float power)
    {
        if(Frozen)Resume();
        EndPan();
        Locked=true;
        lockedAnchor=Quaternion.LookRotation(aim,Vector3.up);
        panAngles=Vector2.zero;
        lockedRotation=lockedAnchor;
        SetMagnification(power);
    }

    public void SetEditing(bool editing)
    {
        if (panEditingBlocked == editing) return;
        panEditingBlocked = editing;
        if (editing) EndPan();
        if (canvas != null) RefreshState();
    }

    Vector2 MaxPanAngles()
    {
        float effV = Mathf.Clamp(effectiveVFov, 1f, 120f);
        float effH = 2f * Mathf.Atan(Mathf.Tan(effV * .5f * Mathf.Deg2Rad) * Mathf.Max(.25f, ZoomCamera.aspect)) * Mathf.Rad2Deg;
        return new Vector2(Mathf.Max(0f, (SensorHorizontalFov - effH) * .5f), Mathf.Max(0f, (SensorVerticalFov - effV) * .5f));
    }

    Quaternion ComputePannedRotation()
    {
        Vector3 dir = lockedAnchor * (Quaternion.Euler(-panAngles.y, panAngles.x, 0f) * Vector3.forward);
        Vector3 up = Mathf.Abs(dir.y) < .98f ? Vector3.up : lockedAnchor * Vector3.up;
        return Quaternion.LookRotation(dir, up);
    }

    void ClampPan()
    {
        Vector2 limit = MaxPanAngles();
        panAngles = new Vector2(Mathf.Clamp(panAngles.x, -limit.x, limit.x), Mathf.Clamp(panAngles.y, -limit.y, limit.y));
        lockedRotation = ComputePannedRotation();
    }

    public bool BeginPanFromRay(string owner, Ray ray)
    {
        if (!CanPan || ActivePan != null) return false;
        var plane = new Plane(viewfinder.rectTransform.forward, viewfinder.rectTransform.position);
        if (!plane.Raycast(ray, out float d) || d <= 0f || d >= 5f) return false;
        return BeginPan(owner, ray.GetPoint(d));
    }

    public bool BeginPan(string owner, Vector3 worldPoint)
    {
        if (!CanPan || ActivePan != null) return false;
        ActivePan = this;
        panOwner = owner;
        panPlane = new Plane(viewfinder.rectTransform.forward, viewfinder.rectTransform.position);
        panStartLocal = viewfinder.rectTransform.InverseTransformPoint(worldPoint);
        panStartAngles = panAngles;
        panAtEdge = false;
        RefreshState();
        return true;
    }

    public void StepPanFromRay(Ray ray)
    {
        if (!Panning) return;
        if (!CanPan) { EndPan(panOwner); return; }
        if (panPlane.Raycast(ray, out float d) && d > 0f && d < 5f)
            StepPanFromWorldPoint(ray.GetPoint(d));
    }

    public void StepPanFromWorldPoint(Vector3 worldPoint)
    {
        if (!Panning || !CanPan) return;
        var rect = viewfinder.rectTransform;
        Vector2 curLocal = rect.InverseTransformPoint(worldPoint);
        Vector2 delta = curLocal - panStartLocal;
        float effV = Mathf.Clamp(effectiveVFov, 1f, 120f);
        float effH = 2f * Mathf.Atan(Mathf.Tan(effV * .5f * Mathf.Deg2Rad) * Mathf.Max(.25f, ZoomCamera.aspect)) * Mathf.Rad2Deg;
        float du = delta.x / Mathf.Max(1f, rect.rect.width);
        float dv = delta.y / Mathf.Max(1f, rect.rect.height);
        Vector2 desired = new Vector2(panStartAngles.x - du * effH, panStartAngles.y - dv * effV);
        Vector2 limit = MaxPanAngles();
        Vector2 clamped = new Vector2(Mathf.Clamp(desired.x, -limit.x, limit.x), Mathf.Clamp(desired.y, -limit.y, limit.y));
        bool atEdge = Mathf.Abs(desired.x) > limit.x + .01f || Mathf.Abs(desired.y) > limit.y + .01f;
        if (clamped == panAngles && atEdge == panAtEdge) return;
        panAngles = clamped;
        panAtEdge = atEdge;
        lockedRotation = ComputePannedRotation();
        MarkFrameStale();
        SyncCamera();
    }

    public void EndPan(string owner = null)
    {
        if (owner != null && panOwner != owner) return;
        if (!Panning && ActivePan != this) return;
        panOwner = null;
        panAtEdge = false;
        if (ActivePan == this) ActivePan = null;
        if (canvas != null) RefreshState();
    }

    void Create()
    {
        AeroDemoCards.Label(transform, "ZoomTitle", "远景望远镜", -188, 114, 240, 34, 27, AeroUiTokens.Ink);
        AeroDemoCards.Label(transform, "ZoomDisclosure", "虚拟远景模拟 · 建议停步查看", -188, 83, 376, 28, 20, AeroUiTokens.Secondary);
        frozenFrame = AeroHudView.NewRect("ZoomFrozenFrame", transform, new Vector2(0,-12), new Vector2(ViewfinderWidth + 6, ViewfinderHeight + 6));
        frameTint = AeroHudView.AddPanelImage(frozenFrame, "FrameTint", AeroUiSprites.White, Vector2.zero, frozenFrame.sizeDelta, AeroUiTokens.Amber);
        frozenFrame.gameObject.SetActive(false);
        viewfinder = AeroHudView.NewRect("ZoomViewfinder", transform, new Vector2(0, -12), new Vector2(ViewfinderWidth, ViewfinderHeight))
            .gameObject.AddComponent<RawImage>();
        viewfinder.raycastTarget = false;
        PanSurface = viewfinder.gameObject.AddComponent<Button>();
        PanSurface.transition = Selectable.Transition.None;
        panCollider = viewfinder.gameObject.AddComponent<BoxCollider>();
        panCollider.size = new Vector3(ViewfinderWidth, ViewfinderHeight, 8f);
        waiting = AeroDemoCards.Label(transform, "ZoomWaiting", "等待取景", 0, -12, 238, 24, 21,
            AeroUiTokens.Secondary, true);
        timestampBacking = AeroHudView.AddPanelImage(transform, "TimestampBacking", AeroUiSprites.White,
            new Vector2(0, -76), new Vector2(192, 22), AeroUiTokens.ButtonFill);
        status = AeroDemoCards.Label(transform, "ZoomStatus", "", 0, -76, 238, 24, 18, AeroUiTokens.Amber, true);

        two = AeroDemoCards.Action(transform, "ZoomTwo", "2×", new Vector2(-170, -115), new Vector2(44, 38), () => SetMagnification(2));
        four = AeroDemoCards.Action(transform, "ZoomFour", "4×", new Vector2(-120, -115), new Vector2(44, 38), () => SetMagnification(4));
        freeze = AeroDemoCards.Action(transform, "ZoomFreeze", "定格", new Vector2(78, 116), new Vector2(44, 38), ToggleFrozen);
        caption = freeze.GetComponentInChildren<TextMeshProUGUI>();
        caption.fontSize = 15;
        AeroUiIcons.Apply(freeze, "pause", 22);

        var cameraObject = new GameObject("AeroTelephotoCamera");
        if (eye != null) cameraObject.transform.SetParent(eye.transform, false);
        ZoomCamera = cameraObject.AddComponent<Camera>();
        ZoomCamera.enabled = false;
        ZoomCamera.stereoTargetEye = StereoTargetEyeMask.None;
        ZoomCamera.clearFlags = CameraClearFlags.Skybox;
        ZoomCamera.nearClipPlane = .25f;
        ZoomCamera.farClipPlane = 100f;
        ZoomCamera.aspect = ViewfinderWidth / ViewfinderHeight;
        ZoomCamera.allowHDR = false;
        ZoomCamera.allowMSAA = false;
        ZoomCamera.useOcclusionCulling = false;
        ZoomCamera.depth = eye != null ? eye.depth - 1 : -10;
        ZoomCamera.cullingMask = LayerMask.GetMask(LandmarkLayer);
        var data = ZoomCamera.GetUniversalAdditionalCameraData();
        data.allowXRRendering = false;
        data.renderShadows = false;
        data.renderPostProcessing = false;
        lockButton=AeroDemoCards.Action(transform,"AimLock","随镜",new Vector2(130,116),new Vector2(44,38),()=>{
            if(Locked){EndPan();Locked=false;panAngles=Vector2.zero;MarkFrameStale();}
            else Lock(AimDirection,Magnification);
        });
        lockCaption = lockButton.GetComponentInChildren<TextMeshProUGUI>();
        lockCaption.fontSize = 15;
        AeroLocalizationRuntime.Exclude(caption);
        AeroLocalizationRuntime.Exclude(lockCaption);
        AeroUiIcons.Apply(lockButton, "crosshair", 22);
        TopCloseButton = AeroDemoCards.Action(transform, "ZoomTopClose", "关闭", new Vector2(182, 116), new Vector2(44, 38), () => {});
        TopCloseButton.GetComponentInChildren<TextMeshProUGUI>().fontSize = 15;
        AeroUiIcons.Apply(TopCloseButton, "close", 22);
        ZoomSlider = AeroValueSlider.Build(transform,"ZoomSlider",new Vector2(16,-109),new Vector2(204,40),
            1,6,2,.1f,v=>v.ToString("0.0")+"×",SetMagnification);
        ZoomSlider.Preview = value => SetMagnification(value ?? ZoomSlider.Value);
        var value = (RectTransform)ZoomSlider.transform.Find("Value");
        value.sizeDelta = new Vector2(64,32);
        value.anchoredPosition = new Vector2(110,-6);
        var valueText = value.GetComponent<TextMeshProUGUI>();
        valueText.alignment = TextAlignmentOptions.Left;
        valueText.fontSize = 20;
        SetMagnification(2);
    }

    void OnEnable()
    {
        RenderPipelineManager.endCameraRendering += FrameRendered;
        AeroLoc.Changed += OnLanguageChanged;
        if (canvas != null) RefreshState();
    }
    void OnLanguageChanged() { if (caption != null) RefreshState(); }

    void OnDisable()
    {
        RenderPipelineManager.endCameraRendering -= FrameRendered;
        AeroLoc.Changed -= OnLanguageChanged;
        EndPan();
        if (ZoomCamera == null) return;
        SetCanvasVisible(false);
    }

    void OnDestroy()
    {
        if (ActivePan == this) ActivePan = null;
        panOwner = null;
        if (ZoomCamera != null)
        {
            ZoomCamera.targetTexture = null;
            Destroy(ZoomCamera.gameObject);
        }
        if (target == null) return;
        target.Release();
        Destroy(target);
    }

    void FrameRendered(ScriptableRenderContext context, Camera camera)
    {
        if (camera != ZoomCamera || !camera.enabled || !canvas.isActiveAndEnabled || Frozen) return;

        if (hasFrame && frameFresh) return;
        hasFrame = frameFresh = true;
        RefreshState();
    }

    public void SetMagnification(float value)
    {
        if (Frozen) return;
        Magnification = Mathf.Clamp(value,1,6);
        ZoomSlider.SetValueWithoutNotify(Magnification);
        ZoomCamera.fieldOfView = 60f / Magnification;
        MarkFrameStale();
        if (ZoomCamera.enabled) CalibrateProjection();
    }

    void ToggleFrozen()
    {
        if (Frozen) { Resume(); return; }
        if (!hasFrame || !frameFresh || !ZoomCamera.enabled || !canvas.isActiveAndEnabled || !target.IsCreated()) return;
        freezeHead = eye.transform.rotation;
        EndPan();
        Frozen = true;
        ZoomCamera.enabled = false;
        status.text = $"FROZEN · {DateTime.Now:HH:mm:ss}";
        RefreshState();
    }

    void Resume()
    {
        InvalidateFrame();
        SyncCamera();
    }

    // Keep the last texture visible during live edits, but never freeze stale pixels.
    void MarkFrameStale()
    {
        frameFresh = false;
        RefreshState();
    }

    void InvalidateFrame()
    {
        EndPan();
        Frozen = hasFrame = frameFresh = false;
        turnedFor = 0;
        RefreshState();
    }

    void RefreshState()
    {
        viewfinder.enabled = hasFrame;
        waiting.gameObject.SetActive(!hasFrame);
        frozenFrame.gameObject.SetActive(Frozen || Panning);
        if (frameTint != null)
            frameTint.color = Frozen ? AeroUiTokens.Amber : (panAtEdge ? AeroUiTokens.Amber : AeroUiTokens.Mint);
        if (PanSurface != null) PanSurface.interactable = CanPan;
        if (panCollider != null) panCollider.enabled = CanPan;
        status.gameObject.SetActive(Frozen);
        timestampBacking.gameObject.SetActive(Frozen);
        caption.text = AeroLoc.L(Frozen ? "实时" : "定格");
        caption.color = Frozen ? AeroUiTokens.Amber : AeroUiTokens.Ink;
        freeze.interactable = Frozen || (hasFrame && frameFresh);
        AeroUiIcons.Set(freeze, Frozen ? "play" : "pause");
        bool freezeHover = freeze.interactable && (freeze == hoverLeft || freeze == hoverRight);
        freeze.GetComponent<Image>().color = !freeze.interactable ? new Color(.08f, .11f, .12f, .45f)
            : freezeHover ? AeroUiTokens.ButtonHover
            : Frozen ? new Color(.34f, .24f, .10f, 1f) : AeroUiTokens.ButtonFill;
        AeroUiIcons.Tint(freeze, Frozen ? AeroUiTokens.Amber : (freeze.interactable ? AeroUiTokens.Ink : AeroUiTokens.Tertiary));
        lockButton.interactable=!Frozen;
        if (lockCaption != null) lockCaption.text=AeroLoc.L(Locked?"锁定":"随镜");
        AeroUiIcons.Set(lockButton, Locked ? "pushpin" : "crosshair");
        bool lockHover = lockButton.interactable && (lockButton == hoverLeft || lockButton == hoverRight);
        lockButton.GetComponent<Image>().color = !lockButton.interactable ? new Color(.08f, .11f, .12f, .45f)
            : lockHover ? AeroUiTokens.ButtonHover
            : Locked ? new Color(.20f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
        AeroUiIcons.Tint(lockButton, Locked ? AeroUiTokens.Mint : (lockButton.interactable ? AeroUiTokens.Ink : AeroUiTokens.Tertiary));
        if (TopCloseButton != null)
        {
            TopCloseButton.gameObject.SetActive(!panEditingBlocked);
            bool topCloseHover = TopCloseButton == hoverLeft || TopCloseButton == hoverRight;
            TopCloseButton.GetComponent<Image>().color = topCloseHover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
            AeroUiIcons.Tint(TopCloseButton, topCloseHover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        }
        ZoomSlider.SetInteractable(!Frozen);
        two.interactable = four.interactable = !Frozen;
        bool twoSelected = Mathf.Approximately(Magnification, 2f);
        bool fourSelected = Mathf.Approximately(Magnification, 4f);
        two.GetComponent<Image>().color = !two.interactable ? new Color(.08f, .11f, .12f, .45f)
            : two == hoverLeft || two == hoverRight ? AeroUiTokens.ButtonHover
            : twoSelected ? new Color(.20f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
        four.GetComponent<Image>().color = !four.interactable ? new Color(.08f, .11f, .12f, .45f)
            : four == hoverLeft || four == hoverRight ? AeroUiTokens.ButtonHover
            : fourSelected ? new Color(.20f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
        two.GetComponentInChildren<TextMeshProUGUI>().color = twoSelected ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
        four.GetComponentInChildren<TextMeshProUGUI>().color = fourSelected ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
    }

    void LateUpdate() => Tick(Time.unscaledDeltaTime);

    internal void SetCanvasVisible(bool visible)
    {
        if (!visible && ZoomCamera != null)
        {
            EndPan();
            ZoomCamera.enabled = false;
            if (hasFrame || Frozen) InvalidateFrame();
        }
    }

    void Tick(float dt)
    {
        if (eye == null || !canvas.enabled)
        {
            SetCanvasVisible(false);
            return;
        }
        if (Frozen)
        {
            turnedFor = Quaternion.Angle(freezeHead, eye.transform.rotation) > 35f ? turnedFor + dt : 0f;
            if (turnedFor >= .4f) Resume();
        }
        if (!Frozen && !Mathf.Approximately(ZoomSlider.Value,Magnification))
            SetMagnification(ZoomSlider.Value);
        SyncCamera();
    }

    void SyncCamera()
    {
        if (Frozen || eye == null || !isActiveAndEnabled || !canvas.enabled) return;
        EnsureTarget();
        if (target == null) return;
        if (!target.IsCreated())
        {
            InvalidateFrame();
            if (!target.Create()) return;
        }
        CalibrateProjection();
        ZoomCamera.transform.rotation = Locked ? lockedRotation : Quaternion.LookRotation(AimDirection, eye.transform.up);
        ZoomCamera.enabled = true;
    }

    void CalibrateProjection()
    {
        // The displayed screen fraction multiplies the capture lens scale. Render its
        // center crop directly into the RT so the full texture resolution remains useful.
        var rect = viewfinder.rectTransform;
        var left = rect.TransformPoint(new Vector3(rect.rect.xMin, 0, 0));
        var right = rect.TransformPoint(new Vector3(rect.rect.xMax, 0, 0));
        float required = eye.stereoEnabled
            ? .5f * (RequiredCaptureScale(left, right, Camera.MonoOrStereoscopicEye.Left,
                         eye.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left).m00) +
                     RequiredCaptureScale(left, right, Camera.MonoOrStereoscopicEye.Right,
                         eye.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right).m00))
            : RequiredCaptureScale(left, right, Camera.MonoOrStereoscopicEye.Mono, eye.projectionMatrix.m00);

        float fov = ZoomCamera.fieldOfView;
        float nominal = 1f / (Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * ZoomCamera.aspect);
        // Limit the center crop for extreme, nearly edge-on manual placements.
        float crop = Mathf.Clamp(required / nominal, .1f, 32f);
        float effectiveFov = 2f * Mathf.Atan(Mathf.Tan(fov * .5f * Mathf.Deg2Rad) / crop) * Mathf.Rad2Deg;
        effectiveVFov = effectiveFov;
        if (Locked) ClampPan();
        ZoomCamera.projectionMatrix = Matrix4x4.Perspective(effectiveFov, ZoomCamera.aspect,
            ZoomCamera.nearClipPlane, ZoomCamera.farClipPlane);
    }

    float RequiredCaptureScale(Vector3 left, Vector3 right, Camera.MonoOrStereoscopicEye viewEye, float eyeScale)
    {
        var a = eye.WorldToViewportPoint(left, viewEye);
        var b = eye.WorldToViewportPoint(right, viewEye);
        if (a.z <= eye.nearClipPlane || b.z <= eye.nearClipPlane) return 0;
        // Measure angular width so corner placement keeps true lens magnification instead of rectilinear stretch.
        float halfTan = Mathf.Tan(Vector3.Angle(left - eye.transform.position, right - eye.transform.position) * .5f * Mathf.Deg2Rad);
        return Magnification / Mathf.Max(halfTan, .001f);
    }

#if UNITY_EDITOR
    public void TickForChecks(float dt) => Tick(dt);
#endif
}
