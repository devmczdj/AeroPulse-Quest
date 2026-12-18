using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class AeroDemoCards : MonoBehaviour
{
    AeroRouteDemo route;
    Image[] stops;
    TextMeshProUGUI[] stopLabels;
    TextMeshProUGUI summary, pulse, signal, signalCaption, status;
    Image[] intensity;
    RectTransform climbSignals;
    Button cruiseButton, climbButton;
    bool climbing;

    internal static TextMeshProUGUI Label(Transform root, string name, string text, float x, float y,
        float width, float height, float fontSize, Color color, bool centered = false)
    {
        var label = AeroHudView.Text(root, name, text, new Vector2(x, y), new Vector2(width, height),
            fontSize, AeroUiFonts.Interface, color, centered ? TextAlignmentOptions.Center : TextAlignmentOptions.Left,
            0, 0, centered);
        label.raycastTarget = false;
        return label;
    }

    internal static Button Action(Transform root, string name, string text, Vector2 position, Vector2 size, Action action)
    {
        var button = AeroHudView.ActionButton(root, name, text, position, size, new Vector3(size.x, size.y + 4, 8));
        var label = button.GetComponentInChildren<TextMeshProUGUI>();
        label.font = AeroUiFonts.Interface;
        label.characterSpacing = 0;
        label.fontSize = 20;
        button.onClick.AddListener(() => action());
        return button;
    }

    static Image Mark(Transform root, string name, Vector2 position, Vector2 size, Color color, Sprite sprite = null)
        => AeroHudView.AddPanelImage(root, name, sprite == null ? AeroUiSprites.White : sprite, position, size, color);

    internal static void BuildElevation(RectTransform root, AeroRouteDemo route)
    {
        var card = root.gameObject.AddComponent<AeroDemoCards>();
        card.route = route ?? new AeroRouteDemo();
        Label(root, "ElevationTitle", "5 站赛段海拔", -188, 79, 240, 34, 26, AeroUiTokens.Ink);
        Label(root, "ElevationDisclosure", "示意路线", 76, 79, 104, 28, 19, AeroUiTokens.Secondary);
        var points = new Vector2[card.route.Count];
        card.stops = new Image[points.Length];
        card.stopLabels = new TextMeshProUGUI[points.Length];
        float totalKm = card.route.StopAt(points.Length - 1).DistanceFromStartKm;
        int min = int.MaxValue, max = int.MinValue;
        for (int i = 0; i < points.Length; i++)
        {
            int elevation = card.route.StopAt(i).ElevationMeters;
            min = Mathf.Min(min, elevation);
            max = Mathf.Max(max, elevation);
        }
        for (int i = 0; i < points.Length; i++)
        {
            var stop = card.route.StopAt(i);
            points[i] = new Vector2(Mathf.Lerp(-158, 158, stop.DistanceFromStartKm / totalKm),
                Mathf.Lerp(-13, 46, Mathf.InverseLerp(min, max, stop.ElevationMeters)));
            if (i == 0) continue;
            Vector2 start = points[i - 1], delta = points[i] - start;
            var stroke = Mark(root, "ElevationLeg" + i, start + delta / 2, new Vector2(delta.magnitude, 2),
                AeroUiTokens.Secondary);
            stroke.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }
        for (int i = 0; i < points.Length; i++)
        {
            var point = points[i];
            card.stops[i] = Mark(root, "ElevationStop" + i, point, new Vector2(12, 12), AeroUiTokens.Secondary, AeroUiSprites.Dot);
            card.stopLabels[i] = Label(root, "ElevationStation" + i, $"CP{i + 1}\n{card.route.StopAt(i).ElevationMeters}m",
                point.x, -37, 58, 36, 15, AeroUiTokens.Secondary, true);
        }
        card.summary = Label(root, "ElevationNext", "", -188, -80, 268, 34, 20, AeroUiTokens.Ink);
        Action(root, "ElevationAdvance", "下一站", new Vector2(140, -80), new Vector2(100, 40), card.route.Advance);
        card.route.Changed += card.RefreshElevation;
        card.RefreshElevation();
    }

    void RefreshElevation()
    {
        for (int i = 0; i < stops.Length; i++)
        {
            Color color = i == route.CurrentIndex ? AeroUiTokens.Mint
                : i == route.NextIndex ? AeroUiTokens.Amber : AeroUiTokens.Secondary;
            stops[i].color = stopLabels[i].color = color;
        }
        summary.text = route.NextLegSummary;
        var next = transform.Find("ElevationAdvance").GetComponentInChildren<TextMeshProUGUI>();
        next.text = route.NextIndex >= 0 ? "下一站" : "回到起点";
    }

    internal static void BuildFusion(RectTransform root)
    {
        var card = root.gameObject.AddComponent<AeroDemoCards>();
        Label(root, "FusionTitle", "双动脉纠偏", -188, 79, 232, 34, 26, AeroUiTokens.Ink);
        Label(root, "FusionDisclosure", "模拟数据", 76, 79, 104, 28, 19, AeroUiTokens.Secondary);
        card.pulse = Label(root, "FusionPulse", "", -188, 22, 170, 52, 35, AeroUiTokens.Ink);
        card.signal = Label(root, "FusionSignal", "", -5, 45, 192, 26, 19, AeroUiTokens.Secondary);
        card.signalCaption = Label(root, "FusionSignalCaption", "", -5, 4, 192, 25, 19, AeroUiTokens.Mint);
        card.status = Label(root, "FusionStatus", "", -188, -28, 198, 28, 19, AeroUiTokens.Mint);
        card.intensity = new Image[5];
        for (int i = 0; i < card.intensity.Length; i++)
            card.intensity[i] = Mark(root, "FusionIntensity" + i, new Vector2(12 + 37 * i, -28),
                new Vector2(31, 7), AeroUiTokens.Secondary);
        card.climbSignals = AeroHudView.NewRect("FusionSignalBars", root, Vector2.zero, new Vector2(420, 220));
        Mark(card.climbSignals, "WristSignalBar", new Vector2(84, 23), new Vector2(178, 5), AeroUiTokens.Amber);
        Mark(card.climbSignals, "TempleSignalBar", new Vector2(65, -18), new Vector2(140, 5), AeroUiTokens.Mint);
        card.cruiseButton = Action(root, "FusionCruise", "平路巡航", new Vector2(-97, -78), new Vector2(180, 40),
            () => card.SetClimbing(false));
        card.climbButton = Action(root, "FusionClimb", "陡坡摆臂", new Vector2(97, -78), new Vector2(180, 40),
            () => card.SetClimbing(true));
        card.SetClimbing(false);
    }

    void SetClimbing(bool value)
    {
        climbing = value;
        signal.text = value ? "腕表 180 SPM 干扰" : "STA + PPG";
        signalCaption.text = value ? "镜腿 STA 核验 142 BPM" : "136–140 BPM";
        status.text = value ? "已滤除摆臂噪声" : "STA+PPG 一致";
        climbSignals.gameObject.SetActive(value);
        foreach (var bar in intensity) bar.gameObject.SetActive(!value);
        cruiseButton.GetComponentInChildren<TextMeshProUGUI>().color = value ? AeroUiTokens.Ink : AeroUiTokens.Mint;
        climbButton.GetComponentInChildren<TextMeshProUGUI>().color = value ? AeroUiTokens.Amber : AeroUiTokens.Ink;
        RefreshPulse();
    }

    void Update()
    {
        if (pulse != null && !climbing && Time.frameCount % 8 == 0) RefreshPulse();
    }

    void RefreshPulse()
    {
        int bpm = climbing ? 142 : Mathf.RoundToInt(138 + 2 * Mathf.Sin(Time.unscaledTime * 2));
        pulse.SetText("{0} BPM", bpm);
        int activeBars = bpm >= 139 ? 4 : 3;
        for (int i = 0; i < intensity.Length; i++)
            intensity[i].color = i < activeBars ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
    }

    internal static void BuildTemple(RectTransform root, PinchHudExperiment owner)
    {
        Label(root, "TempleTitle", "镜腿手势演示（手部代理）", -188, 75, 360, 42, 25, AeroUiTokens.Ink);
        string[] hints = { "单击", "双击", "前后滑动", "长按" };
        for (int i = 0; i < hints.Length; i++)
        {
            int gesture = i;
            float x = i % 2 == 0 ? -98 : 98;
            float y = i < 2 ? 23 : -54;
            Action(root, "TempleGesture" + i, GestureLabel(i), new Vector2(x, y), new Vector2(178, 40),
                () => owner?.RunTempleGesture(gesture));
            Label(root, "TempleHint" + i, hints[i], x, y - 31, 170, 26, 18, AeroUiTokens.Secondary, true);
        }
    }

    internal static string GestureLabel(int index) => gestureLabels[index];
    static readonly string[] gestureLabels = { "唤醒", "隐卡", "亮度", "复位" };

    void OnDestroy()
    {
        if (route != null) route.Changed -= RefreshElevation;
    }
}
