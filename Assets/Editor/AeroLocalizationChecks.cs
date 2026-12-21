using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

public static class AeroLocalizationChecks
{
    static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("Aero localization: " + detail);
    }

    public static void Run()
    {
        Require(Application.isPlaying, "Enter Play Mode first");
        var hud = UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>();
        Require(hud != null, "HUD not found");
        var view = hud.Follow.GetComponent<AeroHudView>();
        var settings = view.SettingsView;

        string saved = PlayerPrefs.GetString(AeroLoc.PrefsKey, "zh");
        try
        {
            AeroLoc.SetLanguage(AeroLanguage.Chinese);
            Require(settings.TabButtons[0].GetComponentInChildren<TextMeshProUGUI>().text == "显示", "Chinese tab label");
            Require(settings.LanguageOptions != null && settings.LanguageOptions.Length == 2, "Missing language switch buttons");

            AeroLoc.SetLanguage(AeroLanguage.English);
            Require(AeroLoc.IsEnglish && PlayerPrefs.GetString(AeroLoc.PrefsKey, "") == "en", "Language preference not saved");
            Canvas.ForceUpdateCanvases();
            Require(settings.TabButtons[0].GetComponentInChildren<TextMeshProUGUI>().text == "Display", "English tab label");
            Require(settings.TabButtons[3].GetComponentInChildren<TextMeshProUGUI>().text == "System", "English system tab label");
            var systemPanel = settings.transform.Find("SystemSettings") as RectTransform;
            Require(systemPanel != null, "Missing SystemSettings page");
            Canvas.ForceUpdateCanvases();
            foreach (var button in settings.LanguageOptions)
            {
                var corners = new Vector3[4];
                ((RectTransform)button.transform).GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    var local = systemPanel.InverseTransformPoint(corner);
                    Require(local.x >= -360f && local.x <= 360f && local.y >= -185f && local.y <= 185f,
                        "Language control outside System card bounds: " + local.ToString("0.0"));
                }
            }

            var allowed = new HashSet<string> { "中文", "English" };
            var leftovers = new List<string>();
            var missing = new List<string>();
            foreach (var t in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
            {
                if (t == null) continue;
                string txt = t.text ?? string.Empty;
                if (AeroLoc.ContainsCjk(txt) && !allowed.Contains(txt))
                    leftovers.Add(t.name + ":" + txt.Replace("\n", " / "));
                foreach (char c in t.GetParsedText())
                {
                    if (char.IsWhiteSpace(c) || c == '\u200b') continue;
                    if (!t.font.HasCharacter(c, true))
                    {
                        missing.Add(t.name + ":" + c);
                        break;
                    }
                }
            }
            Require(leftovers.Count == 0, "Untranslated text: " + string.Join(" | ", leftovers.Take(60)));
            Require(missing.Count == 0, "Missing English glyph in font: " + string.Join(" | ", missing.Take(10)));

            foreach (var page in settings.GetComponentsInChildren<Transform>(true))
                if (page.name == "SystemSettings")
                    foreach (var t in page.GetComponentsInChildren<TextMeshProUGUI>(true))
                        Require(!t.isTextOverflowing, "English overflow in " + t.name);

            AeroLoc.SetLanguage(AeroLanguage.Chinese);
            Canvas.ForceUpdateCanvases();
            Require(!AeroLoc.IsEnglish && PlayerPrefs.GetString(AeroLoc.PrefsKey, "") == "zh", "Chinese preference not saved");
            Require(settings.TabButtons[0].GetComponentInChildren<TextMeshProUGUI>().text == "显示", "Chinese label not restored");
        }
        finally
        {
            AeroLoc.SetLanguage(saved == "en" ? AeroLanguage.English : AeroLanguage.Chinese);
        }
    }
}
