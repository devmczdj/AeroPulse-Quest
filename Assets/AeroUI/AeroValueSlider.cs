using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One captured pointer previews a value. Release commits; loss/hide cancels.
// Inline layout: the interactive rail sits left of a right-aligned readout so
// the row title, rail and value share one baseline inside the 280 px column.
public sealed class AeroValueSlider : MonoBehaviour
{
    public static AeroValueSlider Active { get; private set; }
    public Button Button { get; private set; }
    public float Value { get; private set; }
    public bool Interacting => InteractionOwner != null;
    public string InteractionOwner { get; private set; }
    public Action BeforeCapture { private get; set; }
    public Action<float?> Preview { private get; set; }
    float minimum, maximum, step, startValue, width;
    Matrix4x4 capturedInverse; Plane capturedPlane;
    RectTransform thumb, fill, rail; TextMeshProUGUI valueLabel; Func<float, string> formatter; Action<float> changed;

    public static AeroValueSlider Build(Transform parent, string name, Vector2 position, Vector2 size, float min, float max, float initial, float increment, Func<float, string> format, Action<float> onChange)
    {
        var root = AeroHudView.NewRect(name, parent, position, size);
        var slider = root.gameObject.AddComponent<AeroValueSlider>();
        const float valueWidth = 76f;
        float trackWidth = Mathf.Max(120f, size.x - valueWidth - 10f);
        slider.minimum = min; slider.maximum = max; slider.step = increment;
        slider.width = trackWidth - 20f;
        slider.formatter = format; slider.changed = onChange;
        slider.valueLabel = AeroHudView.Text(root, "Value", "", new Vector2(size.x * .5f - valueWidth, 0f),
            new Vector2(valueWidth, 30f), 20f, AeroUiFonts.Interface, AeroUiTokens.Ink, TextAlignmentOptions.Right, 0f, 0f);
        slider.valueLabel.enableAutoSizing = false;
        slider.valueLabel.textWrappingMode = TextWrappingModes.NoWrap;
        var track = AeroHudView.AddPanelImage(root, "TrackHit", AeroUiSprites.White,
            new Vector2(-size.x * .5f + trackWidth * .5f, 0f), new Vector2(trackWidth, size.y), new Color(0, 0, 0, 0));
        slider.Button = track.gameObject.AddComponent<Button>();
        slider.Button.targetGraphic = track;
        slider.Button.transition = Selectable.Transition.None;
        track.gameObject.AddComponent<BoxCollider>().size = new Vector3(trackWidth, size.y, 8f);
        slider.rail = AeroHudView.AddPanelImage(track.transform, "Rail", AeroUiSprites.White, Vector2.zero, new Vector2(slider.width, 4f), new Color(.3f, .38f, .38f, 1f)).rectTransform;
        slider.fill = (RectTransform)AeroHudView.AddPanelImage(track.transform, "Fill", AeroUiSprites.White, Vector2.zero, new Vector2(1f, 4f), AeroUiTokens.Mint).transform;
        slider.thumb = (RectTransform)AeroHudView.AddPanelImage(track.transform, "Thumb", AeroUiSprites.Dot, Vector2.zero, new Vector2(24f, 24f), AeroUiTokens.Ink).transform;
        slider.SetValueWithoutNotify(initial);
        return slider;
    }

    // The zoom footer stretches with its window. Keep the hit box and pointer mapping in sync.
    internal void LayoutZoom(float rowWidth)
    {
        const float readout = 64f;
        float trackWidth = rowWidth - readout - 10f;
        width = trackWidth - 20f;
        ((RectTransform)transform).sizeDelta = new Vector2(rowWidth, 44f);
        var track = (RectTransform)Button.transform;
        track.sizeDelta = new Vector2(trackWidth, 44f);
        track.anchoredPosition = new Vector2((trackWidth - rowWidth) * .5f, 0);
        Button.GetComponent<BoxCollider>().size = new Vector3(trackWidth, 44f, 8f);
        rail.sizeDelta = new Vector2(width, 5f);
        thumb.sizeDelta = new Vector2(26f, 26f);
        valueLabel.rectTransform.sizeDelta = new Vector2(readout, 36f);
        valueLabel.rectTransform.anchoredPosition = new Vector2(rowWidth * .5f - readout, 0);
        valueLabel.fontSize = 22f;
        Paint();
    }

    public void SetValueWithoutNotify(float value, bool showUnclampedValue = false)
    {
        if (Interacting) return;
        float displayed = showUnclampedValue ? value : Quantize(value);
        if (displayed == Value && valueLabel.text.Length != 0) return;
        Value = displayed;
        Paint();
    }

    public void SetInteractable(bool enabled)
    {
        Button.interactable = enabled;
        if (!enabled) CancelInteraction();
        valueLabel.color = enabled ? AeroUiTokens.Ink : AeroUiTokens.Tertiary;
        thumb.GetComponent<Image>().color = enabled ? AeroUiTokens.Ink : AeroUiTokens.Tertiary;
    }

    float Quantize(float value) => Mathf.Clamp(Mathf.Round((value - minimum) / step) * step + minimum, minimum, maximum);
    public void RefreshLabel() => Paint();
    void Paint()
    {
        float t = Mathf.InverseLerp(minimum, maximum, Value);
        thumb.anchoredPosition = new Vector2((t - .5f) * width, 0f);
        fill.sizeDelta = new Vector2(Mathf.Max(1f, t * width), rail.sizeDelta.y);
        fill.anchoredPosition = new Vector2((t - 1f) * width * .5f, 0f);
        valueLabel.text = formatter(Value);
    }

    public bool BeginInteraction(string owner)
    {
        if (!isActiveAndEnabled || !Button.IsInteractable() || Active != null) return false;
        BeforeCapture?.Invoke();
        Active = this; InteractionOwner = owner; startValue = Value;
        capturedInverse = Button.transform.worldToLocalMatrix;
        capturedPlane = new Plane(Button.transform.forward, Button.transform.position);
        return true;
    }

    public void SetFromWorldPoint(Vector3 point)
    {
        if (!Interacting) return;
        float next = Quantize(Mathf.Lerp(minimum, maximum, capturedInverse.MultiplyPoint3x4(point).x / width + .5f));
        if (next == Value) return;
        Value = next;
        Paint();
        Preview?.Invoke(Value);
    }

    public void SetFromRay(Ray ray) { if (Interacting && capturedPlane.Raycast(ray, out float distance) && distance >= 0 && distance < 5) SetFromWorldPoint(ray.GetPoint(distance)); }
    public void EndInteraction(string owner) { if (InteractionOwner != owner) return; float value = Value; InteractionOwner = null; if (Active == this) Active = null; if (!Mathf.Approximately(value, startValue)) changed?.Invoke(value); else Preview?.Invoke(null); }
    public void CancelInteraction() { if (!Interacting) return; InteractionOwner = null; if (Active == this) Active = null; Value = startValue; Paint(); Preview?.Invoke(null); }
    void OnDisable() => CancelInteraction();
    void OnDestroy() { if (Active == this) Active = null; }
}
