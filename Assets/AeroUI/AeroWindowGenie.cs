using System;
using System.Collections.Generic;
using UnityEngine;

// Lightweight spatial emit/suction transition using transform + CanvasGroup only (zero shaders/RTs).
public sealed class AeroWindowGenie : MonoBehaviour
{
    public const float OpenDuration = 0.22f;
    public const float CloseDuration = 0.16f;

    readonly List<Collider> disabledColliders = new List<Collider>(8);
    CanvasGroup group;
    Transform anchorTransform;
    Vector3 anchorWorld;
    Vector3 restPos, restScale;
    Quaternion restRot;
    Action onComplete;
    float elapsed, duration;
    bool isPlaying, isClosing;

    public bool IsPlaying => isPlaying;
    public bool IsClosing => isPlaying && isClosing;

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
        root != null && root.TryGetComponent<AeroWindowGenie>(out var g) && g.isPlaying && g.isClosing;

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

    public static void PlayCloseIf(Transform root, Transform anchor, Action onComplete, float duration = CloseDuration)
    {
        if (root == null) { onComplete?.Invoke(); return; }
        root.TryGetComponent<AeroWindowGenie>(out var g);
        if (g != null && g.isPlaying)
        {
            if (g.isClosing) return;
            g.CancelImmediate();
        }
        if (anchor == null || Instant || duration <= 0f || !root.gameObject.activeInHierarchy)
        {
            onComplete?.Invoke();
            return;
        }
        if (g == null) g = root.gameObject.AddComponent<AeroWindowGenie>();
        g.BeginClose(anchor, onComplete, duration);
    }

    void BeginOpen(Transform anchor, float dur)
    {
        if (TryGetComponent<HudReveal>(out var reveal)) reveal.Stop();
        EnsureGroup();
        CaptureRest();
        anchorTransform = anchor;
        anchorWorld = anchor.position;
        duration = dur;
        elapsed = 0f;
        isClosing = false;
        isPlaying = true;
        onComplete = null;
        ApplyOpen(0f);
    }

    void BeginClose(Transform anchor, Action complete, float dur)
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
        anchorTransform = anchor;
        anchorWorld = anchor.position;
        duration = dur;
        elapsed = 0f;
        isClosing = true;
        isPlaying = true;
        onComplete = complete;
        ApplyClose(0f);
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

    Vector3 AnchorLocal()
    {
        if (anchorTransform != null) anchorWorld = anchorTransform.position;
        return transform.parent != null ? transform.parent.InverseTransformPoint(anchorWorld) : anchorWorld;
    }

    void ApplyOpen(float t)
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

    void ApplyClose(float t)
    {
        float e = t * t * t;
        float sx = Mathf.Lerp(1f, 0.08f, Mathf.Sqrt(t));
        float sy = Mathf.Lerp(1f, 0.22f, e);
        transform.localPosition = Vector3.Lerp(restPos, AnchorLocal(), e);
        transform.localRotation = restRot;
        transform.localScale = new Vector3(restScale.x * sx, restScale.y * sy, restScale.z);
        if (group != null) group.alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.35f) / 0.65f));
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
        if (!isClosing)
        {
            ApplyOpen(t);
            if (t >= 1f) FinishOpen();
        }
        else
        {
            ApplyClose(t);
            if (t >= 1f) FinishClose();
        }
    }

    void FinishOpen()
    {
        isPlaying = false;
        isClosing = false;
        RestoreRest();
        Physics.SyncTransforms();
    }

    void FinishClose()
    {
        var callback = onComplete;
        onComplete = null;
        isPlaying = false;
        isClosing = false;
        RestoreRest();
        callback?.Invoke();
    }

    public void CancelImmediate()
    {
        if (!isPlaying) return;
        if (isClosing) FinishClose();
        else FinishOpen();
    }

    void OnDisable()
    {
        if (!isPlaying) return;
        isPlaying = false;
        isClosing = false;
        onComplete = null;
        RestoreRest();
    }
}
