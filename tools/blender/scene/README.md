# tools/blender/scene —— 场景资产无头建模管线

> **这份目录是什么**：场景/环境件的 Blender 无头建模脚本。每个子目录产出一套件的 FBX（入
> `pirate-crew/Assets/Art/Models/SceneKit/`），由 Unity 侧套件烘焙器换装、
> 装配链第 ② 步写套件与清单（口径见 [关卡制作.md §1.2](../../../docs/项目/关卡制作.md)
> 与 [关卡数据资产.md §2.1](../../../docs/技术/架构/关卡数据资产.md)）。
> 零外部素材：全部 Blender 图元 + 纯色材质，色值/预算真源是 `style_tokens.py` 的 `SLOTS`。

## 子目录与现状

| 目录 / 脚本 | 产出 | 谁在用 |
| --- | --- | --- |
| `cloudsea/` | 第 1 关「云端漫步」套件：`SceneKit/CloudWalk.fbx`（7 座云台 + 浅海 + 远景云 + 生物） | 现役；`CloudSeaAssetBaker` 烘成 `cloud_walk` 套件（件 id 1） |
| `crystal/` | 宝石件三套：`gem_map.py` → `GemMap.fbx`（巨宝石金币岛）；`gem_slab.py` → `GemSlab*.fbx`（宝石平台）；`assemble_crystal.py` → `CrystalIsland.fbx`（晶体岛原型）。`ref/` 是参考金锭网格与许可（MIT），供 `crystal_kit.py` 读取 | `GemMap.fbx` 经 `GemMapAssetBaker` 烘成 `gem_map` 套件；`GemSlab*.fbx` 经 `GemSlabAssetBaker`、`CrystalIsland.fbx` 经 `CrystalIslandAssetBaker` 烘成 prefab——前者供像素试点场、展示场内容与海报摄影场景（`PosterStudioSetup`）取用，后者只被海报摄影场景取用 |
| `mechdemo/` | 机械标准件两套：`build_demo.py` → `MechDemo.fbx`；`build_anim.py` → `MechAnim.fbx`（并重写 `MechDemoRig.cs` 与姿态快照）。附自动审计 `scene_qa.py` 与连拍出图脚本，口径见其 README | 现役；`ShowcasePlayableLevelKits` 登记为 `mech_demo` / `mech_anim` 套件 |
| `props/` | 弹体模型 `Prop_StandardBomb.fbx` / `Prop_BigCoin.fbx` | `Editor/Projectiles/ProjectilePrefabBuilder` 的弹体预制体 |
| `kit_common.py` | 套件脚本公共库：Mesher 图元、材质、相机、预览 | 被 `cloudsea/`、`crystal/`、`props/` 的脚本直接 import；`mechdemo/`、`coralbay/` 自带同名库（曲面版，基类取自 `chemplant/kit_common.py`） |
| `build_scene_kit.py` | 早期样板套件：`SceneKit/Flagship.fbx`（战垒）与 `Dock.fbx`（木栈桥） | **保留、现役关卡不消费**；海报摄影场景（`PosterStudioSetup`）取用 |
| `style_tokens.py` | 槽位色表 `SLOTS`、导出参数、站面 manifest 校验、预算守卫 | 被上述各 kit 脚本 import，单一风格源 |
| `chemplant/` | 「废弃化工厂」公共几何库（只剩 `kit_common.py`） | 对应关卡已下架，留档；但 `Mesher` 基类仍被 `mechdemo/` 与 `coralbay/` 的同名库 import，不能删 |
| `coralbay/` | 「珊瑚湾·渔火集」全套建模脚本（`CoralBay.fbx` 未入库，口径见其 README） | 未进过正式关，留档 |

## 复现

仓库根执行，Blender 路径 `F:/SteamLibrary/steamapps/common/Blender/blender.exe`：

```bash
B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"

# 第 1 关套件（总装一个 FBX + 三视图预览）
"$B" -b --factory-startup -P tools/blender/scene/cloudsea/assemble_cloudsea.py

# 早期样板套件（--only flagship|dock）
"$B" -b --factory-startup -P tools/blender/scene/build_scene_kit.py
```

有 README 的子目录（`mechdemo/`、`coralbay/`）给出自己的参数与产物；其余（`cloudsea/`、`crystal/`、
`props/`）的参数与契约在脚本头注释（`cloudsea_common.py` 的 `PLATFORMS` 是布局唯一真源）。

## 坐标与导入

**两套相反的轴向约定并存，不跨套件抄坐标表**：

- `cloudsea/` 导出带 `bake_space_transform=True`，实测 Blender (x, y) → Unity (x, **+y**)；
- 早期套件（`build_scene_kit.py`）是 Unity z = **−** Blender y。

导入参数由该套件的 Unity 烘焙器写（如 `CloudSeaAssetBaker`），
不要按本文或别的套件手设。新套件第一次导出后，先放一个不对称标记物、用
`blender -b --factory-startup -P tools/blender/scene/cloudsea/preview_gameview.py` 核对朝向，再铺量。

1 单位 = 1 米，FBX 1:1 不缩放；导出统一走 `style_tokens.export_fbx`
（`FBX_SCALE_NONE`、`axis_forward='-Z'`、`axis_up='Y'`）。
