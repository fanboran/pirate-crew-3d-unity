# 机械视觉语言样板 · 实机像素图

> 由 `Assets/Scenes/Pixelart/PixelartMechDemo.unity` 出图：物体 `PirateCrew/PostLineToonLit`
> （4 色带 + Bayer 0.21、梯度 0.2、1px 描边），海面 `PirateCrew/CloudSea/CloudSeaClearWater`
> 开阔清澈水（波带/碎金/折射/岛影全开，海面收硬影，第一版验收口径）。
> **镜头 = 游戏战斗相机唯一档**：可见 15 m / 机位 30 m / 1 艺术像素 = 1/36 m / 俯角 30°；
> 只出一个方向：当前交付 `pl290-wide.png` 是 135°；第一版抓帧是 **45°**（见 `reference/first-version.png`）。
> 1920×1080 是播放器屏幕抓取；艺术画布 960×540（每艺术像素 2×2 屏幕像素），不另存第二套。
> **光照**：第一版 `CreateSunAndAmbient(castShadows:true)` 全套——太阳 `Euler(58,140)`、
> 白色 1.1、Hard 0.65、平坦环境光 `#333C4A`；不套战斗关的 Bloom/Neutral/天空盒。
> 单位材质/阵营色仍用游戏真实路径，不是美术试点软化色。

| 文件 | 内容 |
| --- | --- |
| `pl290-wide.png`（135°） | 游戏默认视图（可见 15 m）的 1920 屏抓，单方向 |
| `modeling/blender-iso.png` | Blender 2:1 正交预览（当前场景，40 m 宽；**建模预览，不是游戏画面**） |
| `modeling/blender-perspective.jpg` | Blender 透视预览（当前场景；**建模预览，不是游戏画面**） |

## 版本参考（第一版 / 第二版分清）

- **第一版** = 2026-11-28 **23:51:16** 的抓帧，方位 **45°**（`View(90)` 未写方位角时的默认值），
  取景 wide 28 m / mid 14 m / close 7 m。wide 由创始人留存为
  `reference/first-version.png`；同轮的 mid/close/mid-density 在 00:04:25 被第二版重拍覆盖，
  未入 git。已从会话存档恢复 23:51 代码状态并重抓，落 `reference/first-version-*.png`；
  重建 wide 与创始人留存图**同构**（主平台右上、深青水、同一套高光），只有水波相位不同。
- **第二版** = 提交 `c94b5ffe` 的抓帧（00:04），23:58 加了 **135°** 方位；它的
  mid/close/mid-density 保留在 `reference/second-version-*.png`，**不是第一版**，不要混标。

第一版当时是 **3× 艺术画布历史档**（1920 屏抓 / 640 画布），只作观感基准；当前项目固定 2× 的
交付图仍以 `pl290-wide.png`（135°，可见 15 m）为准。

两版的 4 档都来自 `PlayerArtCapture.LevelShots`：`wide` → `mid` → `close` →
`mid-density`。其中 **mid 与 mid-density 是同一机位、同一分辨率**，画面上就是建筑反光/高光
换了一套；同一机位下代码只把 `_UseDither/_DitherStrength` 的 MPB 翻到强档 1.0，Bayer 重排
色带/高光边。反光强度本身是 `_Smoothness`（第一版各槽 0.35–0.65）+ `_Metallic`，这两张之间
没有切它；不是分辨率变化，也不是相机移动。

甲板 `ME_SilverDark` / `ME_Gunmetal` 与反光开关的同机位 A/B：第一版隔离见
[deck-ab/README.md](deck-ab/README.md)；**当前 v2 地图**的 SilverDark 反光候选见
[deck-ab-current/README.md](deck-ab-current/README.md)（`pl290-wide.png` 已换成候选反光开）。
可动机械件已移到独立展示场 **Level 291**，见 [../mech-anim/README.md](../mech-anim/README.md)；
本目录的 Level 290 不再混放这些新件。

| 文件 | 内容 |
| --- | --- |
| `reference/first-version.png` | 第一版 wide（45°，用户留存，1920） |
| `reference/first-version-wide-rebuilt.png` | 23:51 状态重抓 wide（45°，3× 历史档；与上一行同构） |
| `reference/first-version-mid.png` | 第一版 mid（14 m，45°，3× 历史档） |
| `reference/first-version-close.png` | 第一版 close（7 m，45°，3× 历史档） |
| `reference/first-version-mid-density.png` | 第一版 mid-density（同 mid 机位，强 Bayer；高光读法变化） |
| `reference/second-version-mid.png` | 第二版 mid（c94b5ffe，135°） |
| `reference/second-version-close.png` | 第二版 close（c94b5ffe，135°） |
| `reference/second-version-mid-density.png` | 第二版 mid-density（同 mid 机位，强 Bayer） |

## 看什么

- **内容尺度**：主平台 **26×20 m**、下平台 **14×12 m**，间距 8 m；车间 8×5×5.6 m、
  控制塔 8.8 m、门楼净宽 3.4 m、货柜 1.8 m；坦克缩到约 **1.6 m 高 / 3.3 m 长**——
  与 2.03 m 单位同一体感、占地略大一圈（战棋比例），游戏相机下单位约 49 艺术像素。
- **甲板**：顶板 `ME_SilverDark`（受光约 `#677583`，吃硬阴影 `#414B57`；不是第三种材质），
  `ME_Gunmetal` 只做基座/侧裙；+ 2 m 拼缝 + 角铆钉 + 红白警示边；奶油 2×2 地砖沿近侧边缘铺成
  **L 形步道带**（前缘 + 左缘，不是整片奶油格栅）；平台下悬浮舱/推进器/桁架保留。
- **海面**：第一版 CloudSea 开阔水——大块波带、碎浪、金色闪点、平台投影；水面透明 0.16，
  透出 URP Unlit 深青底板 `#14525E`，不是平坦纯色。
- **视觉语言**：2:1 等距、胖平顶烤漆建筑（车间/塔/门楼/罐/筒仓/管架），无圆拱；
  坦克/APC 走《高级战争》《红警 2》的短粗 SD 载具（履带板、外露负重轮、泥挡、楔形车头、
  炮塔环/烟幕/尾篮、粗炮管 + 炮口制退器、阵营色）。
- **光照**：第一版硬阴影（Hard/0.65）+ 冷紫阴影色、暖白高光；单位用真实阵营色
  `#FF3A29 / #3366FF`。
- **像素**：1920 屏抓打开就是 960 艺术像素的 2×2 块；1px 描边/凸棱亮边/拼缝在 2× 屏上读作 2px。
- 平台前缘保留跳跃口，间距 8～13 m。

## 生成

```bash
# 场景（编辑器/无头）
"F:/Unity/2022.3.62f1/Editor/Unity.exe" -batchmode -nographics -quit \
  -projectPath pirate-crew \
  -executeMethod PirateCrew.EditorTools.PixelartMechDemoSetup.BuildAll -logFile -

# 开发包（独立演示播放器，绕开发行预检）
tools/headless/run.sh build PirateCrew.EditorTools.MechDemoCaptureBuild.Build

# 出图（绝对目录；项目固定 2×，不要再传像素档覆盖）
external/mech-demo-player/PirateCrew3D_MechDemo.exe \
  -pixelartOut "<绝对目录>" -pixelartLevel 290 \
  -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

标准件与 Blender 端说明见
[tools/blender/scene/mechdemo/README.md](../../../tools/blender/scene/mechdemo/README.md)；
参考图见 [docs/images/mech-pixel-ref/](../mech-pixel-ref/README.md)。
