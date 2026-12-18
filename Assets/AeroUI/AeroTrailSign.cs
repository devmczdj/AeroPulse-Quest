using UnityEngine;

// Scene-authored position and copy. The front face stays legible under the outdoor sky lighting.
public sealed class AeroTrailSign : MonoBehaviour
{
    [SerializeField] string caption;
    [SerializeField] float boardWidth = 5.6f;

    Canvas canvas;
    TMPro.TextMeshProUGUI label;
    Pose original;
    AeroRouteDemo route;
    Camera eye;

    public void Bind(AeroRouteDemo model, Camera camera)
    {
        route = model;
        eye = camera;
        route.Changed += Refresh;
        if (canvas) Refresh();
    }

    void OnDestroy()
    {
        if (route != null) route.Changed -= Refresh;
    }

    void Refresh()
    {
        bool selected = route.Destination.HasValue && name == "Trail Junction";
        var face = (RectTransform)canvas.transform;
        face.sizeDelta = new Vector2(selected ? 640 : boardWidth * 100, selected ? 200 : 180);
        face.Find("SignBacking").GetComponent<RectTransform>().sizeDelta = face.sizeDelta;
        label.rectTransform.sizeDelta = face.sizeDelta - new Vector2(56, 18);
        label.fontSize = selected ? 31 : 53;
        canvas.enabled = selected || route.LegacySigns;
        if (!selected)
        {
            transform.SetPositionAndRotation(original.position, original.rotation);
            label.text = caption;
            return;
        }
        var point = route.Destination.Value;
        var delta = point - route.Current.Position;
        var direction = new Vector3(delta.x, 0, delta.y).normalized;
        if (direction == Vector3.zero) direction = Vector3.forward;
        transform.SetPositionAndRotation(eye.transform.position + direction * 40, Quaternion.LookRotation(direction));
        label.text = $"{route.PlaceName(point)} · {route.DistanceKm(point):0.00}km\n{AeroRouteDemo.Disclosure} {route.Elevation(point)}m";
    }

    void Awake()
    {
        var face = AeroHudView.NewRect("SignFace", transform, Vector2.zero, new Vector2(boardWidth * 100, 180));
        face.localScale = Vector3.one * .01f;
        face.gameObject.layer = gameObject.layer;
        original = new Pose(transform.position, transform.rotation);
        canvas = face.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        var surface = AeroHudView.AddPanelImage(face, "SignBacking", Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero, face.sizeDelta, AeroUiTokens.ToolPanelFill);
        surface.type = UnityEngine.UI.Image.Type.Sliced;
        surface.pixelsPerUnitMultiplier = 3;
        surface.gameObject.AddComponent<AeroGlassSurface>().Initialize(surface.color);
        var text = label = AeroDemoCards.Label(face, "SignCaption", caption, 0, 0, face.sizeDelta.x - 56, 162, 53,
            AeroUiTokens.Ink, true);
        surface.gameObject.layer = text.gameObject.layer = gameObject.layer;
        canvas.enabled = false;
        if (route != null) Refresh();
    }
}
