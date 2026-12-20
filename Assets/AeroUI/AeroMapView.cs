using System;
using TMPro;
using UnityEngine;

public class AeroMapView : MonoBehaviour
{
    public UnityEngine.UI.Button AdvanceButton { get; private set; }
    public UnityEngine.UI.Button ClearButton { get; private set; }
    public UnityEngine.UI.Button StartNavButton { get; private set; }
    public RectTransform CurrentMarker { get; private set; }
    public RectTransform NextMarker { get; private set; }
    public TextMeshProUGUI CurrentLabel { get; private set; }
    public TextMeshProUGUI NextLabel { get; private set; }
    public TextMeshProUGUI PickedLabel { get; private set; }
    public TextMeshProUGUI RouteEstimateLabel { get; private set; }
    public Action NavRequested;
    bool navActive;
    TextMeshProUGUI stepLabel;
    TextMeshProUGUI advanceLabel;
    RectTransform plannedLine;
    AeroRouteDemo route;
    bool compactMode;
    UnityEngine.UI.Button hoverLeft, hoverRight;

    public static AeroMapView Build(Transform parent, AeroRouteDemo route, bool compact = false)
    {
        var size = compact ? new Vector2(540, 340) : new Vector2(760, 430);
        var root = AeroHudView.NewRect("MapContent", parent, Vector2.zero, size);
        var view = root.gameObject.AddComponent<AeroMapView>();
        view.route = route;
        view.compactMode = compact;
        view.Create();
        route.Changed += view.Refresh;
        view.Refresh();
        return view;
    }

    void OnDestroy() { if (route != null) route.Changed -= Refresh; }

    public RectTransform Board { get; private set; }
    RectTransform target;

    public void SetNavigating(bool active)
    {
        navActive = active;
        if (StartNavButton != null)
        {
            AeroUiIcons.Label(StartNavButton, active ? "pause" : "play", active ? "停止巡航" : "开始巡航", 18, 18);
            var label = StartNavButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.font = AeroUiFonts.Interface;
        }
        PaintButtons();
    }

    public void Pick(Vector3 world)
    {
        Vector2 point = Board.InverseTransformPoint(world);
        if (!Board.rect.Contains(point)) return;
        for (int i = 0; i < route.Count; i++)
        {
            var stop = route.StopAt(i);
            if (Vector2.Distance(point, stop.Position) < 23) point = stop.Position;
        }
        route.SetDestination(point);
    }

    // Intersect the sampled elevation field with three height levels, on a coarse grid.
    void Contours(RectTransform board)
    {
        for (int x = -200; x < 200; x += 40)
        for (int y = -100; y < 100; y += 40)
        {
            var p = new Vector2(x, y);
            var corners = new[] { p, p + Vector2.right * 40, p + Vector2.one * 40, p + Vector2.up * 40 };
            for (int level = 1550; level <= 1950; level += 200)
            {
                Vector2? start = null;
                for (int i = 0; i < 4; i++)
                {
                    var a = corners[i];
                    var b = corners[(i + 1) % 4];
                    int h = route.Elevation(a), k = route.Elevation(b);
                    if ((h < level) == (k < level)) continue;
                    var hit = Vector2.Lerp(a, b, Mathf.InverseLerp(h, k, level));
                    if (start.HasValue)
                    {
                        Line(board, "Contour", start.Value, hit, 2, new Color(.7f, .85f, .8f, .32f));
                        start = null;
                    }
                    else start = hit;
                }
            }
        }
    }

    void Create()
    {
        var boardPos = compactMode ? new Vector2(0, 14) : new Vector2(-98, 22);
        var boardSize = compactMode ? new Vector2(492, 236) : new Vector2(432, 236);
        var board = AeroHudView.NewRect("RouteBoard", transform, boardPos, boardSize);
        Board = board;
        board.gameObject.AddComponent<UnityEngine.UI.Button>();
        board.gameObject.AddComponent<BoxCollider>().size = new Vector3(boardSize.x, boardSize.y, 8);
        Contours(board);
        for (int i = 1; i < route.Count; i++)
            Line(board, "RouteSegment" + i, route.StopAt(i - 1).Position, route.StopAt(i).Position,
                 5f, new Color(0.48f, 0.91f, 0.77f, 0.55f));
        plannedLine = AeroHudView.AddPanelImage(board, "PlannedLine", AeroUiSprites.Pill, Vector2.zero,
            new Vector2(10, 4), AeroUiTokens.Amber).rectTransform;
        plannedLine.gameObject.SetActive(false);
        for (int i = 0; i < route.Count; i++)
        {
            var stop = route.StopAt(i);
            AeroHudView.AddPanelImage(board, "Stop" + i, AeroUiSprites.Dot, stop.Position,
                                     new Vector2(12, 12), AeroUiTokens.Ink);
            Label(board, "Place" + i, stop.Name, stop.Position + new Vector2(0, i % 2 == 0 ? -21 : 23),
                  new Vector2(116, 26), 18, AeroUiTokens.Ink, true);
        }
        CurrentMarker = (RectTransform)AeroHudView.AddPanelImage(board, "CurrentMarker", AeroUiSprites.Dot,
            Vector2.zero, new Vector2(30, 30), AeroUiTokens.Mint).transform;
        AeroHudView.AddPanelImage(CurrentMarker, "CurrentCore", AeroUiSprites.Dot, Vector2.zero,
            new Vector2(13, 13), new Color(0.03f, 0.09f, 0.09f, 1));
        NextMarker = (RectTransform)AeroHudView.AddPanelImage(board, "NextMarker", AeroUiSprites.White,
            Vector2.zero, new Vector2(17, 17), AeroUiTokens.Mint).transform;
        NextMarker.localRotation = Quaternion.Euler(0, 0, 45);
        target = AeroHudView.AddPanelImage(board, "Picked", AeroUiSprites.Dot, Vector2.zero,
            new Vector2(20, 20), AeroUiTokens.Amber).rectTransform;
        if (compactMode)
        {
            Label(transform, "MapOrientation", AeroRouteDemo.Disclosure, new Vector2(-246, 148),
                  new Vector2(210, 26), 17, AeroUiTokens.Secondary);
            PickedLabel = AeroHudView.Text(transform, "PickedInfo", "", new Vector2(246, 148),
                  new Vector2(276, 28), 19, AeroUiFonts.Interface, AeroUiTokens.Secondary, TextAlignmentOptions.Right, 0, 0);
            PickedLabel.rectTransform.pivot = new Vector2(1f, .5f);
            CurrentLabel = Label(transform, "MapCurrent", "", new Vector2(-246, -134),
                                 new Vector2(340, 30), 19, AeroUiTokens.Ink);
            NextLabel = Label(transform, "MapNext", "", Vector2.zero, new Vector2(10, 10), 16, AeroUiTokens.Ink);
            NextLabel.enabled = false;
            stepLabel = Label(transform, "DemoPosition", "", Vector2.zero, new Vector2(10, 10), 16, AeroUiTokens.Secondary);
            stepLabel.enabled = false;
            AdvanceButton = AeroHudView.ActionButton(transform, "AdvanceDemo", "下一站",
                new Vector2(154, -134), new Vector2(64, 44), new Vector3(68, 48, 8));
            advanceLabel = AdvanceButton.GetComponentInChildren<TextMeshProUGUI>();
            advanceLabel.font = AeroUiFonts.Interface;
            advanceLabel.fontSize = 15;
            AeroUiIcons.Apply(AdvanceButton, "arrow-right", 24);
            AdvanceButton.onClick.AddListener(route.Advance);
            ClearButton = AeroDemoCards.Action(transform, "ClearPoint", "清除", new Vector2(226, -134),
                new Vector2(52, 44), () => route.SetDestination(null));
            ClearButton.GetComponentInChildren<TextMeshProUGUI>().fontSize = 15;
            AeroUiIcons.Apply(ClearButton, "trash", 22);
        }
        else
        {
            Label(transform, "MapOrientation", AeroRouteDemo.Disclosure, new Vector2(-314, 152),
                  new Vector2(240, 26), 16, new Color(.75f, .92f, .87f, .32f));
            Label(transform, "CurrentHeading", "当前位置", new Vector2(134, 114),
                  new Vector2(180, 26), 16, AeroUiTokens.Mint);
            CurrentLabel = Label(transform, "MapCurrent", "", new Vector2(134, 84),
                                 new Vector2(180, 34), 22, AeroUiTokens.Ink);
            Label(transform, "NextHeading", "下一站", new Vector2(134, 44),
                  new Vector2(180, 26), 16, AeroUiTokens.Amber);
            NextLabel = Label(transform, "MapNext", "", new Vector2(134, 14),
                              new Vector2(180, 34), 22, AeroUiTokens.Ink);
            stepLabel = Label(transform, "DemoPosition", "", new Vector2(134, -18),
                              new Vector2(180, 26), 16, AeroUiTokens.Secondary);
            AdvanceButton = AeroHudView.ActionButton(transform, "AdvanceDemo", "下一站",
                new Vector2(224, -56), new Vector2(180, 42), new Vector3(188, 48, 8));
            advanceLabel = AdvanceButton.GetComponentInChildren<TextMeshProUGUI>();
            advanceLabel.font = AeroUiFonts.Interface;
            advanceLabel.fontSize = 18;
            AdvanceButton.onClick.AddListener(route.Advance);
            ClearButton = AeroDemoCards.Action(transform, "ClearPoint", "清除标定", new Vector2(224, -104),
                new Vector2(180, 38), () => route.SetDestination(null));
            AeroUiIcons.Label(ClearButton, "trash", "清除标定", 18, 18);
            RouteEstimateLabel = Label(transform, "RouteEstimate", "", new Vector2(-314, -154),
                new Vector2(432, 32), 18, AeroUiTokens.Mint);
            StartNavButton = AeroDemoCards.Action(transform, "StartNav", "开始巡航", new Vector2(224, -154),
                new Vector2(180, 42), () => NavRequested?.Invoke());
            SetNavigating(false);
        }
    }

    void Refresh()
    {
        bool hasDest = route.Destination.HasValue;
        target.gameObject.SetActive(hasDest);
        if (hasDest) target.anchoredPosition = route.Destination.Value;
        CurrentMarker.anchoredPosition = route.Current.Position;
        NextMarker.gameObject.SetActive(route.NextIndex >= 0);
        if (route.NextIndex >= 0) NextMarker.anchoredPosition = route.StopAt(route.NextIndex).Position;
        if (plannedLine != null)
        {
            var guidance = route.GuidancePoint;
            plannedLine.gameObject.SetActive(guidance.HasValue);
            if (guidance.HasValue)
            {
                Vector2 a = route.Current.Position, b = guidance.Value;
                plannedLine.GetComponent<UnityEngine.UI.Image>().color = hasDest ? AeroUiTokens.Amber : AeroUiTokens.Mint;
                plannedLine.anchoredPosition = (a + b) * .5f;
                plannedLine.sizeDelta = new Vector2((b - a).magnitude, 4f);
                plannedLine.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
            }
        }
        if (compactMode)
        {
            CurrentLabel.text = route.Current.DisplayName + " → " +
                (route.NextIndex >= 0 ? route.StopAt(route.NextIndex).DisplayName : "终点");
            if (PickedLabel != null)
            {
                if (hasDest)
                {
                    var p = route.Destination.Value;
                    PickedLabel.text = $"{route.PlaceName(p)} · {route.DistanceKm(p):0.0}km · {route.Elevation(p)}m";
                    PickedLabel.color = AeroUiTokens.Amber;
                }
                else
                {
                    PickedLabel.text = route.GuidancePoint.HasValue
                        ? $"{route.Current.NextLegKm:0.0}km · {route.StopAt(route.NextIndex).ElevationMeters}m"
                        : route.NextIndex < 0 ? "已到终点" : "点按地图标定目的地";
                    PickedLabel.color = route.GuidancePoint.HasValue ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
                }
            }
            AeroUiIcons.Set(AdvanceButton, route.NextIndex < 0 ? "rotate-ccw" : "arrow-right");
        }
        else
        {
            CurrentLabel.text = route.Current.Name;
            NextLabel.text = route.NextName;
            stepLabel.text = "演示 " + (route.CurrentIndex + 1) + " / " + route.Count;
            if (RouteEstimateLabel != null)
            {
                if (hasDest)
                {
                    var p = route.Destination.Value;
                    float km = route.DistanceKm(p);
                    int eta = Mathf.Max(1, Mathf.RoundToInt(km * 5.33f));
                    RouteEstimateLabel.text = $"{route.PlaceName(p)} · {km:0.0} km · {route.Elevation(p)}m · 预计 {eta}m";
                    RouteEstimateLabel.color = AeroUiTokens.Amber;
                }
                else if (route.NextIndex >= 0)
                {
                    var next = route.StopAt(route.NextIndex);
                    int eta = Mathf.Max(1, Mathf.RoundToInt(route.Current.NextLegKm * 5.33f));
                    string climb = route.Current.NextClimbMeters > 0 ? $"+{route.Current.NextClimbMeters}m · " : "";
                    RouteEstimateLabel.text = $"{next.DisplayName} · {route.Current.NextLegKm:0.0} km · {climb}预计 {eta}m";
                    RouteEstimateLabel.color = AeroUiTokens.Mint;
                }
                else
                {
                    RouteEstimateLabel.text = "已到终点";
                    RouteEstimateLabel.color = AeroUiTokens.Secondary;
                }
            }
        }
        advanceLabel.text = route.NextIndex < 0 ? "重新开始" : "下一站";
        if (ClearButton != null) ClearButton.interactable = hasDest;
        PaintButtons();
    }

    public void SetHover(bool hover)
    {
        hoverLeft = hover ? AdvanceButton : null;
        hoverRight = null;
        PaintButtons();
    }

    public void SetHover(UnityEngine.UI.Button left, UnityEngine.UI.Button right)
    {
        if (hoverLeft == left && hoverRight == right) return;
        hoverLeft = left;
        hoverRight = right;
        PaintButtons();
    }

    void PaintButtons()
    {
        if (AdvanceButton != null)
        {
            bool advHover = AdvanceButton == hoverLeft || AdvanceButton == hoverRight;
            AdvanceButton.GetComponent<UnityEngine.UI.Image>().color = advHover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
            advanceLabel.color = advHover ? AeroUiTokens.Mint : AeroUiTokens.Ink;
            AeroUiIcons.Tint(AdvanceButton, advHover ? AeroUiTokens.Mint : AeroUiTokens.Ink);
        }
        if (ClearButton != null)
        {
            bool enabled = ClearButton.interactable;
            bool clrHover = enabled && (ClearButton == hoverLeft || ClearButton == hoverRight);
            ClearButton.GetComponent<UnityEngine.UI.Image>().color = !enabled ? new Color(.08f, .11f, .12f, .45f)
                : clrHover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
            var tint = !enabled ? AeroUiTokens.Tertiary : clrHover ? AeroUiTokens.Amber : AeroUiTokens.Ink;
            var label = ClearButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.color = tint;
            AeroUiIcons.Tint(ClearButton, tint);
        }
        if (StartNavButton != null)
        {
            bool navHover = StartNavButton == hoverLeft || StartNavButton == hoverRight;
            StartNavButton.GetComponent<UnityEngine.UI.Image>().color = navHover ? AeroUiTokens.ButtonHover
                : navActive ? new Color(.34f, .24f, .10f, 1f) : new Color(.2f, .31f, .28f, 1f);
            var tint = navHover ? AeroUiTokens.Mint : navActive ? AeroUiTokens.Amber : AeroUiTokens.Mint;
            var label = StartNavButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.color = tint;
            AeroUiIcons.Tint(StartNavButton, tint);
        }
    }

    static void Line(Transform parent, string name, Vector2 a, Vector2 b, float width, Color color)
    {
        var image = AeroHudView.AddPanelImage(parent, name, AeroUiSprites.Pill, (a + b) * 0.5f,
                                              new Vector2((b - a).magnitude, width), color);
        image.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
    }

    static TextMeshProUGUI Label(Transform parent, string name, string text, Vector2 position,
                                 Vector2 size, float fontSize, Color color, bool centered = false)
        => AeroHudView.Text(parent, name, text, position, size, fontSize, AeroUiFonts.Interface, color,
                            centered ? TextAlignmentOptions.Center : TextAlignmentOptions.Left, 0, 0, centered);
}
