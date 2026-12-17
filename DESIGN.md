---
name: AeroPulse AeroUI
version: v0.25.1
source_of_truth:
  tokens: Assets/AeroUI/AeroUiTokens.cs
  hud_view: Assets/AeroUI/AeroHudView.cs
  settings_view: Assets/AeroUI/AeroHudSettingsView.cs
  opacity_controller: Assets/AeroUI/AeroGlassOpacityController.cs
  glass_shader: Assets/Resources/JetStyle/AeroGlass.shader
---

# AeroPulse AeroUI 设计约定

数值 token、面板尺寸、字号与组件几何布局以代码为唯一真源（见上方 `source_of_truth`），本文仅保留无法由代码自动表达的设计原则与视觉边界。v0.7–v0.17 历史演进归档见 [DESIGN_v0.7-v0.17_history.md](Docs/archive/DESIGN_v0.7-v0.17_history.md)。

## 视觉与信息层级

- **运动仪表而非看板**：主视图聚焦心率核心读数与精简次级指标；禁用卡片套卡片、品牌眉标、装饰性图表、紫色渐变与红色告警配色。
- **图文结合**：高频操作优先图标，设置与动作保留简洁中文短标签；不得退回纯无字图标猜测。
- **状态始终可辨**：`SIMULATED DATA` 与示意路线标记常显，不可隐藏或淡化，不以颜色作为唯一状态编码。

## 设置与交互原则

- **左侧导航 + 右侧控件**：设置页左侧固定「显示 / 交互 / 布局」三类导航，右侧承载显式选项与操作，不把分类导航与具体参数混为一排。
- **连续量用滑块**：距离、手背高度与手动玻璃透明度使用连续滑块并实时显示数值，松手提交；丢失追踪、失焦或切页时取消未提交状态。
- **近处与远处分离**：近处优先食指正面穿越点按/近手抓取把手，远处保持自由射线与释放后新捏合确认。
- **独立天空层**：天空保持无按钮、无窗口停靠的被动曲面地理层，随观察者平移、普通转头保留方向感，与 HUD 开关/召回解耦。顶部航向与下一站距离为只读信息。

## 独立演示卡

- **远景望远镜**默认放在上方偏右，常显停步提示。按取景框的投影宽度校准倍率，4× 视场更窄，需将头部朝向目标。实时取景收到新帧后允许定格。定格显示琥珀边框及时间戳，持续大幅转头后恢复实时。
- **海拔与纠偏**沿用现有墨白、灰绿、薄荷与琥珀 token。海拔标记跟随共享示意路线，纠偏卡常显「模拟数据」。
- **镜腿手势**以左手手背快捷按钮及独立卡片演示。三档亮度作用于玻璃底板，复位只调整当前主卡位置及预设。

## 透明度与技术边界

- **可读性优先于透明**：文字颜色不随玻璃 alpha 淡化；自动模式下按前景白字对 `AeroGlassPanorama` 视线区域（7×5 采样含高光权重）的 WCAG 对比度在 4%–55% 调节透明度，手动模式支持 5%–60%。
- **静态近似边界**：当前玻璃采用静态全景 cubemap 采样近似，**不是**实时相机或 Quest Passthrough 毛玻璃；真机可读性、双眼一致性与舒适度须由 Quest 2 实戴验证。
