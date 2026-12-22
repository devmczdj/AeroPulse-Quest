using System;
using System.Collections.Generic;
using UnityEngine;

// Lightweight spatial transitions using transform + CanvasGroup only (zero shaders/RTs).
public sealed class AeroWindowGenie : MonoBehaviour
{
    public const float OpenDuration = 0.22f;
    public const float CloseDuration = 0.16f;
    public const float MorphOpenDuration = 0.28f;
    public const float RecedeCloseDuration = 0.20f;

    enum Mode { WristEmit, WristSuction, MorphOpen, RecedeClose }

    readonly List<Collider> disabledColliders = new List<Collider>(8);
    CanvasGroup group;
    Transform anchorTransform;
    Vector3 anchorWorld, fromPos, fromScale, toPos;
    Vector3 restPos, restScale;
    Quaternion restRot;
    float endScaleRatio = 0.88f;
    Action onComplete;
    float elapsed, duration;
    bool isPlaying;
    Mode mode;

    bool IsClosingMode => mode == Mode.WristSuction || mode == Mode.RecedeClose;
    public bool IsPlaying => isPlaying;
    public bool IsClosing => isPlaying && IsClosingMode;

#if UNITY_EDITOR
    public static bool ForceAnimateForChecks;
    static bool Instant => Application.isBatchMode && !ForceAnimateForChecks;
    public void StepForChecks(float dt) { if (isPlaying) Step(dt); }
#else
    static bool Instant => false;
#endif

    public static bool IsPlayingOf(Transform root) =>
        root != null && root.TryGetComponent<AeroWindowGenie>(out var g) && g.isPlaying;

    public static bool IsClosingOf(Transform root) =>
        root != null && root.TryGetComponent<AeroWindowGenie>(out var g) && g.isPlaying && g.IsClosingMode;

    public static void Cancel(Transform root)
    {
        if (root != null && root.TryGetComponent<AeroWindowGenie>(out var g)) g.CancelImmediate();
    }

    public static void PlayOpenIf(Transform root, Transform anchor, float duration = OpenDuration)
    {
        if (root == null) return;
        root.TryGetComponent<AeroWindowGenie>(out var g);
        if (g != null) g.CancelImmediate();
        if (anchor == null || Instant || duration <= 0f)
        {
            if (root.TryGetComponent<CanvasGroup>(out var cg)) cg.alpha = 1f;
            return;
        }
        if (g == null) g = root.gameObject.AddComponent<AeroWindowGenie>();
        g.BeginOpen(anchor, duration);
    }

    public static void PlayMorphFromWorldIf(Transform root, Vector3 fromWorldPos, Vector3 fromLocalScale, float duration = MorphOpenDuration, Quaternion? startRotation = null)
    {
        if (root == null) return;
        root.TryGetComponent<AeroWindowGenie>(out var g);
        if (g != null) g.CancelImmediate();
        if (Instant || duration <= 0f || !root.gameObject.activeInHierarchy)
        {
            if (root.TryGetComponent<CanvasGroup>(out var cg)) cg.alpha = 1f;
            return;
        }
        if (g == null) g = root.gameObject.AddComponent<AeroWindowGenie>();
        g.BeginMorphOpen(fromWorldPos, fromLocalScale, duration, startRotation);
    }

    public static void PlayCloseIf(Transform root, Transform anchor, Action onComplete, float duration = CloseDuration)
    {
        if (root == null) { onComplete?.Invoke(); return; }
        if (anchor == null)
        {
            PlayRecedeCloseIf(root, root.position + root.forward * 0.08f, 0.88f, onComplete, duration);
            return;
        }
        root.TryGetComponent<AeroWindowGenie>(out var g);
        if (g != null && g.isPlaying)
        {
            if (g.IsClosingMode) return;
            g.CancelImmediate();
        }
        if (Instant || duration <= 0f || !root.gameObject.activeInHierarchy)
        {
            onComplete?.Invoke();
            return;
        }
        if (g == null) g = root.gameObject.AddComponent<AeroWindowGenie>();
        g.BeginClose(anchor, onComplete, duration);
    }

    public static void PlayRecedeCloseIf(Transform root, Vector3 toWorldPos, float endScaleRatio, Action onComplete, float duration = RecedeCloseDuration)
    {
        if (root == null) { onComplete?.Invoke(); return; }
        root.TryGetComponent<AeroWindowGenie>(out var g);
        if (g != null && g.isPlaying)
        {
            if (g.IsClosingMode) return;
            g.CancelImmediate();
        }
        if (Instant || duration <= 0f || !root.gameObject.activeInHierarchy)
        {
            onComplete?.Invoke();
            return;
        }
        if (g == null) g = root.gameObject.AddComponent<AeroWindowGenie>();
        g.BeginRecedeClose(toWorldPos, endScaleRatio, onComplete, duration);
    }

    void BeginOpen(Transform anchor, float dur)
    {
        if (TryGetComponent<HudReveal>(out var reveal)) reveal.Stop();
        EnsureGroup();
        CaptureRest();
        anchorWorld = anchor.position;
        anchorTransform = anchor.IsChildOf(transform) ? null : anchor;
        duration = dur;
        elapsed = 0f;
        mode = Mode.WristEmit;
        isPlaying = true;
        onComplete = null;
        ApplyWristOpen(0f);
    }

    Quaternion? morphStartRotation;
    void BeginMorphOpen(Vector3 fromWorldPos, Vector3 startLocalScale, float dur, Quaternion? startRotation)
    {
        if (TryGetComponent<HudReveal>(out var reveal)) reveal.Stop();
        EnsureGroup();
        CaptureRest();
        fromPos = ToLocalSpace(fromWorldPos);
        morphStartRotation = startRotation;
        fromScale = startLocalScale;
        duration = dur;
        elapsed = 0f;
        mode = Mode.MorphOpen;
        isPlaying = true;
        onComplete = null;
        ApplyMorphOpen(0f);
    }

    void BeginClose(Transform anchor, Action complete, float dur)
    {
        PrepareClose(complete, dur);
        anchorWorld = anchor.position;
        anchorTransform = anchor.IsChildOf(transform) ? null : anchor;
        mode = Mode.WristSuction;
        ApplyWristClose(0f);
    }

    void BeginRecedeClose(Vector3 toWorldPos, float ratio, Action complete, float dur)
    {
        PrepareClose(complete, dur);
        toPos = ToLocalSpace(toWorldPos);
        endScaleRatio = ratio;
        mode = Mode.RecedeClose;
        ApplyRecedeClose(0f);
    }

    void PrepareClose(Action complete, float dur)
    {
        if (TryGetComponent<HudReveal>(out var reveal)) reveal.Stop();
        EnsureGroup();
        CaptureRest();
        disabledColliders.Clear();
        foreach (var col in GetComponentsInChildren<Collider>(true))
        {
            if (col == null || !col.enabled) continue;
            col.enabled = false;
            disabledColliders.Add(col);
        }
        duration = dur;
        elapsed = 0f;
        isPlaying = true;
        onComplete = complete;
    }

    void EnsureGroup()
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
    }

    void CaptureRest()
    {
        restPos = transform.localPosition;
        restRot = transform.localRotation;
        restScale = transform.localScale;
    }

    void RestoreRest()
    {
        transform.localPosition = restPos;
        transform.localRotation = restRot;
        transform.localScale = restScale;
        if (group != null) group.alpha = 1f;
        for (int i = 0; i < disabledColliders.Count; i++)
            if (disabledColliders[i] != null) disabledColliders[i].enabled = true;
        disabledColliders.Clear();
    }

    Vector3 ToLocalSpace(Vector3 worldPos) =>
        transform.parent != null ? transform.parent.InverseTransformPoint(worldPos) : worldPos;

    Vector3 AnchorLocal()
    {
        if (anchorTransform != null) anchorWorld = anchorTransform.position;
        return ToLocalSpace(anchorWorld);
    }

    void ApplyWristOpen(float t)
    {
        float inv = 1f - t;
        float e = 1f - inv * inv * inv;
        float sx = Mathf.Lerp(0.08f, 1f, t * t);
        float sy = Mathf.Lerp(0.22f, 1f, e);
        transform.localPosition = Vector3.Lerp(AnchorLocal(), restPos, e);
        transform.localRotation = restRot;
        transform.localScale = new Vector3(restScale.x * sx, restScale.y * sy, restScale.z);
        if (group != null) group.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.55f));
    }

    void ApplyMorphOpen(float t)
    {
        float inv = 1f - t;
        float e = 1f - inv * inv * inv;
        transform.localPosition = Vector3.Lerp(fromPos, restPos, e);
        transform.localRotation = Quaternion.Slerp(morphStartRotation ?? restRot, restRot, e);
        transform.localScale = Vector3.Lerp(fromScale, restScale, e);
        if (group != null) group.alpha = morphStartRotation.HasValue ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.45f));
    }

    void ApplyWristClose(float t)
    {
        float e = t * t * t;
        float sx = Mathf.Lerp(1f, 0.08f, Mathf.Sqrt(t));
        float sy = Mathf.Lerp(1f, 0.22f, e);
        transform.localPosition = Vector3.Lerp(restPos, AnchorLocal(), e);
        transform.localRotation = restRot;
        transform.localScale = new Vector3(restScale.x * sx, restScale.y * sy, restScale.z);
        if (group != null) group.alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.35f) / 0.65f));
    }

    void ApplyRecedeClose(float t)
    {
        float e = t * t * t;
        transform.localPosition = Vector3.Lerp(restPos, toPos, e);
        transform.localRotation = restRot;
        transform.localScale = restScale * Mathf.Lerp(1f, endScaleRatio, e);
        if (group != null) group.alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.15f) / 0.85f));
    }

    void Update()
    {
        if (!isPlaying) return;
        Step(Time.unscaledDeltaTime);
    }

    void Step(float dt)
    {
        elapsed += Mathf.Max(0f, dt);
        float t = duration <= 0f ? 1f : Mathf.Clamp01(elapsed / duration);
        switch (mode)
        {
            case Mode.WristEmit: ApplyWristOpen(t); break;
            case Mode.MorphOpen: ApplyMorphOpen(t); break;
            case Mode.WristSuction: ApplyWristClose(t); break;
            case Mode.RecedeClose: ApplyRecedeClose(t); break;
        }
        if (t >= 1f)
        {
            if (IsClosingMode) FinishClose();
            else FinishOpen();
        }
    }

    void FinishOpen()
    {
        isPlaying = false;
        RestoreRest();
        Physics.SyncTransforms();
    }

    void FinishClose()
    {
        var callback = onComplete;
        onComplete = null;
        isPlaying = false;
        RestoreRest();
        callback?.Invoke();
    }

    public void CancelImmediate()
    {
        if (!isPlaying) return;
        if (IsClosingMode) FinishClose();
        else FinishOpen();
    }

    void OnDisable()
    {
        if (!isPlaying) return;
        isPlaying = false;
        onComplete = null;
        RestoreRest();
    }
}
