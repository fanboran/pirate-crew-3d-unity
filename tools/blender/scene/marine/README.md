# tools/blender/scene/marine —— 残骸与码头 kit（WorldKit-Marine）

> **产出**：9 件残骸 / 功能性资产——前段船体、后段船体、断柱桥、灯塔、长栈桥、桥头、浮标环、
> 搁浅小艇、锚纪念碑。纯 Blender 无头程序化，零贴图：错缝板、撕裂板缘、焦黑区、锈蚀、缆绳盘绕、
> 破洞暗腔、焦黑框全部用几何表达。槽 / 预算 / 站面工具一律 `import style_tokens as ST`。
>
> **现状**：M4 大海域 WorldKit 资产，**保留、运行时已不消费**；资产与脚本去留待创始人裁决
> （[交接与恢复指南 §6](../../../../docs/项目/交接与恢复指南.md)）。`.standable.json` 当前只作上游清单登记，
> 没有运行期碰撞生成器。

## 用法

仓库根执行：

```bash
"F:/SteamLibrary/steamapps/common/Blender/blender.exe" -b --factory-startup \
    -P tools/blender/scene/marine/marine_kit.py
#   --only WreckBowHalf|WreckSternHalf|MastBridge|LighthouseTower|PierLong|PierHead|
#          BuoyRing|RowboatBeached|AnchorMonument|all   只重建一件（默认 all）
#   --samples N      预览图采样数（默认 96；迭代期 48 加速）
#   --no-render      只建模 + 导出 FBX/manifest，不出预览图
```

**产物**（重跑幂等覆盖）：

| 路径 | 内容 |
| --- | --- |
| `pirate-crew/Assets/Art/Models/WorldKit/Marine/<名>.fbx` | 9 件资产（单网格多 `Kit_` 槽） |
| `pirate-crew/Assets/Art/Models/WorldKit/Marine/<名>.standable.json` | 站面 manifest（Blender 本地系 Z-up、米） |
| `docs/images/worldkit-marine/<名>-front34.jpg / <名>-side.jpg` | 预览 1024² |
| `external/worldkit-marine-work/marine_kit_debug.blend` | 调参 GUI 缓存（gitignored） |

## 坐标与站面

- Blender +Z 上、1 单位 = 1 米；原点 = 足印中心、z=0 海平面。
- 站面 manifest 格式同 `style_tokens.write_standable_manifest`；每件导出前先 `check_standable_boxes`，
  窄站面（水平最小边 < 4.0 m）走 `standable_write()` 本地放宽校验并在控制台打 `RELAXED` 行。
- 6 个大件根节点放水面高度（现役 y=-0.4）落位；3 个小件放地面/滩面。
- 导入参数（`useFileUnits` / `useFileScale` / `materialImportMode`）以该套件 Unity 烘焙器为准；
  当前没有运行时消费者。
