using UnityEngine;

// Scene-authored position and copy. The front face stays legible under the outdoor sky lighting.
public sealed class AeroTrailSign : MonoBehaviour
{
    [SerializeField] string caption;
    [SerializeField] float boardWidth = 5.6f;

    void Awake()
    {
        Solid("Board", new Vector3(0, 0, .095f), new Vector3(boardWidth, 1.8f, .18f));
        Solid("Left post", new Vector3(-boardWidth * .35f, -1.55f, .14f), new Vector3(.16f, 2.05f, .16f));
        Solid("Right post", new Vector3(boardWidth * .35f, -1.55f, .14f), new Vector3(.16f, 2.05f, .16f));

        var face = AeroHudView.NewRect("SignFace", transform, Vector2.zero, new Vector2(boardWidth * 100, 180));
        face.localScale = Vector3.one * .01f;
        face.gameObject.layer = gameObject.layer;
        face.gameObject.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var surface = AeroHudView.AddPanelImage(face, "SignBacking", AeroUiSprites.White, Vector2.zero, face.sizeDelta,
            new Color(.025f, .065f, .055f));
        var stripe = AeroHudView.AddPanelImage(face, "SignStripe", AeroUiSprites.White,
            new Vector2(-face.sizeDelta.x / 2 + 9, 0), new Vector2(18, 180), AeroUiTokens.Amber);
        var text = AeroDemoCards.Label(face, "SignCaption", caption, 6, 0, face.sizeDelta.x - 48, 162, 55,
            AeroUiTokens.Ink, true);
        surface.gameObject.layer = stripe.gameObject.layer = text.gameObject.layer = gameObject.layer;
    }

    void Solid(string name, Vector3 position, Vector3 scale)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.layer = gameObject.layer;
        part.transform.SetParent(transform, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        var collider = part.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
    }
}
