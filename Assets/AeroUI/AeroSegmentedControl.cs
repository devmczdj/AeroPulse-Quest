using UnityEngine;
using UnityEngine.UI;

// Two/three segment slider track used for small enumerations. Existing
// Button[] references stay untouched so raycasts, checks and handlers keep
// working; this component only paints and slides the selection thumb.
public sealed class AeroSegmentedControl : MonoBehaviour
{
    public Button[] Buttons { get; private set; }
    RectTransform thumb;
    float trackWidth;
    float segmentWidth;
    float targetX, startX, elapsed;
    int targetIndex = -1;
    bool hasThumb, animating;
    const float Duration = .14f;

    public bool Animating => animating;
    public RectTransform Thumb => thumb;
    public float TargetX => targetX;

    public void Configure(Button[] buttons, RectTransform thumbTransform, float width, float segWidth)
    {
        Buttons = buttons;
        thumb = thumbTransform;
        trackWidth = width;
        segmentWidth = segWidth;
        if (thumb != null)
        {
            thumb.SetParent(transform, false);
            thumb.anchorMin = thumb.anchorMax = new Vector2(.5f, .5f);
            thumb.pivot = new Vector2(.5f, .5f);
            thumb.gameObject.SetActive(false);
        }
    }

    public void SetSelected(int index)
    {
        if (thumb == null) return;
        if (index < 0 || Buttons == null || index >= Buttons.Length)
        {
            thumb.gameObject.SetActive(false);
            targetIndex = -1;
            hasThumb = false;
            animating = false;
            return;
        }
        thumb.gameObject.SetActive(true);
        thumb.SetSiblingIndex(1);
        if (hasThumb && targetIndex == index) return;
        thumb.sizeDelta = new Vector2(Mathf.Max(24f, segmentWidth - 6f), 36f);
        targetX = -trackWidth * .5f + segmentWidth * (index + .5f);
        targetIndex = index;
        if (!hasThumb || !gameObject.activeInHierarchy)
        {
            hasThumb = true;
            animating = false;
            thumb.anchoredPosition = new Vector2(targetX, 0f);
            return;
        }
        startX = thumb.anchoredPosition.x;
        elapsed = 0f;
        animating = Mathf.Abs(startX - targetX) > .5f;
    }

    void Update() { Step(Time.unscaledDeltaTime); }
    public void StepForChecks(float dt) { Step(dt); }

    void Step(float dt)
    {
        if (!animating || thumb == null) return;
        elapsed += Mathf.Max(0f, dt);
        float t = Mathf.Clamp01(elapsed / Duration);
        float eased = 1f - Mathf.Pow(1f - t, 3f);
        thumb.anchoredPosition = new Vector2(Mathf.Lerp(startX, targetX, eased), 0f);
        if (t < 1f) return;
        thumb.anchoredPosition = new Vector2(targetX, 0f);
        animating = false;
    }
}
