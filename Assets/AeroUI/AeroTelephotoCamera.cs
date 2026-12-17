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

    Camera eye;
    Canvas canvas;
    RenderTexture target;
    RawImage viewfinder;
    Button freeze, two, four;
    TextMeshProUGUI caption, status, waiting;
    RectTransform frozenFrame;
    Image timestampBacking;
    bool hasFrame, isFour;
    Quaternion frameRotation;
    float turnedFor;

    internal static void Build(RectTransform root, Camera camera)
    {
        var view = root.gameObject.AddComponent<AeroTelephotoCamera>();
        view.eye = camera;
        view.canvas = root.GetComponent<Canvas>();
        view.Create();
    }

    void Create()
    {
        AeroDemoCards.Label(transform, "ZoomTitle", "远景望远镜", -188, 114, 306, 34, 27, AeroUiTokens.Ink);
        AeroDemoCards.Label(transform, "ZoomDisclosure", "虚拟远景模拟 · 建议停步查看", -188, 83, 376, 28, 20, AeroUiTokens.Secondary);
        frozenFrame = AeroHudView.NewRect("ZoomFrozenFrame", transform, new Vector2(0,-12), new Vector2(ViewfinderWidth + 6, ViewfinderHeight + 6));
        AeroHudView.AddPanelImage(frozenFrame, "FrameTint", AeroUiSprites.White, Vector2.zero, frozenFrame.sizeDelta, AeroUiTokens.Amber);
        frozenFrame.gameObject.SetActive(false);
        viewfinder = AeroHudView.NewRect("ZoomViewfinder", transform, new Vector2(0, -12), new Vector2(ViewfinderWidth, ViewfinderHeight))
            .gameObject.AddComponent<RawImage>();
        viewfinder.raycastTarget = false;
        waiting = AeroDemoCards.Label(transform, "ZoomWaiting", "等待取景", 0, -12, 238, 24, 19,
            AeroUiTokens.Secondary, true);
        timestampBacking = AeroHudView.AddPanelImage(transform, "TimestampBacking", AeroUiSprites.White,
            new Vector2(0, -76), new Vector2(192, 22), AeroUiTokens.ButtonFill);
        status = AeroDemoCards.Label(transform, "ZoomStatus", "", 0, -76, 238, 24, 16, AeroUiTokens.Amber, true);

        two = AeroDemoCards.Action(transform, "ZoomTwo", "2×", new Vector2(-128, -115), new Vector2(106, 38), () => SetMagnification(false));
        four = AeroDemoCards.Action(transform, "ZoomFour", "4× 实验", new Vector2(0, -115), new Vector2(132, 38), () => SetMagnification(true));
        freeze = AeroDemoCards.Action(transform, "ZoomFreeze", "定格", new Vector2(131, -115), new Vector2(112, 38), ToggleFrozen);
        caption = freeze.GetComponentInChildren<TextMeshProUGUI>();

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
        SetMagnification(false);
    }

    void OnEnable() => RenderPipelineManager.endCameraRendering += FrameRendered;

    void OnDisable()
    {
        RenderPipelineManager.endCameraRendering -= FrameRendered;
        if (ZoomCamera == null) return;
        SetCanvasVisible(false);
    }

    void OnDestroy()
    {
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
        frameRotation = camera.transform.rotation;
        if (hasFrame) return;
        hasFrame = true;
        RefreshState();
    }

    void SetMagnification(bool value)
    {
        if (Frozen) return;
        isFour = value;
        ZoomCamera.fieldOfView = value ? 15f : 30f;
        InvalidateFrame();
        if (ZoomCamera.enabled) CalibrateProjection();
    }

    void ToggleFrozen()
    {
        if (Frozen) { Resume(); return; }
        if (!hasFrame || !ZoomCamera.enabled || !canvas.isActiveAndEnabled || !target.IsCreated()) return;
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

    void InvalidateFrame()
    {
        Frozen = hasFrame = false;
        turnedFor = 0;
        RefreshState();
    }

    void RefreshState()
    {
        viewfinder.enabled = hasFrame;
        waiting.gameObject.SetActive(!hasFrame);
        frozenFrame.gameObject.SetActive(Frozen);
        status.gameObject.SetActive(Frozen);
        timestampBacking.gameObject.SetActive(Frozen);
        caption.text = Frozen ? "实时" : "定格";
        caption.color = Frozen ? AeroUiTokens.Amber : AeroUiTokens.Ink;
        freeze.interactable = Frozen || hasFrame;
        two.interactable = four.interactable = !Frozen;
        two.GetComponentInChildren<TextMeshProUGUI>().color = isFour ? AeroUiTokens.Secondary : AeroUiTokens.Mint;
        four.GetComponentInChildren<TextMeshProUGUI>().color = isFour ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
    }

    void LateUpdate() => Tick(Time.unscaledDeltaTime);

    internal void SetCanvasVisible(bool visible)
    {
        if (!visible && ZoomCamera != null)
        {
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
            turnedFor = Quaternion.Angle(frameRotation, eye.transform.rotation) > 35f ? turnedFor + dt : 0f;
            if (turnedFor >= .4f) Resume();
        }
        SyncCamera();
    }

    void SyncCamera()
    {
        if (Frozen || eye == null || !isActiveAndEnabled || !canvas.enabled) return;
        if (target == null)
        {
            target = new RenderTexture(512, 320, 16, RenderTextureFormat.ARGB32)
                { name = "AeroTelephotoFrame", antiAliasing = 1, useMipMap = false, filterMode = FilterMode.Bilinear };
            ZoomCamera.targetTexture = target;
            viewfinder.texture = target;
        }
        if (!target.IsCreated())
        {
            InvalidateFrame();
            if (!target.Create()) return;
        }
        CalibrateProjection();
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
        float crop = Mathf.Clamp(required / nominal, 1f, 12f);
        float effectiveFov = 2f * Mathf.Atan(Mathf.Tan(fov * .5f * Mathf.Deg2Rad) / crop) * Mathf.Rad2Deg;
        ZoomCamera.projectionMatrix = Matrix4x4.Perspective(effectiveFov, ZoomCamera.aspect,
            ZoomCamera.nearClipPlane, ZoomCamera.farClipPlane);
    }

    float RequiredCaptureScale(Vector3 left, Vector3 right, Camera.MonoOrStereoscopicEye viewEye, float eyeScale)
    {
        var a = eye.WorldToViewportPoint(left, viewEye);
        var b = eye.WorldToViewportPoint(right, viewEye);
        if (a.z <= eye.nearClipPlane || b.z <= eye.nearClipPlane) return 0;
        float width = Mathf.Abs(b.x - a.x);
        return (isFour ? 4f : 2f) * eyeScale / Mathf.Max(width, .001f);
    }

#if UNITY_EDITOR
    public void TickForChecks(float dt) => Tick(dt);
#endif
}
