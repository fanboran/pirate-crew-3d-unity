# 机械标准件示范 · 实机像素图

> 由 `Assets/Scenes/Pixelart/PixelartMechDemo.unity` 出图：云海同一条 `PirateCrew/PostLineToonLit`
> 4 色带 + 0.21 Bayer + 1px 描边；海面 `PirateCrew/CloudSea/CloudSeaClearWater`。
> 出图链 `PlayerArtCapture -pixelartOut <目录> -pixelartLevel 90 -pixelartPixelScale 3`；
> 取景 28/14/7 m、方位 135°（建筑门/窗/雨棚正对镜头）。
> 640×360 是艺术画布（3× 放大前），1920×1080 是播放器屏幕抓取。

| 文件 | 内容 |
| --- | --- |
| `pl90-wide.png` / `_640.png` | 三平台全景（可见 28 m） |
| `pl90-mid.png` / `_640.png` | 主/中平台近景（可见 14 m） |
| `pl90-close.png` / `_640.png` | 场景中心特写（可见 7 m） |
| `pl90-mid-density.png` / `_640.png` | 强抖动对照档（验收抖动/色带边界） |
| `blender-iso.png` | Blender 2:1 正交预览（30°/45°，仅形体/摆位，无 Unity shader） |
| `blender-kit.jpg` | 标准件目录预览（Blender 平色，仅形体） |

## 看什么

- 2:1 等距阶梯线；平台前缘保留跳跃口，间距 8～13 m。
- 胖平顶建筑（蓝烤漆主体 + 红女儿墙 + 黄门/屋箱 + 平顶雨棚），无圆拱。
- 吊机/货柜/地砖/栏杆/天线/灯/管等标准件的 1px 凸棱亮边与深色拼缝。
- 海面：`CloudSeaClearWater` 的岛影硬边、亮带与碎金；不是水洼/玻璃那支点阵 shader。
- 阴影偏冷紫，高光偏暖白；无锈迹/泥土/写实噪点。

## 生成

```bash
# 场景（编辑器/无头）
"F:/Unity/2022.3.62f1/Editor/Unity.exe" -batchmode -nographics -quit \
  -projectPath pirate-crew \
  -executeMethod PirateCrew.EditorTools.PixelartMechDemoSetup.BuildAll -logFile -

# 开发包（独立演示播放器，绕开发行预检）
tools/headless/run.sh build PirateCrew.EditorTools.MechDemoCaptureBuild.Build

# 出图（绝对目录）
external/mech-demo-player/PirateCrew3D_MechDemo.exe \
  -pixelartOut "<绝对目录>" -pixelartLevel 90 -pixelartPixelScale 3 \
  -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

标准件与 Blender 端说明见
[tools/blender/scene/mechdemo/README.md](../../../tools/blender/scene/mechdemo/README.md)；
参考图见 [docs/images/mech-pixel-ref/](../mech-pixel-ref/README.md)。
