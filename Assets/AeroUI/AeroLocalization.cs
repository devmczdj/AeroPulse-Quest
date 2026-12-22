using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

public enum AeroLanguage { Chinese = 0, English = 1 }

// Runtime language service for the Quest prototype. Chinese source strings double as
// lookup keys so existing layout profiles, PlayerPrefs keys and widget ids stay untouched.
public static class AeroLoc
{
    public const string PrefsKey = "AeroPulse.Language";
    const string EnglishCode = "en";
    static bool loaded;
    static AeroLanguage language;
    public static event Action Changed;

    public static AeroLanguage Language
    {
        get { EnsureLoaded(); return language; }
    }
    public static bool IsEnglish { get { return Language == AeroLanguage.English; } }

    static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        language = PlayerPrefs.GetString(PrefsKey, "zh") == EnglishCode ? AeroLanguage.English : AeroLanguage.Chinese;
    }

    public static void SetLanguage(AeroLanguage value)
    {
        EnsureLoaded();
        if (language == value) return;
        language = value;
        PlayerPrefs.SetString(PrefsKey, value == AeroLanguage.English ? EnglishCode : "zh");
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    public static void Toggle() { SetLanguage(IsEnglish ? AeroLanguage.Chinese : AeroLanguage.English); }

    public static string T(string zh) { return Translate(zh); }
    public static string L(string zh) { EnsureLoaded(); return language == AeroLanguage.English ? Translate(zh) : zh; }

    public static string Translate(string zh)
    {
        if (string.IsNullOrEmpty(zh)) return zh;
        EnsureLoaded();
        string en;
        if (ZhToEn.TryGetValue(zh, out en)) return en;
        for (int i = 0; i < Rules.Count; i++)
        {
            var rule = Rules[i];
            var m = rule.Pattern.Match(zh);
            if (m.Success) return rule.Format(m);
        }
        if (zh.IndexOf('\n') >= 0)
        {
            var lines = zh.Split('\n');
            for (int i = 0; i < lines.Length; i++) lines[i] = Translate(lines[i]);
            return string.Join("\n", lines);
        }
        return zh;
    }

    public static bool ContainsCjk(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c >= '\u4e00' && c <= '\u9fff') return true;
        }
        return false;
    }

    static readonly Dictionary<string, string> ZhToEn = new Dictionary<string, string>(StringComparer.Ordinal)
    {
            {"显示三个模拟路标并清除标定。\n在掌心地图选点退出演示。", "Shows three simulated signs and clears the mark.\nPick a palm-map point to exit."},
            {"编辑布局中拖动「远近」调整距离", "Drag Depth in Edit layout"},
            {"随视野 · 调整远近", "With view · adjust depth"},
            {"随左手 · 用离手调整", "On left hand · off-hand adjusts"},
            {"调试工具", "Debug tools"},
            {"关于 AeroPulse", "About AeroPulse"},
            {"关闭", "Off"},
            {"开启", "On"},
            {"取消", "Cancel"},
            {"确认重置", "Confirm reset"},
            {"恢复", "Restore"},
            {"完成", "Done"},
            {"显示", "Display"},
            {"交互", "Input"},
            {"布局", "Layout"},
            {"系统", "System"},
            {"显示设置", "Display settings"},
            {"交互设置", "Interaction settings"},
            {"当前布局", "Current layout"},
            {"全部设置", "All settings"},
            {"镜腿键位", "Temple buttons"},
            {"恢复默认", "Restore defaults"},
            {"恢复默认设置", "Reset settings"},
            {"恢复默认键位", "Reset bindings"},
            {"设置", "Settings"},
            {"返回", "Back"},
            {"退出", "Exit"},
            {"收起", "Collapse"},
            {"保存", "Save"},
            {"已保存", "Saved"},
            {"另存", "Save as"},
            {"改名", "Rename"},
            {"管理档案", "Profiles"},
            {"上一页", "Previous page"},
            {"下一页", "Next page"},
            {"档案", "Profiles"},
            {"布局档案", "Layout profiles"},
            {"档案名称", "Profile name"},
            {"另存档案", "Save profile as"},
            {"另存新档案", "Save as new profile"},
            {"修改档案名称", "Rename profile"},
            {"未保存 · ", "Unsaved · "},
            {"有未保存的修改", "Unsaved changes"},
            {"已启用", "Active"},
            {"已启用 ", "Enabled "},
            {"启用", "Enable"},
            {"已保存并启用 ", "Saved and enabled "},
            {"当前：", "Current: "},
            {"已恢复最近使用的档案", "Restored the most recent profile"},
            {"已恢复上次完整档案", "Restored the last complete profile"},
            {"已恢复默认设置", "Default settings restored"},
            {"尚未保存", "Not saved yet"},
            {"当前布局未保存", "Current layout is unsaved"},
            {"档案不存在", "Profile not found"},
            {"保存失败；原档案保持", "Save failed; previous profile kept"},
            {"保存失败；当前布局保持", "Save failed; current layout kept"},
            {"切换失败；当前布局保持", "Switch failed; current layout kept"},
            {"档案读取失败；当前布局保持", "Could not load profile; current layout kept"},
            {"档案未能恢复；当前布局保持", "Could not restore profile; current layout kept"},
            {"改名失败；原名称保持", "Rename failed; previous name kept"},
            {"名称已更新", "Name updated"},
            {"布局已保存", "Layout saved"},
            {"保存一套布局，随时启用", "Save a layout and enable it anytime"},
            {"最多保存 12 个档案", "Up to 12 profiles"},
            {"最多 24 字，点击保存后生效", "Up to 24 characters; applies when saved"},
            {"最多 24 字", "Up to 24 characters"},
            {"请输入名称", "Enter a name"},
            {"这个名称已存在", "That name already exists"},
            {"名称不能包含换行等控制字符", "Name cannot contain line breaks or control characters"},
            {"含有暂不支持的字符，请修改名称", "Contains unsupported characters; please edit the name"},
            {"也可选择上方的预设名称", "Or choose a preset name above"},
            {"点名称打开键盘；语言由系统键盘决定", "Tap the name to open the keyboard; keyboard language follows the system"},
            {"系统键盘不可用；射线已恢复，可使用预设名称", "System keyboard unavailable; pointer restored, presets still available"},
            {"系统键盘未显示；射线已恢复，可重试或选择预设名称", "System keyboard did not appear; pointer restored, retry or pick a preset name"},
            {"正在打开系统键盘；射线仍可点取消", "Opening system keyboard; pointer can still cancel"},
            {"请在系统键盘中完成或取消", "Finish or cancel in the system keyboard"},
            {"日常", "Daily"},
            {"演示", "Demo"},
            {"运动", "Sport"},
            {"传统", "Classic"},
            {"旧小窗", "Old mini card"},
            {"天空地图", "Sky map"},
            {"召回", "Recall"},
            {"召回主卡", "Recall main card"},
            {"自动", "Auto"},
            {"手动", "Manual"},
            {"玻璃", "Glass"},
            {"透明度", "Transparency"},
            {"快捷窗口置顶", "Keep shortcuts on top"},
            {"优先显示并操作最近打开的快捷窗口", "Recent shortcuts take input first"},
            {"快捷预设：", "Preset: "},
            {"提示音", "Sound feedback"},
            {"关闭多路标演示", "Turn off multi-sign demo"},
            {"开启多路标演示", "Turn on multi-sign demo"},
            {"查看帮助", "View help"},
            {"操作帮助", "Help"},
            {"关于", "About"},
            {"开发演示", "Demo"},
            {"调试功能", "Debug tools"},
            {"多路标演示", "Trail sign demo"},
            {"单眼实验", "Single-eye lab"},
            {"运动隐退", "Auto-hide"},
            {"触发速度", "Speed"},
            {"恢复方式", "Return"},
            {"模拟行进", "Simulate"},
            {"仅环境跟随组件 · 停止后自动恢复", "Environment-follow widgets only · auto-return when stopped"},
            {"显示三个模拟路标，开启后清除当前标定。\n在掌心地图选点可退出演示。", "Shows three simulated signs and clears the current mark.\nPick a point on the palm map to exit the demo."},
            {"保留已保存的档案、天空状态与路线进度。", "Saved profiles, sky state and route progress are kept."},
            {"版本 ", "Version "},
            {"运动眼镜交互演示 · Quest 2\n体征、路线与海拔为模拟数据。\n镜腿手势由演示卡模拟。", "Sport eyewear interaction demo · Quest 2\nVitals, route and elevation are simulated.\nTemple gestures are simulated by the demo card."},
            {"只恢复单击、双击、滑动与长按的默认键位。", "Restores only the default single-tap, double-tap, swipe and hold actions."},
            {"恢复自动透明度和快捷应用优先级。", "Restores automatic transparency and shortcut priority."},
            {"恢复手背入口、高度、右手快捷栏和镜腿键位。", "Restores hand-back entry, height, right-hand shortcuts and temple buttons."},
            {"恢复组件显示、位置、大小与跟随方式。", "Restores widget visibility, position, size and follow mode."},
            {"恢复显示、交互、当前布局及提示音。", "Restores display, interaction, current layout and sound cues."},
            {"打开方式", "Entry mode"},
            {"手背", "Back of hand"},
            {"前方", "In front"},
            {"右手快捷栏", "Right-hand shortcuts"},
            {"编辑快捷栏", "Edit shortcuts"},
            {"自定义键位", "Customize buttons"},
            {"手背高度", "Hand offset"},
            {"镜腿手势", "Temple keys"},
            {"镜腿手势演示", "Temple gesture demo"},
            {"跟随方式", "Follow"},
            {"柔和", "Smooth"},
            {"快速", "Fast"},
            {"固定", "Fixed"},
            {"移到面前", "Move in front"},
            {"编辑位置", "Edit position"},
            {"编辑布局", "Edit layout"},
            {"随左手：用编辑中的离手调整。", "Follows left hand: adjust Off-hand while editing."},
            {"随视野：用编辑中的远近调整。", "Follows view: adjust Distance while editing."},
            {"在编辑布局中拖动「远近」调整面板距离。", "Drag Distance while editing layout to set panel depth."},
            {"版本", "Version"},
            {"单击", "Tap"},
            {"双击", "Double tap"},
            {"前后滑动", "Swipe"},
            {"长按", "Hold"},
            {"不执行", "None"},
            {"主卡开关", "Main card"},
            {"主卡大小", "Main card size"},
            {"主卡远近", "Main card distance"},
            {"望远镜", "Telephoto"},
            {"望远镜倍率", "Zoom level"},
            {"视场调节", "Field of view"},
            {"· 选择功能", " · Choose action"},
            {" · 选择功能", " · Choose action"},
            {"心率", "Heart rate"},
            {"配速", "Pace"},
            {"距离", "Distance"},
            {"会话计时", "Session timer"},
            {"应用运行时长", "Elapsed time"},
            {"5 站赛段海拔", "5-stop elevation"},
            {"双动脉纠偏", "Dual-artery correction"},
            {"远景望远镜", "Telephoto"},
            {"基础指标", "Metrics"},
            {"演示拓展", "Demo"},
            {"组件", "Widgets"},
            {"组件工具", "Widget tools"},
            {"编辑", "Edit"},
            {"保持打开", "Keep open"},
            {"回到面前", "Back in front"},
            {"左侧选择组件；右侧可关闭或召回", "Select a widget on the left; close or recall it on the right."},
            {"点按添加，捏合拖出", "Tap to add; pinch and drag out to remove"},
            {"手部未追踪，请抬起左手", "Hands not tracked; raise your left hand"},
            {"请先打开实时望远镜", "Open live telephoto first"},
            {"请先关闭一个组件", "Close one widget first"},
            {"先打开一层再添加组件", "Open a layer before adding widgets"},
            {"先抬起左手", "Raise your left hand first"},
            {"请抬起左手，恢复手部组件", "Raise your left hand to restore hand widgets"},
            {"主卡已回到面前", "Main card moved in front"},
            {"主卡已移到面前", "Main card moved in front"},
            {"主卡已固定在环境中", "Main card fixed in the environment"},
            {"主卡已打开；近处用食指点按", "Main card open; tap nearby with your index finger"},
            {"主卡已放入掌心 · 翻掌查看，长按左手背召回", "Main card docked to palm · turn palm to view, hold left hand back to recall"},
            {"主面板", "Main panel"},
            {"主面板已收起，组件保留", "Main panel hidden; widgets stay"},
            {"主卡跟随方式已更新", "Main card follow mode updated"},
            {"设置面板已回到面前", "Settings panel returned in front"},
            {"手背按钮高度已更新", "Hand-back button height updated"},
            {"面板距离已更新", "Panel distance updated"},
            {"小型读数位置已更新", "Mini readout position updated"},
            {"入口方式已更新", "Entry mode updated"},
            {"天空地图已关闭", "Sky map off"},
            {"天空地图已开启", "Sky map on"},
            {"天空地图已回到前上方", "Sky map returned ahead"},
            {"提示音已关闭", "Sound cues off"},
            {"提示音已开启", "Sound cues on"},
            {"已恢复视野组件", "Visible widgets restored"},
            {"清空视野", "Clear view"},
            {"恢复视野", "Restore view"},
            {"已开始巡航", "Cruise started"},
            {"已停止巡航", "Cruise stopped"},
            {"本次会话已停止", "Session stopped"},
            {"会话已开始", "Session started"},
            {"会话已暂停", "Session paused"},
            {"开始", "Start"},
            {"开始巡航", "Start cruise"},
            {"暂停", "Pause"},
            {"停止", "Stop"},
            {"计段", "Lap"},
            {"标点", "Mark"},
            {"下一站", "Next stop"},
            {"全程", "Full route"},
            {"轻巡模式", "Light cruise"},
            {"全显模式", "Full display"},
            {"模拟数据", "Simulated"},
            {"示意路线", "Demo route"},
            {"平路巡航", "Flat cruise"},
            {"陡坡摆臂", "Climb swing"},
            {"腕表 180 SPM 干扰", "Watch 180 SPM noise"},
            {"镜腿 STA 核验 142 BPM", "Temple STA checks 142 BPM"},
            {"已滤除摆臂噪声", "Arm-swing noise filtered"},
            {"STA+PPG 一致", "STA+PPG match"},
            {"STA + PPG", "STA + PPG"},
            {"回到起点", "Back to start"},
            {"标定点", "Marked point"},
            {"当前位置", "Current position"},
            {"清除", "Clear"},
            {"清除标定", "Clear mark"},
            {"点按地图标定目的地", "Tap the map to mark a destination"},
            {"已到终点", "Destination reached"},
            {"重新开始", "Restart"},
            {"终点", "End"},
            {"距离已到终点", "Destination reached"},
            {"CP1 起点", "CP1 Start"},
            {"CP2 山脊", "CP2 Ridge"},
            {"CP3 垭口", "CP3 Pass"},
            {"CP4 补给泉", "CP4 Spring"},
            {"CP5 顶峰", "CP5 Summit"},
            {"示意地形 · 模拟海拔", "Stylized terrain · simulated elevation"},
            {"环境", "Environment"},
            {"手部", "Hand"},
            {"面前", "In front"},
            {"跟随", "Follow"},
            {"离手", "Off-hand"},
            {"远近", "Depth"},
            {"缩放", "Scale"},
            {"工具", "Tools"},
            {"广播", "Broadcast"},
            {"天空", "Sky"},
            {"数据", "Data"},
            {"地图", "Map"},
            {"框架", "Frame"},
            {"镜腿", "Temple"},
            {"框选", "Box select"},
            {"望远", "Telephoto"},
            {"海拔", "Elevation"},
            {"纠偏", "Correction"},
            {"亮度", "Brightness"},
            {"主卡", "Main card"},
            {"限制", "Limit"},
            {"最多固定 6 项快捷键", "Up to 6 pinned shortcuts"},
            {"至少保留 1 项快捷键", "Keep at least 1 shortcut"},
            {"已选 ", "Selected "},
            {"添加", "Add"},
            {"移除", "Remove"},
            {"标准 85%", "Standard 85%"},
            {"林荫 55%", "Shade 55%"},
            {"雪线 100%", "Snow line 100%"},
            {"玻璃透明度已切换为手动", "Glass transparency switched to manual"},
            {"随背景亮度自动调整", "Follows background brightness"},
            {"已切换为手动", "Switched to manual"},
            {"玻璃透明度已切换为自动", "Glass transparency switched to automatic"},
            {"等待取景", "Waiting for view"},
            {"定格", "Freeze"},
            {"实时", "Live"},
            {"锁定", "Lock"},
            {"随镜", "Follow view"},
            {"虚拟远景模拟 · 建议停步查看", "Virtual telephoto simulation · best viewed while standing still"},
            {"视场", "FOV"},
            {"人眼视场", "Eye FOV"},
            {"左眼", "Left eye"},
            {"右眼", "Right eye"},
            {"双眼", "Both eyes"},
            {"全视野", "Full view"},
            {"仅限静止短时体验", "Brief, stationary use only"},
            {"目镜", "Eyepiece"},
            {"° 广角", "° wide"},
            {"° · ", "° · "},
            {"左手手背开 HUD、翻掌看地图；右手手背显示快捷键\n设置 / 交互可编排右手快捷键，布局内可编辑排版", "Left hand back toggles HUD, turn palm for map; right hand back shows shortcuts\nSettings / Interaction edits right shortcuts; Layout edits placement"},
            {"左翻掌标定路线；设置 / 交互可自定义右手快捷键\n设置 / 布局可进入编辑，工具默认收起", "Turn left palm to mark route; Settings / Interaction customizes right shortcuts\nSettings / Layout enters edit mode; tools start collapsed"},
            {"用手或控制器射线指向前方入口\n松开后再次按下，打开 HUD", "Aim hand or controller ray at the front entry\nRelease and press again to open HUD"},
            {"已重新识别到手\n先松开并移开手指，再点按或捏合", "Hand re-acquired\nRelease and move fingers away, then tap or pinch again"},
            {"将左手移入视野，手背朝向自己\n右食指轻触手背的 HUD 入口", "Move left hand into view, back facing you\nTap the hand-back HUD entry with right index finger"},
            {"将双手移回视野，等待追踪恢复\n先松开并移开手指，再点按或捏合", "Move both hands into view and wait for tracking\nRelease and move fingers away, then tap or pinch again"},
            {"组件工具已收起\n左手手背轻触设置，右手抬起后打开", "Widget tools collapsed\nTap Settings with left hand back, raise right hand to open"},
            {"光轴", "Optical axis"},
            {"已放回", "Restored"},
            {"已添加", "Added"},
            {"已移除", "Removed"},
            {"未找到", "Not found"},
            {"无效", "Invalid"},
            {"已关闭", "Closed"},
            {"已打开", "Open"},
            {"出错", "Error"},
            {"恢复失败", "Restore failed"},
            {"保存失败", "Save failed"},
            {"移回面前后可调距离", "Move back in front to adjust distance"},
            {"确认提示音已开启", "Sound cues turned on"},
            {"确认提示音已关闭", "Sound cues turned off"},
            {"保存并切换", "Save & switch"},
            {"放弃并切换", "Discard & switch"},
            {"切换到：", "Switching to: "},
            {"名称最多 24 字", "Name up to 24 characters"},
            {"开启天空", "Show sky"},
            {"掌心", "Palm"},
            {"切换", "Switch"},
            {"双动脉PPG 优 · ANT+ 2 · 11h", "Dual-artery PPG · ANT+ 2 · 11h"},
            {"管理组件 →", "Manage widgets →"},
            {"隐藏", "Hide"},
            {"左侧", "Left"},
            {"右侧", "Right"},
            {"追上", "Catch up"},
            {"多个手势已使用同一功能", "Several gestures share this action"},
            {"\n保留已保存的档案、天空状态与路线进度。", "\nSaved profiles, sky state and route progress are kept."},
            {"停止巡航", "Stop cruise"},
            {"演示 ", "Demo "},
            {"打开工具", "Open tools"},
            {"右手捏合框选", "Right-hand pinch box"},
            {"环绕", "Orbit"},
            {"BPM · 模拟数据", "BPM · simulated data"},
            {"/km · 模拟数据", "/km · simulated data"},
            {"km · 模拟数据", "km · simulated data"},
            {"完成编辑", "Finish"},
            {"显示/隐藏", "Show/Hide"},
            {"个性化", "Personalize"},
            {"语音", "Voice"},
            {"单眼", "Single eye"},
            {"左手", "Left hand"},
            {"右手", "Right hand"},
            {"近处", "Near"},
            {"远处", "Far"},
            {"前置", "Front"},
            {"重置", "Reset"},
            {"陷阱", "Trap"},
            {"优先", "Priority"},
            {"恢复显示设置", "Restore display settings"},
            {"恢复交互设置", "Restore interaction settings"},
            {"恢复当前布局", "Restore current layout"},
            {"恢复全部设置", "Restore all settings"},
            {"恢复镜腿键位", "Restore temple keys"},
            {"新", "New"},
            {"语言", "Language"},
            {"示意地形", "Stylized terrain"},
            {"模拟海拔", "Simulated elevation"},
    };

    sealed class Rule
    {
        public readonly Regex Pattern;
        public readonly Func<Match, string> Format;
        public Rule(string pattern, Func<Match, string> format)
        {
            Pattern = new Regex(pattern, RegexOptions.CultureInvariant);
            Format = format;
        }
    }

    static string Tr(Match m, int i) { return Translate(m.Groups[i].Value); }

    static readonly List<Rule> Rules = new List<Rule>
    {
        new Rule(@"^已选 (\d+)/6$", m => "Selected " + m.Groups[1].Value + "/6"),
        new Rule(@"^已计第 (\d+) 段$", m => "Lap " + m.Groups[1].Value + " logged"),
        new Rule(@"^已标第 (\d+) 个补给点$", m => "Waypoint " + m.Groups[1].Value + " marked"),
        new Rule(@"^已暂停 · 第 (\d+) 段$", m => "Paused · Lap " + m.Groups[1].Value),
        new Rule(@"^第 (\d+) 段 · 运行中$", m => "Lap " + m.Groups[1].Value + " · Running"),
        new Rule(@"^玻璃透明度已设为(\d+)%$", m => "Glass transparency set to " + m.Groups[1].Value + "%"),
        new Rule(@"^恢复(.+)？$", m => "Restore " + Tr(m, 1) + "?"),
        new Rule(@"^(.+) · 选择功能$", m => Tr(m, 1) + " · Choose action"),
        new Rule(@"^已保存并启用 (.+)$", m => "Saved and enabled " + Translate(m.Groups[1].Value)),
        new Rule(@"^已启用 (.+)$", m => "Enabled " + m.Groups[1].Value),
        new Rule(@"^当前：(.+)$", m => "Current: " + Translate(m.Groups[1].Value)),
        new Rule(@"^切换到：(.+)$", m => "Switching to: " + Translate(m.Groups[1].Value)),
        new Rule(@"^未保存 · (.+)$", m => "Unsaved · " + m.Groups[1].Value),
        new Rule(@"^演示 (\d+) / (\d+)$", m => "Demo " + m.Groups[1].Value + " / " + m.Groups[2].Value),
        new Rule(@"^版本 (.+)$", m => "Version " + m.Groups[1].Value),
        new Rule(@"^(.+?)已打开$", m => Tr(m, 1) + " opened"),
        new Rule(@"^(.+?)已关闭$", m => Tr(m, 1) + " closed"),
        new Rule(@"^(\d+)° 广角$", m => m.Groups[1].Value + "° wide"),
        new Rule(@"^(\d+)° · ([\d.]+)×$", m => m.Groups[1].Value + "° · " + m.Groups[2].Value + "×"),
        new Rule(@"^距 CP(\d+) ([\d.]+) km$", m => "To CP" + m.Groups[1].Value + " " + m.Groups[2].Value + " km"),
        new Rule(@"^航向 (\d+)° (\w+) · (.+)$", m => "Heading " + m.Groups[1].Value + "° " + m.Groups[2].Value + " · " + Tr(m, 3)),
        new Rule(@"^(.+?) · ([\d.]+) km · (\+(\d+)m · )?预计 (\d+)m$", m => Tr(m, 1) + " · " + m.Groups[2].Value + " km · " + (m.Groups[3].Success ? m.Groups[3].Value : "") + "est. " + m.Groups[5].Value + " min"),
        new Rule(@"^(.+?) · ([\d.]+) km · (\d+)m · 预计 (\d+)m$", m => Tr(m, 1) + " · " + m.Groups[2].Value + " km · " + m.Groups[3].Value + " m · est. " + m.Groups[4].Value + " min"),
        new Rule(@"^(.+?) \+(\d+)m · ([\d.]+)km$", m => Tr(m, 1) + " +" + m.Groups[2].Value + "m · " + m.Groups[3].Value + " km"),
        new Rule(@"^(\+\d+m · )?([\d.]+)km · 示意路线$", m => (m.Groups[1].Success ? m.Groups[1].Value : "") + m.Groups[2].Value + " km · Demo route"),
        new Rule(@"^(NEXT\s+)(.+)$", m => m.Groups[1].Value + Tr(m, 2)),
        new Rule(@"^恢复(.+)$", m => "Restore " + Tr(m, 1)),
        new Rule(@"^(.+?) · (\d+) / (\d+)$", m => Tr(m, 1) + " · " + m.Groups[2].Value + " / " + m.Groups[3].Value),
        new Rule(@"^(.+?) · ([\d.]+) km · (\d+)m$", m => Tr(m, 1) + " · " + m.Groups[2].Value + " km · " + m.Groups[3].Value + " m"),
        new Rule(@"^海拔 ([\d,]+)m$", m => "Elevation " + m.Groups[1].Value + " m"),
        new Rule(@"^模拟海拔 ([\d,]+)m$", m => "Simulated elevation " + m.Groups[1].Value + " m"),
        new Rule(@"^示意地形 · 模拟海拔 ([\d,]+)m$", m => "Stylized terrain · simulated elevation " + m.Groups[1].Value + " m"),
        new Rule(@"^(.+?) · ([\d.]+)km$", m => Tr(m, 1) + " · " + m.Groups[2].Value + " km"),
        new Rule(@"^(.+?) → (.+)$", m => Tr(m, 1) + " → " + Tr(m, 2)),
        new Rule(@"^(.+?) · (.+)$", m => Tr(m, 1) + " · " + Tr(m, 2)),
    };
}

// Keeps every TMP text in sync with the selected language. Factory-created labels are bound
// immediately; direct `.text` assignments and other TMP objects are caught through TMP's own
// TEXT_CHANGED_EVENT and re-applied on the next frame.
public class AeroLocalizationRuntime : MonoBehaviour
{
    class Entry
    {
        public TMP_Text Text;
        public string Source = string.Empty;
        public string Applied;
        public bool Styled;
        public bool OrigAutoSize;
        public float OrigFontSize;
        public TextWrappingModes OrigWrap;
    }

    static readonly Dictionary<TMP_Text, Entry> entries = new Dictionary<TMP_Text, Entry>();
    static readonly HashSet<TMP_Text> excluded = new HashSet<TMP_Text>();
    static readonly List<TMP_Text> pending = new List<TMP_Text>();
    static AeroLocalizationRuntime instance;
    static bool reflowing;
    bool subscribed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        var go = new GameObject("[AeroLocalization]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<AeroLocalizationRuntime>();
    }

    void OnEnable()
    {
        if (subscribed) return;
        subscribed = true;
        TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
        AeroLoc.Changed += ApplyAll;
    }

    void OnDisable()
    {
        if (!subscribed) return;
        subscribed = false;
        TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
        AeroLoc.Changed -= ApplyAll;
    }

    public static bool IsExcluded(TMP_Text text) => text != null && excluded.Contains(text);
    public static void Exclude(TMP_Text text)
    {
        if (text == null) return;
        excluded.Add(text);
        entries.Remove(text);
        pending.Remove(text);
    }

    public static void Bind(TMP_Text text, string source)
    {
        if (text == null) return;
        Entry e;
        if (!entries.TryGetValue(text, out e))
        {
            e = NewEntry(text, source);
            entries[text] = e;
        }
        else
        {
            e.Text = text;
            e.Source = source ?? string.Empty;
            e.Applied = null;
        }
        if (AeroLoc.IsEnglish) ApplyEnglish(text, e);
    }

    void OnTextChanged(UnityEngine.Object obj)
    {
        if (reflowing) return;
        var text = obj as TMP_Text;
        if (text == null || excluded.Contains(text)) return;
        if (!pending.Contains(text)) pending.Add(text);
    }

    void LateUpdate()
    {
        if (pending.Count == 0) return;
        reflowing = true;
        try
        {
            while (pending.Count > 0)
            {
                int last = pending.Count - 1;
                var text = pending[last];
                pending.RemoveAt(last);
                Handle(text);
            }
        }
        finally { reflowing = false; }
    }

    static Entry NewEntry(TMP_Text text, string source)
    {
        var e = new Entry { Text = text, Source = source ?? string.Empty };
        e.OrigAutoSize = text.enableAutoSizing;
        e.OrigFontSize = text.fontSize;
        e.OrigWrap = text.textWrappingMode;
        return e;
    }

    static void PruneDead()
    {
        if (entries.Count > 0)
        {
            List<TMP_Text> dead = null;
            foreach (var kv in entries)
                if (kv.Key == null) (dead ?? (dead = new List<TMP_Text>())).Add(kv.Key);
            if (dead != null)
                for (int i = 0; i < dead.Count; i++) entries.Remove(dead[i]);
        }
        if (pending.Count > 0) pending.RemoveAll(t => t == null);
        if (excluded.Count > 0) excluded.RemoveWhere(t => t == null);
    }

    static void Handle(TMP_Text t)
    {
        if (t == null || excluded.Contains(t)) return;
        string cur = t.text ?? string.Empty;
        Entry e;
        if (!entries.TryGetValue(t, out e))
        {
            e = NewEntry(t, string.Empty);
            entries[t] = e;
        }
        else
        {
            e.Text = t;
        }
        if (cur.Length == 0) { e.Source = string.Empty; e.Applied = null; return; }

        bool english = AeroLoc.IsEnglish;
        if (!AeroLoc.ContainsCjk(cur))
        {
            if (english && e.Applied != null && cur == e.Applied) return;
            if (e.Source != cur) { e.Source = cur; e.Applied = null; }
            return;
        }
        if (e.Source == cur)
        {
            if (english) ApplyEnglish(t, e);
            else { RestoreStyle(t, e); e.Applied = null; }
            return;
        }
        e.Source = cur;
        e.Applied = null;
        if (english) ApplyEnglish(t, e); else RestoreStyle(t, e);
    }

    static void ApplyEnglish(TMP_Text t, Entry e)
    {
        string en = AeroLoc.Translate(e.Source);
        if (en == e.Source) { RestoreStyle(t, e); e.Applied = null; return; }
        e.Applied = en;
        if (t.text != en) t.text = en;
        ApplyEnglishStyle(t, e);
    }

    static void ApplyEnglishStyle(TMP_Text t, Entry e)
    {
        if (t.enableAutoSizing || t.rectTransform == null) return;
        float width = t.rectTransform.rect.width;
        if (width < 8f) return;
        var pref = t.GetPreferredValues(t.text, 0f, 0f);
        if (pref.x <= width + 1f) return;
        bool canWrap = t.rectTransform.rect.height >= t.fontSize * 1.9f && t.text.IndexOf(' ') >= 0;
        if (canWrap) t.textWrappingMode = TextWrappingModes.Normal;
        float baseSize = e.OrigFontSize;
        t.enableAutoSizing = true;
        t.fontSizeMin = Mathf.Max(8f, baseSize * 0.55f);
        t.fontSizeMax = baseSize;
        e.Styled = true;
    }

    static void RestoreStyle(TMP_Text t, Entry e)
    {
        if (!e.Styled) return;
        e.Styled = false;
        t.enableAutoSizing = e.OrigAutoSize;
        t.fontSize = e.OrigFontSize;
        t.textWrappingMode = e.OrigWrap;
    }

    public static void ApplyAll()
    {
        reflowing = true;
        try
        {
            PruneDead();
            var texts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include);
            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                if (t == null || excluded.Contains(t)) continue;
                string cur = t.text ?? string.Empty;
                if (cur.Length == 0) continue;
                Entry e;
                if (!entries.TryGetValue(t, out e))
                {
                    if (!AeroLoc.ContainsCjk(cur)) continue;
                    e = NewEntry(t, cur);
                    entries[t] = e;
                }
                else e.Text = t;
                bool english = AeroLoc.IsEnglish;
                if (english)
                {
                    string src = AeroLoc.ContainsCjk(cur) ? cur : (e.Source.Length > 0 ? e.Source : null);
                    if (src == null) continue;
                    e.Source = src;
                    ApplyEnglish(t, e);
                }
                else
                {
                    if (e.Source.Length > 0 && (cur == e.Applied || !AeroLoc.ContainsCjk(cur)))
                    {
                        if (t.text != e.Source) t.text = e.Source;
                        e.Applied = null;
                    }
                    else if (AeroLoc.ContainsCjk(cur))
                    {
                        e.Source = cur;
                        e.Applied = null;
                    }
                    RestoreStyle(t, e);
                }
            }
            AeroUiIcons.RelayoutAll();
        }
        finally { reflowing = false; }
    }
}
