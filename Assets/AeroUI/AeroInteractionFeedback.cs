using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Passive guidance and acknowledgement. The owner ticks this after hover/selection;
// this component never changes HUD, sky, tracking, or input-gate state.
public sealed class AeroInteractionFeedback : MonoBehaviour
{
public const string SoundPreferenceKey = "AeroPulse.FeedbackSoundEnabled";
    public bool SoundEnabled { get; set; }
    public bool HandEntryEnabled { get; set; } = true;
    public bool RecoveryControlVisible { get; set; }
    public string Message => label != null ? label.text : string.Empty;
    public bool Visible => feedbackCanvas != null && feedbackCanvas.enabled;
#if UNITY_EDITOR
public float AudioVolumeForChecks => source != null ? source.volume : 0f;
#endif

    const float FlashDuration = 0.14f;
    const float LostDelay = 1.2f;
    const float TooltipDelay = 0.45f;
    static readonly Color PressColor = new Color(0.10f, 0.42f, 0.33f, 1f);
    public bool TooltipVisible => tooltipCanvas != null && tooltipCanvas.enabled;
    public string TooltipText => tooltipLabel != null ? tooltipLabel.text : string.Empty;
    const string TouchIntro = "左手手背开 HUD、翻掌看地图；右手手背显示快捷键\n设置 / 交互可编排右手快捷键，布局内可编辑排版";
    const string FrontIntro = "用手或控制器射线指向前方入口\n松开后再次按下，打开 HUD";
    const string HelpText = "左翻掌标定路线；设置 / 交互可自定义右手快捷键\n设置 / 布局可进入编辑，工具默认收起";

    struct Flash
    {
        public UnityEngine.UI.Image Image;
        public Color Restore;
        public float Remaining;
    }

    readonly List<Flash> flashes = new List<Flash>(4);
    sealed class Press
    {
        public RectTransform Rect;
        public Vector3 BaseScale;
        public BoxCollider[] Colliders;
        public Vector3[] BaseSizes;
        public float Elapsed;
    }
    readonly List<Press> presses = new List<Press>(4);
    Camera eyeCamera;
    Canvas feedbackCanvas, tooltipCanvas;
    RectTransform tooltipRoot;
    UnityEngine.UI.Image tooltipBacking;
    TextMeshProUGUI label, tooltipLabel;
    Component hoverTarget;
    float hoverElapsed;
    AudioSource source;
    AudioClip click;
    bool introDismissed, wasFocused = true;
    bool contextKnown, previousHudOpen, previousHandEntry;
    bool lossAnnounced, lossNoticeShown;
    float introRemaining = 8f, helpRemaining, noticeRemaining, recoveryRemaining;
    float unavailableTime, availableTime, clock, nextLossNotice;
    string notice = string.Empty, recovery = string.Empty;

    public static AeroInteractionFeedback Build(Camera camera)
    {
        var go = new GameObject("InteractionFeedback", typeof(RectTransform), typeof(Canvas),
                                typeof(CanvasGroup));
        go.transform.SetParent(camera.transform, false);
        // The closed-state guide stays above the front entry; Tick places open-state notices below the editor strip.
        go.transform.localPosition = new Vector3(0f, -0.28f, 1.2f);
        go.transform.localScale = Vector3.one * 0.001f;
        ((RectTransform)go.transform).sizeDelta = new Vector2(680f, 104f);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        var group = go.GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        var guidanceBacking=AeroHudView.AddPanelImage(go.transform, "GuidanceBacking", AeroUiSprites.Pill,
            Vector2.zero, new Vector2(680f, 104f), new Color(0.025f, 0.055f, 0.055f, 0.94f));
        guidanceBacking.gameObject.AddComponent<AeroGlassSurface>().Initialize(guidanceBacking.color);
        var feedback = go.AddComponent<AeroInteractionFeedback>();
        feedback.eyeCamera = camera;
        feedback.feedbackCanvas = canvas;
        feedback.BuildTooltip(camera);
        feedback.label = AeroHudView.Text(go.transform, "GuidanceMessage", TouchIntro,
            Vector2.zero, new Vector2(636f, 88f), 21f, AeroUiFonts.Interface,
            AeroUiTokens.Ink, TextAlignmentOptions.Center, 0f, 0f, true);
        AeroLocalizationRuntime.Exclude(feedback.label);
        var emitter = new GameObject("SpatialFeedback");
        emitter.transform.SetParent(go.transform,false);
        feedback.source = emitter.AddComponent<AudioSource>();
        feedback.source.playOnAwake = false;
        feedback.source.spatialBlend = 1f;
        feedback.source.volume = 0.18f;
        feedback.SoundEnabled = PlayerPrefs.GetInt(SoundPreferenceKey, 1) != 0;
        canvas.enabled = true;
        return feedback;
    }

    void BuildTooltip(Camera camera)
    {
        var tip = new GameObject("HoverTooltip", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        tooltipRoot = (RectTransform)tip.transform;
        tooltipRoot.sizeDelta = new Vector2(96f, 36f);
        tooltipRoot.localScale = Vector3.one * 0.0007f;
        tooltipCanvas = tip.GetComponent<Canvas>();
        tooltipCanvas.renderMode = RenderMode.WorldSpace;
        tooltipCanvas.worldCamera = camera;
        tooltipCanvas.sortingOrder = 220;
        var group = tip.GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        tooltipBacking = AeroHudView.AddPanelImage(tip.transform, "TooltipBacking", Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero, tooltipRoot.sizeDelta, new Color(0.03f, 0.06f, 0.065f, 0.94f));
        tooltipBacking.type = UnityEngine.UI.Image.Type.Sliced;
        tooltipBacking.pixelsPerUnitMultiplier = 6f;
        tooltipLabel = AeroHudView.Text(tip.transform, "TooltipLabel", "",
            Vector2.zero, new Vector2(84f, 32f), 20f, AeroUiFonts.Interface,
            AeroUiTokens.Ink, TextAlignmentOptions.Center, 0f, 0f, true);
        tooltipCanvas.enabled = false;
    }

    public void ClearTooltip()
    {
        hoverTarget = null;
        hoverElapsed = 0f;
        if (tooltipCanvas != null) tooltipCanvas.enabled = false;
    }

    // Icon-only buttons and drag handles store their concise Chinese name on their disabled TMP child.
    public void UpdateTooltip(Component hovered, float dt)
    {
        if (tooltipCanvas == null || eyeCamera == null) return;
        if (!wasFocused || hovered == null || !hovered.gameObject.activeInHierarchy ||
            (hovered.transform.Find("ActionIcon") == null && hovered.transform.Find("Icon") == null))
        {
            ClearTooltip();
            return;
        }
        var caption = hovered.GetComponentInChildren<TextMeshProUGUI>(true);
        if (caption == null || caption.enabled || string.IsNullOrWhiteSpace(caption.text))
        {
            ClearTooltip();
            return;
        }
        if (hovered != hoverTarget)
        {
            hoverTarget = hovered;
            hoverElapsed = 0f;
            tooltipCanvas.enabled = false;
            return;
        }
        hoverElapsed += Mathf.Clamp(dt, 0f, 0.25f);
        if (hoverElapsed < TooltipDelay) return;
        if (tooltipLabel.text != caption.text) tooltipLabel.text = caption.text;
        tooltipLabel.ForceMeshUpdate();
        float width = Mathf.Max(64f, tooltipLabel.preferredWidth + 28f);
        tooltipRoot.sizeDelta = new Vector2(width, 36f);
        tooltipBacking.rectTransform.sizeDelta = tooltipRoot.sizeDelta;
        tooltipLabel.rectTransform.sizeDelta = new Vector2(tooltipLabel.preferredWidth + 12f, 32f);
        var rect = (RectTransform)hovered.transform;
        Vector3 center = rect.TransformPoint(rect.rect.center);
        float halfH = rect.rect.height * 0.5f * rect.lossyScale.y;
        float dist = Vector3.Distance(eyeCamera.transform.position, center);
        float tipScale = Mathf.Clamp(dist * 0.00072f, 0.00038f, 0.0012f);
        tooltipRoot.position = center + rect.up * (halfH + 26f * tipScale) - rect.forward * 0.008f;
        tooltipRoot.rotation = Quaternion.LookRotation(tooltipRoot.position - eyeCamera.transform.position, eyeCamera.transform.up);
        tooltipRoot.localScale = Vector3.one * tipScale;
        tooltipCanvas.enabled = true;
    }

    public void SetSoundEnabled(bool enabled)
    {
        SoundEnabled = enabled;
        PlayerPrefs.SetInt(SoundPreferenceKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    public void Confirm(UnityEngine.UI.Button button, string message = null)
    {
        if (!wasFocused) return;
        if (button != null && button.gameObject.activeInHierarchy)
        {
            var image = button.GetComponent<UnityEngine.UI.Image>();
            if (image != null)
            {
                int found = -1;
                for (int i = 0; i < flashes.Count; i++)
                    if (flashes[i].Image == image) { found = i; break; }
                var flash = found >= 0 ? flashes[found] : new Flash { Image = image, Restore = image.color };
                if (image.color != PressColor) flash.Restore = image.color;
                flash.Remaining = FlashDuration;
                if (found >= 0) flashes[found] = flash; else flashes.Add(flash);
                image.color = PressColor;
            }
        }
        if (!Application.isBatchMode && button != null && button.gameObject.activeInHierarchy &&
            !button.name.StartsWith("CloseWidget_") && button.GetComponentInParent<AeroValueSlider>() == null) StartPress(button);
        Cue(button ? button.transform.position : transform.position);
        if (!string.IsNullOrWhiteSpace(message)) Notify(message);
    }

    public void Cue(Vector3 location, float pitch=1)
    {
        if(!wasFocused || !SoundEnabled || !source || !source.isActiveAndEnabled)return;
        if(!click)click=MakeClick();
        source.transform.position=location;
        source.pitch=pitch;
        source.PlayOneShot(click);
    }

    public void Notify(string message, float duration = 2.4f)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        notice = message;
        noticeRemaining = Mathf.Max(.5f, duration);
        if (wasFocused) SetText(notice);
    }

    public void ShowHelp()
    {
        helpRemaining = 8f;
        noticeRemaining = 0f;
        if (wasFocused) SetText(HandEntryEnabled ? HelpText : FrontIntro);
    }

    public void Tick(bool hudOpen, bool handAnchorAvailable, bool anyAimTracked, bool focused, float dt)
    {
        float elapsed = Mathf.Clamp(dt, 0f, 0.25f);
        if (!focused)
        {
            wasFocused = false;
            ClearTooltip();
            if (feedbackCanvas != null) feedbackCanvas.enabled = false;
            RestoreFlashes();
            RestorePresses();
            if (source != null && source.isPlaying) source.Stop();
            unavailableTime = availableTime = 0f;
            lossAnnounced = lossNoticeShown = false;
            recoveryRemaining = 0f;
            return;
        }
        wasFocused = true;
        var panelPosition = !hudOpen || RecoveryControlVisible
            ? new Vector3(0f, -0.28f, 1.2f) : new Vector3(0f, -0.64f, 1.4f);
        if (transform.localPosition != panelPosition) transform.localPosition = panelPosition;
        clock += elapsed;
        TickFlashes(elapsed);
        TickPresses(elapsed);

        if (hudOpen) { introDismissed = true; introRemaining = 0f; }
        if (!contextKnown || previousHudOpen != hudOpen || previousHandEntry != HandEntryEnabled)
        {
            // Opening the card or changing its entry is not a tracking-recovery event.
            contextKnown = true; previousHudOpen = hudOpen; previousHandEntry = HandEntryEnabled;
            unavailableTime = availableTime = 0f;
            lossAnnounced = lossNoticeShown = false;
            recoveryRemaining = 0f;
        }

        noticeRemaining = Mathf.Max(0f, noticeRemaining - elapsed);
        helpRemaining = Mathf.Max(0f, helpRemaining - elapsed);
        recoveryRemaining = Mathf.Max(0f, recoveryRemaining - elapsed);
        if (!introDismissed) introRemaining = Mathf.Max(0f, introRemaining - elapsed);

        bool available = hudOpen ? anyAimTracked : HandEntryEnabled ? handAnchorAvailable : anyAimTracked;
        if (available)
        {
            unavailableTime = 0f;
            availableTime += elapsed;
            if (lossAnnounced && availableTime >= 0.35f)
            {
                if (lossNoticeShown)
                {
                    recovery = "已重新识别到手\n先松开并移开手指，再点按或捏合";
                    recoveryRemaining = 2.5f;
                }
                lossAnnounced = lossNoticeShown = false;
            }
        }
        else
        {
            availableTime = 0f;
            unavailableTime += elapsed;
            if (!lossAnnounced && unavailableTime >= LostDelay)
            {
                lossAnnounced = true;
                if (clock >= nextLossNotice)
                {
                    recovery = !hudOpen && HandEntryEnabled
                        ? "将左手移入视野，手背朝向自己\n右食指轻触手背的 HUD 入口"
                        : "将双手移回视野，等待追踪恢复\n先松开并移开手指，再点按或捏合";
                    recoveryRemaining = 4.5f;
                    lossNoticeShown = true;
                    nextLossNotice = clock + 10f;
                }
            }
        }

        if (noticeRemaining > 0f) SetText(notice);
        else if (helpRemaining > 0f) SetText(HandEntryEnabled ? HelpText : FrontIntro);
        else if (!introDismissed && introRemaining > 0f) SetText(HandEntryEnabled ? TouchIntro : FrontIntro);
        else if (recoveryRemaining > 0f) SetText(recovery);
        else if (!introDismissed && !available && unavailableTime >= LostDelay) SetText(HandEntryEnabled ? TouchIntro : FrontIntro);
        else if (feedbackCanvas != null) feedbackCanvas.enabled = false;
    }

    void SetText(string value)
    {
        if (label == null || feedbackCanvas == null) return;
        string shown = AeroLoc.L(value);
        if (label.text != shown) label.text = shown;
        if (!feedbackCanvas.enabled) feedbackCanvas.enabled = true;
    }

    void TickFlashes(float dt)
    {
        for (int i = flashes.Count - 1; i >= 0; i--)
        {
            var flash = flashes[i];
            if (flash.Image == null) { flashes.RemoveAt(i); continue; }
            // Preserve changes made by selection/hover styling while the flash is active.
            if (flash.Image.color != PressColor) flash.Restore = flash.Image.color;
            flash.Remaining -= dt;
            if (flash.Remaining <= 0f || !flash.Image.gameObject.activeInHierarchy)
            {
                if (flash.Image.color == PressColor) flash.Image.color = flash.Restore;
                flashes.RemoveAt(i);
            }
            else
            {
                flash.Image.color = PressColor;
                flashes[i] = flash;
            }
        }
    }

    void StartPress(UnityEngine.UI.Button button)
    {
        var rect = (RectTransform)button.transform;
        Press press = null;
        for (int i = 0; i < presses.Count; i++) if (presses[i].Rect == rect) { press = presses[i]; break; }
        if (press == null)
        {
            press = new Press { Rect = rect, BaseScale = rect.localScale, Colliders = button.GetComponents<BoxCollider>() };
            press.BaseSizes = new Vector3[press.Colliders.Length];
            for (int i = 0; i < press.Colliders.Length; i++) press.BaseSizes[i] = press.Colliders[i].size;
            presses.Add(press);
        }
        press.Elapsed = 0f;
        ApplyPress(press, .975f);
    }

    void ApplyPress(Press press, float factor)
    {
        if (press.Rect == null) return;
        press.Rect.localScale = press.BaseScale * factor;
        float inverse = press.BaseScale.x / Mathf.Max(.001f, factor);
        for (int i = 0; i < press.Colliders.Length; i++)
            if (press.Colliders[i] != null) press.Colliders[i].size = press.BaseSizes[i] * inverse;
    }

    void TickPresses(float dt)
    {
        for (int i = presses.Count - 1; i >= 0; i--)
        {
            var press = presses[i];
            if (press.Rect == null) { presses.RemoveAt(i); continue; }
            press.Elapsed += dt;
            float t = Mathf.Clamp01(press.Elapsed / .12f);
            if (t >= 1f)
            {
                ApplyPress(press, 1f);
                presses.RemoveAt(i);
                continue;
            }
            ApplyPress(press, Mathf.Lerp(.975f, 1f, 1f - (1f - t) * (1f - t)));
        }
    }

    void RestorePresses()
    {
        foreach (var press in presses) ApplyPress(press, 1f);
        presses.Clear();
    }

    void RestoreFlashes()
    {
        foreach (var flash in flashes)
            if (flash.Image != null && flash.Image.color == PressColor) flash.Image.color = flash.Restore;
        flashes.Clear();
    }

    static AudioClip MakeClick()
    {
        const int rate = 24000;
        const float duration = 0.055f;
        var samples = new float[Mathf.CeilToInt(rate * duration)];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            float envelope = Mathf.Min(1f, t / 0.005f) * Mathf.Pow(1f - t / duration, 2f);
            samples[i] = Mathf.Sin(2f * Mathf.PI * 880f * t) * envelope * 0.45f;
        }
        var tone = AudioClip.Create("AeroSelectionTick", samples.Length, 1, rate, false);
        tone.SetData(samples, 0);
        return tone;
    }

    void OnDisable()
    {
        ClearTooltip();
        RestoreFlashes();
        if (feedbackCanvas != null) feedbackCanvas.enabled = false;
        if (source != null) source.Stop();
    }

    void OnDestroy()
    {
        RestoreFlashes();
        if (tooltipRoot != null)
        {
            if (Application.isPlaying) Destroy(tooltipRoot.gameObject); else DestroyImmediate(tooltipRoot.gameObject);
        }
        if (click != null)
        {
            if (Application.isPlaying) Destroy(click); else DestroyImmediate(click);
        }
    }
}
