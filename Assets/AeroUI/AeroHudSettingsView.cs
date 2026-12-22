using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Left-side categories navigate only; the content region owns settings and actions.
// All pages share one 476 px content grid: labels start at x=-238, value controls
// occupy the 280 px right column (x 98), and action rows span the full 476 px.
public class AeroHudSettingsView : MonoBehaviour
{
    public enum SettingsTab { Display, Input, Layout, System }
    public SettingsTab CurrentTab { get; private set; }
    public bool LayoutPage => CurrentTab == SettingsTab.Layout;
    public bool ResetConfirmationOpen { get; private set; }
    public UnityEngine.UI.Button[] TabButtons, EntryOptions,
        HeightOptions, ModeOptions, GlassModeOptions, RightShortcutButtons;
    TextMeshProUGUI rightShortcutCount;
    public AeroValueSlider HeightSlider { get; private set; }
    public UnityEngine.UI.Button EditShortcutsButton, DoneShortcutsButton;
    RectTransform shortcutEditor;
    public UnityEngine.UI.Button MotionButton;
    public UnityEngine.UI.Button[] ReturnOptions;
    public AeroToggleSwitch SkyToggle, ShortcutToggle, SoundToggle, RetreatToggle, SimulationToggle, MonoToggle, LegacyToggle;
    public AeroValueSlider SpeedSlider;
    RectTransform motion;
    RectTransform detail, systemReset, about, debugPanel, bindings, choices;
    PinchHudExperiment.ResetScope pending;
    TextMeshProUGUI resetTitle, resetText, choiceTitle;
    public UnityEngine.UI.Button AboutButton, DebugButton, TempleButton, ResetBindingsButton, ProfilesButton;
    public UnityEngine.UI.Button[] ResetOptions = new UnityEngine.UI.Button[4], GestureButtons = new UnityEngine.UI.Button[4], ChoiceButtons = new UnityEngine.UI.Button[7];
    readonly TextMeshProUGUI[] bindingLabels = new TextMeshProUGUI[4];
    int editingGesture;
    static readonly string[] resetNames = { "显示设置", "交互设置", "当前布局", "全部设置", "镜腿键位" };
    static readonly string[] scopes = { "恢复自动透明度和快捷应用优先级。", "恢复手背入口、高度、右手快捷栏和镜腿键位。", "恢复组件显示、位置、大小与跟随方式。", "恢复显示、交互、当前布局及提示音。", "只恢复单击、双击、滑动与长按的默认键位。" };
    public UnityEngine.UI.Button[] LanguageOptions { get; private set; }
    public AeroValueSlider GlassTransparencySlider { get; private set; }
    public UnityEngine.UI.Button WidgetLibraryButton, HelpButton, ConfirmResetButton, CancelResetButton;
    public TextMeshProUGUI CurrentModeLabel { get; private set; }
    public TextMeshProUGUI GlassHint { get; private set; }
    public UnityEngine.UI.Button LegacyButton, EntryButton, EditCardButton, EditSkyButton,
        ModeButton, HeightButton, RecenterButton, ResetButton;

    PinchHudExperiment owner;
    RectTransform[] pages;
    RectTransform resetConfirmation;
    readonly List<Control> controls = new List<Control>();
    UnityEngine.UI.Button hoverLeft, hoverRight;
    RectTransform fadePanel;
    CanvasGroup fadeGroup;
    float fadeElapsed;
    public bool Fading => fadePanel != null;
    public float FadeAlpha => fadeGroup != null ? fadeGroup.alpha : 1f;

    sealed class Control
    {
        public UnityEngine.UI.Button Button;
        public UnityEngine.UI.Image Fill;
        public TextMeshProUGUI Label;
        public bool Selected, Navigation;
        public AeroSegmentedControl Strip;
    }

    public static AeroHudSettingsView Build(Transform parent)
    {
        var root = AeroHudView.NewRect("SettingsContent", parent, Vector2.zero, new Vector2(760, 430));
        var view = root.gameObject.AddComponent<AeroHudSettingsView>();
        view.pages = new[] {
            AeroHudView.NewRect("DisplaySettings", root, Vector2.zero, new Vector2(760, 430)),
            AeroHudView.NewRect("InputSettings", root, Vector2.zero, new Vector2(760, 430)),
            AeroHudView.NewRect("LayoutSettings", root, Vector2.zero, new Vector2(760, 430)),
            AeroHudView.NewRect("SystemSettings", root, Vector2.zero, new Vector2(760, 430))
        };
        // Navigation lives in its own left column. Plain text and a quiet neutral selection
        // distinguish category changes from the value controls on the right.
        var navigation = AeroHudView.NewRect("SettingsNavigation", root, new Vector2(-270, -20), new Vector2(148, 302));
        view.TabButtons = new UnityEngine.UI.Button[view.pages.Length];
        string[] tabs = { "显示", "交互", "布局", "系统" };
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            var button = view.Button(navigation, "SettingsTab" + ((SettingsTab)i), tabs[i],
                new Vector2(0, 120 - i * 80), new Vector2(148, 56), false, 24, true);
            button.GetComponent<UnityEngine.UI.Image>().sprite = null;
            view.TabButtons[i] = button;
            button.onClick.AddListener(() => view.SelectTab((SettingsTab)index));
        }

        // Every page and subpage shares the same content origin: x in [-238, 238], rows on 476 px.
        foreach (var page in view.pages) page.anchoredPosition = new Vector2(98, -20);

        var display = view.pages[0];
        view.SkyToggle = view.ToggleRow(display, "SkyToggle", "天空地图", 126, 56, 388f, -54f);
        view.SkyToggle.Button.onClick.AddListener(() => { if (view.owner != null) view.owner.SetSkyVisible(!view.owner.Sky.Visible); });
        view.EditSkyButton = view.Button(display, "RecallSky", "召回", new Vector2(200, 126), new Vector2(96, 44));
        AeroUiIcons.Label(view.EditSkyButton, "rotate-ccw", "召回", 22, 18);
        view.EditSkyButton.onClick.AddListener(() => { if (view.owner != null) view.owner.RecenterSky(); });
        view.RowCard(display, "GlassGroup", 3, 130);
        AeroHudView.AddPanelImage(display, "GlassGroupDivider", AeroUiSprites.Pill, new Vector2(1, 12), new Vector2(462, 2), new Color(1f, 1f, 1f, .12f));
        view.RowLabel(display, "GlassModeHeading", "玻璃", 40);
        view.GlassModeOptions = view.Options(display, "GlassMode", new[] { "自动", "手动" }, 40);
        view.GlassModeOptions[0].onClick.AddListener(() => { if (view.owner != null) view.owner.SetGlassOpacityMode(AeroGlassOpacityMode.Auto); });
        view.GlassModeOptions[1].onClick.AddListener(() => { if (view.owner != null) view.owner.SetGlassOpacityMode(AeroGlassOpacityMode.Manual); });
        view.Text(display, "GlassTransparencyHeading", "透明度", new Vector2(-212, -14), new Vector2(150, 32), 22, AeroUiTokens.Secondary);
        view.GlassTransparencySlider = AeroValueSlider.Build(display, "GlassTransparencySlider", new Vector2(96, -14),
            new Vector2(272, 44), .05f, .60f, .22f, .01f, value => Mathf.RoundToInt(value * 100) + "%",
            value => { if (view.owner != null) view.owner.SetGlassTransparency(value); });
        view.GlassHint = view.Text(display, "GlassModeHint", "", new Vector2(-40, -46), new Vector2(272, 18), 16,
            new Color(AeroUiTokens.Secondary.r, AeroUiTokens.Secondary.g, AeroUiTokens.Secondary.b, .82f));
        AeroLocalizationRuntime.Exclude(view.GlassHint);

        view.GlassTransparencySlider.Preview = value => {
            if (view.owner == null || view.owner.GlassOpacity == null) return;
            view.owner.GlassOpacity.PreviewTransparency(value);
            if (value.HasValue) { view.Select(view.GlassModeOptions, 1); view.GlassHint.text = AeroLoc.L("已切换为手动"); view.Paint(); }
            else view.Refresh();
        };

        view.ShortcutToggle = view.ToggleRow(display, "ShortcutToggle", "快捷窗口置顶", -126, 56, 496f, 0f, "优先显示并操作最近打开的快捷窗口");
        view.ShortcutToggle.Button.onClick.AddListener(() => {
            bool next = !view.owner.Layout.ShortcutInput;
            view.owner.Layout.SetShortcutPriority(next, next); view.Refresh();
        });

        var input = view.pages[1];
        view.RowCard(input, "EntryRow", 126, 56);
        view.RowLabel(input, "EntryHeading", "打开方式", 126);
        view.EntryOptions = view.Options(input, "HandEntryMode", new[] { "手背", "前方" }, 126);
        for (int i = 0; i < view.EntryOptions.Length; i++)
        {
            int index = i;
            view.EntryOptions[i].onClick.AddListener(() => { if (view.owner != null) view.owner.SetHandEntryMode(index == 0 ? 0 : 2); });
        }
        view.EditShortcutsButton = view.ActionRow(input, "EditRightShortcuts", "", "右手快捷栏", 42, true, 56f);
        view.EditShortcutsButton.onClick.AddListener(() => view.ShowDetail(view.shortcutEditor));
        var editor = view.shortcutEditor = AeroHudView.NewRect("ShortcutEditor", root, new Vector2(106, -20), new Vector2(476, 308));
        view.Text(editor, "EditorTitle", "右手快捷栏", new Vector2(-238, 128), new Vector2(200, 36), 24, AeroUiTokens.Ink);
        view.rightShortcutCount = view.Text(editor, "RightShortcutsCount", "", new Vector2(30, 128), new Vector2(68, 30), 18, AeroUiTokens.Secondary);
        view.DoneShortcutsButton = view.Button(editor, "DoneShortcuts", "完成", new Vector2(172, 128), new Vector2(132, 44));
        AeroUiIcons.Label(view.DoneShortcutsButton, "check", "完成", 22, 20);
        view.DoneShortcutsButton.onClick.AddListener(() => view.SelectTab(SettingsTab.Input));
        view.RightShortcutButtons = new UnityEngine.UI.Button[AeroHandToolsEntry.Specs.Length];
        for (int i = 0; i < view.RightShortcutButtons.Length; i++)
        {
            var spec = AeroHandToolsEntry.Specs[i];
            string id = spec.Id;
            var btn = view.Button(editor, "RightShortcutOpt_" + id, spec.Label,
                new Vector2(i % 2 == 0 ? -124 : 124, 63 - i / 2 * 51), new Vector2(228, 42), false, 20);
            AeroUiIcons.Row(btn, spec.Icon, spec.Label, 20, false);
            btn.onClick.AddListener(() => view.owner.ToggleRightShortcut(id));
            view.RightShortcutButtons[i] = btn;
        }
        view.TempleButton = view.ActionRow(input, "EditTemple", "", "镜腿手势", -42, true, 56f);
        view.TempleButton.onClick.AddListener(() => view.ShowDetail(view.bindings));
        view.RowCard(input, "HeightRow", -126, 56);
        view.RowLabel(input, "HeightHeading", "手背高度", -126);
        view.HeightSlider = AeroValueSlider.Build(input, "HandHeightSlider", new Vector2(96, -126), new Vector2(272, 44),
            .025f, .045f, .035f, .001f, value => Mathf.RoundToInt(value * 1000) + " mm",
            value => { if (view.owner != null) view.owner.SetHandHeight(value); });

        var layout = view.pages[2];
        view.RowCard(layout, "FollowRow", 126, 56);
        view.RowLabel(layout, "FollowHeading", "跟随方式", 126);
        view.ModeOptions = view.Options(layout, "FollowMode", new[] { "柔和", "快速", "固定" }, 126);
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            view.ModeOptions[i].onClick.AddListener(() => { if (view.owner != null) view.owner.SetFollowMode((HudSoftFollow.FollowMode)index); });
        }
        view.CurrentModeLabel = view.Text(layout, "CurrentDockState", "", new Vector2(-230, 43), new Vector2(496, 36), 22, AeroUiTokens.Secondary);
        AeroLocalizationRuntime.Exclude(view.CurrentModeLabel);
        view.RecenterButton = view.Button(layout, "RecenterHud", "移到面前", new Vector2(-122, -43), new Vector2(232, 48));
        view.RecenterButton.onClick.AddListener(() => { if (view.owner != null) view.owner.Recenter(); });
        view.EditCardButton = view.Button(layout, "EditCard", "编辑位置", new Vector2(122, -43), new Vector2(232, 48));
        view.EditCardButton.onClick.AddListener(() => { if (view.owner != null) view.owner.Layout.BeginEdit(false); });

        view.ProfilesButton = view.Button(layout, "LayoutProfiles", "布局档案", new Vector2(-122, -128), new Vector2(232, 48));
        AeroUiIcons.Label(view.ProfilesButton, "browser", "布局档案", 22, 24);
        view.ProfilesButton.onClick.AddListener(() => view.owner.OpenLayoutProfiles());
        view.MotionButton = view.Button(layout, "MotionOptions", "运动隐退", new Vector2(122, -128), new Vector2(232, 48));
        AeroUiIcons.Label(view.MotionButton, "fast-forward", "运动隐退", 22, 24);
        view.MotionButton.onClick.AddListener(() => view.ShowDetail(view.motion));
        view.BuildMotion(root);
        view.BuildSystem(root);
        view.BuildBindings(root);

        view.EntryButton = view.EntryOptions[0];
        view.ModeButton = view.ModeOptions[0]; view.HeightButton = view.HeightSlider.Button;
        view.HeightOptions = new[] { view.HeightButton };
        AeroUiIcons.Label(view.RecenterButton, "crosshair", "移到面前", 24, 22);
        AeroUiIcons.Label(view.EditCardButton, "grip-vertical", "编辑位置", 24, 22);
        AeroUiIcons.Label(view.TabButtons[3], "settings", "系统", 28, 24);
        AeroUiIcons.Label(view.CancelResetButton, "close", "取消", 24);
        AeroUiIcons.Label(view.ConfirmResetButton, "check", "确认重置", 24);
        AeroUiIcons.Label(view.TabButtons[0], "vr-headset", "显示", 28, 24);
        AeroUiIcons.Label(view.TabButtons[1], "hand-open", "交互", 28, 24);
        AeroUiIcons.Label(view.TabButtons[2], "grip-vertical", "布局", 28, 24);
        view.PrewarmText();
        view.PrepareFadeGroups();
        view.SelectTab(SettingsTab.Display);
        return view;
    }

    RectTransform Panel(Transform root, string name) => AeroHudView.NewRect(name, root, new Vector2(106, -20), new Vector2(476, 308));

    void BuildMotion(Transform root)
    {
        motion = AeroHudView.NewRect("MotionSettings", root, new Vector2(98, -20), new Vector2(496, 430));
        RetreatToggle = ToggleRow(motion, "RetreatToggle", "运动隐退", 126, 56);
        RetreatToggle.Button.onClick.AddListener(() => {
            owner.Layout.ConfigureMotion(!owner.Layout.RetreatEnabled, owner.Layout.RetreatSpeed, owner.Layout.CatchUp); Refresh();
        });
        RowCard(motion, "SpeedRow", 42, 56);
        RowLabel(motion, "SpeedTitle", "触发速度", 42);
        SpeedSlider = AeroValueSlider.Build(motion, "RetreatSpeed", new Vector2(96, 42), new Vector2(272, 44),
            .6f, 2.5f, 1.2f, .1f, value => value.ToString("F1") + " m/s",
            value => { owner.Layout.ConfigureMotion(true, value, owner.Layout.CatchUp); Refresh(); });
        RowCard(motion, "ReturnRow", -42, 56);
        RowLabel(motion, "ReturnTitle", "恢复方式", -42);
        ReturnOptions = Options(motion, "ReturnStyle", new[] { "显示", "追上" }, -42);
        for (int i = 0; i < 2; i++)
        {
            bool on = i == 1;
            ReturnOptions[i].onClick.AddListener(() => {
                owner.Layout.ConfigureMotion(true, owner.Layout.RetreatSpeed, on); Refresh();
            });
        }
    }

    void BuildSystem(Transform root)
    {
        var system = pages[3];
        SoundToggle = ToggleRow(system, "FeedbackSoundToggle", "提示音", 135, 48);
        SoundToggle.Button.onClick.AddListener(() => { owner.SetFeedbackSound(!owner.FeedbackSoundEnabled); });

        HelpButton = ActionRow(system, "InteractionHelp", "", "操作帮助", 81, false, 48f);
        HelpButton.onClick.AddListener(() => owner.ShowHelp());
        AboutButton = ActionRow(system, "About", "", "关于 AeroPulse", 27, true, 48f);
        AboutButton.onClick.AddListener(() => ShowDetail(about));
        DebugButton = ActionRow(system, "Debug", "", "调试工具", -27, true, 48f);
        DebugButton.onClick.AddListener(() => ShowDetail(debugPanel));
        ResetButton = ActionRow(system, "ResetHudDefaults", "", "恢复默认设置", -81, true, 48f);
        ResetButton.onClick.AddListener(() => ShowDetail(systemReset));

        RowCard(system, "LanguageRow", -135, 48);
        RowLabel(system, "LanguageHeading", "语言", -135);
        LanguageOptions = Segmented(system, "Language", new[] { "中文", "English" }, -135, 96, 272);
        LanguageOptions[0].onClick.AddListener(() => AeroLoc.SetLanguage(AeroLanguage.Chinese));
        LanguageOptions[1].onClick.AddListener(() => AeroLoc.SetLanguage(AeroLanguage.English));

        debugPanel = Panel(root, "DebugPanel");
        Text(debugPanel, "DebugTitle", "调试功能", new Vector2(-238, 130), new Vector2(476, 42), 26, AeroUiTokens.Ink);
        Text(debugPanel, "DebugInfo", "显示三个模拟路标并清除标定。\n在掌心地图选点退出演示。", new Vector2(-238, 76), new Vector2(476, 64), 20, AeroUiTokens.Secondary);
        LegacyToggle = ToggleRow(debugPanel, "LegacySigns", "多路标演示", 6, 48, 476f);
        LegacyButton = LegacyToggle.Button;
        LegacyToggle.Button.onClick.AddListener(() => { owner.Sky.Route.ToggleLegacy(); Refresh(); });
        SimulationToggle = ToggleRow(debugPanel, "SimulationToggle", "模拟行进", -48, 48, 476f);
        SimulationToggle.Button.onClick.AddListener(() => {
            owner.Layout.SimulateMotion(!owner.Layout.SimulatingMotion); Refresh();
        });
        MonoToggle = ToggleRow(debugPanel, "MonoToggle", "单眼实验", -101, 48, 476f);
        MonoToggle.Button.onClick.AddListener(() => {
            owner.ToolsEntry.Lab.ShowSingleEyeControls(!owner.ToolsEntry.Lab.SingleEyeControls); Refresh();
        });

        about = Panel(root, "AboutPanel");
        Text(about, "Product", "AeroPulse", new Vector2(-238, 105), new Vector2(476, 42), 30, AeroUiTokens.Ink);
        Text(about, "Version", "版本 " + Application.version, new Vector2(-238, 55), new Vector2(476, 36), 22, AeroUiTokens.Mint);
        Text(about, "AboutText", "运动眼镜交互演示 · Quest 2\n体征、路线与海拔为模拟数据。\n镜腿手势由演示卡模拟。", new Vector2(-238, -45), new Vector2(476, 140), 20, AeroUiTokens.Secondary);
        systemReset = Panel(root, "ResetCategories");
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            ResetOptions[i] = Button(systemReset, "ResetScope" + i, "恢复" + resetNames[i], new Vector2(0, 108 - i * 72), new Vector2(476, 52));
            ResetOptions[i].onClick.AddListener(() => RequestReset((PinchHudExperiment.ResetScope)index));
        }
        resetConfirmation = Panel(root, "ResetHudConfirmation");
        resetTitle = Text(resetConfirmation, "ResetTitle", "", new Vector2(-236, 85), new Vector2(472, 40), 26, AeroUiTokens.Ink);
        resetText = Text(resetConfirmation, "ResetScope", "", new Vector2(-236, 0), new Vector2(472, 90), 19, AeroUiTokens.Secondary);
        CancelResetButton = Button(resetConfirmation, "CancelHudReset", "取消", new Vector2(-124, -100), new Vector2(228, 50));
        ConfirmResetButton = Button(resetConfirmation, "ConfirmHudReset", "确认重置", new Vector2(124, -100), new Vector2(228, 50));
        CancelResetButton.onClick.AddListener(CancelReset);
        ConfirmResetButton.onClick.AddListener(() => {
            if (!ResetConfirmationOpen) return;
            owner.ResetSettings(pending);
            ShowDetail(pending == PinchHudExperiment.ResetScope.Temple ? bindings : null);
        });
    }

    void BuildBindings(Transform root)
    {
        bindings = Panel(root, "TempleBindings");
        choices = Panel(root, "TempleChoices");
        Text(bindings, "TempleTitle", "镜腿手势", new Vector2(-238, 126), new Vector2(180, 38), 24, AeroUiTokens.Ink);
        ResetBindingsButton = Button(bindings, "ResetBindings", "恢复默认键位", new Vector2(143, 126), new Vector2(190, 44), false, 19);
        ResetBindingsButton.onClick.AddListener(() => RequestReset(PinchHudExperiment.ResetScope.Temple));
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            float y = 62 - i * 62;
            Text(bindings, "Gesture" + i, AeroTempleBindings.Gestures[i], new Vector2(-238, y), new Vector2(130, 38), 22, AeroUiTokens.Secondary);
            var button = GestureButtons[i] = Button(bindings, "Binding" + i, "", new Vector2(74, y), new Vector2(328, 48));
            bindingLabels[i] = button.GetComponentInChildren<TextMeshProUGUI>();
            AeroHudView.AddPanelImage(button.transform, "Choose", AeroUiIcons.Get("arrow-right"), new Vector2(132, 0), Vector2.one * 20, AeroUiTokens.Secondary).raycastTarget = false;
            button.onClick.AddListener(() => ChooseGesture(index));
        }
        choiceTitle = Text(choices, "GestureTitle", "", new Vector2(-238, 126), new Vector2(476, 38), 23, AeroUiTokens.Ink);
        for (int i = 0; i < ChoiceButtons.Length; i++)
        {
            int index = i;
            var button = ChoiceButtons[i] = Button(choices, "Assign" + i, "", new Vector2(i % 2 == 0 ? -124 : 124, 64 - i / 2 * 62), new Vector2(228, 48));
            button.onClick.AddListener(() => {
                var action = AeroTempleBindings.Options(editingGesture)[index];
                bool duplicate = false;
                for (int j = 0; j < 4; j++) if (j != editingGesture && owner.Temple[j] == action) duplicate = true;
                owner.Temple.Assign(editingGesture, action);
                ShowDetail(bindings);
                if (duplicate && action != AeroTempleBindings.Action.Off) owner.Feedback.Notify("多个手势已使用同一功能");
            });
        }
    }

    void ChooseGesture(int index)
    {
        editingGesture = index;
        choiceTitle.text = AeroTempleBindings.Gestures[index] + " · 选择功能";
        var options = AeroTempleBindings.Options(index);
        for (int i = 0; i < ChoiceButtons.Length; i++)
        {
            var button = ChoiceButtons[i];
            button.gameObject.SetActive(i < options.Length);
            if (i < options.Length) button.GetComponentInChildren<TextMeshProUGUI>(true).text = AeroTempleBindings.Name(options[i]);
        }
        Select(ChoiceButtons, System.Array.IndexOf(options, owner.Temple[index]));
        ShowDetail(choices);
    }

    UnityEngine.UI.Button ActionRow(Transform parent, string name, string icon, string label, float y, bool chevron, float height = 44f)
    {
        var button = Button(parent, name, "", new Vector2(0, y), new Vector2(496, height), false, 22);
        AeroUiIcons.Row(button, icon, label, 22, chevron);
        return button;
    }

    AeroToggleSwitch ToggleRow(Transform parent, string name, string label, float y, float height, float width = 496f, float centerX = 0f, string hint = null)
    {
        var button = Button(parent, name, "", new Vector2(centerX, y), new Vector2(width, height), false, 22);
        AeroUiIcons.Row(button, "", label, 22, false);
        if (!string.IsNullOrEmpty(hint))
        {
            var layout = button.GetComponent<IconButtonLayout>();
            if (layout != null) layout.LabelYOffset = 8f;
            Text(button.transform, name + "Hint", hint, new Vector2(-230, -14), new Vector2(340, 20), 16,
                new Color(AeroUiTokens.Secondary.r, AeroUiTokens.Secondary.g, AeroUiTokens.Secondary.b, .82f));
        }
        var sprite = Resources.Load<Sprite>("JetStyle/RoundedRect");
        var track = AeroHudView.AddPanelImage(button.transform, "SwitchTrack", sprite, Vector2.zero, new Vector2(60f, 32f), new Color(.24f, .30f, .30f, 1f));
        track.type = UnityEngine.UI.Image.Type.Sliced; track.pixelsPerUnitMultiplier = 4f; track.raycastTarget = false;
        var knob = AeroHudView.AddPanelImage(track.transform, "SwitchKnob", AeroUiSprites.Dot, Vector2.zero, new Vector2(24f, 24f), AeroUiTokens.Ink);
        knob.raycastTarget = false;
        var toggle = button.gameObject.AddComponent<AeroToggleSwitch>();
        toggle.Configure(button, track, knob, width * .5f - 46f);
        return toggle;
    }

    RectTransform RowCard(Transform parent, string name, float y, float height, float width = 496f, float centerX = 0f)
    {
        var card = AeroHudView.NewRect(name + "Card", parent, new Vector2(centerX, y), new Vector2(width, height));
        var sprite = Resources.Load<Sprite>("JetStyle/RoundedRect");
        var back = AeroHudView.AddPanelImage(card, "Back", sprite, Vector2.zero, new Vector2(width, height), new Color(.05f, .08f, .088f, .76f));
        back.type = UnityEngine.UI.Image.Type.Sliced; back.pixelsPerUnitMultiplier = 5f; back.raycastTarget = false;
        if (sprite == null) back.enabled = false;
        return card;
    }

    TextMeshProUGUI RowLabel(Transform parent, string name, string label, float y, float x = -230f, float width = 190f)
        => Text(parent, name, label, new Vector2(x, y), new Vector2(width, 32), 22, AeroUiTokens.Secondary);

    UnityEngine.UI.Button Button(Transform parent, string name, string label, Vector2 position, Vector2 size, bool choice = false, float fontSize = 24, bool navigation = false, AeroSegmentedControl strip = null, bool clearFill = false)
    {
        var button = AeroHudView.ActionButton(parent, name, label, position, size, new Vector3(size.x, size.y + 2f, 8));
        var fill = button.GetComponent<UnityEngine.UI.Image>();
        var caption = button.GetComponentInChildren<TextMeshProUGUI>();
        caption.font = AeroUiFonts.Interface; caption.fontSize = fontSize; caption.characterSpacing = 0;
        if (!navigation) fill.pixelsPerUnitMultiplier = 5f;
        if (clearFill) { fill.sprite = null; fill.color = Color.clear; }
        controls.Add(new Control { Button = button, Fill = fill, Label = caption, Navigation = navigation, Strip = strip });
        return button;
    }

    UnityEngine.UI.Button[] Segmented(Transform parent, string name, string[] labels, float y, float centerX, float width)
    {
        var track = AeroHudView.NewRect(name + "Track", parent, new Vector2(centerX, y), new Vector2(width, 44));
        var sprite = Resources.Load<Sprite>("JetStyle/RoundedRect");
        var back = AeroHudView.AddPanelImage(track, "TrackBack", sprite, Vector2.zero, new Vector2(width, 40), new Color(.06f, .085f, .09f, .9f));
        back.type = UnityEngine.UI.Image.Type.Sliced; back.pixelsPerUnitMultiplier = 4f; back.raycastTarget = false;
        if (sprite == null) back.enabled = false;
        float segW = width / labels.Length;
        var thumbImage = AeroHudView.AddPanelImage(track, "Thumb", sprite, Vector2.zero, new Vector2(segW - 6, 36), new Color(.20f, .31f, .28f, 1f));
        thumbImage.type = UnityEngine.UI.Image.Type.Sliced; thumbImage.pixelsPerUnitMultiplier = 4f; thumbImage.raycastTarget = false;
        if (sprite == null) thumbImage.enabled = false;
        var strip = track.gameObject.AddComponent<AeroSegmentedControl>();
        var result = new UnityEngine.UI.Button[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            float x = -width * .5f + segW * (i + .5f);
            result[i] = Button(track, name + i, labels[i], new Vector2(x, 0), new Vector2(Mathf.Max(40f, segW - 8f), 44), true, 22, false, strip, true);
        }
        strip.Configure(result, thumbImage.rectTransform, width, segW);
        return result;
    }

    UnityEngine.UI.Button[] Options(Transform parent, string name, string[] labels, float y)
        => Segmented(parent, name, labels, y, 96, 272);

    TextMeshProUGUI Text(Transform parent, string name, string label, Vector2 position, Vector2 size, float fontSize, Color tint)
        => AeroHudView.Text(parent, name, label, position, size, fontSize, AeroUiFonts.Interface, tint, TextAlignmentOptions.Left, 0, 0);
    void Heading(Transform parent, string name, string label, float y)
        => Text(parent, name, label, new Vector2(-238, y), new Vector2(180, 32), 24, AeroUiTokens.Secondary);

    AeroRouteDemo route;
    public void Bind(PinchHudExperiment hud)
    {
        if (route != null) route.Changed -= OnRouteChanged;
        owner = hud;
        route = hud.Sky.Route;
        route.Changed += OnRouteChanged;
        AeroLoc.Changed -= OnLanguageChanged;
        AeroLoc.Changed += OnLanguageChanged;
        Refresh();
    }
    void OnRouteChanged()
    {
        if (isActiveAndEnabled && detail == debugPanel) Refresh();
    }
    void OnDestroy()
    {
        if (route != null) route.Changed -= OnRouteChanged;
        AeroLoc.Changed -= OnLanguageChanged;
    }
    public void SelectTab(SettingsTab tab)
    {
        CurrentTab = tab;
        ShowDetail(null);
    }
    public void TogglePage() => SelectTab(LayoutPage ? SettingsTab.Display : SettingsTab.Layout);
    public void RequestReset(PinchHudExperiment.ResetScope scope = PinchHudExperiment.ResetScope.All)
    {
        if (owner == null) return;
        pending = scope;
        resetTitle.text = "恢复" + resetNames[(int)scope] + "？";
        resetText.text = scopes[(int)scope] + "\n保留已保存的档案、天空状态与路线进度。";
        ShowDetail(resetConfirmation);
    }
    public void CancelReset() => ShowDetail(pending == PinchHudExperiment.ResetScope.Temple ? bindings : systemReset);
    public bool Back()
    {
        if (!detail) return false;
        if (ResetConfirmationOpen) CancelReset();
        else ShowDetail(detail == choices ? bindings : null);
        return true;
    }
    void ShowDetail(RectTransform next)
    {
        detail = next;
        ResetConfirmationOpen = detail == resetConfirmation;
        ApplyVisibility(); Refresh();
        if (owner != null) owner.ClearPresses();
        Physics.SyncTransforms();
    }
    void ApplyVisibility()
    {
        for (int i = 0; i < pages.Length; i++) pages[i].gameObject.SetActive(!detail && i == (int)CurrentTab);
        shortcutEditor.gameObject.SetActive(detail == shortcutEditor);
        systemReset.gameObject.SetActive(detail == systemReset);
        resetConfirmation.gameObject.SetActive(detail == resetConfirmation);
        debugPanel.gameObject.SetActive(detail == debugPanel);
        about.gameObject.SetActive(detail == about);
        bindings.gameObject.SetActive(detail == bindings);
        choices.gameObject.SetActive(detail == choices);
        motion.gameObject.SetActive(detail == motion);
        var activePanel = detail != null ? detail : pages[(int)CurrentTab];
        if (activePanel != null && activePanel.gameObject.activeInHierarchy)
        {
            if (fadeGroup != null && fadePanel != activePanel) fadeGroup.alpha = 1f;
            var group = activePanel.GetComponent<CanvasGroup>();
            if (group == null) group = activePanel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = .82f;
            fadePanel = activePanel;
            fadeGroup = group;
            fadeElapsed = 0f;
        }
    }
    void PrepareFadeGroups()
    {
        foreach (var page in pages) page.gameObject.AddComponent<CanvasGroup>();
        foreach (var panel in new[] { shortcutEditor, systemReset, resetConfirmation, debugPanel, about, bindings, choices, motion })
            if (panel != null && panel.GetComponent<CanvasGroup>() == null) panel.gameObject.AddComponent<CanvasGroup>();
    }
    void PrewarmText()
    {
        foreach (var text in GetComponentsInChildren<TextMeshProUGUI>(true))
            if (text != null) text.ForceMeshUpdate(true, true);
    }
    public void FinishMotionForChecks()
    {
        if (fadeGroup != null) fadeGroup.alpha = 1f;
        fadePanel = null;
        fadeGroup = null;
    }
    void OnEnable()
    {
        if (systemReset) { ApplyVisibility(); Refresh(); }
    }
    void OnLanguageChanged() { if (systemReset != null) Refresh(false); }
    void OnDisable()
    {
        if (fadeGroup != null) fadeGroup.alpha = 1f;
        fadePanel = null;
        fadeGroup = null;
        detail = null;
        ResetConfirmationOpen = false;
    }
    void Select(UnityEngine.UI.Button[] options, int index)
    {
        AeroSegmentedControl strip = null;
        for (int i = 0; i < options.Length; i++)
            foreach (var control in controls)
                if (control.Button == options[i])
                {
                    control.Selected = i == index;
                    if (control.Strip != null) strip = control.Strip;
                    break;
                }
        if (strip != null) strip.SetSelected(index);
    }
    public void Refresh(bool relayout = true)
    {
        if (TabButtons == null) return;
        Select(TabButtons, (int)CurrentTab);
        if (owner != null)
        {
            bool skyVisible = owner.Sky.Visible;
            EditSkyButton.gameObject.SetActive(true);
            EditSkyButton.interactable = skyVisible;
            SkyToggle.Set(skyVisible);
            ShortcutToggle.Set(owner.Layout.ShortcutInput);
            SoundToggle.Set(owner.FeedbackSoundEnabled);
            if (owner.ToolsEntry?.Lab != null) MonoToggle.Set(owner.ToolsEntry.Lab.SingleEyeControls);
            if (LegacyToggle != null) LegacyToggle.Set(owner.Sky.Route.LegacySigns);
            Select(EntryOptions, owner.HandEntry.EnabledForEntry ? 0 : 1);
            if (detail == bindings)
                for (int i = 0; i < bindingLabels.Length; i++) bindingLabels[i].text = AeroTempleBindings.Name(owner.Temple[i]);
            if (owner.ToolsEntry != null && RightShortcutButtons != null)
            {
                if (detail == shortcutEditor)
                {
                    for (int i = 0; i < RightShortcutButtons.Length; i++)
                    {
                        bool pinned = owner.ToolsEntry.IsPinned(AeroHandToolsEntry.Specs[i].Id);
                        foreach (var control in controls)
                            if (control.Button == RightShortcutButtons[i]) { control.Selected = pinned; break; }
                        AeroUiIcons.SetSummary(RightShortcutButtons[i], pinned ? "−" : "+");
                    }
                }
                if (rightShortcutCount != null) rightShortcutCount.text = $"{owner.ToolsEntry.PinnedShortcuts.Count}/6";
                if (EditShortcutsButton != null) AeroUiIcons.SetSummary(EditShortcutsButton, $"{owner.ToolsEntry.PinnedShortcuts.Count}/6");
            }
            HeightSlider.SetValueWithoutNotify(owner.HandEntry.HeightOffset);
            if (LanguageOptions != null) Select(LanguageOptions, AeroLoc.IsEnglish ? 1 : 0);
            if (owner.GlassOpacity != null)
            {
                Select(GlassModeOptions, owner.GlassOpacity.ReadabilityPresetActive ? -1 : (int)owner.GlassOpacity.Mode);
                RefreshGlassTransparency();
            }
            bool attached = owner.Layout.MainAnchor == AeroWindowAnchor.Hand || owner.Layout.MainAnchor == AeroWindowAnchor.View;
            if (detail == motion)
            {
                var layout = owner.Layout;
                RetreatToggle.Set(layout.RetreatEnabled);
                Select(ReturnOptions, layout.CatchUp ? 1 : 0);
                SpeedSlider.SetValueWithoutNotify(layout.RetreatSpeed);
                SpeedSlider.SetInteractable(layout.RetreatEnabled);
                foreach (var button in ReturnOptions) button.interactable = layout.RetreatEnabled;
            }
            SimulationToggle.Set(owner.Layout.SimulatingMotion);
            SimulationToggle.SetInteractable(owner.Layout.RetreatEnabled);
            Select(ModeOptions, attached ? -1 : (int)owner.Follow.Mode);
            foreach (var mode in ModeOptions) mode.interactable = !attached;
            CurrentModeLabel.text = AeroLoc.L(owner.Layout.MainAnchor == AeroWindowAnchor.Hand ? "随左手 · 用离手调整" :
                owner.Layout.MainAnchor == AeroWindowAnchor.View ? "随视野 · 调整远近" : "编辑布局中拖动「远近」调整距离");
        }
        Paint();
        if (relayout) AeroUiIcons.RelayoutAll();
    }

    void Update()
    {
        StepFade(Time.unscaledDeltaTime);
        if (owner == null || owner.GlassOpacity == null || GlassTransparencySlider == null || CurrentTab != SettingsTab.Display) return;
        RefreshGlassTransparency();
    }
    public void StepFadeForChecks(float dt) { StepFade(dt); }
    void StepFade(float dt)
    {
        if (fadePanel == null || fadeGroup == null) return;
        fadeElapsed += Mathf.Max(0f, dt);
        float t = Mathf.Clamp01(fadeElapsed / .15f);
        fadeGroup.alpha = Mathf.Lerp(.82f, 1f, 1f - (1f - t) * (1f - t));
        if (t < 1f) return;
        fadeGroup.alpha = 1f;
        fadePanel = null;
        fadeGroup = null;
    }

    void RefreshGlassTransparency()
    {
        var glass = owner.GlassOpacity;
        GlassTransparencySlider.SetValueWithoutNotify(glass.EffectiveTransparency, glass.ReadabilityPresetActive || glass.Mode == AeroGlassOpacityMode.Auto);
        if (GlassHint == null || GlassTransparencySlider.Interacting) return;
        GlassHint.text = glass.ReadabilityPresetActive ? AeroLoc.L("快捷预设：") + AeroLoc.L(glass.PresetName)
            : AeroLoc.L(glass.Mode == AeroGlassOpacityMode.Auto ? "随背景亮度自动调整" : "已切换为手动");
    }
    public void SetHover(UnityEngine.UI.Button left, UnityEngine.UI.Button right)
    {
        if (hoverLeft == left && hoverRight == right) return;
        hoverLeft = left; hoverRight = right; Paint();
    }
    void Paint()
    {
        foreach (var control in controls)
        {
            bool enabled = control.Button.IsInteractable();
            bool hover = enabled && (control.Button == hoverLeft || control.Button == hoverRight);
            if (control.Navigation)
            {
                control.Fill.color = control.Selected ? new Color(1f, 1f, 1f, .09f) : hover ? new Color(1f, 1f, 1f, .045f) : Color.clear;
                control.Label.color = control.Selected ? AeroUiTokens.Mint : AeroUiTokens.Secondary;
                AeroUiIcons.Tint(control.Button, control.Label.color);
            }
            else if (control.Strip != null)
            {
                control.Fill.color = Color.clear;
                var tint = !enabled ? new Color(.55f, .64f, .62f, .65f) : control.Selected ? AeroUiTokens.Mint : hover ? AeroUiTokens.Mint : AeroUiTokens.Ink;
                control.Label.color = tint;
            }
            else
            {
                control.Fill.color = !enabled ? new Color(.08f, .11f, .12f, .45f) : hover ? new Color(.20f, .28f, .27f, 1f) :
                    control.Selected ? new Color(.20f, .31f, .28f, 1f) : AeroUiTokens.ButtonFill;
                var tint = !enabled ? new Color(.55f, .64f, .62f, .65f) : control.Selected ? AeroUiTokens.Mint : AeroUiTokens.Ink;
                control.Label.color = tint;
                AeroUiIcons.Tint(control.Button, tint);
            }
        }
    }
}
