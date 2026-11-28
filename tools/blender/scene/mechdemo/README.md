# tools/blender/scene/mechdemo —— 机械标准件示范

> **这份目录解决什么问题**：按「2:1 等距、现代超合金微缩沙盘」口径做一套**机械标准件**
> （平台/地砖/平顶建筑/吊机/货柜/灯/管/栏杆/栈道/天线），再拼一个可跳的示范场景，
> 用第一关云海同一条 `PostLineToonLit` 物体 shader 与 `CloudSeaWater` 海面出实机像素图。
>
> **参考图**：[`docs/images/mech-pixel-ref/`](../../../../docs/images/mech-pixel-ref/README.md)。
> 核心是《高级战争》（现代感/胖烤漆/网格可读性）与《洛克人 EXE》（赛璐璐与像素同源分色）；
> 《合金弹头》只借圆厚形体/强反光/结构线，不够偏现代；不要暗黑重工业写实。
>
> **形体纪律**：胖、圆、厚、油亮、干净；平顶 + 厚倒角 + 宽 45° 倒角；功能锚点放大；
> 禁圆拱顶；不做锈迹/泥土/写实噪点。面数、材质槽、贴图分辨率按参考图做足，不设上限。

## 复现

```bash
B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"

# 标准件目录（3×4 网格）
"$B" -b --factory-startup -P tools/blender/scene/mechdemo/mech_kit.py

# 示范场景：三块浮空平台 + 平顶建筑 + 吊机 + 天线；出 2:1 正交预览并导 FBX
"$B" -b --factory-startup -P tools/blender/scene/mechdemo/build_demo.py
```

产物：
- `pirate-crew/Assets/Art/Models/SceneKit/MechDemo.fbx`（多节点一件；海面不进 FBX）
- `external/coralbay-work/mech_demo_iso.png`（1280×720，30°/45° 正交）
- `external/coralbay-work/mech_demo_preview.jpg`（透视构图参考）

## 标准件

| 件 | 尺寸/口径 | 说明 |
| --- | --- | --- |
| `Mech_Tile` | 2 × 2 m，顶 z=0 | 厚倒角地砖；奶油面板 + 深色框 + 角铆钉 + 警示条；变体带圆形舱盖 |
| `Mech_Platform` | 8×8 / 6×6 / 4×4 m，顶 z=0 | 厚甲板 + 侧裙/防撞 + 底部梁/桁架 + 中央引擎舱/发光环 + 两侧悬浮舱 + 栏杆/爬梯 |
| `Mech_Building` | 4 × 4 × 3.4 m | 平顶胖机械工坊：奶油墙 + 红/蓝色带 + 厚倒角 + 平顶雨棚 + 门/窗/格栅/管束/屋面设备/编号 |
| `Mech_Crane` | 约 3.5 m 高 | 桁架塔 + 吊臂 + 配重 + 吊钩 + 黄色驾驶舱 + 警示条 |
| `Mech_Container` | 2 × 1 × 1.2 m | 瓦楞货柜 + 角件 + 门闩 + 警示条 |
| `Mech_Crate` | 1 × 1 × 1 m | 胖货箱 + 箍带 + 警示条 |
| `Mech_Canister` | 0.9 m 高 | 圆罐 + 三道箍 + 阀 + 警示条 |
| `Mech_Lamp` | 2.3 m 高 | 灯柱 + 悬臂 + 发光面板 + 警示条 |
| `Mech_Pipe` | 2 m 长 | 法兰管段 + 阀门 + 支架 + 警示条 |
| `Mech_Railing` | 2 m | 立柱 + 双横杆 |
| `Mech_Catwalk` | 4 × 1.2 m | 格栅栈道 + 两侧栏杆 + 底梁 |
| `Mech_Antenna` | 约 3 m 高 | 桅杆 + 雷达板 + 航标灯 + 法兰环 |

零件原点 = 底面中心；站面顶面 z=0；标准格 2 m；角色 1.85 m 作比例尺。

## 示范场景

- 主平台 8×8（顶 y=0）：平顶建筑 + 4 块地砖 + 货箱/罐/灯/管/栏杆。
- 中平台 6×6（顶 y=2.5，主右缘到中左缘 8 m）：吊机 + 两只货柜 + 灯 + 断栈道。
- 高平台 4×4（顶 y=5，中右缘到高左缘 7 m）：天线 + 货箱/罐。
- 间距在 8～13 m 判据内；平台前缘保留跳跃口，不做整圈栏杆。
- 展示海面在 y=-3；平台底面约 -1.6，读得出浮空。

## Unity 侧

- 装配器：`pirate-crew/Assets/Pixelart/Editor/PixelartMechDemoSetup.cs`
  - 菜单 `PirateCrew/Pixelart/烘焙机械标准件示范场景`
  - 无头 `-executeMethod PirateCrew.EditorTools.PixelartMechDemoSetup.BuildAll`
  - 产物场景：`Assets/Scenes/Pixelart/PixelartMechDemo.unity`；取景表 Level 90–93（宽 32 / 中 13.7 / 近 7 m，与云海 Level 1 同口径；方位 45/135/225/315°）。
- 物体材质：云海同一条 `PirateCrew/PostLineToonLit`
  - 4 色带、Bayer 0.21、1px 描边；`_UseToneColors=1` 用冷紫阴影乘色 + 暖白高光乘色；
  - 烤漆件 `Metallic 0.05 / Smoothness 0.40～0.45`；银件 `0.35～0.45 / 0.48～0.55`；
  - 逐槽参数见装配器 `Slots` 表；材质资产落 `Assets/Pixelart/Materials/MechDemo_ME_*.mat`。
- 海面：`PirateCrew/CloudSea/CloudSeaClearWater` 平坦深青档（关波带/碎金/折射/岛影，自由镜头四方位水色一致），下垫深水底板。
- 出图：开发包 + `-pixelartOut <绝对目录> -pixelartLevel 90`；机位/出图档由 `PlayerArtCapture` 统一。

## 当前状态

- Blender 标准件与示范场景：完成（2:1 正交预览已出）。
- Unity 场景：已烘焙（134 个材质槽全部 `PostLineToonLit`，Build Settings 已注册）。
- 实机像素图：已出图；`docs/images/mech-demo/pl90-*`（640×360 艺术画布 + 1920 抓屏）。
- 下一步：按实机图校 640×360 可读性（轮廓/1px 高光/落脚面/颜色），再扩标准件与关卡。
