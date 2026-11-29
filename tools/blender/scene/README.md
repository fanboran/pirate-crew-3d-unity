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
| `chemplant/kit_common.py` | 化工厂套件留下的公共几何 + 材质库（Mesher 图元） | 被 `cloudsea/` 直接 import（`cloudsea_common.py`、`mod_clouds.py` 把它加进 `sys.path`）；化工厂套件本身已随关卡下架，本文件是共享库、保留 |
| `build_scene_kit.py` | 早期样板套件：`SceneKit/Flagship.fbx`（战垒）与 `Dock.fbx`（木栈桥） | **保留、现役关卡不消费**；仅编辑器样板场 `SceneKitPilot.unity`（不在发行/开发场景集）引用 |
| `style_tokens.py` | 槽位色表 `SLOTS`、导出参数、站面 manifest 校验、预算守卫 | 被上述各 kit 脚本 import，单一风格源 |

## 复现

仓库根执行，Blender 路径 `F:/SteamLibrary/steamapps/common/Blender/blender.exe`：

```bash
B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"

# 第 1 关套件（总装一个 FBX + 三视图预览）
"$B" -b --factory-startup -P tools/blender/scene/cloudsea/assemble_cloudsea.py

# 早期样板套件（--only flagship|dock）
"$B" -b --factory-startup -P tools/blender/scene/build_scene_kit.py
```

各子目录 README 给出自己的参数与产物；`cloudsea/` 没有 README，参数与契约在脚本头注释
（`cloudsea_common.py` 的 `PLATFORMS` 是布局唯一真源）。

## 坐标与导入

**两套相反的轴向约定并存，不跨套件抄坐标表**：

- `cloudsea/` 导出带 `bake_space_transform=True`，实测 Blender (x, y) → Unity (x, **+y**)；
- 早期套件（`build_scene_kit.py`）是 Unity z = **−** Blender y。

导入参数由该套件的 Unity 烘焙器写（如 `CloudSeaAssetBaker`），
不要按本文或别的套件手设。新套件第一次导出后，先放一个不对称标记物、用
`blender -b --factory-startup -P tools/blender/scene/cloudsea/preview_gameview.py` 核对朝向，再铺量。

1 单位 = 1 米，FBX 1:1 不缩放；导出统一走 `style_tokens.export_fbx`
（`FBX_SCALE_NONE`、`axis_forward='-Z'`、`axis_up='Y'`）。
