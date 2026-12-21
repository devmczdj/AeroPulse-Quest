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
    int selected = -1;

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
        selected = index;
        if (thumb == null) return;
        if (index < 0 || Buttons == null || index >= Buttons.Length)
        {
            thumb.gameObject.SetActive(false);
            return;
        }
        thumb.gameObject.SetActive(true);
        thumb.sizeDelta = new Vector2(Mathf.Max(24f, segmentWidth - 6f), 36f);
        thumb.anchoredPosition = new Vector2(-trackWidth * .5f + segmentWidth * (index + .5f), 0f);
        thumb.SetSiblingIndex(1);
    }
}
