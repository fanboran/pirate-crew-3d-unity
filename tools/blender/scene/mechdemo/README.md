# tools/blender/scene/mechdemo —— 机械视觉语言样板

> **这份目录解决什么问题**：按「2:1 等距、现代超合金微缩沙盘」口径做一套**视觉语言标准件**
> （平台 / 车间 / 控制塔 / 门楼 / 吊机 / 罐 / 筒仓 / 管架 / 传送带 / 货柜 / 灯 / 栏杆 / 栈道 /
> 天线 / 广告牌 / 泛光灯 / 坦克 / APC），再拼一个可跳的海港样板，用游戏战斗关同一套光照/后处理
> 与 `PostLineToonLit` 出实机像素图。**这些件只规范视觉语言，正式地图不保证逐件复用。**
>
> **参考图**：[`docs/images/mech-pixel-ref/`](../../../../docs/images/mech-pixel-ref/README.md)。
> 核心是《高级战争》（现代感/胖烤漆/网格可读性）与《洛克人 EXE》（赛璐璐与像素同源分色）；
> 《合金弹头》只借圆厚形体/强反光/结构线，不够偏现代；不要暗黑重工业写实。
> 坦克参考《高级战争》《红警 2》的胖 SD 载具：短粗车体、外露负重轮、厚炮塔、粗炮管、阵营色。
>
> **形体纪律**：胖、圆、厚、油亮、干净；平顶 + 厚倒角 + 宽 45° 倒角；功能锚点放大；
> 禁圆拱顶；不做锈迹/泥土/写实噪点。面数、材质槽、贴图分辨率按参考图做足，不设上限。

## 复现

```bash
B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"

# 场景：主平台 26×20 + 下平台 14×12 + 坦克/车间/塔/门/罐/管架/传送带；出 2:1 预览并导 FBX
"$B" -b --factory-startup -P tools/blender/scene/mechdemo/build_demo.py

# 机关展示场（独立新场地）：32×24 深灰甲板 + 六件红警建筑式可动机关；审计 → 预览 → 导 MechAnim.fbx
# 审计不通过直接退出码 1，不渲染不导出（见下「防穿模流程」）
"$B" -b --factory-startup --python-exit-code 1 -P tools/blender/scene/mechdemo/build_anim.py
# 只跑审计（不渲染不导出）；调试时跳过审计加 --no-qa
"$B" -b --factory-startup --python-exit-code 1 -P tools/blender/scene/mechdemo/build_anim.py -- --qa-only
```

产物：
- `checkers-brawl/Assets/Art/Models/SceneKit/MechDemo.fbx`（多节点一件；海面不进 FBX）
- `checkers-brawl/Assets/Art/Models/SceneKit/MechAnim.fbx`（机关展示场；`Anim_*` 可动件保留枢轴）
- `checkers-brawl/Assets/Scripts/CheckersBrawl/Rendering/Pixelart/MechDemoRig.cs` + `tools/blender/scene/mechdemo/mech_anim_poses.txt`
  （**生成物**：Unity 侧机构常量 + 整圈姿态快照，每次构建重写，不要手改）
- `external/coralbay-work/mech_demo_iso.png`（1280×720，30°/45° 正交，与游戏同向）
- `external/coralbay-work/mech_anim_iso.png` / `mech_anim_posed.png`（机关展示场：1920×1080，
  40 m 宽构图；建模预览，不是游戏相机；posed = 摆到动作中段，检查枢轴/朝向）
- `external/coralbay-work/mech_demo_preview.jpg` / `mech_anim_preview.jpg`（透视构图参考）

### 可动机关（`build_anim.py` / `mech_anim.py`）

形体口径 = 经典机械 Chamfer（参考 `docs/images/mech-pixel-ref/y2k-heavy-chamfer-case.jpg`），
**一个壳体 = 一个轮廓**：底切角 / 直壁 / 黑夹层 / 盖 / 顶切角是同一个壳的段，共用一套角切平面
（`mech_anim.py` 的 `housing`：共享顶点的封闭壳，`well=` 在顶面开井；孤立的开放面片会被
`to_object` 的法线重算翻掉）；只有主体边有宽切角（`ME_Silver`，0.2～0.45 m），
细节（门框、机组、护角柱、垫块、警示条）一律锐边贴在壳的平面上；内凹面板 + 四角沉头螺栓。
配色 = 方案跟功能走（口径见 `docs/项目/交接/机械像素关卡.md` §3.2）：重工业黄（冲压线 / 工厂 /
升降台）、热工橙（精炼厂 / 冷却塔 / 翻斗车）、军电绿（碉堡 / 雷达）；切角留亮银，色板只用 5 个烤漆主色。
底座函数：`heavy_box`（侧面 / 切角 / 顶面 / 四角斜面分材质）、`heavy_frame`（带井厚框）、
`corner_bolt`。件都是建筑体量（6～12 m 宽、6～10 m 高）。

| 件 | 常规行为 | 可动节点 |
| --- | --- | --- |
| 冲压线 | 辊道步进送料 → 滑块加速砸下（压扁 + 蒸汽）→ 停留 → 抬起 | `Anim_Press_Ram` / `_Billet_0..3` / `_Steam_0..1` |
| 开合碉堡 | 双开盖后掀（前扇对折到后扇上）→ 炮塔从黑井升起 → 扫射两发 → 缩回 → 关盖 | `Anim_Bunker_Door_B/F` / `_Turret` / `_Flash` / `_Beacon` |
| 战车工厂 | 卷帘门分段卷进门楣 → 运兵车开出 → 门关 → 升降台整车沉入甲板 | `Anim_Factory_Door_0..7` / `_Carrier` / `_Lift` / `_Smoke_0..1` / `_Lamp` |
| 精炼厂 | 侧面料仓经溜槽装矿 → 翻斗车沿陡轨上升 → 料斗上翻倒卸矿 → 下降；炉筒回转 | `Anim_Refinery_Skip` / `_Ore_0..2` / `_Drum` |
| 雷达塔 | 碟面扫描 + 顶灯闪烁 | `Anim_Radar_Dish` / `_Beacon` |
| 冷却塔 | 六叶风扇 + 周期蒸汽 | `Anim_Cooling_Fan` / `_Steam_0..3` |

导出时静态件烘变换，`Anim_*` 不烘，Unity 才能绕自身枢轴动。Unity 侧驱动与节点坐标系口径见
`MechDemoMotion.cs` 头注释（父坐标系位移 / 绕父轴旋转 / 缩放乘基础缩放）。

### 摆位依据

先按**功能分区**摆，再按屏幕遮挡规则调。每一条都是 `scene_qa.py` 里的硬约束，改摆位先改约束表：

| 区 | 放什么 | 依据 | 约束在哪 |
| --- | --- | --- | --- |
| 后排（前脸对齐） | 精炼厂 → 冲压线 → 战车工厂 | 一条生产线，物流从右往左：精炼厂出料 → 冲压进料端（+X）→ 冲压 → 出料端（−X）→ 工厂 | `LAYOUT`；两机之间是物料通道 `press_feed` / `press_output` |
| 工厂门前 | 升降台竖井 | 运兵车出厂门直接开上竖井；井离前缘 ≥ 6 m，井壁在甲板以下 | `LIFT_PIT`、`factory_vehicle_route` |
| 前排正中 | 开合碉堡 | 冲压线正前方，炮口朝外，正面射界清空 | `bunker_front` |
| 右前 | 冷却塔、油罐、货柜、货箱 | 公用设施贴角：冷却塔在精炼厂正前方（冷却水管直连），油罐存精炼厂出的油 | `PROP_RULES` |
| 左前 | 雷达塔 | 独占屏幕左缘一列，不挡升降台 | `LAYOUT` |
| 左前 | 货柜堆场 | 物资贴边叠放，不占通路 | `PROP_RULES` |
| 后排前脸 | 货箱 | 冲压出料端的散货箱，靠墙不进主通道 | `PROP_RULES` |
| 冲压砧座前 | 步道砖 | 操作位 | `PROP_RULES` |
| 中间 | 灯柱 ×2 | 主通道照明 | `main_aisle`、`PROP_RULES` |

屏幕遮挡规则（俯角 30°）：近处的东西在屏幕上偏下、远处偏高，同一屏幕列里“近处不高、远处不矮”
就互不挡——所以前排只放矮的（碉堡 / 货柜 / 货箱），高的全在后排或独占一列。

`CLEAR_ZONES`（通路 / 操作空间矩形）由 `LAYOUT` 推导，`PROP_RULES` 登记每个道具的分区 + 理由，
没登记的道具直接判布局失败；道具离机关 ≥ 0.3 m、机关之间 ≥ 1 m。

### 防穿模流程

`build_anim.py` 默认 = 建模 → **审计（`scene_qa.run_qa`）→ 不通过就退出，不渲染不导出** → 渲染 → 导 FBX。
审计四项：

- **静态穿透**：对象两两做三角形级相交（BVH），区分贴合与穿透——两三角形所在平面的交线段落在两三角形
  内部、且离两边都 > 2 mm 才算穿透；只碰边 / 点算贴合（叠放、拼接、坐落）。Blender `BVHTree.overlap`
  对完全共面直接返回 false，所以贴合是漏报不是误报，审计只对穿透零容忍。
- **扫掠穿透**：整条循环按 0.05 s 采样，每个采样点用 `pose_parts` 摆好姿态再查，抓运动中才出现的相交
  （门扫过门框、轮子蹭轨、矿块落进车里）。
- **浮空**：零件最低点必须落在支撑面上。
- **布局**：机关落地占地（只算 2 m 以下部分，顶梁悬挑不算）两两不重叠且 ≥ 1 m；不出甲板；
  `CLEAR_ZONES` 里没有别的机关 / 道具；道具必须登记 `PROP_RULES`、不重叠。

特效粒子（名字带 `_Steam_` / `_Smoke_` / `_Flash`）之间不互查，同机关的粒子 × 实体不查。
白名单只登记机构上必然的嵌套、每条写理由（当前只有一条：液压杆伸进横梁里的液压缸）；能用净空解决的
一律用净空。

写新机关照做：动件路径全程留净空 ≥ 1 cm（多边形球的弦面比真球面低约 1 cm，“贴着走”的面按弦高留余量）；
配合面只贴合不穿透；空腔件用 `cup()`、门洞用 `housing(skip=)` 开真口，不拿实心板假装门；
轮子骑轨按轨的法向定轮心，一套轮子只服务一种轨向（同一只轮子切不了陡轨又切水平轨）。

### 单一数据源 + 契约测试

- 机构常量（站位 / 行程 / 枢轴 / 门段参数）只在 `mech_anim.py` 定义一次：`scene_qa.py` 直接
  `import mech_anim`；`MechDemoRig.cs` 由构建生成（坐标已换成 Unity 父坐标系）。
- 时间线：Blender 侧 `scene_qa.pose_parts`（审计用）与 Unity 侧 `MechDemoTimeline.Eval`（纯函数）同式；
  构建同时导出姿态快照 `mech_anim_poses.txt`，`MechDemoTimelineTests` 逐帧比对。
  改一边的时间点没同步另一边，测试就失败——否则会“审计通过、游戏里照样穿模”。
- `MechDemoMotion.cs` 只是胶水：按节点名找 FBX 里的 `Anim_*` 节点、记基础变换、每帧 `Eval` 后写回。

注意：`mech_kit.hazard_plate(..., rz=)` 的 `rz` 只转各条自身、不转偏移，要转向的警示条先在局部
`Surf` 做好再 `append_mesh` 带矩阵并入（`build_anim.py` 甲板 X 边就是这么做的）。
斜置件用 `d.to_track_quat("Z", "Y")` 时局部 +Y 朝镜头，“背后”是局部 −Y（陡轨轨床别放 +Y）。

连拍帧拼 GIF：`python tools/blender/scene/mechdemo/motion_gif.py <连拍目录> out.gif <player.log>`。
同一批连拍帧按机关时间轴挑帧裁 3×3 分镜：
`python tools/blender/scene/mechdemo/sequence_board.py <连拍目录> <输出目录> <player.log>`。
抓图时机关时间轴所处的秒数用播放器参数 `-pixelartMotionTime <秒>` 钉死（直接设
`MechDemoMotion.TimeOffset`，不是等游戏时间——场景加载本身就吃掉两秒多，早期相位只能这样抓）；
不指定的话抓到的是加载完那一刻的随机相位。取值口径见 `docs/images/mech-anim/README.md`。

## 标准件

| 件 | 尺寸/口径 | 说明 |
| --- | --- | --- |
| `Mech_Tile` | 2 × 2 m，顶 z=0 | 厚倒角地砖；奶油面板 + 深色框 + 角铆钉 + 警示条；变体带圆形舱盖 |
| `Mech_Platform` | 26×20 / 14×12 m（可选 8×8），顶 z=0 | 深灰 Gunmetal 甲板 + 2 m 拼缝/铆钉 + 奶油 2×2 地砖近侧 L 形步道带 + 红白警示边 + 侧裙/防撞 + 底部梁/桁架 + 悬浮舱/推进器 + 栏杆/侧爬梯 |
| `Mech_Workshop` | 8 × 5 × 5.6 m | 胖平顶车间：蓝墙 + 红女儿墙 + 奶油门框 + 3.4 m 卷帘门 + 侧窗/管束/屋面机组/编号 |
| `Mech_Tower` | 4 × 4 × 8.8 m | 控制塔：奶油基座 + 阳台/玻璃带 + 蓝机房 + 红顶 + 天线 |
| `Mech_Gate` | 5.4 × 1.2 × 5.1 m | 平顶门楼：双柱 + 平过梁 + 警示条 + 信号灯；净宽约 3.4 m |
| `Mech_Building` | 4 × 4 × 3.4 m | 小工坊变体（旧件保留） |
| `Mech_Crane` | 3.5 m 基准，可 scale | 桁架塔 + 吊臂 + 配重 + 吊钩 + 黄色驾驶舱；样板 scale 1.65 ≈ 5.8 m |
| `Mech_Container` | 3.0 × 1.6 × 1.8 m | 瓦楞货柜 + 角件 + 门闩 + 警示条 |
| `Mech_Crate` | 1.3 × 1.3 × 1.3 m | 胖货箱 + 箍带 + 警示条 |
| `Mech_Canister` | 1.1 m 高 | 圆罐 + 三道箍 + 阀 + 警示条 |
| `Mech_Lamp` | 3.2 m 高 | 灯柱 + 悬臂 + 发光面板 + 警示条 |
| `Mech_Pipe` | 2.6 m 长 | 法兰管段 + 阀门 + 支架 + 警示条 |
| `Mech_Railing` | 2.4 m | 立柱 + 双横杆 |
| `Mech_Catwalk` | 5 × 1.6 m | 格栅栈道 + 两侧栏杆 + 底梁 |
| `Mech_Antenna` | 4.0 m 高 | 桅杆 + 雷达板 + 航标灯 + 法兰环 |
| `Mech_PipeRack` | 4.4 × 1.2 × 2.5 m | 管架：四柱 + 横梁 + 三层法兰管 + 阀门 |
| `Mech_FuelTank` | r1.4 × 3.4 m | 奶油罐体 + 红箍 + 顶阀 + 爬梯 + 警示基座 |
| `Mech_Silo` | r1.1 × 4.8 m | 蓝身 + 奶油箍 + 锥顶 + 爬梯/通风 |
| `Mech_Conveyor` | 4.2 × 1.3 × 1.9 m | 斜皮带板条 + 滚筒 + 侧板 + 支腿 + 警示条 |
| `Mech_BridgeStub` | 3.2 × 2.0 m | 断桥头：格栅桥面 + 桁架 + 栏杆 + 断口 |
| `Mech_Floodlight` | 4.6 m 高 | 杆 + 双灯头 + 发光面 + 警示基座 |
| `Mech_Billboard` | 4.2 × 2.4 m | 双柱 + 厚框 + 高饱和色块 + 发光边 |
| `Mech_Tank`（轻） | 基准 4.2×2.4×2.0 m；样板 scale 0.78 → 3.3×1.9×1.6 m | 履带板 + 外露负重轮 + 泥挡 + 楔形车头 + 炮塔环/烟幕/尾篮 + 热护套/炮口制退器；红/蓝阵营色 |
| `Mech_Tank`（重） | 基准 5.0×2.8×2.4 m；样板 0.78 → 3.9×2.2×1.9 m | 宽履带 + 大炮塔 + 侧裙/工具箱；重坦 |
| `Mech_APC` | 基准 4.2×2.3×2.2 m；样板 0.80 → 3.4×1.8×1.8 m | 六轮 + 方舱 + 侧窗 + 顶舱口 + 小机枪 + 保险杠 |

零件原点 = 底面中心；站面顶面 z=0；标准格 2 m；角色 2.0321 m 作比例尺
（`CrewMeshLibrary` 实测；Unity 场景摆位见下）。

## 示范场景

- **主平台 26×20**（顶 y=0）：深灰金属甲板 + 边缘奶油地砖带；车间（左，门朝 +X）、控制塔（右后）、
  门楼（左前，净宽 3.4 m）、油罐/筒仓（右）、管架（前）、吊机（右前，scale 1.65）、
  红轻坦 + 蓝 APC（中央）、货柜/货箱/罐/灯/栈道/天线/断桥头（沿边）。
- **下平台 14×12**（顶 y=-2，主右缘到下左缘 8 m）：蓝重坦 + 货柜 + 油罐 + 传送带 +
  广告牌 + 泛光灯 + 灯。
- 间距 8 m（跳跃判据 8～13 m）；主平台前缘留跳跃口，栏杆只走外圈。
- 展示海面在 y=-5.5；下平台底面约 -4，读得出浮空。
- Unity 场景摆 **2.0321 m 单位**作比例尺（车间门/门楼/坦克/下平台）；坦克缩到约 1.6 m 高 /
  3.3 m 长，与单位同一体感、占地略大一圈（战棋比例）；游戏战斗相机
  **可见 15 m / 机位 30 m / 1 艺术像素 = 1/36 m**，单位约 73 艺术像素（1920 屏抓 146 px）。

## Unity 侧

- 装配器：`checkers-brawl/Assets/Pixelart/Editor/PixelartMechDemoSetup.cs`
  - 菜单 `CheckersBrawl/Pixelart/烘焙机械标准件示范场景`
  - 无头 `-executeMethod CheckersBrawl.EditorTools.PixelartMechDemoSetup.BuildAll`
  - 产物场景：`Assets/Scenes/Pixelart/PixelartMechDemo.unity`；美术试点 290 只出游戏默认视图
    （`PixelScaleContract`：可见 15 m / 机位 30 m / 俯角 30°），只保留第一版同向的 135° 单方向。
  - **光照/后处理与游戏战斗关同源**：`BattleSceneLighting` 的白光 1.1、第一版硬阴影
    Hard/0.65（云海由 `CloudSeaSunShadow` 运行时切硬影）、Trilight 暗暖环境光、
    Neutral + Bloom + ColorAdjustments + Vignette；不是美术试点的平环境光。
  - **单位**：直接用 `Crew.prefab` 自带的游戏材质 `CrewTeamCloth`（`PostLineToonLit`），
    真实阵营色 `#FF3A29 / #3366FF`（`CrewVisualCatalog`），头用木色。静态示范场景里 MPB
    不随场景序列化，所以红/蓝各生成一份同源材质副本 `MechDemo_Crew_Red/Blue.mat`
    （只改 `_BaseColor`），显式赋给 Body；运行时战斗关仍走 `UnitOutlineBinder` 的 MPB。
- 物体材质：`CheckersBrawl/PostLineToonLit`
  - 4 色带硬切（`_UseDither=0`、`_ThresholdGradientSize=0`）、1px 描边；`_UseToneColors=1` 用冷紫阴影乘色 + 暖白高光乘色；
  - 烤漆件 `Metallic 0.05 / Smoothness 0.40～0.45`；银件 `0.35～0.45 / 0.48～0.55`；
  - 逐槽参数见装配器 `Slots` 表；材质资产落 `Assets/Pixelart/Materials/MechDemo_ME_*.mat`。
- 海面：`CheckersBrawl/CloudSea/CloudSeaClearWater` 开阔清澈水（波带/碎金/折射/岛影全开，
  海面收硬影），下垫 URP Unlit 深青底板 `#14525E`；不是平坦纯色档。
- 出图：开发包 + `-pixelartOut <绝对目录> -pixelartLevel 290`；机位/出图档由 `PlayerArtCapture` 统一。

## 当前状态

- Blender 标准件 v2 与海港样板：完成（2:1 正交预览已出）。
- Unity 场景：已烘焙（全部材质槽走 `PostLineToonLit`，Build Settings 已注册）。
- 实机像素图：旧图已清理（当前机关展示场见 `docs/images/mech-anim/pl291-wide.png`）。
- 下一步：按 1920 屏抓校坦克/车间/塔的形体与密度，再决定哪些件进正式关卡。
