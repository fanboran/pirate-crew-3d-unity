# Shader 归一收敛

> 一句话现状：两项都已收口。CrewBase 兜底方块迁到 PostLine 布料材质，旧反壳 shader 与材质删除；云海 shader 命名等第二个消费者，不提前抽象。

## 详情

### 1. PostLine 二风格去留（已裁决：只留 PostLine）

- 创始人裁决全仓只保留 PostLine（屏后描边线），CellShade 线退役。CellShade 的代码已整条物理删除（渲染特性 / shader / compute / 渲染器资产 / 换装器 / 风格切换），运行期没有可切回的路径。
- 余下的物理删除（材质底座换 ToonLit、删 CellShade 的 shader / compute / 渲染特性 / 换装器 / 相机装配器分支）已完成，记录见 [CellShade线退役.md](归档/CellShade线退役.md)。

### 2. CrewBase 反壳描边（已删除）

- `CrewBase.prefab` 是正常单位视觉预制体缺失时的**兜底方块**；`BattleController.crewVisualPrefab` 在现役 `BattleRig.prefab` 已接线，正常游戏不显示它。
- 兜底方块现在复用 `Art/Materials/Crew/CrewTeamCloth.mat`（PostLineToonLit）；阵营色/受击白闪仍由 `UnitOutlineBinder` 写 `_BaseColor`。
- 旧链 `CrewOutline.shader` 与 `CrewOutlineUnit.mat` 已删除；`BattleSceneSetup` 不再创建老材质，`AmbientLibrary.OutlineShaderName` 一并移除。

### 3. 云海效果 shader 命名（不单独做）

- `CheckersBrawl/CloudSea/Water` 与 `CloudSeaRain` 是通用透明效果，只是名字带云海品牌；当前唯一消费者是云端漫步，没有第二个消费者。
- 泛化命名要同步 shader 内名、Resources 文件名约定、`CloudSeaPath` 契约三处；等第二个消费者或特效重做开线时随新命名一起做，不作为待办挂账。
