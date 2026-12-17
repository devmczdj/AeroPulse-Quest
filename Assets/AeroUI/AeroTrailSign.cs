using UnityEngine;

// Scene-authored position and copy. The front face stays legible under the outdoor sky lighting.
public sealed class AeroTrailSign : MonoBehaviour
{
    [SerializeField] string caption;
    [SerializeField] float boardWidth = 5.6f;

    void Awake()
    {
        var face = AeroHudView.NewRect("SignFace", transform, Vector2.zero, new Vector2(boardWidth * 100, 180));
        face.localScale = Vector3.one * .01f;
        face.gameObject.layer = gameObject.layer;
        var canvas = face.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        var surface = AeroHudView.AddPanelImage(face, "SignBacking", Resources.Load<Sprite>("JetStyle/RoundedRect"),
            Vector2.zero, face.sizeDelta, AeroUiTokens.ToolPanelFill);
        surface.type = UnityEngine.UI.Image.Type.Sliced;
        surface.pixelsPerUnitMultiplier = 3;
        surface.gameObject.AddComponent<AeroGlassSurface>().Initialize(surface.color);
        var text = AeroDemoCards.Label(face, "SignCaption", caption, 0, 0, face.sizeDelta.x - 56, 162, 53,
            AeroUiTokens.Ink, true);
        surface.gameObject.layer = text.gameObject.layer = gameObject.layer;
    }
}
