# AeroPulse Quest 协作约定

1. **开工入口**：先读 [README.md](README.md) 与 [CHANGELOG.md](CHANGELOG.md) 最新一条；历史档案在 `Docs/archive/`，非追溯历史勿批量读取。
2. **机械校验**：改动后运行 `python3 Tools/05_repo_lint.py`、`python3 Tools/06_repo_lint_checks.py` 与 `python3 Tools/04_release_manifest_checks.py`（检查 `.meta` 配对、禁止提交产物/凭据、路径卫生、关键构建与检查入口、文档链接与体积上限）。涉及 Unity 运行时改动时，在 Play Mode 运行对应 `Assets/Editor/*Checks.cs`（见 [Docs/01_运行与验证.md](Docs/01_运行与验证.md)）。
3. **当前范围**：专注 Unity 功能、XR 交互、画质/性能、APK 构建与 Quest 2 实测；不主动制作或扩展路演 PPT、众筹或商业展示材料。
4. **证据与口径红线**：Editor 注入检查不等于 Quest 2 实机验收；记录用户原话、测试条件与未验证边界。模拟体征与示意路线不冒充真实传感器、GPS、地物配准或实时 Passthrough 模糊；硬件重量与光学指标仍为设计目标。
5. **交互不可回退意图**：天空层保持独立被动环境地理层（无面板按钮或停靠，HUD 开关/召回不联动它）；手势保持自由射线、释放后新捏合确认与丢失恢复后重武装（不擅自引入吸附或自动点击）。
6. **Git 与发布**：在短期分支提交并更新 `CHANGELOG.md`；通过 [Tools/01_publish_release.py](Tools/01_publish_release.py) 发布版本并保持源码 tag 与 APK SHA-256 对应；禁止强推、改写已发布历史或擅自修改仓库可见性。
7. 逐版校验后按授权推送当前分支至 GitHub，打包并覆盖安装至 Quest 2，核对版本。离线留包，APK 不入库。
