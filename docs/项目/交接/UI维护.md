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

### 主菜单与 HUD：开发分支与首次 Win64 的差异

- `b13c4bdf` 首次试玩包曾重新加载旧海报字标与演示板；后续版本不再用。主菜单采用 `MainMenuLanding` 的正式水墨场景 + Aseprite 小窗，保留原选关入口。编辑器/开发版比发行版多「调试场景」「单位管理」，不能拿开发截图断言发布版显示它们。
- 上栏每席仍有选中、血量和王冠，槽内留空，不能再填手画头像。左下按可用道具格收宽，点击与悬停读同一套库存，跳跃和结束回合只表示操作权限；右下按钮保持方形。按钮文字须能在真实窄屏画布渲染。连续金币的份和枚不能混读。
- 设置由 `SettingsWindowController` 共用主菜单和战斗入口，`AdaptiveSettingsSheet` 按整数物理像素重新布置受限画幅。战斗 P 暂停后打开，Esc 一次只退一层；当前瞄准可用 Q 原地切换，进入局内设置可更改默认模式。冒险放弃是单独确认，不等于暂停或返回设置。
- 恢复 UI 相关工作前先看 [首次试玩问题与复验](../审计/Win64%20首次试玩问题与复验-2026-12-17.md)；实机复验优先 `PauseSettingsPlayTests`、`WeaponRackLiveTests`、`BattleImpactReadoutTests`，不要恢复 R5 的假头像与旧演示板。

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
