# 像素化素材与装配（Pixelart）

> 本工程只有一条渲染路径：**PostLine（屏后描边线）**。本文件夹是这条路径在 `Assets/` 下的
> **素材与编辑器装配**落点——物体材质、场景搭建器、渲染器安装器。渲染口径、着色数学与
> 静默失效点见 [`docs/技术/渲染/管线/渲染管线.md`](../../../docs/技术/渲染/管线/渲染管线.md)。
>
> 运行时 C# 因为程序集边界**必须**留在 `Assets/Scripts/`（理由见 §2）；它按职责分离，
> 本文件 §3 给出「要改什么、去哪找」的单一来源表。

## 1. 目录（AssetDatabase 路径）

| 子目录 | 装什么 | 谁产出 |
| --- | --- | --- |
| `Materials/` | 像素场景的物体材质（`.mat`）。以 `CheckersBrawl/PostLineToonLit` 为本体，色带/抖动/影调/边缘光/描边优先级由 `PixelartMaterialFactory` 的配方写入；例外是两张机械示范海面材质——`MechDemo_SeaSurface.mat`（`CheckersBrawl/CloudSea/CloudSeaClearWater`）与 `MechDemo_SeaDeepFlat.mat`（URP Unlit） | 编辑器装配器与配方同步工具 |
| `Editor/` | **编辑器专用脚本**（`Assembly-CSharp-Editor`，不进播放器）：`PixelartStageKit`（材质、太阳、环境、相机的共用件）、各场景搭建器、`PostLineInstaller`（渲染器与管线材质安装）、`PixelartScenesRebuild`（角色与像素场景全量重烘） | 手写 |

**渲染器与管线材质不在这里**：屏后描边渲染器资产是 `Assets/Settings/URP/PostLine_Renderer.asset`，
三张管线材质在 `Assets/Art/Materials/PostLine/`，shader 在 `Assets/Resources/PixelartShaders/`。
三者都由 `PostLineInstaller` 装配，不要手工改索引或槽位。

## 2. 刻意留在外面的东西（改动前先看这里）

| 东西 | 位置 | 为什么不在本文件夹 |
| --- | --- | --- |
| 运行时 C#（相机装配 / 材质配方 / 取景表 / 换算） | `Assets/Scripts/CheckersBrawl/Rendering/Pixelart/` | 属于 `CheckersBrawl.Rendering` 程序集；挪出该目录会掉进 `Assembly-CSharp`，而 `CheckersBrawl.Gameplay` 是按程序集名引用它的 |
| 屏后描边链（四趟后处理 / 环境下发 / 物体编号） | `Assets/Scripts/CheckersBrawl/Rendering/PostLine/` | 同上 |
| 渲染名字契约（shader 名 / 全局名 / 材质属性名 / 渲染器名） | `Assets/Scripts/CheckersBrawl/Rendering/RenderGlobals.cs` | 字面量只允许出现一次；`Assets/Tests/Rendering/RenderGlobalsContractTests.cs` 扫 `Assets/Resources/PixelartShaders/` 下全部 shader 源，C# 侧拼错或 shader 侧改名当场红 |
| shader | `Assets/Resources/PixelartShaders/` | 由 Resources 持有、经 `PixelartShaders` 取用——只靠 `Shader.Find` 的 shader 在播放器里会被构建剥离 |
| 像素场景 | `Assets/Scenes/Pixelart/` | Unity 场景必须在 `Assets/Scenes/` 的二级目录下；固定场景名在 `Core/SceneNames`，关卡试点场景名与进 Build Settings 的名单由取景表 `PixelartLevelScene` 派生（`Editor/Build/BuildScenes` 只是转手） |
| 出图入口 | `Assets/Editor/BattleHudScreenshot.cs`（`CaptureHeadless`） | 与战斗 HUD 出图同一条链；必须带图形跑，`-nographics` 不编译 shader |

## 3. 单一来源表：值不在这里抄

| 想找什么 | 单一来源 |
| --- | --- |
| 像素档位（一个艺术像素占几个屏幕像素）、俯角/方位 | `PixelartPilotScene`（`PixelScale` / `PitchDegrees` / `AzimuthDegrees`）。**俯角也是游戏内相机的来源**：`CameraFraming.BasePitchDegrees` 直接引用 `PitchDegrees`，`BattleCameraDriver` 的基准俯角取自它 |
| 基准可见米数、裁切放大档位（上下限 / 步进 / 平滑）、可见米数 ↔ 每像素世界尺寸的换算 | `PixelScaleContract`（纯函数，无头验证台可直接跑） |
| 关卡试点的场景名 / 构图中心 / 方位角 | `PixelartLevelScene`（一行一个场景：可玩关 1–99 归 `Kind.Playable`、美术试点 201–299 归 `Kind.ArtPilot`；装配器与出图脚本共用，含 `ShotPrefix` 与 `CameraDistanceFor`） |
| 画布尺寸、相机装配、缓冲分配 | `PixelartCameraRig` |
| 全局名、材质属性名、shader 名、渲染器名 | `RenderGlobals`（**唯一登记处**，别在别处写字面量） |
| 后处理四趟的顺序与产物 | `PostLineRendererFeature`（降采 → 描边 → 合成 → 锐利放大） |
| 逐材质配方（色带档数 / 抖动 / 影调乘色 / 边缘光 / 像素块归属 / 不描边） | `PixelartMaterialFactory` |
| 场景装配共用件（材质、太阳、环境、相机） | `PixelartStageKit` |
| 场景序列化契约（像素档 / 环境光 / 主光） | `PixelartSceneContract`；装配器写入、契约测试读场景 YAML 比对 |
| 渲染器与管线材质安装 | `PostLineInstaller.Install` |
| 出图档位与环境变量 | `BattleHudScreenshot`（代码注释登记全表） |

## 4. 怎么跑（全部 batchmode，一次只跑一个 Unity 进程）

```bash
U="F:/Unity/2022.3.62f1/Editor/Unity.exe"
P="F:/VSCode/pirate-crew-3d-unity/checkers-brawl"

# ① 装配 PostLine 渲染器与三张管线材质（幂等；两档 URP 资产写同一索引）
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod CheckersBrawl.EditorTools.PostLineInstaller.Install -logFile -

# ② 重烘角色与常用像素场景（角色网格/材质/预制体 + 试点场 + 关卡试点 + 角色镜头调试场）
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod CheckersBrawl.EditorTools.PixelartScenesRebuild.FromCommandLine -logFile -
```

角色探针场、几何标定场、资产特写场各有独立装配器：编辑器菜单
`CheckersBrawl/Pixelart/…` 或 `CheckersBrawl/像素探针/…`，也可用同名 `-executeMethod …BuildAll`。
它们不在 `PixelartScenesRebuild` 的范围内，改了共用件后按需逐个重跑。

出图走带图形设备的 batchmode（`-nographics` 不编译 shader）；发行包与编辑器 `CaptureHeadless` 是同一条链。
日常入口是仓库根的脚本，环境变量全表见 `BattleHudScreenshot.cs` 头注释：

```bash
bash tools/scene-review/capture.sh <名字> PC3D_CAPTURE_LEVEL=1   # 产物落 <仓库根>/temp/scene-review/<名字>/
```

## 5. 档案与口径

- **实现口径 / 静默失效点**：[`docs/技术/渲染/管线/渲染管线.md`](../../../docs/技术/渲染/管线/渲染管线.md)。
- **取景与像素档的裁决史**：`git log` 与 `docs/项目/待办/` 的归档记录；本文只写现役口径，不抄沿革。
- 新写的物体 shader 一律自带标准前向通道（`UniversalForward`）。
