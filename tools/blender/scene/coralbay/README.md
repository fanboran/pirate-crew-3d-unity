# tools/blender/scene/coralbay —— 珊瑚湾·渔火集

> **状态：未进入正式关，仅留档。** 本目录不接入当前关卡/渲染管线；`CoralBay.fbx` 未入库
> （约 21 MB），需要时按下方命令重建。参考图/成品图不在主库，留在归档标签 `archive/coralbay-original`。
>
> **这份目录解决什么问题**：新关卡「珊瑚湾·渔火集」的场景件建模——浮空渔市主岛、望楼岛、贝母祠岛与远景浮礁，
> 用 Blender 无头管线按参考图临摹、曲面建模，导出 `CoralBay.fbx` 供 Unity 装配。
>
> **建模纪律**：参考图临摹 + 曲面建模；形体用放样/管状/叶带/布料/细分/平滑法线做出曲面、厚度与轮廓变化；
> 面数、材质槽、贴图分辨率按参考图做足，不设上限。`box/cyl` 只作结构梁柱的起步块，收工前倒角/细分。

## 复现命令

仓库根（worktree 则用 worktree 根）执行：

```bash
B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"

# 单件校形（秒级）：岛体
"$B" -b --factory-startup -P tools/blender/scene/coralbay/mod_island.py
# 单件校形：渔市 / 望楼 / 贝母祠
"$B" -b --factory-startup -P tools/blender/scene/coralbay/mod_market.py
"$B" -b --factory-startup -P tools/blender/scene/coralbay/mod_buildings.py
"$B" -b --factory-startup -P tools/blender/scene/coralbay/mod_watch.py
"$B" -b --factory-startup -P tools/blender/scene/coralbay/mod_shrine.py

# 总装 + 成品图 + 导出 FBX（分钟级）
"$B" -b --factory-startup -P tools/blender/scene/coralbay/assemble_coralbay.py
#    可选：-- --views hero,market,gate,watch,shrine,top
#          --res 1440 --samples 30 --no-render --no-export
```

> `mod_buildings.py` 的 `main()` 只建单体，装配入口在总装脚本；改建筑后跑总装看落位。

## 目录

| 文件 | 作用 |
| --- | --- |
| `kit_common.py` | 曲面累加器 `Surf`（loft / tube / profile_tube / ribbon / grid_surface / thick_surface / lathe / disc / torus / plank / rope / rock_island / island_top / rim_roll / band_materials）、材质、噪声、出图 |
| `flora.py` | 椰树 / 蕨 / 草簇 / 藤蔓 / 枝珊瑚 / 扇珊瑚 / 脑珊瑚 / 管海绵 / 海星 / 扇贝 / 礁石 / 海鸥 / 鹦鹉 / 花丛 |
| `props.py` | 木桶 / 板条箱 / 藤筐 / 麻袋 / 陶罐 / 绳圈 / 鱼 / 蟹笼 / 浮标 / 渔网 / 灯笼 / 灯串 / 彩旗 / 雨棚 / 分层茅草顶 / 柱梁 / 栏杆 / 踏步 |
| `mod_island.py` | 主岛岩基、岛顶、岛缘植被、悬瀑、崖壁珊瑚台 |
| `mod_market.py` | 中央木栈广场、南门、灯架塔、拍卖桌/鱼堆、六个摊位、摊布、南门台阶、东栈桥、沙滩渔具、告示板、彩旗灯串 |
| `mod_buildings.py` | 双桅酒馆「SALTY RUM」、杂货铺「ANCHOR & ROPE」、门窗/山墙/招牌 |
| `mod_watch.py` | 望楼岛：瞭望塔、外挑信号火、守塔小屋、吊床、断桥 |
| `mod_shrine.py` | 贝母祠岛：立式开壳巨贝与珍珠、珊瑚拱门、潮池、供台/蜡烛、钟柱 |
| `assemble_coralbay.py` | 三岛总装、海面/云/飞鸟、机位出图、FBX 导出 |

## 世界摆位（Blender 米制，Z-up）

| 件 | 局部基准 | 世界摆放 | 说明 |
| --- | --- | --- | --- |
| 主岛 | 顶面 `z=0` | 原点 | 岩基向下 11.4 m，悬瀑落向海面 |
| 渔市/建筑 | 木甲板顶 `z=0` | 整体 `z+0.5` | 甲板面抬到 0.5 m；支柱/台阶落到岛面 |
| 望楼岛 | 顶面 `z=0` | `(23, 10, +3)` | 高于主岛 3 m；断桥朝主岛 |
| 贝母祠岛 | 顶面 `z=0` | `(-20, -8, -1.5)` | 低于主岛 1.5 m |
| 远景浮礁 | 顶面 `z=0` | 四个方向，`z=0.5~3` | 只作纵深，不参与可玩区 |
| 展示海面 | — | `z=-12.3` | 只在总装预览；运行时用 OceanRig |

岛顶可站立面是平的（`island_top` 在 `z=0.02`）；甲板/台阶/建筑按 0.5 m 档抬升，支柱插入岛面。

## 导出与材质

- `ST.export_fbx`：`axis_forward='-Z', axis_up='Y'`、`FBX_SCALE_NONE`、`path_mode='COPY'`；
  Blender Z-up → Unity Y-up，1 单位 = 1 米，Unity 导入 `bakeAxisConversion=true`。
- 产物：`pirate-crew/Assets/Art/Models/SceneKit/CoralBay.fbx`（21 MB；**未入库**，需要时按上方命令重建）。
- 海面 `CoralBay_Sea` 与云/飞鸟 `CoralBay_SkyLife` 只在 Blender 预览，不进 FBX；运行时由 OceanRig 与天空承担。
- 材质槽：`Kit_*` 复用地形/木材/布料/金属预设；本关新增 `CB_*` 槽见 `kit_common.py:CB_SLOTS`。
  FBX 里按槽名保留材质；Unity 侧按槽名重建像素化材质（同 `PixelartChemPlantSetup` 的口径），未知槽名品红暴露。

## 实测（2026-11-22，Blender 5.3，OPTIX 回退 CPU）

| 项 | 值 |
| --- | --- |
| FBX 三角面（不含海/云） | 1,227,579 |
| 展示全场景三角面（含海/云） | 1,254,073 |
| 材质槽（FBX 并集） | 57 |
| FBX 包围盒（X×Y×Z，Blender） | 72.88 × 55.32 × 23.95 m |
| 成品图 | 主库仅保留 hero 一张；其余成品图与参考图在归档标签 `archive/coralbay-original` |

> 面数高是分层茅草顶、草叶/棕榈叶、珊瑚枝与密排板条累积出来的实到值；按参考图做足，不砍细节。

## 与 Unity 的接线口径

- 场景件已按 **一件一 FBX 多节点** 导出：`CoralBay_MainRock` / `CoralBay_MainTop` / `CoralBay_Market` /
  `CoralBay_Tavern` / `CoralBay_Shop` / `CoralBay_WatchRock` / `CoralBay_WatchTower` /
  `CoralBay_ShrineRock` / `CoralBay_Shrine` / `CoralBay_Backdrop*`。
- Unity 侧新增一个 `ShowcasePieceId`（如 `CoralBay`），预制引用 = FBX 本体；装配器按
  `PixelartChemPlantSetup` 的导入参数（`materialImportMode=ImportStandard`、`useFileScale=true`、
  `bakeAxisConversion=true`）建 prefab，并将 `CB_*` 槽按 `kit_common.py` 的色值/粗糙度重建像素材质。
- 可玩布局（岛位/出生点/编成）以关卡资产为准；本目录只负责场景件与展示装配。
