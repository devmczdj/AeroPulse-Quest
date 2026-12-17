# AeroPulse Quest

AeroPulse Ultra 课程概念的 Meta Quest 2 交互原型：左手手背轻触呼出平视运动 HUD、查看独立天空示意路线与多组件布局，并在模拟户外场景中验证 XR 手势交互。

**当前源码 `v0.25.2`（Android `versionCode 56`）**将三块远景路标改为随 HUD 透明度变化的圆角玻璃牌，移除粉色方块和立柱。[操作与构建](Docs/01_运行与验证.md) · [设计约定](DESIGN.md) · [协作规则](AGENTS.md)

![v0.25.2 默认混合布局，Unity Editor 运行画面](Docs/11_Releases/0.25.2-mixed-default.png)

## 当前核心能力

- **日常与编辑分离**：左手手背开关主 HUD（支持控制器射线/扳机兜底）；通过「设置 → 布局 → 编辑布局」显式开启右手手背工具面板、组件关闭与把手编辑，点「完成编辑」恢复日常模式。
- **独立组件与布局档案**包含心率、配速、距离、下一站、会话计时和四张演示卡。组件工具分为「基础指标 / 演示拓展」，按「环境 / 手部 / 面前」三层放置、环绕/远近与等比缩放，以及最多 12 套命名布局档案（含 Quest 系统键盘输入与预设回退）。默认添加与召回会为卡片寻找空位。旧版六面板档案会自动补齐四张隐藏卡片。
- **近远交互仲裁**：近处支持食指点按与近手抓取把手，远处保持自由射线与释放后新捏合确认。
- **独立被动天空地图**：曲面地理层无按钮与停靠把手，随观察者位移、普通转头保留方向并缓慢回归，与 HUD 开关解耦。顶部显示观察航向及示意路线的下一段距离。
- **对比度驱动玻璃透明度**：「设置 → 显示」支持自动（7×5 视线采样 + 高光加权，4%–55%）与手动（5%–60%）；静态全景近似，不读取 Passthrough 摄像头。
- **离线模拟边界**：心率、配速、距离与路线均采用固定或会话内模拟数据。远景望远镜取景于虚拟天空和场景内三块路标。

## 快速开始与校验

1. 使用 **Unity 6000.6.9f1**（含 Android Build Support）打开本工程并加载 `Assets/Scenes/SampleScene.unity`。
2. 提交或改文档前运行仓库机械校验：
   ```bash
   python3 Tools/05_repo_lint.py
   python3 Tools/06_repo_lint_checks.py
   python3 Tools/04_release_manifest_checks.py
   ```
3. 构建与 Play Mode 回归命令见 [Docs/01_运行与验证.md](Docs/01_运行与验证.md)。

## 活跃文档与归档索引

| 路径 | 用途 |
|---|---|
| [AGENTS.md](AGENTS.md) | 精简协作边界与机械校验入口 |
| [DESIGN.md](DESIGN.md) | 现行视觉/UX 原则（数值真源在 `Assets/AeroUI/`） |
| [Docs/01_运行与验证.md](Docs/01_运行与验证.md) | 环境、当前操作、CLI 构建与 Play Mode 测试入口 |
| [Docs/03_第三方许可.md](Docs/03_第三方许可.md) | 字体、JetStyle、XR Hands、Alps Field 与图标许可 |
| [CHANGELOG.md](CHANGELOG.md) | 唯一时间线变更日志 |
| [Tools/05_repo_lint.py](Tools/05_repo_lint.py) | `.meta`、禁用文件/凭据、路径卫生与文档预算检查 |
| [Docs/11_Releases](Docs/11_Releases) | 各版本发布元数据、说明与编辑器预览图 |
| [Docs/archive](Docs/archive) | 已归档历史设计稿、v0.7–v0.24.13 单版记录与旧展示材料（非现行规范） |
