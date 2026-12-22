#!/usr/bin/env python3
"""Capture the UI review matrix (ZH/EN) from a running Unity Editor Play Mode.

Run from the project root:
    python3 Tools/07_capture_ui_matrix.py

Outputs PNGs and manifest.json under Logs/Matrix. The script drives the real
runtime UI through its public buttons/methods; it does not edit source assets.
"""
import json
import os
import subprocess
import sys
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Logs", "Matrix")
UNITY = "unity"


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
                  '(h!=null && h.Follow!=null && h.Widgets!=null).ToString()') == "True":
                return
        except Exception:
            pass
        time.sleep(1)
    raise RuntimeError("Play Mode HUD not ready")


def main():
    os.makedirs(OUT, exist_ok=True)
    run([UNITY, "command", "editor.playmode", "start", "--project-path", ROOT, "--timeout", "30"])
    wait_ready()
    original_lang = ev('AeroLoc.IsEnglish ? "en" : "zh"')
    ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
       'var c=Camera.main; var v=h.Follow.GetComponent<AeroHudView>(); '
       'c.transform.SetPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.identity); '
       'h.HandEntry.enabled=false; h.DirectInputForChecks=true; h.ResetViewOptions(); '
       'if(!v.IsSettingsOpen) v.ToggleSettings(); '
       'SessionState.SetInt("MatrixGlass", (int)h.GlassOpacity.Mode); '
       'SessionState.SetInt("MatrixFollow", (int)h.Follow.Mode); '
       'SessionState.SetBool("MatrixSky", h.Sky.Visible); "setup"')

    manifest = {"languages": {}, "dynamic": []}
    for lang in ("zh", "en"):
        ev(f'AeroLoc.SetLanguage(AeroLanguage.{"Chinese" if lang == "zh" else "English"}); "lang"')
        files = []
        # Main card, then settings pages.
        ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
           'var v=h.Follow.GetComponent<AeroHudView>(); '
           'if(v.IsSettingsOpen) v.ToggleSettings(); h.OpenDataFromShortcut(); '
           'var cg=v.GetComponent<CanvasGroup>(); if(cg!=null) cg.alpha=1f; "main"')
        files.append(save(lang, "01-main"))
        ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); '
           'var v=h.Follow.GetComponent<AeroHudView>(); '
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
           'h.Layout.EndEdit(); if(!v.IsSettingsOpen) v.ToggleSettings(); var s=v.SettingsView; '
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
        files.append(save(lang, "16-telephoto"))
        ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); if(h.Layout.WidgetRoot("zoom").gameObject.activeSelf) h.ToggleDailyWidget("zoom"); "teleclose"')
        ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); h.ToolsEntry.Lab.Toggle(); "eye"')
        files.append(save(lang, "17-eyeview"))
        ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); h.ToolsEntry.Lab.Hide(); "eyeclose"')
        manifest["languages"][lang] = files

    # Non-batch dynamic frames: animations must actually run between captures.
    ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
       'if(!v.IsSettingsOpen) v.ToggleSettings(); var s=v.SettingsView; '
       'h.SetSkyVisible(true); h.SetGlassOpacityMode(AeroGlassOpacityMode.Auto); '
       's.SelectTab((AeroHudSettingsView.SettingsTab)0); s.FinishMotionForChecks(); "dynsetup"')
    ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
       'v.SettingsView.SkyToggle.Button.onClick.Invoke(); "toggle"')
    time.sleep(0.03)
    manifest["dynamic"].append(save("zh", "20-dynamic-toggle-early"))
    time.sleep(0.20)
    manifest["dynamic"].append(save("zh", "21-dynamic-toggle-late"))
    ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
       'var s=v.SettingsView; s.GlassModeOptions[1].onClick.Invoke(); "seg"')
    time.sleep(0.03)
    manifest["dynamic"].append(save("zh", "22-dynamic-segment-early"))
    time.sleep(0.20)
    manifest["dynamic"].append(save("zh", "23-dynamic-segment-late"))
    ev('var v=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>().Follow.GetComponent<AeroHudView>(); '
       'v.SettingsView.SelectTab((AeroHudSettingsView.SettingsTab)1); "page"')
    time.sleep(0.03)
    manifest["dynamic"].append(save("zh", "24-dynamic-page-early"))
    time.sleep(0.20)
    manifest["dynamic"].append(save("zh", "25-dynamic-page-late"))

    # Restore user-visible state touched by capture.
    ev(f'AeroLoc.SetLanguage(AeroLanguage.{"Chinese" if original_lang == "zh" else "English"}); "restorelang"')
    ev('var h=UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>(); var v=h.Follow.GetComponent<AeroHudView>(); '
       'h.SetSkyVisible(SessionState.GetBool("MatrixSky", true)); '
       'h.SetGlassOpacityMode((AeroGlassOpacityMode)SessionState.GetInt("MatrixGlass", 0)); '
       'h.SetFollowMode((HudSoftFollow.FollowMode)SessionState.GetInt("MatrixFollow", 0)); '
       'if(v.IsSettingsOpen) v.ToggleSettings(); h.HandEntry.enabled=true; h.DirectInputForChecks=false; "restore"')
    run([UNITY, "command", "editor.playmode", "stop", "--project-path", ROOT, "--timeout", "20"])
    with open(os.path.join(OUT, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=2)
    total = sum(len(v) for v in manifest["languages"].values()) + len(manifest["dynamic"])
    print(f"OK: {total} captures in {OUT}")


if __name__ == "__main__":
    main()
