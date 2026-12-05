# Shader 归一收敛

> 一句话现状：渲染风格已裁决只留 PostLine，口径转正到 [渲染管线.md](../../技术/渲染/管线/渲染管线.md)；CellShade 线已整条物理删除，记录见 [CellShade线退役.md](归档/CellShade线退役.md)。本文件剩两件收敛项——PirateBase 反壳描边核对、云海效果 shader 命名泛化。

## 详情

### 1. PostLine 二风格去留（已裁决：只留 PostLine）

- 创始人裁决全仓只保留 PostLine（屏后描边线），CellShade 线退役。CellShade 的代码已整条物理删除（渲染特性 / shader / compute / 渲染器资产 / 换装器 / 风格切换），运行期没有可切回的路径。
- 余下的物理删除（材质底座换 ToonLit、删 CellShade 的 shader / compute / 渲染特性 / 换装器 / 相机装配器分支）已完成，记录见 [CellShade线退役.md](归档/CellShade线退役.md)。

### 2. PirateBase 反壳描边核对（老链最后活口）

- `PirateOutlineUnit.mat`（shader = 老链反壳 `PirateOutline`，实际路径 `Assets/Prefabs/PirateCrew/Materials/`）挂在 `PirateBase.prefab` 根物体 MeshRenderer 上；该预制体由 `BattleSceneSetup` 生成并接到 `BattleController.piratePrefab`，是 `crewVisualPrefab` 缺失时的**兜底外观**（正常单位走像素路径的 Crew 预制体）。
- 待实机一眼定性：选中反馈已定为头顶小血条（`SelectionHealthBar`）、单位不再做描边——若该 renderer 仍有画面职责则迁像素路径方案，若纯残留则删材质 + shader（`PirateOutline`）+ 预制引用。

### 3. 云海效果 shader 命名泛化（等第二消费者）

- `PirateCrew/CloudSea/Water` 与 `CloudSeaRain` 走标准前向收件：Water 带 `UniversalForward` 通道，Rain 是不带 LightMode 标签的透明档（`SRPDefaultUnlit`）；不再有 `PixelartTransparent` 专用标签。机制通用、命名是云海品牌名（历史：生于云端漫步场景重做）。
- 其它关卡要水/雨/光柱/彩虹/涟漪时接入成本为零管线改动（写带标签的 pass 或直接复用）。泛化命名（如挪到 `PirateCrew/Fx/Transparent/`）**等特效重做开线或第二个消费者出现时一并做**，涉及 shader 内名 + Resources 文件名约定 + `CloudSeaPath.cs` 契约三处同步，单消费者下不提前抽象。
