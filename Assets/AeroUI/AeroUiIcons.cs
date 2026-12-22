using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Local IconMCP assets. Semantic names remain on GameObjects for help and checks.
// Icon + label buttons keep their geometry tied to the live caption text, so a
// ZH/EN switch never leaves an English caption inside a box measured for Chinese.
public static class AeroUiIcons
{
    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
    static readonly List<IconButtonLayout> layouts = new List<IconButtonLayout>();

    public static Sprite Get(string name)
    {
        if (cache.TryGetValue(name, out var sprite) && sprite != null) return sprite;
        sprite = Resources.Load<Sprite>("AeroIcons/" + name);
        if (sprite == null)
        {
            var texture = Resources.Load<Texture2D>("AeroIcons/" + name);
            if (texture != null)
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100);
        }
        if (sprite == null) Debug.LogError("Missing HUD icon: " + name);
        cache[name] = sprite;
        return sprite;
    }

    public static void Apply(Button button, string name, float size = 28)
    {
        foreach (var text in button.GetComponentsInChildren<TextMeshProUGUI>(true)) text.enabled = false;
        var t = button.transform.Find("ActionIcon");
        Image icon;
        if (t == null)
            icon = AeroHudView.AddPanelImage(button.transform, "ActionIcon", Get(name), Vector2.zero, new Vector2(size, size), AeroUiTokens.Ink);
        else
        {
            icon = t.GetComponent<Image>();
            icon.sprite = Get(name);
            ((RectTransform)t).sizeDelta = new Vector2(size, size);
        }
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        var existing = button.GetComponent<IconButtonLayout>();
        if (existing != null) { existing.IconName = name; existing.IconSize = size; existing.IconImage = icon; }
    }

    public static void Label(Button button, string name, string text, float size = 28, float fontSize = 22f)
        => LabelInternal(button, name, text, size, fontSize, false, false);

    // Full-width row affordance: icon left, title, optional summary and chevron right.
    public static TextMeshProUGUI Row(Button button, string name, string text, float fontSize = 22f, bool chevron = true)
        => LabelInternal(button, name, text, 24f, fontSize, true, chevron).Label;

    static IconButtonLayout LabelInternal(Button button, string name, string text, float size, float fontSize, bool leftAligned, bool chevron)
    {
        var layout = button.GetComponent<IconButtonLayout>();
        TextMeshProUGUI label;
        if (layout != null && layout.Label != null) label = layout.Label;
        else label = button.GetComponentInChildren<TextMeshProUGUI>(true);

        if (string.IsNullOrEmpty(name))
        {
            foreach (var caption in button.GetComponentsInChildren<TextMeshProUGUI>(true)) caption.enabled = false;
            var previousIcon = button.transform.Find("ActionIcon");
            if (previousIcon != null) previousIcon.gameObject.SetActive(false);
        }
        else
        {
            Apply(button, name, size);
            var restoredIcon = button.transform.Find("ActionIcon");
            if (restoredIcon != null) restoredIcon.gameObject.SetActive(true);
        }
        if (label != null)
        {
            label.enabled = true;
            label.text = text;
            label.font = AeroUiFonts.Interface;
            label.fontSize = fontSize;
            label.characterSpacing = 0;
            label.alignment = TextAlignmentOptions.Left;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            AeroLocalizationRuntime.Bind(label, text);
        }

        if (layout == null)
        {
            layout = button.gameObject.AddComponent<IconButtonLayout>();
            layout.Button = button;
            layout.Label = label;
            layouts.Add(layout);
        }
        layout.Button = button;
        layout.Label = label;
        layout.IconImage = button.transform.Find("ActionIcon")?.GetComponent<Image>();
        layout.IconName = name;
        layout.IconSize = size;
        layout.FontSize = fontSize;
        layout.LeftAligned = leftAligned;
        layout.Chevron = chevron;

        var chevronTransform = button.transform.Find("RowChevron");
        if (chevron)
        {
            Image chevronImage;
            if (chevronTransform == null)
                chevronImage = AeroHudView.AddPanelImage(button.transform, "RowChevron", Get("arrow-right"), Vector2.zero, new Vector2(20, 20), AeroUiTokens.Secondary);
            else chevronImage = chevronTransform.GetComponent<Image>();
            chevronImage.raycastTarget = false;
            chevronImage.enabled = true;
            layout.ChevronImage = chevronImage;
        }
        else if (chevronTransform != null)
        {
            layout.ChevronImage = chevronTransform.GetComponent<Image>();
            if (layout.ChevronImage != null) layout.ChevronImage.enabled = false;
        }

        layout.Apply();
        return layout;
    }

    public static void SetSummary(Button button, string text)
    {
        if (button == null) return;
        var layout = button.GetComponent<IconButtonLayout>();
        if (layout == null) return;
        if (layout.Summary == null)
        {
            layout.Summary = AeroHudView.Text(button.transform, "RowSummary", "", Vector2.zero,
                new Vector2(80, 30), 18f, AeroUiFonts.Interface, AeroUiTokens.Secondary,
                TextAlignmentOptions.Right, 0f, 0f, false);
            layout.Summary.raycastTarget = false;
            layout.Summary.enableAutoSizing = false;
            layout.Summary.textWrappingMode = TextWrappingModes.NoWrap;
        }
        layout.Summary.text = text ?? string.Empty;
        layout.Summary.enabled = !string.IsNullOrEmpty(text);
        layout.Apply();
    }

    public static void RelayoutAll()
    {
        for (int i = layouts.Count - 1; i >= 0; i--)
        {
            var layout = layouts[i];
            if (layout == null) { layouts.RemoveAt(i); continue; }
            if (layout.Button == null) continue;
            layout.Apply();
        }
    }

    public static void Tint(Button button, Color color)
    {
        if (button == null) return;
        var layout = button.GetComponent<IconButtonLayout>();
        var icon = layout != null && layout.IconImage != null ? layout.IconImage : button.transform.Find("ActionIcon")?.GetComponent<Image>();
        if (icon != null) { if (layout != null) layout.IconImage = icon; icon.color = color; }
        if (layout != null && layout.ChevronImage != null && layout.ChevronImage.enabled)
            layout.ChevronImage.color = new Color(color.r, color.g, color.b, Mathf.Min(color.a, .75f));
    }

    public static void Set(Button button, string name)
    {
        var layout = button.GetComponent<IconButtonLayout>();
        var icon = layout != null && layout.IconImage != null ? layout.IconImage : button.transform.Find("ActionIcon")?.GetComponent<Image>();
        if (icon == null) Apply(button, name);
        else { icon.sprite = Get(name); if (layout != null) layout.IconName = name; }
        if (layout != null) layout.Apply();
    }
}

// Lives on icon + text buttons. Holds no data keys or interaction logic; only
// re-centres the icon/caption pair from the live caption width and style.
public sealed class IconButtonLayout : MonoBehaviour
{
    public Button Button;
    public TextMeshProUGUI Label;
    public TextMeshProUGUI Summary;
    public Image ChevronImage;
    public Image IconImage;
    public string IconName = "";
    public float IconSize = 24f;
    public float FontSize = 22f;
    public float LabelYOffset;
    public bool LeftAligned;
    public bool Chevron;
    string lastText, lastSummary;
    float lastWidth, lastHeight, lastIconSize, lastFontSize, lastYOffset;
    bool lastLeft, lastChevron, lastHasIcon, lastSummaryOn;

    public void Apply()
    {
        if (Button == null || Label == null) return;
        var buttonRect = (RectTransform)Button.transform;
        if (buttonRect.rect.width < 1f) return;
        var iconTransform = IconImage != null ? (RectTransform)IconImage.transform : Button.transform.Find("ActionIcon") as RectTransform;
        bool hasIcon = iconTransform != null && iconTransform.gameObject.activeSelf;
        float width = buttonRect.rect.width;
        float height = buttonRect.rect.height;
        string text = Label.text ?? string.Empty;
        bool summaryOn = Summary != null && Summary.enabled;
        string summaryText = summaryOn ? (Summary.text ?? string.Empty) : string.Empty;
        if (width == lastWidth && height == lastHeight && text == lastText && summaryText == lastSummary &&
            IconSize == lastIconSize && FontSize == lastFontSize && LabelYOffset == lastYOffset &&
            LeftAligned == lastLeft && Chevron == lastChevron && hasIcon == lastHasIcon && summaryOn == lastSummaryOn) return;
        lastWidth = width; lastHeight = height; lastText = text; lastSummary = summaryText;
        lastIconSize = IconSize; lastFontSize = FontSize; lastYOffset = LabelYOffset;
        lastLeft = LeftAligned; lastChevron = Chevron; lastHasIcon = hasIcon; lastSummaryOn = summaryOn;
        float iconW = hasIcon ? IconSize : 0f;
        if (hasIcon)
        {
            iconTransform.sizeDelta = new Vector2(iconW, iconW);
            iconTransform.pivot = new Vector2(.5f, .5f);
        }

        Label.font = AeroUiFonts.Interface;
        Label.enableAutoSizing = false;
        Label.textWrappingMode = TextWrappingModes.NoWrap;
        Label.alignment = TextAlignmentOptions.Left;
        Label.characterSpacing = 0f;
        Label.rectTransform.pivot = new Vector2(0f, .5f);
        Label.rectTransform.sizeDelta = new Vector2(900f, Mathf.Min(height, 36f));

        float baseFont = FontSize;
        Label.fontSize = baseFont;
        float natural = Label.GetPreferredValues(Label.text ?? string.Empty, 0f, 0f).x;

        float padLeft = LeftAligned ? 18f : 0f;
        float padRight = LeftAligned ? 16f : 0f;
        float chevronSize = Chevron ? 20f : 0f;
        float chevronGap = Chevron ? 8f : 0f;
        float summaryWidth = (Summary != null && Summary.enabled && !string.IsNullOrEmpty(Summary.text))
            ? Summary.GetPreferredValues(Summary.text, 0f, 0f).x + 10f : 0f;
        float rightReserve = padRight + (Chevron ? chevronSize + chevronGap : 0f) + summaryWidth;
        float iconGap = hasIcon ? (LeftAligned ? 10f : 8f) : 0f;
        float maxTextWidth = LeftAligned
            ? Mathf.Max(40f, width - padLeft - iconW - iconGap - rightReserve)
            : Mathf.Max(32f, width - iconW - 24f);

        float textWidth = Mathf.Clamp(natural, 24f, maxTextWidth);
        if (natural > maxTextWidth && natural > 0f)
        {
            Label.fontSize = Mathf.Max(13f, baseFont * maxTextWidth / natural);
            natural = Label.GetPreferredValues(Label.text ?? string.Empty, 0f, 0f).x;
            textWidth = Mathf.Clamp(natural, 24f, maxTextWidth);
        }
        Label.rectTransform.sizeDelta = new Vector2(textWidth, Mathf.Min(height, 36f));

        float iconX, labelX;
        if (LeftAligned)
        {
            float left = -width * .5f;
            iconX = left + padLeft + iconW * .5f;
            labelX = left + padLeft + iconW + iconGap;
            if (Summary != null)
            {
                float summaryRight = width * .5f - padRight - (Chevron ? chevronSize + chevronGap : 0f);
                Summary.font = AeroUiFonts.Interface;
                Summary.enableAutoSizing = false;
                Summary.textWrappingMode = TextWrappingModes.NoWrap;
                Summary.alignment = TextAlignmentOptions.Right;
                Summary.rectTransform.pivot = new Vector2(1f, .5f);
                Summary.rectTransform.sizeDelta = new Vector2(summaryWidth > 0 ? summaryWidth : 10f, 30f);
                Summary.rectTransform.anchoredPosition = new Vector2(summaryRight, 0f);
            }
        }
        else
        {
            float groupWidth = iconW + iconGap + textWidth;
            float start = -groupWidth * .5f;
            iconX = start + iconW * .5f;
            labelX = start + iconW + iconGap;
            if (Summary != null) Summary.enabled = false;
        }
        if (hasIcon) iconTransform.anchoredPosition = new Vector2(iconX, 0f);
        Label.rectTransform.anchoredPosition = new Vector2(labelX, LabelYOffset);
        if (Chevron && ChevronImage != null)
        {
            var chevronRect = (RectTransform)ChevronImage.transform;
            chevronRect.sizeDelta = new Vector2(chevronSize, chevronSize);
            chevronRect.pivot = new Vector2(.5f, .5f);
            chevronRect.anchoredPosition = new Vector2(width * .5f - padRight - chevronSize * .5f, 0f);
        }
    }
}
