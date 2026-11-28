# CellShade 线物理退役

> 一句话现状：第 1–3 波全部完成并**并入 main**（merge `d7756e2b`），待创始人实机验收；门禁：验证台 1149 通过 / EditMode 1216 通过 / PlayMode 10 全过 / 第 1 关出图在噪声内。第 2 波（名字契约 RenderGlobals、像素换算纯函数、编辑器去重、描边死契约与七步链）与第 3 波（代码题材词与旧口径清扫、旧判据脚本/僵尸探针删除、文档过时内容审计）的结果见下方各节。
> 全局名/材质属性名收进 `RenderGlobals`，装配链对齐为七步，单位描边状态死契约与渲染器空特性槽已清理。
> 余下**第 3 波：文档终态与死内容**（本批文档清理）。第二目标的技巧落地口径见下方「落地口径」表，
> 技术细节以 [渲染管线.md §6](../../../技术/渲染/管线/渲染管线.md) 与 [PostLine规格.md §12](../../../技术/渲染/调研/PostLine规格.md) 为准。

## 详情

### 为什么要排到海面之后

- 删除会牵动全部关卡的画面，和海面重做混在一个分支里出问题难定位。
- 海面的新 shader 全是自带标准前向通道的独立件，不依赖 CellShade 底座，不必等删除完成。
- 在途分支（伤害数字特效、关卡扩充）可能还在新增以 `PixelartObject` 为本体的材质，等它们合入后再删可少一轮冲突。

### 删除清单（第 1 波开工盘点，已全部执行；留作删除范围记录）

| 类别 | 内容 |
| --- | --- |
| shader | `Resources/PixelartShaders/` 下的 PixelartObject / PixelartOutline / PixelartRimLight / PixelartShading / PixelartTransparent，及 `Assets/Pixelart/Shaders/Includes/RimLight.hlsl` |
| compute | `Assets/Pixelart/Compute/` 整目录（连通域 Check / Flood / Result 与 Connectivity.hlsl、BlockPatch、RimLightCorrection） |
| 渲染特性 | PixelartBeforeRender / Object / Connectivity / Outline / RimLight / Shading / Transparent / WaterLabScene / ScreenCopy 九个 Feature 及其装配器 `PixelartPathInstaller` |
| 渲染器资产 | PixelartCast_Renderer / PixelartScreen_Renderer / PixelartOverlay_Renderer，及它们在两档 URP 资产列表里的条目 |
| 相机装配器 | `PixelartCameraRig` 里的 Cast / 叠加透明相机与风格分支；`RenderStyleState` / `RenderStyleStore` / `RenderStyleService` |
| 材质换装 | `PixelartContentConverter`、`PostLineMaterialSwapper`——派生规则（色带档数、抖动、云体与海底自然物的 Palette 影调与噪声）改进材质工厂，由烘焙器直接落成 `PostLineToonLit` 材质 |
| 云海家族 | Water / Rain 两支 shader 里的 `PixelartTransparent` 通道与域闸门全局；`CloudSeaWater.PushPixelDomain`、`CloudSeaWeather.PushChainGate` 两个下发点；`PostLineMaterialSwapper`（海面族已自带前向 pass，换装器只剩水上件在用） |
| 测试 | PixelartSceneContractTests、PixelartLevelSceneTests、PixelartPureFunctionsTests、RenderStyleStoreTests 等随代码删除的用例 |
| 文档 | 接口契约.md、调研/v3蓝本.md、调研/CellShade缺口规格.md；`docs/images/pixelart-path/` 的历史实拍留作沿革 |
| 代码注释 | 仍按"两套风格"口径写的头注：PostLineInstaller、PostLineToonLit.shader、CloudSeaRain.shader、PixelartCameraRig（两处）、PixelartPath——其中几处还指向已删除的双风格切换文档 |

### 开工前要先裁的三件事

1. **像素贴片的透明裁切**：CellShade 的物体 shader 有 `_BaseMap` + `_Cutoff` 的剪影遮罩通道，ToonLit 没有（纯色）。先确认现在有没有材质在用它；有的话要么给 ToonLit 补上，要么随草叶线另行处理。
2. **CellShade 独有的观感项**：边缘光（云海鱼材质配了背光边缘光）、镜面高光与金属度、逐物体描边开关、密度图案抖动——这些在 PostLine 下本来就不生效，删除即正式放弃，需创始人知情。
3. **试点 / 探针 / 实验场景的去留**：`Assets/Scenes/Pixelart/` 下的试点、探针、样板场景与 `WaterLab` 实验场景里有依赖 CellShade 特性的件（画布快照、透明叠加相机、异物 shader 断言），逐个定保留改造还是删除。

### 验收

- 无头验证台全量通过；EditMode 全量通过（随删除同步清理用例）。
- 删除前后全关卡 PostLine 同机位出图逐像素比对：除已裁定的观感项外不应有差异，每条差异都要能解释。
- Battle 装配链转储前后比对（见 `pirate-crew/Assets/Scenes/README.md` §五）。

### 已知的坑

- 重跑 Battle 装配链第 ① 步是破坏性重建，相关接线要落在生成器里而不是手改预制体。
- PostLine 装配器会清空 PostLine 渲染器的全部特性再装一个——往该渲染器加特性必须改装配器。
- WaterLab 复刻线本身不删：实验室场景在 PostLine 下走标准前向趟，删 CellShade 特性前先在 PostLine 下拍一张确认无损。

### 执行设计（分支 `refactor/render-unify`）

分支基于 `feat/cloudsea-clear-sea`，工作树 `temp/render-unify`。除了删除，同一条分支上一并解决渲染系统的内聚、解耦、紧致与参数分层。

**三件前置事项的裁定**

1. **透明裁切**：以 `PixelartObject` 为本体的 186 个材质里，同时用贴图底色与裁切阈值的为 0 → 不给 ToonLit 补，随线删除。密度图案抖动在用的材质也是 0 个，同。
2. **独有观感项**：边缘光、镜面与金属度、逐物体描边开关、密度图案抖动在 PostLine 下本就不生效，删除不改画面。多盏边缘光、树叶镂空是 PostLine 日后的新功能，不在本次范围。
3. **场景**：`Assets/Scenes/Pixelart/` 下 10 个开发场景与 `BattleRig.prefab` 全部保留，只摘掉 CellShade 专用件（Cast 相机、叠加透明相机、相机 rig 上的相关字段），改它们的生成器后重生成，不删任何场景。

**目标结构**（运行时 `Scripts/PirateCrew/Rendering/`，目录与命名空间不动）

| 文件 | 职责 |
| --- | --- |
| `Pixelart/RenderGlobals.cs` | 全局名契约：shader 名、全局名、渲染器名的字面量只在这里出现；`Resources/PixelartShaders/RenderGlobals.hlsl` 逐名对应，由测试守护 |
| `Pixelart/RenderAnchors.cs` | 风格锚点常量 |
| `Pixelart/PixelartCameraRig.cs` | 相机装配器，只留 PostLine 必需的职责 |
| `Pixelart/PixelScaleContract.cs` | 像素档位与换算的纯函数（从相机 rig 拆出） |
| `Pixelart/PixelartMaterialFactory.cs` | 材质配方，只留 Toon 参数面 |
| `Pixelart/PixelartShaders.cs`、`PixelartLevelScene.cs`、`PixelartPilotScene.cs`、`CloudSeaPath.cs` | 不动 |
| `PostLine/PostLineRendererFeature.cs` | 四趟后处理 |
| `PostLine/PostLineEnvironment.cs` | 每帧把氛围与云影下发给 shader |
| `PostLine/MapAtmosphere.cs` | 随地图变的量，做成场景件 |

编辑器脚本按用途分子目录（同一程序集内挪动）：`Assets/Pixelart/Editor/Installers/`（装配器）、`Staging/`（关卡与调试场搭建）、`Recipes/`（材质配方同步）。

**参数三层**

| 层 | 内容 | 落点 |
| --- | --- | --- |
| 风格锚点（全游戏定死） | 正交与俯角 30°、可见米数不随像素档变、像素档的整数倍规则、主光方向、描边 9 参数、色带档数默认 4、Bayer 4×4 抖动与默认强度 0.21（云体 0.08）、档边界平滑带默认、云影形态常数、纹理导入规则 | `RenderAnchors.cs`、`PostLine_Renderer` 资产、材质工厂默认值 |
| 地图氛围（随地图变） | 环境色、主光颜色与强度、云影密度/对比度/影底、主光是否投影、天空与雾 | `MapAtmosphere` 场景件与各关场景件 |
| 逐材质 | 固有色、受光/背光乘色、档数覆盖、光照陡度、半兰伯特偏移、档边界平滑、抖动开关与强度覆盖、斑块层 | `.mat` 上的 `PostLineToonLit` 属性 |

主光方向各关若不一致，暂留作地图级并登记，不在本次强行统一。

**阶段**（每阶段结束都过验证台，后三阶段另跑 Unity）

| 阶段 | 内容 | 闸门 |
| --- | --- | --- |
| 0 | 文档口径落到终态 | 人工过目 |
| 1 | 材质底座换到 `PostLineToonLit`：把换装器的派生规则搬进编辑器工具，离线落到 186 个 `.mat`；保留旧属性供等价性测试比对 | EditMode 等价性测试全过 |
| 2 | 删除：shader、compute、九个渲染特性、装配器、三个渲染器资产、风格切换、换装器、死测试、三份文档；相机 rig 摘掉 CellShade 分支；云海 Water/Rain 摘掉像素域通道 | 验证台 ≥ 基线；EditMode 全量 |
| 3 | 结构：拆相机 rig、全局名合并成一份契约并加守护测试、编辑器脚本分目录 | 验证台；EditMode 全量 |
| 4 | 参数分层：`RenderAnchors` 与 `MapAtmosphere` 落地 | 同上 + 出图比对 |
| 5 | 验收与文档终态同步 | 下列验收全过 |

**基线**（改动前，验证台全量）：通过 1086、失败 1、跳过 13。失败的那条是 `TryGet_OutOfRegistryLevel_ReturnsFalse`（取景表有第 5 关、测试没跟上），分支原有。

### 第 1 波执行结果（2026-11-28）

物理退役执行完毕，门禁全绿：

| 项 | 结果 |
| --- | --- |
| 无头验证台 `All` | 编译 0 错；1133 通过 / 0 失败 / 12 跳过（共 1145） |
| Unity EditMode 全量 | 1199 条：1198 通过 / 0 失败 / 1 跳过 |
| Unity PlayMode | 10/10 通过 |
| 资产清理 | BattleRig 摘 1 个丢失脚本（−22 行）；10 个像素场景重存，只删已删字段（+10/−68 行） |
| 死材质 | 代码普查 56 ∩ Unity 依赖闭包 56 → 删除 56 个 `.mat` + 56 个 `.meta`；重新普查 244 → 188 |
| 弹道预览 / 选中框 | `Trajectory.mat` 换到新 `PirateCrew/PostLineTransparent`（保留 guid）；这两件此前在现行管线下不显示，现补上透明前向通道 |
| 出图 | 四关各 3 张（`export/render-unify/wave1/`）；第 1 关对已接受版本差 16–18%，低于同版本重跑噪声 27–30%；边缘光改为默认全关（工厂 `RimLightAllowedFor` 登记表留空；放大对比 `cmp-unit-rimoff.png`） |

顺带修掉：分支上原本就红的两条用例（取景表第 5 关、NUnit 约束误用）；运行期查找白名单的僵尸条目与漏登记（描边编号表）。

### 第 2 波执行结果（结构收紧）

| 项 | 结果 |
| --- | --- |
| 名字契约 | shader 名 / 全局名 / 材质属性名 / 渲染器名收进 `Rendering/RenderGlobals.cs`，与 `Resources/PixelartShaders/RenderGlobals.hlsl` 逐名对应，契约测试按 `Shader.HasProperty` 验 |
| 装配链 | `BattleScenePipeline` 七步；`Scenes/README.md` / ArtGate / 注释三处对齐 |
| 描边状态 | `UnitOutlineBinder` 摘掉 `_OutlineState` 状态分支；`OutlineStateRules` 与其测试删除；阵营色与受击白闪保留 |
| 渲染器 | `PC_Balanced_Renderer` 的空特性槽清理，启动不再报 `missing RendererFeatures` |
| 编辑器装配 | 渲染特性安装样板收进 `RendererFeatureInstaller` 共用件 |

**遗留处置**：① 单位描边状态契约（`_OutlineState` / `OutlineStateRules`）已摘除；② `PC_Balanced_Renderer` 空特性槽已清理；③ 出图脚本默认关卡含 4/5 的问题按创始人 2026-11-28 裁定不处理（4/5 关不管，出图只拍 1–3）。

### 第二目标：第一关的技巧对齐（创始人 2026-11-26 定）

把参照库里分析出来的技巧对照第一关（云端漫步）补齐，排在结构收紧之后做，加在 PostLine 这一条线上。下表读自本分支的材质、`PostLine_Renderer` 资产与 `BattleRig.prefab`。

**技巧覆盖**（14 项：同款 2、变体 3、没用 7、不用 1、数值不同 1）

| 技巧 | 参照库（认可值） | 第一关现状 |
| --- | --- | --- |
| 主光分档 | 4 档硬切，球 3 档 | 同款：云体 16 个材质全是 4 档；档边界有 20% 平滑带 |
| 色带抖动 | 强度 0.008~0.04 | 同款：现为 0.21（云体 0.08） |
| 描边 | 线色 = 本体色 × 0.25，连通域判据，逐物体开关 | 变体：线色 = 邻近色 × 0.15，深度差判据（阈值 0.21 米） |
| 环境光 | 冷色三段 | 变体：单色 `#333C4A` 加数 |
| 投影 | 主光硬影 | 变体：本地阴影图 |
| 高光、金属度、边缘光、掠射亮环、附加光、像素吸附 | 有 | 当时没用；旧材质带的边缘光色是黑色，等于没开（「186 个材质都填了边缘光强度 1.0 但不生效」是误读） |
| 棱线 | 压暗一档成内线 | 没用同款：现为提亮 50% |
| 相机 | 俯角 16°、方位 10°、20.6 像素/米 | 俯角 30°、方位 45°、24 像素/米 |
| 色板吸附 | 整帧过查找表 | 不用（已取消） |

**主光**：参照库岩石场景高出地平 80°、方位 −158°、颜色 `(1, 0.98, 0.88)` × 1；第一关高出地平 58°、方位 −40°、纯白 × 1.1。

**落地口径**（各项已落地，技术细节以 [渲染管线.md §6](../../../技术/渲染/管线/渲染管线.md) 与 [PostLine规格.md §12](../../../技术/渲染/调研/PostLine规格.md) 为准）

| 技巧 | 落地口径 |
| --- | --- |
| 环境光 | 物体 shader 吃统一环境色（各朝向同色）：`AmbientDirector` 在每关把 `RenderSettings.ambientLight × ambientIntensity` 覆写为天空色 `#7E90A3 × 0.85`，三关一致（创始人 2026-11-28 裁定第 2/3 关也套第 1 关这一档）；三段拆分（按法线朝向分天 / 中 / 地，配比照参照库）做成可选开关 `PostLineEnvironment.TriAmbientSplit`，默认关——实拍会稀释单位饱和度，创始人 2026-11-27 要求退回；不读场景里烘焙的三色 |
| 高光 | Blinn-Phong 硬切成一块，指数由光滑度定；光滑度一身二任——定大小也定强度（0 = 哑光无高光）。**当前角色高光总开关关**（`PixelartMaterialFactory.EnableRoleSpecular = false`）：金属件是生锈的、岛屿与化工厂不再区分反光，全材质哑光；要恢复时打开开关并重烘材质 |
| 金属度 | 漫反射按金属度压低、高光色在白与固有色之间取；角色规则保留在代码里（金属件 1/0.8、玻璃水晶 0.5、岩石 0.05/0.2、其余哑光），但**总开关当前为关**（同上）；云海世界另有整组哑光规则：名字含 cloud 的材质跳过角色规则——Cloud_Silver 是银色鱼、Cloud_Rock 是云石、Cloud_Glass 是水泡 |
| 棱线 | 逐材质四档：关 / 压暗 / 提亮 / 按材质底色明暗自动；**默认提亮**（改动前口径），自动档是可选项（菜单「棱线：按材质明暗自动」：底色明度 ≥ 0.5 算亮色材质提亮、否则压暗；饱和的大红大蓝算偏亮） |
| 描边出线判据 | 按逐像素物体编号实现：深度断开出剪影线、不同物体相贴出接触线（贴地、贴墙的接触处因此有线）；四类线优先级 剪影 > 接触 > 边缘光 > 棱线。**物体感知开关**（`PostLine_Renderer` 的 `objectAware`）默认关：关时只有剪影线与棱线（创始人 2026-11-27 看实拍后定：描边改动太多，退回旧口径）；接触线与棱线的同物体判据都要它开；边缘光另有独立开关 `rimLight`（默认开，创始人 2026-11-27 定） |
| 逐物体描边开关 | 材质上开「不描边」，登记进编号表、物体照常领号（它要有自己的优先级）；不是「编号 0 表示不描」 |
| 像素块归属 | 降采样可按物体优先级挑代表纹素（判据与描边趟共用一份）；默认关 = 旧的点采样口径，只让「不描边的嵌入细节」（鸟的眼睛）占住所在的块 |
| 边缘光 | 三盏按相机定向的方向灯（前 = 相机右 / 后 / 顶；**只调亮度不调色相**：暖白 / 中性白 / 暖白，本仓自定常数——彩色灯会把红底物体染出紫边，创始人 2026-11-28 裁定去掉红蓝光）；材质只报边缘光色与强度，经编号登记表按物体下发；物体 shader 里没有边缘光；材质默认全关，只有登记在工厂 `RimLightAllowedFor` 的特定物品开（当前登记表为空）；独立开关 `rimLight` 默认开 |
| 掠射亮环 | 物体 shader 内实现：视线掠射超过阈值且乘光滑度才加一圈天色亮环；哑光面无环 |
| 抖动 | 沿用旧强度 0.21（云体 0.08，两个探针地面保持关）；阶段 1 曾统一成 0.008，创始人 2026-11-27 看实拍后要求恢复 |
| 描边压暗 | `PostLine_Renderer` 的 `lineDarken` 保持 0.15（曾调 0.25，创始人 2026-11-27 看实拍后要求退回） |
| 岛影 | 保持未做（创始人只是问过，建议不动） |

**待创始人定**：主光颜色改偏暖；像素吸附做不做；附加光（看情况）。主光高度与方位、相机俯角、档边界平滑带（保持 0.2）默认不动。

**出线判据与像素块归属的实现口径**：不搬参照库的 16 张缓冲与三趟连通域计算，靠的是逐像素的物体编号与两张按编号查的全局表。物体编号写进法线纹理的 alpha 通道（8 位**有符号**码点：码点 = 编号 − 127，127 = 背景、126 留空，其余共 254 个号；由 `OutlineIdRegistry` 每 15 帧扫场景发号、经 `MaterialPropertyBlock` 逐渲染器下发 `_OutlineId`）。优先级不占纹理通道：它与棱线模式、不描边标记一起进 `_OutlineProps[编号]`，边缘光色进 `_OutlineRim[编号]`；物体归组由 `OutlineGroup` / `OutlineSeparate` 组件声明（挂归组的子树是一个描边物体）。描边趟与降采样趟共用同一份代表纹素判据（`PostLineOutlineCommon.hlsl`），像素块归属按物体优先级挑代表纹素，不再固定取块角。

**执行顺序**（创始人 2026-11-26 定：先出第一关画面）：改动前第一关实拍 → 阶段 1（材质换底座，新参数才有落脚处）→ 技巧对齐并出第一关实拍（**已落地**，口径见「落地口径」表）→ 阶段 2 至 5（删除与结构收紧，不改画面）。

**实拍口径**：第一关的游戏内画面只能用 `BattleHudScreenshot.CaptureHeadless` 拍。`docs/images/cloudsea/` 下的图是 Blender 渲染的示意图，不能当作游戏画面的证据。
