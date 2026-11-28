# tools/blender/scene/horizon —— 远景剪影 kit（WorldKit-Horizon）

> **产出**：8 件不可达远景装饰（远岛 S/M/L、云堤、露背鲸、海怪触手、巨肋拱、远景船队），
> Blender 无头纯程序化、零贴图、shade_flat、无站面无碰撞。低多边形，靠轮廓层次取胜
> （山脊起伏、云团堆叠、鲸背弧线、螺旋盘绕、肋拱错落），不做表面小细节。
>
> **现状**：M4 大海域 WorldKit 资产，**保留、运行时已不消费**；资产与脚本去留待创始人裁决
> （[交接与恢复指南 §6](../../../../docs/项目/交接与恢复指南.md)）。原 Unity 侧远景环摆放表随
> WorldKit 线退役，本 kit 只出资产。

## 用法

仓库根执行（全量约 4 分钟）：

```bash
"F:/SteamLibrary/steamapps/common/Blender/blender.exe" -b --factory-startup \
    -P tools/blender/scene/horizon/horizon_kit.py
#   --only <FBX名>   只重建一件（DistantIsleS / DistantIsleM / DistantIsleL / CloudBankL /
#                     WhaleSurfacing / LeviathanTentacle / GiantRibs / FarFleet）
#   --samples N      预览图采样数（默认 64）
#   --no-render      只建模 + 导出 FBX，不出预览图
```

**产物**（重跑幂等覆盖）：

| 路径 | 内容 |
| --- | --- |
| `pirate-crew/Assets/Art/Models/WorldKit/Horizon/<名>.fbx` | 8 件远景件（每件单网格 ≤2 材质槽） |
| `docs/images/worldkit-horizon/<名>-front34.jpg / -side.jpg` | 每件 2 视角预览 1024² |
| `external/worldkit-horizon-work/horizon_kit_debug.blend` | 调参 GUI 缓存（gitignored） |

## 坐标

- Blender +Z 上、1 单位 = 1 米；原点 = 足印中心、z=0 海平面；底部插入水下，
  落位时根节点贴水面即可。正面朝 -Y、主展开轴沿 X。
- 无 standable manifest、不要生成碰撞体（不可达区域装饰）。
- 槽位与预算同源 `tools/blender/scene/style_tokens.py`；
  远观剪影判读用的预览相机距离 / 灯光补偿在脚本参数区（`CAM` / `LIGHT_BOOST`）。
