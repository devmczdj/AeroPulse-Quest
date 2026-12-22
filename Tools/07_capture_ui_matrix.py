#!/usr/bin/env python3
"""Capture the UI review matrix (ZH/EN) from a running Unity Editor Play Mode.

Run from the project root:
    python3 Tools/07_capture_ui_matrix.py

Outputs PNGs and manifest.json under Logs/Matrix. Snapshots and restores only
the PlayerPrefs keys modified by this script in a try/finally (never calls
PlayerPrefs.DeleteAll()), uses a disposable profile store for profile captures
(never deletes the real layout-profiles-v1.json), and captures animation
early/late frames inside one Unity call.
"""
import json
import os
import subprocess
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Logs", "Matrix")
TMP_PROFILES = os.path.join(OUT, "_tmp-profiles.json")
UNITY = "unity"
MATRIX_PREFS = (
    ("AeroPulse.Language", "s"),
    ("AeroPulse.GlassOpacityMode", "i"),
    ("AeroPulse.GlassManualTransparency", "f"),
    ("AeroPulse.MotionRetreat", "i"),
    ("AeroPulse.MotionRetreat.Speed", "f"),
    ("AeroPulse.MotionRetreat.Chase", "i"),
)


def run(args, timeout=90):
    p = subprocess.run(args, cwd=ROOT, capture_output=True, text=True, timeout=timeout)
    if p.returncode != 0:
        raise RuntimeError((p.stdout or "") + (p.stderr or ""))
    return p.stdout


def ev(code, timeout=90):
    out = run([UNITY, "command", "script", "eval", "--project-path", ROOT,
               "--timeout", "60", code], timeout=timeout)
    return out.strip().splitlines()[-1].strip() if out.strip() else ""


def save(lang, name):
    path = os.path.join(OUT, lang, name + ".png")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    ev(f'AeroJourneyCapture.Save("{path.replace(os.sep, "/")}"); "ok"')
    if not os.path.exists(path):
        raise RuntimeError("capture missing: " + path)
    return os.path.relpath(path, ROOT)


def wait_ready():
    for _ in range(60):
        try:
            if ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
                  '(h!=null && h.Follow!=null && h.Widgets!=null && h.Profiles!=null).ToString()') == "True":
                return
        except Exception:
            pass
        time.sleep(1)
    raise RuntimeError("Play Mode HUD not ready")


def escape(s):
    return str(s).replace("\\", "\\\\").replace('"', '\\"')


def snapshot_prefs():
    parts = []
    for k, kind in MATRIX_PREFS:
        key = escape(k)
        getter = {"s": 'PlayerPrefs.GetString("{k}","")',
                  "i": 'PlayerPrefs.GetInt("{k}",0)',
                  "f": 'PlayerPrefs.GetFloat("{k}",0f)'}[kind].format(k=key)
        parts.append(f'd["{key}"] = PlayerPrefs.HasKey("{key}") ? (object){getter} : null;')
    code = (
        'var d = new System.Collections.Generic.Dictionary<string, object>(); '
        + " ".join(parts)
        + ' var sb = new System.Text.StringBuilder("{"); bool first = true;'
        ' foreach (var kv in d) { if (!first) sb.Append(","); first = false;'
        ' sb.Append("\\"").Append(kv.Key).Append("\\":");'
        ' if (kv.Value == null) sb.Append("null");'
        ' else if (kv.Value is string s) sb.Append("\\"").Append(s.Replace("\\\\","\\\\\\\\").Replace("\\"","\\\\\\"")).Append("\\"");'
        ' else if (kv.Value is float f) sb.Append(f.ToString("R", System.Globalization.CultureInfo.InvariantCulture));'
        ' else sb.Append(System.Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture)); }'
        ' sb.Append("}"); sb.ToString()'
    )
    raw = ev(code)
    return json.loads(raw)


def restore_prefs_code(data):
    types = dict(MATRIX_PREFS)
    parts = []
    for k, v in data.items():
        if k not in types:
            continue
        key = escape(k)
        if v is None:
            parts.append(f'PlayerPrefs.DeleteKey("{key}");')
        elif types[k] == "i":
            parts.append(f'PlayerPrefs.SetInt("{key}", {int(v)});')
        elif types[k] == "f":
            parts.append(f'PlayerPrefs.SetFloat("{key}", {float(v):.9g}f);')
        elif types[k] == "s":
            parts.append(f'PlayerPrefs.SetString("{key}", "{escape(v)}");')
    parts.append('PlayerPrefs.Save(); "restored"')
    return " ".join(parts)


def main():
    os.makedirs(OUT, exist_ok=True)
    prefs_snapshot = None
    original_lang = "zh"
    manifest = {"languages": {}, "dynamic": []}
    started = False
    restore_error = None
    try:
        run([UNITY, "command", "editor.playmode", "start", "--project-path", ROOT, "--timeout", "30"])
        started = True
        wait_ready()
        prefs_snapshot = snapshot_prefs()
        original_lang = "en" if prefs_snapshot.get("AeroPulse.Language") == "en" else "zh"
        ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
           'var c=Camera.main; var v=h.Follow.GetComponent<AeroHudView>(); '
           'c.transform.SetPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.identity); '
           'h.HandEntry.enabled=false; h.DirectInputForChecks=true; '
           'if(!v.IsSettingsOpen) v.ToggleSettings(); "setup"')

        for lang in ("zh", "en"):
            ev(f'AeroLoc.SetLanguage(AeroLanguage.{"Chinese" if lang == "zh" else "English"}); "lang"')
            files = []
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
               'var v=h.Follow.GetComponent<AeroHudView>(); '
               'if(v.IsSettingsOpen) v.ToggleSettings(); h.OpenDataFromShortcut(); '
               'var cg=v.GetComponent<CanvasGroup>(); if(cg!=null) cg.alpha=1f; v.ShowMap(false); "main"')
            files.append(save(lang, "01-main"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'v.ShowMap(true); "mainmap"')
            files.append(save(lang, "01b-main-map"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
               'var v=h.Follow.GetComponent<AeroHudView>(); v.ShowMap(false); '
               'if(!v.IsSettingsOpen) v.ToggleSettings(); var s=v.SettingsView; '
               'h.SetSkyVisible(true); s.SelectTab((AeroHudSettingsView.SettingsTab)0); s.FinishMotionForChecks(); "display"')
            files.append(save(lang, "02-display-sky-on"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; h.SetSkyVisible(false); s.FinishMotionForChecks(); "skyoff"')
            files.append(save(lang, "03-display-sky-off"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; h.SetSkyVisible(true); h.SetGlassOpacityMode(AeroGlassOpacityMode.Auto); s.FinishMotionForChecks(); "auto"')
            files.append(save(lang, "04-glass-auto"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; h.SetGlassOpacityMode(AeroGlassOpacityMode.Manual); s.FinishMotionForChecks(); "manual"')
            files.append(save(lang, "05-glass-manual"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; s.SelectTab((AeroHudSettingsView.SettingsTab)1); s.FinishMotionForChecks(); "input"')
            files.append(save(lang, "06-input"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; s.EditShortcutsButton.onClick.Invoke(); s.FinishMotionForChecks(); "shortcuts"')
            files.append(save(lang, "07-shortcuts"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; s.DoneShortcutsButton.onClick.Invoke(); '
               's.SelectTab((AeroHudSettingsView.SettingsTab)2); s.FinishMotionForChecks(); "layout"')
            files.append(save(lang, "08-layout"))
            for mode, name in ((0, "soft"), (1, "quick"), (2, "fixed")):
                ev(f'var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var s=h.Follow.GetComponent<AeroHudView>().SettingsView; '
                   f'h.SetFollowMode((HudSoftFollow.FollowMode){mode}); s.FinishMotionForChecks(); "mode"')
                files.append(save(lang, "09-layout-" + name))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; h.OpenLayoutProfiles(); s.FinishMotionForChecks(); "profiles"')
            files.append(save(lang, "10-profiles"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
               'h.Layout.EndEdit(); if(!v.IsSettingsOpen) v.ToggleSettings(); '
               f'AeroMatrixProfileStore.Begin("{escape(TMP_PROFILES)}"); '
               'var h2=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
               'h2.Profiles.ReloadStoreForChecks(); h2.Layout.BeginEdit(false); '
               'h2.Profiles.SaveAs("这是一个很长的布局档案名称用于测试溢出"); h2.Layout.EndEdit(); '
               'h2.OpenLayoutProfiles(); "profileLong"')
            files.append(save(lang, "10b-profiles-long"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
               'h.Layout.EndEdit(); if(!v.IsSettingsOpen) v.ToggleSettings(); '
               f'if(System.IO.File.Exists("{escape(TMP_PROFILES)}")) System.IO.File.Delete("{escape(TMP_PROFILES)}"); '
               'h.Profiles.ReloadStoreForChecks(); h.OpenLayoutProfiles(); "profileEmpty"')
            files.append(save(lang, "10c-profiles-empty"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
               'h.Layout.EndEdit(); AeroMatrixProfileStore.End(); if(!v.IsSettingsOpen) v.ToggleSettings(); var s=v.SettingsView; '
               's.SelectTab((AeroHudSettingsView.SettingsTab)2); s.FinishMotionForChecks(); s.MotionButton.onClick.Invoke(); s.FinishMotionForChecks(); "motion"')
            files.append(save(lang, "11-motion-on"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; if(s.RetreatToggle.IsOn) s.RetreatToggle.Button.onClick.Invoke(); s.FinishMotionForChecks(); "motionoff"')
            files.append(save(lang, "12-motion-off"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; if(!s.RetreatToggle.IsOn) s.RetreatToggle.Button.onClick.Invoke(); '
               's.Back(); s.SelectTab((AeroHudSettingsView.SettingsTab)3); s.FinishMotionForChecks(); "system"')
            files.append(save(lang, "13-system"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; s.DebugButton.onClick.Invoke(); s.FinishMotionForChecks(); "debug"')
            files.append(save(lang, "14-debug"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; s.LegacyToggle.Button.onClick.Invoke(); s.FinishMotionForChecks(); "debuglegacy"')
            files.append(save(lang, "15-debug-legacy"))
            ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; s.LegacyToggle.Button.onClick.Invoke(); s.Back(); '
               'if(v.IsSettingsOpen) v.ToggleSettings(); "closeSettings"')
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var cg=h.Follow.GetComponent<AeroHudView>().GetComponent<CanvasGroup>(); '
               'if(cg!=null) cg.alpha=1f; if(!h.Layout.WidgetRoot("zoom").gameObject.activeSelf) h.ToggleDailyWidget("zoom"); "tele"')
            time.sleep(.25)
            files.append(save(lang, "16-telephoto"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
               'var b=h.Layout.WidgetRoot("zoom").transform.Find("ZoomFreeze")?.GetComponent<UnityEngine.UI.Button>(); '
               'if(b!=null&&b.interactable) b.onClick.Invoke(); "freeze"')
            time.sleep(.12)
            files.append(save(lang, "16b-telephoto-frozen"))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
               'var b=h.Layout.WidgetRoot("zoom").transform.Find("ZoomFreeze")?.GetComponent<UnityEngine.UI.Button>(); '
               'if(b!=null&&b.interactable) b.onClick.Invoke(); if(h.Layout.WidgetRoot("zoom").gameObject.activeSelf) h.ToggleDailyWidget("zoom"); "teleclose"')
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var lab=h.ToolsEntry.Lab; '
               'lab.Toggle(); lab.Choose(2); "eye"')
            for deg, name in ((45, "17-eyeview-45"), (90, "17b-eyeview-90"), (135, "17c-eyeview-135"), (180, "17d-eyeview-180")):
                ev(f'var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
                   f'h.ToolsEntry.Lab.Field.SetValueWithoutNotify({deg}f); "eyefov"')
                files.append(save(lang, name))
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); h.ToolsEntry.Lab.Hide(); "eyeclose"')
            manifest["languages"][lang] = files

        # Deterministic dynamic frames: trigger, step, and capture inside ONE Unity call.
        ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
           'AeroLoc.SetLanguage(AeroLanguage.Chinese); if(!v.IsSettingsOpen) v.ToggleSettings(); var s=v.SettingsView; '
           'h.SetSkyVisible(true); h.SetGlassOpacityMode(AeroGlassOpacityMode.Auto); '
           's.SelectTab((AeroHudSettingsView.SettingsTab)0); s.FinishMotionForChecks(); "dynsetup"')
        for early, late, trigger, step, finish in (
            ("20-dynamic-toggle-early", "21-dynamic-toggle-late",
             's.SkyToggle.Button.onClick.Invoke();', 's.SkyToggle.StepForChecks(.06f);', 's.SkyToggle.StepForChecks(.2f);'),
            ("22-dynamic-segment-early", "23-dynamic-segment-late",
             's.GlassModeOptions[1].onClick.Invoke();', 's.GlassModeOptions[0].GetComponentInParent<AeroSegmentedControl>().StepForChecks(.06f);',
             's.GlassModeOptions[0].GetComponentInParent<AeroSegmentedControl>().StepForChecks(.2f);'),
            ("24-dynamic-page-early", "25-dynamic-page-late",
             's.SelectTab((AeroHudSettingsView.SettingsTab)1);', 's.StepFadeForChecks(.06f);', 's.StepFadeForChecks(.2f);'),
        ):
            pe = os.path.join(OUT, "zh", early + ".png").replace(os.sep, "/")
            pl = os.path.join(OUT, "zh", late + ".png").replace(os.sep, "/")
            os.makedirs(os.path.dirname(pe), exist_ok=True)
            ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
               'var s=v.SettingsView; ' + trigger + ' ' + step +
               f' AeroJourneyCapture.Save("{pe}"); ' + finish +
               f' AeroJourneyCapture.Save("{pl}"); "dynok"')
            for p in (pe, pl):
                if not os.path.exists(p):
                    raise RuntimeError("capture missing: " + p)
            manifest["dynamic"].append(os.path.relpath(pe, ROOT))
            manifest["dynamic"].append(os.path.relpath(pl, ROOT))

        ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
           'if(v.IsSettingsOpen) v.ToggleSettings(); h.HandEntry.enabled=true; h.DirectInputForChecks=false; "runtime"')
    finally:
        try:
            if prefs_snapshot is not None:
                ev(f'AeroLoc.SetLanguage(AeroLanguage.{"Chinese" if original_lang == "zh" else "English"}); "langrestore"')
                ev(restore_prefs_code(prefs_snapshot))
        except Exception as e:
            restore_error = e
        try:
            ev('AeroMatrixProfileStore.End(); "endprofiles"')
        except Exception as e:
            if restore_error is None:
                restore_error = e
        if started:
            try:
                run([UNITY, "command", "editor.playmode", "stop", "--project-path", ROOT, "--timeout", "20"])
            except Exception as e:
                if restore_error is None:
                    restore_error = e
        if os.path.exists(TMP_PROFILES):
            try:
                os.remove(TMP_PROFILES)
            except Exception as e:
                if restore_error is None:
                    restore_error = e
    if restore_error is not None:
        raise RuntimeError("matrix restore failed: " + str(restore_error))
    with open(os.path.join(OUT, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=2)
    total = sum(len(v) for v in manifest["languages"].values()) + len(manifest["dynamic"])
    print(f"OK: {total} captures in {OUT}")


if __name__ == "__main__":
    main()
