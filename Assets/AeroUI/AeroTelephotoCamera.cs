using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// A directional view of the virtual scene. The target retains the last rendered frame while frozen.
public sealed class AeroTelephotoCamera : MonoBehaviour
{
    public const string LandmarkLayer = "AeroLandmarks";
    public Camera ZoomCamera { get; private set; }
    public bool Frozen { get; private set; }

    Camera eye;
    Canvas canvas;
    RenderTexture target;
    RawImage viewfinder;
    Button freeze, two, four;
    TextMeshProUGUI caption, status;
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
        frozenFrame = AeroHudView.NewRect("ZoomFrozenFrame", transform, new Vector2(0,-12), new Vector2(262,166));
        AeroHudView.AddPanelImage(frozenFrame, "FrameTint", AeroUiSprites.White, Vector2.zero, frozenFrame.sizeDelta, AeroUiTokens.Amber);
        frozenFrame.gameObject.SetActive(false);
        viewfinder = AeroHudView.NewRect("ZoomViewfinder", transform, new Vector2(0, -12), new Vector2(256, 160))
            .gameObject.AddComponent<RawImage>();
        viewfinder.raycastTarget = false;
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
        RefreshState();
    }

    void OnEnable() => RenderPipelineManager.endCameraRendering += FrameRendered;

    void OnDisable()
    {
        RenderPipelineManager.endCameraRendering -= FrameRendered;
        if (ZoomCamera == null) return;
        ZoomCamera.enabled = false;
        Frozen = hasFrame = false;
        turnedFor = 0;
        RefreshState();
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
        if (camera != ZoomCamera || Frozen) return;
        frameRotation = camera.transform.rotation;
        if (hasFrame) return;
        hasFrame = true;
        freeze.interactable = true;
    }

    void SetMagnification(bool value)
    {
        isFour = value;
        hasFrame = false;
        ZoomCamera.fieldOfView = value ? 15f : 30f;
        RefreshState();
    }

    void ToggleFrozen()
    {
        if (Frozen) { Resume(); return; }
        if (!hasFrame || !canvas.enabled) return;
        Frozen = true;
        ZoomCamera.enabled = false;
        status.text = $"FROZEN · {DateTime.Now:HH:mm:ss}";
        RefreshState();
    }

    void Resume()
    {
        Frozen = hasFrame = false;
        turnedFor = 0;
        RefreshState();
        SyncCamera();
    }

    void RefreshState()
    {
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
            turnedFor = 0;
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
        if (!target.IsCreated()) target.Create();
        ZoomCamera.enabled = true;
    }

#if UNITY_EDITOR
    public void TickForChecks(float dt) => Tick(dt);
#endif
}
