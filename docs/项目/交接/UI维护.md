# UI 维护

> 正在主程线整合 Windows Demo。旧 UI 维护分支已收口；下列旧待办须回看现状，不直接照单恢复已撤销的实现。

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

### 主菜单首屏与 HUD：已入主线，发行构建另验

- 范围：首屏编排和静态图放在 MainMenuLanding 与 Assets/Resources/MainMenu。字标沿用本作海报字形；千嶂飞练、极夜星仪、鸣沙悬日取自正式场景实拍，是选景，不是三个可点的选关入口。沿用 Aseprite Dark 按钮皮与原有浮层，未动公用皮肤、设置逻辑、战斗 HUD 或选关。
- 发行首屏只留「开始游戏」「设置」「退出游戏」。「开始游戏」仍经选关，再选闯关或自由对战；旧单位管理不充当发行主入口。编辑器/开发包仍保留「调试场景」和旧单位管理。
- Unity 取证：F:\VSCode\pirate-crew-3d-unity\temp\scene-review\demo-ui-r5\01-menu.png、02-hall.png，来自 PlayMode 真主菜单→选关。整页离线合成只用于草排，不能代替实机。发行包的设置、退出、键盘、窄窗与焦点回归须另验。
- 棋局：双方血线、小地图和回合共用上栏。棋子肖像用本作球头圆柱身；跳跃与结束回合是权限按钮，不显示数量。受击数字跟随活棋，出局留在接触点；数字临近地图窗会侧让。先看真实低分辨率窗口，再切 720p、1080p 重复选棋、受击，避免相机倍率上限随视口尺寸改变导致的错误截断。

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
