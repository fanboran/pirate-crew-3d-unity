# tools/blender/scene/props —— WorldKit 道具套件

> **产出**：18 件道具——棕榈三态、岩石四态、漂木、木桶、板条箱堆、篝火、炮位、断柱、石拱、
> 舵轮立柱、宝藏堆、草丛、蕨丛。纯 bpy/bmesh 图元 + 纯色材质、零贴图，细节全靠几何
> （木板错缝、桶箍、树干分节棱化、叶簇分层、篝火石圈、断裂斜口），全部 shade_flat。
> 槽值与面数预算唯一来源 `tools/blender/scene/style_tokens.py`。
>
> **现状**：M4 大海域 WorldKit 资产，**保留、运行时已不消费**；资产与脚本去留待创始人裁决
> （[交接与恢复指南 §6](../../../../docs/项目/交接与恢复指南.md)）。道具无站面 manifest、无碰撞。

## 用法

仓库根执行（全量约 10 分钟，GPU 不可用自动回退 CPU）：

```bash
"F:/SteamLibrary/steamapps/common/Blender/blender.exe" -b --factory-startup \
    -P tools/blender/scene/props/props_kit.py
#   --only PalmTall,RockS     只重建指定件（逗号分隔，大小写不敏感；'all' 全量）
#   --samples N               预览图采样数（默认 64；CPU 回退时自动减半）
#   --no-render               只建模 + 导出 FBX，不出预览图
```

**产物**（重跑幂等覆盖）：

| 路径 | 内容 |
| --- | --- |
| `pirate-crew/Assets/Art/Models/WorldKit/Props/<名>.fbx` | 18 件道具（单网格多 `Kit_` 槽） |
| `docs/images/worldkit-props/<名>-front34.jpg / <名>-side.jpg` | 预览 1024² |
| `external/worldkit-props-work/props_debug.blend` | 调参 GUI 缓存（gitignored） |

## 坐标与材质

- Blender +Z 上、1 单位 = 1 米；每件原点 = 落地接触面中心、底面 z=0，X/Y 居中。
- 材质槽只用 `style_tokens.SLOTS` 已登记槽，每件 ≤8；预算 prop ≤3000 tri / prop_small ≤600 tri。
- 叶片 / 草 / 蕨 / 棕榈叶 / 枯叶柄 / 苔片是单层开放面片，
  Unity 侧对应槽材质需 `Render Face = Both`（同 `Kit_Sail` 惯例）。
- 导入参数以该套件 Unity 烘焙器为准；当前没有运行时消费者。
