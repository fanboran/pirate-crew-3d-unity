# tools/blender/scene/archipelago —— 大号地形件 kit（WorldKit-Archipelago）

> **产出**：环礁弧 / 泻湖心岛 / 梯田岛 / 海蚀柱 / 沙洲 / 礁阶 / 红树墩 / 火山缘环 / 龟甲岛 / 沉没广场
> 共 12 件大号地形，纯 bpy 程序化建模、零贴图、shade_flat，几何承担全部细节（侧壁地层带、顶面三档明度拼板、
> 水线湿沙带、贝壳 / 草裙 / 漂木等散布）。色值、面数预算、导出与站面校验一律来自
> `tools/blender/scene/style_tokens.py`（`SLOTS` / `POLY_BUDGETS` / `check_standable_boxes`）。
>
> **现状**：M4 大海域 WorldKit 资产，**保留、运行时已不消费**（WorldKit 线退役；资产与脚本去留待创始人裁决，
> 见 [交接与恢复指南 §6](../../../../docs/项目/交接与恢复指南.md)）。产出的 `<名>.standable.json`
> 当前只作上游清单登记，没有运行期碰撞生成器。

## 用法

仓库根执行（全量约 8 分钟，OPTIX 不可用时自动回退 CPU）：

```bash
"F:/SteamLibrary/steamapps/common/Blender/blender.exe" -b --factory-startup \
    -P tools/blender/scene/archipelago/archipelago_kit.py
#   --only <资产名>|all   只重建一件（随机种子逐件派生，单件重跑与全量一致）
#   --samples N           预览图采样数（默认 96）
#   --no-render           只建模 + 导出 FBX + manifest，不出预览图
```

**产物**（重跑幂等覆盖）：

| 路径 | 内容 |
| --- | --- |
| `pirate-crew/Assets/Art/Models/WorldKit/Archipelago/<名>.fbx` | 12 件地形（单网格多 `Kit_` 槽） |
| `pirate-crew/Assets/Art/Models/WorldKit/Archipelago/<名>.standable.json` | 站面 manifest（Blender 本地系 Z-up、米；box 可带 `yaw`） |
| `docs/images/worldkit-archipelago/<名>-{front34,side,back}.jpg` | 预览 1024² |
| `external/worldkit-archipelago-work/archipelago_debug.blend` | 调参 GUI 缓存（gitignored） |

## 坐标与站面

- Blender +Z 上、1 单位 = 1 米；原点 = 足印中心、z=0 海平面；水下裙边统一到 z=-3。
- 可站顶面全部为 0.5 m 整数档、面内高低差 0；`check_standable_boxes` 在导出前强制校验，
  违规即抛错退出。站面最小边 4.0 m（`ST.MIN_STANDABLE_SIZE`）。
- manifest box 格式 `{"c":[x,y,z],"s":[sx,sy,sz],"yaw":度}`（Blender 本地系；消费顺序「先 yaw 后平移 c」）。
  Unity 侧导入轴向以该套件烘焙器为准；当前没有运行时消费者。
