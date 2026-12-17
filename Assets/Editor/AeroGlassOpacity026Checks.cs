using System;
using UnityEngine;

public static class AeroGlassOpacity026Checks
{
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("GlassOpacity026: " + message);
    }

    public static void Run()
    {
        Require(Application.isPlaying, "Play Mode required");
        var owner = UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>();
        Require(owner != null && owner.GlassOpacity != null, "Glass opacity controller is missing");
        var controller = owner.GlassOpacity;
        var originalMode = controller.Mode;
        float originalManual = controller.ManualTransparency;
        var eye = Camera.main.transform;
        var originalRotation = eye.rotation;
        try
        {
            Require(AeroGlassSurface.Active.Count >= 5, "Not enough registered glass surfaces");
            var mainGlass = owner.Follow.GetComponent<AeroHudView>()?.GlassSurface;
            Require(mainGlass != null && mainGlass.GetComponent<AeroGlassSurface>() != null,
                "Main HUD glass is not registered");

            var signs = UnityEngine.Object.FindObjectsByType<AeroTrailSign>(FindObjectsInactive.Exclude);
            Require(signs.Length == 3, "Missing landmarks");
            void CheckSigns()
            {
                var main = mainGlass.GetComponent<AeroGlassSurface>();
                foreach (var sign in signs)
                {
                    var face = sign.transform.Find("SignFace");
                    var glass = face.Find("SignBacking").GetComponent<AeroGlassSurface>();
                    Require(AeroGlassSurface.Active.Contains(glass) && glass.BaseAlpha > 0 &&
                        Mathf.Approximately(glass.CurrentAlpha / glass.BaseAlpha, main.CurrentAlpha / main.BaseAlpha) &&
                        face.Find("SignCaption").GetComponent<TMPro.TextMeshProUGUI>().color == AeroUiTokens.Ink,
                        "Glass or ink out of sync on " + sign.name);
                }
            }
            for (int preset = 0; preset < 3; preset++)
            {
                controller.SetReadabilityPreset(preset);
                CheckSigns();
            }
            controller.SetManualTransparency(.45f);
            CheckSigns();
            Require(controller.Mode == AeroGlassOpacityMode.Manual, "Slider value did not select manual mode");
            Require(Mathf.Approximately(controller.EffectiveTransparency, .45f), "Manual transparency was not applied");
            foreach (var surface in AeroGlassSurface.Active)
            {
                if (surface == null) continue;
                Require(Mathf.Abs(surface.CurrentAlpha - surface.BaseAlpha * .55f) < .01f,
                    "Registered glass ignored the manual transparency scale");
            }

            controller.SetMode(AeroGlassOpacityMode.Auto);
            controller.RefreshForChecks();
            Require(controller.BackgroundLuminance >= 0f && controller.BackgroundLuminance <= 1f,
                "Environment luminance is outside 0..1");
            Require(controller.BackgroundContrast >= 1f,
                "White-text contrast ratio is outside the valid range");
            Require(controller.EffectiveTransparency >= .039f && controller.EffectiveTransparency <= .551f,
                "Automatic transparency is outside the intended range");
            float darkTarget = AeroGlassOpacityController.TargetTransparencyForLuminance(.02f);
            float midTarget = AeroGlassOpacityController.TargetTransparencyForLuminance(.18f);
            float whiteTarget = AeroGlassOpacityController.TargetTransparencyForLuminance(.98f);
            Require(darkTarget > midTarget + .15f && midTarget > whiteTarget + .05f,
                "Contrast policy did not make dark backgrounds clearer than light backgrounds");
            Require(darkTarget >= .54f && whiteTarget <= .041f,
                "Contrast policy did not reach the opaque/clear endpoints");
            eye.rotation = Quaternion.Euler(-25f, 0f, 0f);
            controller.RefreshForChecks();
            CheckSigns();
            float skyTransparency = controller.EffectiveTransparency;
            eye.rotation = Quaternion.Euler(25f, 0f, 0f);
            controller.RefreshForChecks();
            CheckSigns();
            Require(controller.EffectiveTransparency > skyTransparency + .15f,
                "Looking down at grass should leave glass clearer than looking up at the sky");
            controller.SetMode(AeroGlassOpacityMode.Manual);
            Require(Mathf.Approximately(controller.EffectiveTransparency, .45f) &&
                Mathf.Abs(mainGlass.color.a - mainGlass.GetComponent<AeroGlassSurface>().BaseAlpha * .55f) < .01f,
                "Switching back to manual did not restore the saved glass opacity immediately");
            Debug.Log("[AeroPulse GlassOpacity026] luminance=" + controller.BackgroundLuminance.ToString("F3") +
                " contrast=" + controller.BackgroundContrast.ToString("F3") +
                " transparency=" + controller.EffectiveTransparency.ToString("F3"));
            Debug.Log("[AeroPulse GlassOpacity026] PASS manual mode, white-text contrast policy, dark/light response and environment sampling.");
        }
        finally
        {
            eye.rotation = originalRotation;
            controller.SetManualTransparency(originalManual);
            controller.SetMode(originalMode);
            controller.RefreshForChecks();
        }
    }
}
