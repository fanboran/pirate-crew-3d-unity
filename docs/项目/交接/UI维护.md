# UI 维护

> 一句话现状：**未收线，暂停中**。已落地的部分都在 main；「现状」一节按代码核实过，下面的待办是停工时的清单，
> 复工时先逐条对现状再动（停工后界面侧仍有改动，如菜单文案改名，重新开工时情况会有变化）。

## 详情

### 现状（按代码）

- 分支 `feat/ui-maintain` 已并入 main（merge `3f71610c`）并删除，没有独立工作台；复工时新开 worktree。
- **控件库**在 `checkers-brawl/Assets/Scripts/UI/Controls/`（命名空间 `CheckersBrawl.UI.Controls`）：Aseprite 风格的通用件
  （窗体、条目、列表、滚动条、组合框、勾选框、悬停提示）、文本出口 `AseText`、浮层登记 `AsePopupScope`、
  列表滚动 `UiScrollList`、世界锚点 `WorldUiAnchor`。调试窗体壳在 `UI/DebugUi/`（`CheckersBrawl.UI.DebugUi`）。
- **并入时落地**：菜单浮层栈 `UiModalStack`（Esc 关闭栈顶）与焦点账本；键盘焦点 `UiKeyboardFocus`
  （只挂在菜单画布，Tab / Shift+Tab 循环）；设置页像素比例档（现行档位规则以 `PixelScaleStore` 为准）；
  提示字对比度（`UiSkin.HintText`）；队伍色盲冗余的形状图标（`TeamMarkIcon`）；分辨率切换倒计时确认。
- UI 目录里还有本档之前没记的件：摇杆（`UI/Stick/`）、`UiScreenBuilder`、`UiRowFocus`、`UiMotion`、`UiTextRules`、
  `UiStrings` 等，以 [架构总览.md](../../技术/架构/架构总览.md) §8.1 和代码为准。
- 唯一权威仍是 Aseprite 参考库：`checkers-brawl/Assets/Art/Sprites/UI/Aseprite/theme.xml` + `sheet.png`。

### 停工时的待办（未复核）

- 重烘三屏 Prefab（`SceneSetup.BuildAll` 主菜单、`ManagementSceneSetup.BuildAll` 单位管理与选关）：
  生成器改了必须重装配，否则场景里还是旧 UI。
- 实机走查：选关列表超过一屏时可滚动；主菜单设置、退出确认、选关结算三处 Esc 关闭并落盘。
- 世界空间 UI：头顶面板本体与接线（两个占位图标钮：跳跃、结束本回合；选中变化时 SetTarget；Battle 重烘）。
  镜头策略见 [选中面板与镜头策略.md](../待办/选中面板与镜头策略.md)。
- 屏幕宿主：按名字注册控件，取代各屏近 30 字段的 refs 结构（先主菜单试点）。
- 图标管线：等绘图 AI 的样图；负责去背、调色板量化、12–16 px 下采样、对齐、注册表、预览工具。无图源前不开工。
- 审计余项（原审计已归档：[UI系统性审计-2026-11-22.md](../审计/归档/UI系统性审计-2026-11-22.md)）：场上单位的色盲形状标记、
  武器格图标、raycastTarget / 调试独立 Canvas / 列表行复用；选关星级受战役结算冻结阻塞。各项现状以
  [全游戏系统性审计-2026-12-04.md](../审计/全游戏系统性审计-2026-12-04.md) §6.2 的逐条复核为准（raycastTarget 一项已收敛）。

### 恢复顺序

1. 读本档 + [架构总览.md](../../技术/架构/架构总览.md) §8.1。
2. 把上面的待办逐条对一遍代码，划掉已经做了的，再定这一轮做什么。
