using UnityEngine;
using UnityEngine.UI;

// Paints the trailing switch of a whole-row boolean setting. The row Button
// owns input and state; this component only draws the track and knob.
public sealed class AeroToggleSwitch : MonoBehaviour
{
    public Button Button { get; private set; }
    public bool IsOn { get; private set; }
    public float Blend => blend;
    Image track, knob;
    float target, blend, trackX;
    bool initialized;

    public void Configure(Button button, Image trackImage, Image knobImage, float x)
    {
        Button = button; track = trackImage; knob = knobImage; trackX = x;
        Paint();
    }

    public void Set(bool value, bool instant = false)
    {
        IsOn = value;
        target = value ? 1f : 0f;
        if (!initialized) { initialized = true; blend = target; }
        if (instant || Application.isBatchMode || !Application.isPlaying) blend = target;
        Paint();
    }

    public void SetTrackX(float x) { trackX = x; Paint(); }

    public void SetInteractable(bool enabled)
    {
        if (Button != null) Button.interactable = enabled;
        Paint();
    }

    void Update() { StepForChecks(Time.unscaledDeltaTime); }
    public void StepForChecks(float dt)
    {
        if (Mathf.Approximately(blend, target)) return;
        blend = Mathf.MoveTowards(blend, target, Mathf.Max(0f, dt) / .12f);
        Paint();
    }

    void Paint()
    {
        if (track == null || knob == null) return;
        bool enabled = Button == null || Button.IsInteractable();
        var offTrack = new Color(.24f, .30f, .30f, enabled ? 1f : .4f);
        var onTrack = new Color(.18f, .44f, .36f, enabled ? 1f : .4f);
        track.color = Color.Lerp(offTrack, onTrack, blend);
        knob.color = enabled ? Color.Lerp(new Color(.72f, .78f, .76f, 1f), Color.white, blend)
            : new Color(.72f, .78f, .76f, .4f);
        ((RectTransform)track.transform).anchoredPosition = new Vector2(trackX, 0f);
        ((RectTransform)knob.transform).anchoredPosition = new Vector2(Mathf.Lerp(-14f, 14f, blend), 0f);
    }
}
