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
        bool wasSettingsOpen = view.IsSettingsOpen;
        if (!wasSettingsOpen)
        {
            hud.OpenDataFromShortcut();
            if (!view.IsSettingsOpen) view.ToggleSettings();
        }
        Require(view.IsSettingsOpen, "Settings panel is not open for localization checks");

        string saved = PlayerPrefs.GetString(AeroLoc.PrefsKey, "zh");
        string tempProfile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aero-loc-profiles.json");
        if (System.IO.File.Exists(tempProfile)) System.IO.File.Delete(tempProfile);
        try
        {
            using (hud.Profiles.UseStoreForChecks(tempProfile))
            {
            hud.Layout.BeginEdit(false);
            Require(hud.Profiles.SaveAs("配速"), "Cannot create temporary profile");
            hud.Layout.EndEdit();
            AeroLoc.SetLanguage(AeroLanguage.Chinese);
            Require(settings.TabButtons[0].GetComponentInChildren<TextMeshProUGUI>().text == "显示", "Chinese tab label");
            Require(settings.LanguageOptions != null && settings.LanguageOptions.Length == 2, "Missing language switch buttons");

            AeroLoc.SetLanguage(AeroLanguage.English);
            Require(AeroLoc.IsEnglish && PlayerPrefs.GetString(AeroLoc.PrefsKey, "") == "en", "Language preference not saved");
            Canvas.ForceUpdateCanvases();
            Require(settings.TabButtons[0].GetComponentInChildren<TextMeshProUGUI>().text == "Display", "English tab label");
            Require(settings.TabButtons[3].GetComponentInChildren<TextMeshProUGUI>().text == "System", "English system tab label");
            Require(hud.Profiles.Store.Data.profiles.Length > 0 && hud.Profiles.Store.Data.profiles[0].name == "配速", "Profile name translated");
            hud.Profiles.Refresh();
            Require(hud.Profiles.StatusText == "Saved and enabled 配速", "Saved profile name translated in status: " + hud.Profiles.StatusText);
            Require(settings.CurrentModeLabel.text.Length > 0 && !AeroLoc.ContainsCjk(settings.CurrentModeLabel.text), "Dock state not localized in English");
            Require(settings.GlassHint.text.Length > 0 && !AeroLoc.ContainsCjk(settings.GlassHint.text), "Glass hint not localized in English");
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
                if (t == null || AeroLocalizationRuntime.IsExcluded(t)) continue;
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
                    {
                        Require(!t.isTextOverflowing, "English overflow in " + t.name);
                        Require(!t.text.Contains("\\n"), "Literal newline in " + t.name);
                    }

            var systemRect = (RectTransform)settings.transform.Find("SystemSettings");
            foreach (var button in systemRect.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                var corners = new Vector3[4];
                ((RectTransform)button.transform).GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    var local = systemRect.InverseTransformPoint(corner);
                    Require(local.x >= -360f && local.x <= 360f && local.y >= -185f && local.y <= 185f,
                        "English System control outside card: " + button.name + " " + local.ToString("0.0"));
                }
            }

            if (!view.IsSettingsOpen) view.ToggleSettings();
            var originalTab = settings.CurrentTab;
            for (int i = 0; i < 4; i++)
            {
                settings.SelectTab((AeroHudSettingsView.SettingsTab)i);
                Canvas.ForceUpdateCanvases();
                var page = settings.transform.Find(((AeroHudSettingsView.SettingsTab)i) + "Settings");
                Require(page != null, "Missing page " + ((AeroHudSettingsView.SettingsTab)i));
                Require(page.gameObject.activeInHierarchy, "Inactive page " + ((AeroHudSettingsView.SettingsTab)i));
                int checkedTexts = 0;
                foreach (var t in page.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (!t.gameObject.activeInHierarchy) continue;
                    checkedTexts++;
                    t.ForceMeshUpdate();
                    Require(!t.isTextOverflowing, "English page overflow in " + ((AeroHudSettingsView.SettingsTab)i) + "/" + t.name + " = " + t.text);
                    Require(!t.text.Contains("\\n"), "Literal newline in " + ((AeroHudSettingsView.SettingsTab)i) + "/" + t.name);
                }
                Require(checkedTexts > 0, "No active texts checked on " + ((AeroHudSettingsView.SettingsTab)i));
            }
            settings.SelectTab(originalTab);

            AeroLoc.SetLanguage(AeroLanguage.Chinese);
            Canvas.ForceUpdateCanvases();
            Require(!AeroLoc.IsEnglish && PlayerPrefs.GetString(AeroLoc.PrefsKey, "") == "zh", "Chinese preference not saved");
            Require(settings.TabButtons[0].GetComponentInChildren<TextMeshProUGUI>().text == "显示", "Chinese label not restored");
            Require(AeroLoc.ContainsCjk(settings.CurrentModeLabel.text), "Dock state not restored in Chinese");
            Require(AeroLoc.ContainsCjk(settings.GlassHint.text), "Glass hint not restored in Chinese");
            }
        }
        finally
        {
            AeroLoc.SetLanguage(saved == "en" ? AeroLanguage.English : AeroLanguage.Chinese);
        }
    }
}
