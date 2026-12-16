# UI 维护

> 一句话现状：**未收线，暂停中**。已落地的部分都在 main；「现状」一节按代码核实过，下面的待办是停工时的清单，
> 复工时先逐条对现状再动（停工后界面侧仍有改动，重新开工时情况会有变化）。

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

### 主菜单首屏：待主程合入并验证实机

- 范围：首屏编排和静态图放在 MainMenuLanding 与 Assets/Resources/MainMenu。字标沿用本作海报字形；千嶂飞练、极夜星仪、鸣沙悬日取自正式场景实拍，是选景，不是三个可点的选关入口。沿用 Aseprite Dark 按钮皮与原有浮层，未动公用皮肤、设置逻辑、战斗 HUD 或选关。
- 发行首屏只留「开始游戏」「设置」「退出游戏」。「开始游戏」仍经选关，再选闯关或自由对战；旧单位管理不充当发行主入口。编辑器/开发包仍保留「调试场景」和旧单位管理。
- 离线对位图：[宽屏](file:///F:/VSCode/pirate-crew-3d-unity/temp/menu-key-art/temp/menu-wide-offline.png)、[窄屏](file:///F:/VSCode/pirate-crew-3d-unity/temp/menu-key-art/temp/menu-compact-offline.png)。关卡图是 Unity 真机图；整页是离线合成，不是 Unity 首屏抓图。离线运行时代码编译和现有 ScreenStackRulesTests、UiMotionRulesTests 回归通过；未开 Unity，不把它们算作首屏接线或画面验收。
- 合入后的原生只查这一屏：打开主菜单，分别看正常宽屏和窄窗、默认与 3×/4× 像素比例；检查字标/中文按钮/关卡图无错位、裁切遮挡，开始游戏进入选关，设置和退出确认压在图板上且可关闭。用 Tab/Shift+Tab 走一遍；编辑器或开发包再确认调试场景清单可开关，发行包确认没有调试或旧单位入口。已有主链路 PlayMode 可检查场景流转，画面和点击仍看真实首屏。验收后移除此待收口段。

### 停工时的待办（未复核）

- 实机走查：选关列表超过一屏时可滚动；主菜单设置、退出确认、选关结算三处 Esc 关闭并落盘。
- 屏幕宿主：按名字注册控件，取代各屏近 30 字段的 refs 结构（先主菜单试点）。
- 图标管线：等绘图 AI 的样图；负责去背、调色板量化、12–16 px 下采样、对齐、注册表、预览工具。无图源前不开工。
- 审计余项（历史审计见 Git）：武器格图标、
  调试独立 Canvas / 列表行复用；选关星级受战役结算冻结阻塞。各项现状以
  [全游戏系统性审计-2026-12-04.md](../审计/全游戏系统性审计-2026-12-04.md) §6.2 的逐条复核为准。

### 恢复顺序

1. 读本档 + [架构总览.md](../../技术/架构/架构总览.md) §8.1。
2. 把上面的待办逐条对一遍代码，划掉已经做了的，再定这一轮做什么。
