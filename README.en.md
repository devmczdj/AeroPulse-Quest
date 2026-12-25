# AeroPulse Quest

[简体中文](README.md) · **English**

AeroPulse Quest is a Unity prototype for **AeroPulse Ultra**, a sports eyewear concept. On Meta Quest 2, you can tap the back of your hand to check your pace, turn your palm toward you to pick a destination, and frame a distant trail sign to see it up close.

**Release candidate** `v0.27.0-rc.14` · Android version code `123` · Unity `6000.6.9f1`

> The trail, elevation, workout readings, and telephoto view are simulated. The prototype runs offline without GPS, live health sensors, or a Passthrough camera feed. The session timer measures time in the app. Headset testing is still required to assess readability, tracking, and comfort.

![English display settings in the Unity Editor, captured in v0.26.52](Docs/11_Releases/0.26-52-settings-en.png)

## Try it on Quest 2

1. **Open the HUD.** Face the back of your left hand toward you and tap **HUD** with your right index finger. Tap **HIDE** to tuck the main card away. Independent widgets stay visible. You can also point with a controller and press the trigger.
2. **Switch to English.** Open **设置 → 系统 → 语言 → English**. The app remembers your choice across sessions. Your saved layouts and button bindings stay intact.
3. **Arrange your widgets.** Go to **Settings → Layout → Edit layout** and tap the tool button on the back of your right hand. Add heart rate, pace, distance, the next checkpoint, or a session timer. Place a card in the environment, on your hand, or in front of you. Grab its handles up close or point and pinch from a distance. Save up to 12 named layouts.
4. **Pick a destination.** Turn your left palm toward you and hold briefly. Tap the map or use a ray to place a marker. A glass sign appears in the corresponding direction. Clear the marker to remove the sign. Controller users can select a point on the main HUD map.
5. **Inspect a trail sign.** While stationary, choose the framing tool on the back of your right hand. Release your pinch, then pinch again and drag diagonally. Release to open the telephoto card. Tap **2×** or **4×** for a quick jump, or drag the slider anywhere from **1× to 6×**. Freeze the view to inspect details.

## How the display works

- **Route guidance** stays visible independently of the main HUD. The sky layer shows the route and heading without buttons or drag handles.
- **Glass transparency** adapts to contrast in the virtual panorama. In **Settings → Display**, choose automatic adjustment (4–55%) or drag the manual slider (5–60%). Text stays opaque.
- **Layout editing** keeps move, resize, and remove controls off everyday metric cards until you enter edit mode. If hand tracking drops, release and pinch again before selecting.

## Run and build

Open the project in **Unity 6000.6.9f1** with Android Build Support, SDK, NDK, and OpenJDK installed. Load [SampleScene](Assets/Scenes/SampleScene.unity). For USB deployment, enable developer mode and USB debugging on the headset.

To build from the repository root, close the project in the Editor and set `UNITY` to the Unity executable.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD" -buildTarget Android -executeMethod AeroUiBuild.Build
```

The [build script](Assets/Editor/AeroUiBuild.cs) writes the APK to `Builds/`. For repository checks, run the following commands from the project root.

```sh
python3 Tools/05_repo_lint.py
python3 Tools/06_repo_lint_checks.py
python3 Tools/04_release_manifest_checks.py
```

## Further reading

Most project documentation is in Chinese.

- [Controls, builds, and Play Mode checks](Docs/01_运行与验证.md)
- [Design principles](DESIGN.md) and [contribution guidelines](AGENTS.md)
- [Third-party licenses](Docs/03_第三方许可.md)
- [Changelog](CHANGELOG.md) and [release notes and Editor previews](Docs/11_Releases)
