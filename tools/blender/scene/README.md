# tools/blender/scene —— 场景资产无头建模管线

> **这份目录是什么**：场景/环境件的 Blender 无头建模脚本。每个子目录产出一套件的 FBX（入
> `checkers-brawl/Assets/Art/Models/SceneKit/`），由 Unity 侧套件烘焙器换装、
> 装配链第 ② 步写套件与清单（口径见 [关卡制作.md §1.2](../../../docs/项目/关卡制作.md)
> 与 [关卡数据资产.md §2.1](../../../docs/技术/架构/关卡数据资产.md)）。
> 场景套件的色值与预算真源为 `style_tokens.py` 的 `SLOTS`；独立玩法道具的色槽见下。

## 子目录与现状

| 目录 / 脚本 | 产出 | 谁在用 |
| --- | --- | --- |
| `cloudsea/` | 第 1 关「云端漫步」套件：`SceneKit/CloudWalk.fbx`（7 座云台 + 浅海 + 远景云 + 生物） | 现役；`CloudSeaAssetBaker` 烘成 `cloud_walk` 套件（件 id 1） |
| `crystal/` | 宝石件三套：`gem_map.py` → `GemMap.fbx`（巨宝石金币岛）；`gem_slab.py` → `GemSlab*.fbx`（宝石平台）；`assemble_crystal.py` → `CrystalIsland.fbx`（晶体岛原型）。`ref/` 是参考金锭网格与许可（MIT），供 `crystal_kit.py` 读取 | `GemMap.fbx` 经 `GemMapAssetBaker` 烘成 `gem_map` 套件；`GemSlab*.fbx` 经 `GemSlabAssetBaker`、`CrystalIsland.fbx` 经 `CrystalIslandAssetBaker` 烘成 prefab——前者供像素试点场、展示场内容与海报摄影场景（`PosterStudioSetup`）取用，后者只被海报摄影场景取用 |
| `mechdemo/` | 机械标准件两套：`build_demo.py` → `MechDemo.fbx`；`build_anim.py` → `MechAnim.fbx`（并重写 `MechDemoRig.cs` 与姿态快照）。附自动审计 `scene_qa.py` 与连拍出图脚本，口径见其 README | 现役；`ShowcasePlayableLevelKits` 登记为 `mech_demo` / `mech_anim` 套件 |
| `props/build_props.py` | 原有弹体模型 `Prop_StandardBomb.fbx` / `Prop_BigCoin.fbx` | 正式战斗通过 `ProjectilePrefabBuilder` 使用既有预制体 |
| `props/build_gameplay_props.py` | `Art/Models/GameplayProps/`：武器、投掷物、余量补给、空投探索、构筑物件 | 独立图鉴 `GameplayPropGallery`；不会改变战斗发放 |
| `props/build_live_supply_capsules.py` | 墨釉梭、三瓣导流舱、铜缘雪壳 | 正式密封补给外观，只生成独立模型、预制与资源引用；旧器件和图鉴保留 |
| `kit_common.py` | 套件脚本公共库：Mesher 图元、材质、相机、预览 | 被 `cloudsea/`、`crystal/`、`props/` 的脚本直接 import；`mechdemo/` 自带同名库（曲面版，基类取自 `chemplant/kit_common.py`） |
| `build_scene_kit.py` | 早期样板套件：`SceneKit/Flagship.fbx`（战垒）与 `Dock.fbx`（木栈桥） | **保留、现役关卡不消费**；海报摄影场景（`PosterStudioSetup`）取用 |
| `style_tokens.py` | 槽位色表 `SLOTS`、导出参数、站面 manifest 校验、预算守卫 | 被上述各 kit 脚本 import，单一风格源 |
| `chemplant/` | 「废弃化工厂」公共几何库（只剩 `kit_common.py`） | 对应关卡已下架，留档；但 `Mesher` 基类仍被 `mechdemo/` 的同名库 import，不能删 |

## 复现

仓库根执行，Blender 路径 `F:/SteamLibrary/steamapps/common/Blender/blender.exe`：

```bash
B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"

# 第 1 关套件（总装一个 FBX + 三视图预览）
"$B" -b --factory-startup -P tools/blender/scene/cloudsea/assemble_cloudsea.py

# 早期样板套件（--only flagship|dock）
"$B" -b --factory-startup -P tools/blender/scene/build_scene_kit.py
```

有 README 的子目录（`mechdemo/`）给出自己的参数与产物；其余（`cloudsea/`、`crystal/`、
`props/`）的参数与契约在脚本头注释（`cloudsea_common.py` 的 `PLATFORMS` 是布局唯一真源）。

## 玩法道具

`props/build_gameplay_props.py` 汇总各器件族的造型源。每件用实际曲面、接缝和轮廓表现用途；像素化由 Unity 的 PostLine 完成，不靠大三角分面代替曲面或贴图掩盖折线。需要硬止面的机械壳、岩石断面和宝石分面仍按材料结构判断。

```bash
"$B" -b --factory-startup --python-exit-code 2 -P tools/blender/scene/props/build_gameplay_props.py
```

- Blender 的 `GP_` 材质槽和 `prop-index.json` 记录归属、枢轴及同名颜色。`key` 是策划资源对应关系，不自动注册玩法；地面件枢轴在底沿，投掷件枢轴在包围盒中心。每个 FBX、材质和预制体均可单独使用。
- Unity 菜单「CheckersBrawl → 道具图鉴 → 重建材质、预制体和图鉴」生成 `Art/Materials/GameplayProps/` 与 `Prefabs/CheckersBrawl/GameplayProps/` 中的 PostLine 资产及 `Scenes/Lab/GameplayPropGallery.unity`。关卡注册、原有弹体、骰子、武器清单和战后菜单均不因这个装配器改变。
- 开新批先从战斗入口盘点已接通的模型。炸弹、金币、骰子等已有件只要实战读形达标就复用；缺项或同机位暴露问题才补做。已接入件换造型时保留玩法键、枢轴和单位，在 Unity 实际落地或挂载位置复核，不能拿图鉴摆正来代替。
- 无头图鉴用带图形的 Unity 调 `CheckersBrawl.EditorTools.GameplayPropGallery.BuildAndCapture`；`PC3D_PROPS_OUT` 可指定本地出图目录。全图、按组原战斗像素密度图、近景是同一批预制体。先用同一战斗像素密度核轮廓和待领／触发能否分辨，再放大检查表面和接缝；两种问题不要用同一个旋钮解决。批量切换离屏尺寸时先以该目标同步相机画布，近景正确不等于更大视口的全图有效。
- 空投落地触达后直接入库武器，不开选项或显示可捡实体。云端、熔炉、水墨和砂地用墨釉梭，数据和机械用三瓣导流舱，雪原用铜缘长壳。三者靠完整明暗面、实闭缝、揭壳轮廓认出，不靠符号或展示奖励。保留实际落点信号，开壳不拓展既有闭合碰撞边界；空腔向上解封后退场。工作网格由 `props/build_live_supply_capsules.py` 导出，运行时以 `Resources/GameplayProps/SupplyBeaconViewArt.asset` 引纯网格预制。战斗调用 `SupplyBeaconView.Spawn(floor, levelNumber)`、接触时调 `Reveal()`，动箱由物理底心驱动，作废用 `Dismiss()`；战斗自己持有碰撞和奖励。真实物品按原顺序在领取者头顶逐个亮，重复也单独显示，不阻塞入库。 读牌位置按棋体与头部血条／顶冠的合并投影留空，牌面上抬扫过区也不得占用它；窄画布折到头侧，仍放不下才落到己方棋列下。单行名字和序号的像素盒不得小于原生字体行高，浅图像井单独保障真实库存图标的反差。
- 要编辑原造型，可重建本机临时区的 `gameplay-props-source.blend`；版本化来源是无头脚本与 FBX。Blender `preview_gameplay_props.py` 可做模型巡检，但不替代 Unity 的同机位像素验收。

## 坐标与导入

**两套相反的轴向约定并存，不跨套件抄坐标表**：

- `cloudsea/` 导出带 `bake_space_transform=True`，实测 Blender (x, y) → Unity (x, **+y**)；
- 早期套件（`build_scene_kit.py`）是 Unity z = **−** Blender y。

导入参数由该套件的 Unity 烘焙器写（如 `CloudSeaAssetBaker`），
不要按本文或别的套件手设。新套件第一次导出后，先放一个不对称标记物、用
`blender -b --factory-startup -P tools/blender/scene/cloudsea/preview_gameview.py` 核对朝向，再铺量。

1 单位 = 1 米，FBX 1:1 不缩放；导出统一走 `style_tokens.export_fbx`
（`FBX_SCALE_NONE`、`axis_forward='-Z'`、`axis_up='Y'`）。
