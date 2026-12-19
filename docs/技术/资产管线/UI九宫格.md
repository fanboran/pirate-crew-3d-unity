# UI 九宫格与 Aseprite 直切件

> **这份文档解决什么问题**：UI 贴图的**像素比与换算链、九宫格切片、件从哪来、运行时怎么取、怎么判合格**。
> 设计意图与界面纪律见 [UI设计语言](../../设计/UI设计语言.md)；风格定位见 [美术 §5](../../设计/美术.md)。
>
> **一句话口径**：UI 是 **2:1 像素**——1 设计格 = 1 画布像素 = 2 屏幕像素（默认 2× 档，1080p 下画布 960×540）。
> **唯一权威** = Aseprite dark 主题（`checkers-brawl/Assets/Art/Sprites/UI/Aseprite/theme.xml` + `sheet.png`，
> CC-BY-4.0；授权与署名见 [ui-pixel-ref](../../images/ui-pixel-ref/README.md)）。控件件一律从
> `theme.xml <parts>` 原值直切；程序化生成只剩零调用方的存件，见 §六。

---

## 一、像素比与换算链

| 层 | 值 | 依据 |
| --- | --- | --- |
| 设计格（theme.xml 的数字） | 1 格 | Aseprite 主题的设计单位；`theme.xml` 根 `screenscaling="2" uiscaling="1"` |
| 贴图像素 | 1 贴图像素 = 1 设计格 | `sheet.png` 是 1x 设计格图集，直切不缩放（`BeveledPixelSpriteBuilder.BakeAsePart`） |
| 画布像素 | 1 画布像素 = 1 设计格 | ×1 终局：`AseLayout.Px()` 恒等；`UiSkin.Px.Unit = 1` |
| 屏幕像素 | 1 画布像素 = `Unit` 屏幕像素（默认 2） | 画布 `ConstantPixelSize`、`scaleFactor = PixelSkin.Unit = 2`；画布尺寸 = 屏幕 ÷ `Unit` |

**换算链**：theme 数字 →（×1）→ 贴图像素 →（×1）→ 画布像素 →（×`Unit`）→ 屏幕像素。
画布尺寸 = 屏幕尺寸 ÷ 显示倍数：1080p 下 2× → 960×540、3× → 640×360、4× → 480×270。

**档位**：显示倍数三档 {2, 3, 4}，默认 2，只由玩家在设置页选（不随屏高自动升档）——
`PixelScaleStore` 是纯键值层（存设置槽 9），`PixelScaleService` 运行期应用（遍历全部 `CanvasScaler`
写 `scaleFactor`）。`PixelSkin.Unit = 2` 只是**出厂值**（装配器写进场景画布），运行期由服务覆写；
渲染侧读 `PixelScaleState.Unit`。切 3× / 4× 前先过可读性警告，应用后 15 秒倒计时还原
（主菜单与局内暂停共用 SettingsWindowController）。像素倍率立即保存，失败时随关闭设置重试。关闭面板时音量、视频和瞄准合并写入槽 9，已有档读失败则保留原档并提示重试。
小窗口或 3× / 4× 时，AdaptiveSettingsSheet 在有限画布内安排可滚动内容，只在极小画面按整数物理像素调整窗体。底部「恢复默认 / 返回」不随内容滚动。暂停时只退出设置，不应直接解冻棋局。

**与 3D 艺术像素的关系**：任何档位下都是**同一套像素尺寸**（同读一个显示倍数）——像素化 rig 的
艺术画布 = 屏幕 ÷ `pixelScale`（`PixelartCameraRig` 对齐 `PixelScaleState.Unit`），默认档 1080p 下
与 UI 画布同为 960×540；`TopViewFraming` 的「1 画布单位 = 1 艺术像素」即此。UI 仍是
**全分辨率独立层**（不进像素化 pass，见
[渲染管线 §4](../渲染/管线/渲染管线.md)）——「同格」指**每格占同样的屏幕像素块**，
不是同一趟后处理。3D 世界标尺另有 1 m = 36 艺术像素（`PixelScaleContract.ArtPixelMeters`），
那是世界↔艺术画布的换算，不参与 UI 布局。

**装配侧像素纪律**：战斗画布开 `pixelPerfect`（UGUI 顶点吸附整屏像素），件坐标与尺寸取整；
分数像素会让九宫格色带糊宽。

## 二、tone 取色令牌（不是贴图族）

**九族 tone 贴图已退役**：面板/按钮/条槽/窗体皮的现役来源是 Aseprite 直切件（§三）。
tone 只余**取色职能**：7 个色相 × 3 档（亮/中/暗），供平涂取色——结算星、金色武器名、
窗底文字等。运行时出口是 `PixelSkin.LightOf / MidOf / DarkOf / TextColorOn`，图集字段是
`toneColors`（7×3）。

| tone | hi（亮档） | mid（中档） | dark（暗档） | 来源 |
| --- | --- | --- | --- | --- |
| `Frame` | `UI_BEVEL_HI` | `UI_PANEL` | `UI_BEVEL_LO` | Aseprite window_face 族 #41444A / #2C2C30 / #202125 |
| `Dense` | `UI_BEVEL_HI` | `UI_BTN_BODY` | `UI_BEVEL_LO` | button_normal：唇亮 / 身 / 唇暗（#41444A / #292B30 / #202125） |
| `Light` | `UI_HOVER_HI` | `UI_BEVEL_HI` | `UI_PANEL` | 悬停面族（slider_full / check_hot_face）#575B61 / #41444A / #2C2C30 |
| `Sea` | `SEA_SHALLOW` | `SEA_MID` | `SEA_DEEP` | 本仓海面语义色 |
| `Primary` | `UI_ACCENT_HI` | `UI_ACCENT_MID` | `UI_ACCENT_DEEP` | button_selected 蓝三档原值 #6E9ADB / #4069C2 / #2A4185 |
| `Danger` | `UI_DANGER_HI` | `UI_DANGER_MID` | `UI_DANGER_DEEP` | 蓝阶 R/B 换位（亮度结构不变）；原 `UI_DANGER` 槽留血条底/落水提示 |
| `Warn` | `GLOW_WARM` | `UI_WARN` | `SHADOW_WARM` | 本仓警告/冷却语义色 |

槽位 id 的唯一定义处 = `BeveledPixelSpriteBuilder.SlotsOf`；色值真源 = 调色板 JSON
（见 [调色板.md](调色板.md)）。`TextColorOn(tone)` 按中档亮度决定墨字/暖白字
（浅底给墨字，避免红底红字这类同色相低对比）。

## 三、现役管线：Aseprite dark 直切 + 九宫格切片

| 项 | 事实 |
| --- | --- |
| 直切真源 | `Assets/Art/Sprites/UI/Aseprite/theme.xml` 的 `<parts>` 表 + `sheet.png` |
| parts 两种形态 | 整图件声明 `x/y/w/h`；切片件声明 `x/y/w1..3/h1..3`，宽 = `w1+w2+w3`、高 = `h1+h2+h3` |
| 直切产物 | `Assets/Art/Sprites/UI/Aseprite/Parts/<part id>.png`，一件一 PNG |
| 九宫格切片 | = theme 声明值（`spriteBorder` 左/下/右/上）；整图件全 0 |
| 入口 | `BeveledPixelSpriteBuilder.BakeAsepriteParts()`（`BuildAll` 内自动跑） |
| 判据 | 盘上 PNG 与 `sheet.png` 源区域逐位一致 + 尺寸/切片与声明一致 + 导入五项一致（`VerifyAsepriteParts`） |

- **加件 = 改 theme.xml 后重烘焙**，无需在代码里登记白名单。
- 家族归类表 `AseFamilyOrder` 只服务陈列廊分组，不是取用门槛——取用一律 `PixelSkin.Ase("<part id>")`。
- 直切件天然 1:1，无任何倍率。

### 游戏专用双风格拼装套（`gk_*` / `tk_*`）

在保持原版 Aseprite dark 区域（`sheet.png` 左上 `304×304` 与全部原生 `<parts>`/`<colors>`）逐位不动的前提下，于 `sheet.png` 下方同源扩展两套纯几何像素斜面、零铆钉的游戏专用拼装件，并同步登记于 `theme.xml`（`<parts>` 与交互 `<styles>`）：

| 风格套 | 前缀 | 定位 | 典型结构特征 |
| --- | --- | --- | --- |
| Classic（原味） | `gk_` | 忠实延续 Aseprite dark 暖石板与软阶斜面 | 软阶斜角、双层暗槽游戏窗 + 顶冠标徽帽、L 型品质角标 |
| Tactical（战术） | `tk_` | 冷岩蓝灰 45° 锋利切角战术风 | 大 45° 斜切角、对角双杠品质槽、缺口军旗横幅、不对称文件夹阶梯窗 |

- **部件族覆盖**（每套族目以 `GameUiPart` 与 `theme.xml` 为准）：双翼小地图与下挂梯形回合牌、阵营回合横幅、主指令坞与三段 45° 阶梯无缝拼接件（`dock_open_*` + `dock_step_bridge_*` + `dock_wing_*`）、贴屏边/角坞板、上挂耳翼页签、深凹武器/物品槽与品质角标、外扩四角选择括号、肉鸽中空跨格覆盖框与端帽、八角路线节点、战利品竖卡与空投拾取飞卡、升级游戏窗与顶冠徽帽、深色战术 Tooltip 卡与四向独立可滑移尖嘴、四语义色（蓝/绿/红/金）三态行动键、数字角标胶囊、斜切分段血条与扣血残影。
- **生成器**：`tools/ui/build_game_ui_kit.py` 确定性生成并同步 `sheet.png`、`Aseprite/Parts/{gk_*,tk_*}.{png,png.meta}`、`theme.xml`、`Resources/AseWidgets/theme.xml.txt` 与 `Resources/UI/PixelSkin.asset`；支持 `--verify` 只检不写盘。
- **验收预览图**：[双风格全量实拉对照表](../../images/ui-gamekit/gamekit-catalog.png)、[原味 Classic 实机预览](../../images/ui-gamekit/preview-classic-gk.png)、[战术 Tactical 实机预览](../../images/ui-gamekit/preview-tactical-tk.png)。

**九宫格使用契约**：

1. 可见包边件的 `width/height` **不低于切片和**（按钮 = theme button 上下切片和，
   `PixelSkin.PlateMinRender`）；低于它角会切进内容区。
2. `Image.type = Sliced`、`Image.pixelsPerUnitMultiplier = 1`、件禁乘色（白色原样）——
   统一走 `AseUi.SetRawPart` 或 `UiGameKit.ApplyPart`（固定尺寸件如四向尖嘴自动走 `Simple`，周期点线走 `Tiled`）。
3. 窗体内容避开标题带（`WindowTitleBand = 15`；完整 `window_with_title` 的
   `border-top` = 17，见 `AseLayout.WindowBorderTop`）。

导入设置五值（Point / 无 mip / Uncompressed / sRGB on / alphaIsTransparency 关）+ 切片由
`PixelArtTextureRules.ApplySprite / CheckSprite` 统一强制；UI 件 `textureType = Sprite`，
不并进 `Textures/Pixel/**` 约定域（域内规则定死 Default，会静默退化成白块），
见 [像素纹理.md §3.3](像素纹理.md)。

## 四、运行时取用：`PixelSkin` 与 `UiGameKit`（装配侧唯一入口）

- **图集**：`Assets/Resources/UI/PixelSkin.asset`（`PixelSkinAsset`），烘焙末步 `GenerateAtlas`
  生成/刷新；`ApplyBake` 是唯一写口，运行时只读。缺图红灯，绝不静默白块。
- **通用出口**：`Ase(partId)`——按 theme part id 原名取（如 `"button_focused"`、`"menu"`、
  `"tooltip_arrow"`）。Editor 装配与运行时同源。
- **游戏拼装件出口**：
  - `GameUiCatalog`（`Assets/Scripts/UI/Skin/GameUiKit.cs`）：纯 C# 枚举与 id 映射表（`GameUiPart` × `GameUiStyle`、`ButtonStyleId` / `SlotButtonStyleId` / `DockTabStyleId`）。
  - `PixelSkin.Game(GameUiPart, GameUiStyle)`（及 `PixelSkin.DefaultGameStyle` 缺省重载）：类型安全取游戏直切件。
  - `GameStyleButton`（`Assets/Scripts/UI/Stick/Controls/GameStyleButton.cs`）：继承 `AseButtonBase`，按可配置 `styleId` 驱动四语义色按钮、深凹交互槽与耳翼页签的四态换图与禁用双层影子字。
  - `UiGameKit`（`Assets/Scripts/UI/Skin/UiGameKit.cs`）：高层模块化拼装工厂（双翼小地图、45° 阶梯坞、贴屏坞、武器槽+四角框+角标胶囊、中空跨格覆盖框、战利品卡/空投飞卡/游戏窗、四向尖嘴详情卡、语义彩键与分段血条）。
- **具名取用器**（固定族，id 与 theme 件一一对应）：

| 取用器 | theme 件 | 说明 |
| --- | --- | --- |
| `WindowButton(state)` | `window_button_normal / _hot / _selected` | Normal→normal、Hovered→hot、Pressed→selected |
| `WindowIconSprite(icon)` | `window_{close,help,play,stop,center}_icon` | 乘色换染（`Theme.Text` 为常态色） |
| `Check(selected)` / `Radio(selected)` | `check_normal/_selected`、`radio_normal/_selected` | 8×8 |
| `WidgetFocus` | `check_focus` | 现役焦点环（2/6/2） |
| `Sunken(focused)` | `sunken_normal / _focused` | 凹槽（输入框/列表底/血条槽） |
| `SliderEmpty/Full(focused)`、`SliderThumb` | `slider_empty/_full(+_focused)`、`mini_slider_thumb` | 充满 = 压暗语法（内芯 #41444A），不是彩色 |
| `Scrollbar(thumb)` | `scrollbar_bg / _thumb` | |
| `Tooltip`、`ArrowDown(state)` | `tooltip`、`combobox_arrow_down(+_selected/_disabled)` | 悬停不换图标（theme 只给按钮底换 hot 皮） |
| `Ase("window")` / `Ase("menu")` | 窗体/菜单底 | 现役面板/窗体皮 |

- **取色令牌**：`LightOf / MidOf / DarkOf(tone)`（图集 `toneColors`）、`Ink`、`PaperWhite`
  （= `UI_TEXT` #C0C0C0）、`TextColorOn(tone)`。
- **`Theme` 静态色表**：Aseprite dark 权威配色（`Text` #C0C0C0、`Face` #2C2C30、
  `Background` #41444A、`Disabled` #202125、`HotFace` #575B61、`Selected` #E1B85F 等）——
  **搬皮件的唯一取色源**，别再从 tone 阶梯里换算。

## 五、判据（生成器 `Verify()`，全部可复算）

| 层 | 判什么 |
| --- | --- |
| 调色板 | 缺槽预检（`UsedSlotIds`，缺槽写盘前红灯）；tone 三档明度单调、相邻档亮度比 ≤ 0.90 |
| 程序化存件 | 盘上 PNG 与生成器输出逐像素一致；尺寸/切片与目标表一致；焦点环 8 连通 1 段无端点 |
| 直切件 | 盘上 PNG 与 `sheet.png` 源区域逐位一致 + 尺寸/导入一致；扩展套九宫格拉伸带逐列/逐行单调恒定 |
| 样式与索引 | `GameUiKitTests` 验全表枚举映射、`theme.xml`↔`theme.xml.txt` 一致性及全部交互样式四态/禁用双层字解析；`ThemeColorParityTests` 锁手抄色值零漂移 |
| 图集 | `windows` = tone 数、`toneColors` = tone×3、`aseParts` 三数组与 theme 全表对齐、全槽非空 |
| 档位 | UI 画布 `scaleFactor` 与 `PixelScaleState.Unit` 同源（默认 2）；直切件零倍率 |

```bash
# 重建并自检双风格游戏拼装套（同步 sheet.png / Parts / theme.xml / theme.xml.txt / PixelSkin.asset）
python3 tools/ui/build_game_ui_kit.py
# 只校验游戏拼装套与全表一致性（不写盘）
python3 tools/ui/build_game_ui_kit.py --verify

# Unity 侧重烘焙（Aseprite 全量直切 + 程序化存件 + 判据 + 图集）
"<Unity>" -batchmode -nographics -quit -projectPath "<工程>" \
  -executeMethod CheckersBrawl.EditorTools.BeveledPixelSpriteBuilder.BuildFromCommandLine -logFile -
# 只判据（不写盘）
… -executeMethod CheckersBrawl.EditorTools.BeveledPixelSpriteBuilder.VerifyFromCommandLine
```

菜单：`CheckersBrawl/UI/重烘焙 Beveled Pixel 九宫格`；管线：`ArtGate` 第 ⑦.5 步。
判据以生成器 `Verify()` 自检为准；纹理导入契约 `PixelArtTextureImportTests` 与 `GameUiKitTests` 继续生效。

## 六、已退役（不作设计依据）

- **tone 贴图九族**（Plate / Track / Tab / Fill / Panel / Ring / Pip / Separator / Shadow）
  已整族退役：面板/窗体/血条走 Aseprite 原版件或 `gk_*`/`tk_*` 游戏拼装件。
- **两套程序化边带语法**（条槽五段 / 面板唇边）与「u = 3px 对齐 640×360 3D 块」是历史阶段；
  现役几何以 theme.xml 声明为准，§一 的 2:1 链是唯一换算口径。
- **存件·零调用方**：`PixelSkin.Focus`、`PixelSkin.Window(tone)` 只留作烘焙器存件，
  连同 `PixelSkinAsset` 的 `windows` 数组一并待清退；新代码禁用。`PressOffset` / `ShadowOffset`
  已随 ×1 终局退役（位移不在贴图里，也不在装配侧）。
- 原版 Aseprite dark 逐像素量测图与走查记录保留在 [ui-pixel-ref](../../images/ui-pixel-ref/README.md)。
  

