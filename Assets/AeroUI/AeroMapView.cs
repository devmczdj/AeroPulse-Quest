using TMPro;
using UnityEngine;

public class AeroMapView : MonoBehaviour
{
    public UnityEngine.UI.Button AdvanceButton { get; private set; }
    public RectTransform CurrentMarker { get; private set; }
    public RectTransform NextMarker { get; private set; }
    public TextMeshProUGUI CurrentLabel { get; private set; }
    public TextMeshProUGUI NextLabel { get; private set; }
    TextMeshProUGUI stepLabel;
    TextMeshProUGUI advanceLabel;
    AeroRouteDemo route;

    public static AeroMapView Build(Transform parent, AeroRouteDemo route)
    {
        var root = AeroHudView.NewRect("MapContent", parent, Vector2.zero, new Vector2(760, 430));
        var view = root.gameObject.AddComponent<AeroMapView>();
        view.route = route;
        view.Create();
        route.Changed += view.Refresh;
        view.Refresh();
        return view;
    }

    void OnDestroy() { if (route != null) route.Changed -= Refresh; }

    public RectTransform Board { get; private set; }
    RectTransform target;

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
                        Line(board, "Contour", start.Value, hit, 2, new Color(.7f,.85f,.8f,.32f));
                        start = null;
                    }
                    else start = hit;
                }
            }
        }
    }

    void Create()
    {
        var board = AeroHudView.NewRect("RouteBoard", transform, new Vector2(-128, -6), new Vector2(432, 232));
        Board = board;
        board.gameObject.AddComponent<UnityEngine.UI.Button>();
        board.gameObject.AddComponent<BoxCollider>().size = new Vector3(432,232,8);
        Contours(board);
        for (int i = 1; i < route.Count; i++)
            Line(board, "RouteSegment" + i, route.StopAt(i - 1).Position, route.StopAt(i).Position,
                 5f, new Color(0.48f, 0.91f, 0.77f, 0.85f));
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
            Vector2.zero, new Vector2(17, 17), AeroUiTokens.Amber).transform;
        NextMarker.localRotation = Quaternion.Euler(0, 0, 45);
        target = AeroHudView.AddPanelImage(board, "Picked", AeroUiSprites.Dot, Vector2.zero,
            new Vector2(20,20), AeroUiTokens.Amber).rectTransform;
        Label(transform, "MapOrientation", AeroRouteDemo.Disclosure, new Vector2(-336, 104),
              new Vector2(220, 26), 18, AeroUiTokens.Secondary);
        Label(transform, "CurrentHeading", "当前位置", new Vector2(112, 88),
              new Vector2(240, 28), 18, AeroUiTokens.Mint);
        CurrentLabel = Label(transform, "MapCurrent", "", new Vector2(112, 55),
                             new Vector2(240, 36), 22, AeroUiTokens.Ink);
        Label(transform, "NextHeading", "下一站", new Vector2(112, 12),
              new Vector2(240, 28), 18, AeroUiTokens.Amber);
        NextLabel = Label(transform, "MapNext", "", new Vector2(112, -20),
                          new Vector2(240, 36), 22, AeroUiTokens.Ink);
        stepLabel = Label(transform, "DemoPosition", "", new Vector2(112, -55),
                          new Vector2(240, 28), 18, AeroUiTokens.Secondary);
        AdvanceButton = AeroHudView.ActionButton(transform, "AdvanceDemo", "ADVANCE",
            new Vector2(244, -94), new Vector2(208, 52), new Vector3(216, 56, 8));
        advanceLabel = AdvanceButton.GetComponentInChildren<TextMeshProUGUI>();advanceLabel.font=AeroUiFonts.Interface;
        AdvanceButton.onClick.AddListener(route.Advance);
        AeroDemoCards.Action(transform, "ClearPoint", "清除标定", new Vector2(244,-152),
            new Vector2(208,42), () => route.SetDestination(null));
    }

    void Refresh()
    {
        target.gameObject.SetActive(route.Destination.HasValue);
        if (route.Destination.HasValue) target.anchoredPosition = route.Destination.Value;
        CurrentMarker.anchoredPosition = route.Current.Position;
        NextMarker.gameObject.SetActive(route.NextIndex >= 0);
        if (route.NextIndex >= 0) NextMarker.anchoredPosition = route.StopAt(route.NextIndex).Position;
        CurrentLabel.text = route.Current.Name;
        NextLabel.text = route.NextName;
        stepLabel.text = "演示 " + (route.CurrentIndex + 1) + " / " + route.Count;
        advanceLabel.text = route.NextIndex < 0 ? "重新开始" : "下一站";
    }

    public void SetHover(bool hover)
    {
        AdvanceButton.GetComponent<UnityEngine.UI.Image>().color = hover ? AeroUiTokens.ButtonHover : AeroUiTokens.ButtonFill;
        advanceLabel.color = hover ? AeroUiTokens.Mint : AeroUiTokens.Ink;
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
