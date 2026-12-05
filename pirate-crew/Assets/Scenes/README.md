# 场景目录与装配契约

> 本文件回答一个问题：**这个目录里的场景，内容在哪、由谁生成、改的时候该动谁。**
> 分层总览见 [`docs/技术/架构/架构总览.md`](../../../docs/技术/架构/架构总览.md) §7。

## 一、两种形态：Battle 折叠，菜单/管理屏烘焙为 Screen Prefab 实例

**Battle** 仍是「场景 = 一个 Prefab 实例」：场景文件里只有场景级设置，全部内容在
`BattleRig.prefab`——场景 diff 能读、内容可在 Prefab 模式里单独打开调、Prefab 能被别的场景复用。

**三个菜单/管理屏（MainMenu / LevelSelect / CrewManagement）UI 烘焙**：页面（含设置面板/退出确认/结算模态）由
`Scripts/UI/UiScreenBuilder.cs` 的构建代码在**烘焙期**建成，经 `Editor/MenuScreenPrefab.cs`
烘成 `Assets/Prefabs/UI/*Screen.prefab`——场景 = 相机 + EventSystem + 1 个零覆盖 Prefab 实例，
打开场景即见 UI（Scene/Game 窗口直接预览）。
构建代码仍是唯一真相源，prefab 是派生产物；控制器 refs 由烘焙器序列化接线。
屏内静态文案在运行时从 `Scripts/UI/UiStrings.cs` 回写（Prefab 里的值是编辑期预览），改名只需改文案表。

改 UI 后按屏重烘：主菜单用菜单 `PirateCrew/Scenes/重烘主菜单`（`SceneSetup.RebakeMainMenu`，只重建
MainMenu 场景 + prefab，末尾收口为零覆盖纯实例，不碰 Bootstrapper 与 Build Settings）；船员管理 / 选关用
`PirateCrew/Scenes/重建管理场景`（`ManagementSceneSetup.BuildAll`，连同 Build Settings 登记一起重写，
两屏各自收口）。
整条资产管线的 ArtGate ⑨⑩ 步调的也是这两套，⑪ 步把 Battle 折叠与三屏收口一起做。

| 场景 | 来源 | 内容载体 | 形态 |
| --- | --- | --- | --- |
| `Bootstrapper.unity` | 手摆（组合根 + 视频设置） | 场景本体（**有意不折叠**） | 2 对象 |
| `MainMenu.unity` | `Editor/SceneSetup.cs` | `Prefabs/UI/MainMenuScreen.prefab` 实例 | 相机+ES+1 实例 |
| `LevelSelect.unity` | `Editor/ManagementSceneSetup.cs` | `Prefabs/UI/LevelSelectScreen.prefab` 实例 | 相机+ES+1 实例 |
| `CrewManagement.unity` | `Editor/ManagementSceneSetup.cs` | `Prefabs/UI/CrewManagementScreen.prefab` 实例 | 相机+ES+1 实例 |
| **`Battle.unity`** | `Editor/BattleScenePipeline.cs` 六步子链 | `Assets/Prefabs/PirateCrew/Battle/BattleRig.prefab` | 折叠实例（对象/根数以 `ScenePrefabCollapse` 校验实测为准） |
| `UIShowcase.unity` | `Editor/UiShowcaseSceneSetup.cs` | 场景本体（相机 + `UiShowcaseBoot`，页面运行时自建） | 2 |

> Battle 数字口径（可复现）：对象数 = Prefab YAML 的 `GameObject` 块数
> （`grep -c '^--- !u!1 &' Assets/Prefabs/PirateCrew/Battle/BattleRig.prefab`）；
> 根数 = 载体根 `BattleRig` Transform 的 `m_Children` 条数。

星级图标在烘焙期取 `Assets/Art/Sprites/UI/Glyph_Star.png` 的持久 Sprite（`UiKit.CreateGlyph` 的
编辑器路径），Prefab 直接引用资产；单独打开 `LevelSelectScreen.prefab` 也能看到星标。

`UIShowcase` 是**组件展示实机调试窗口**：内容刻意不折叠——场景里只有相机和一个引导件，
页面由 `UiShowcaseBoot` 引导、`PartsGalleryPage` 运行时自建（组件总表的真件版，全页落在 3:1 艺术像素栅格 +
像素字体），没有需要手维护的 UI 层级。入口：编辑器菜单
PirateCrew/UI/打开组件展示（构建并播放）。

`Bootstrapper` 只有 2 个对象且是入口场景，折它只增加一层间接，**有意保留手摆**。

场景文件里仍然保留的、**不属于 Prefab** 的东西是场景级设置：`RenderSettings`（雾、环境光、
天空盒）、`LightmapSettings`、`NavMeshSettings`、以及 `SceneRoots`。这些本来就必须在场景里。

## 二、Battle 的装配链（六步，顺序是代码）

六步都写在 `Assets/Editor/BattleScenePipeline.cs` 的 `Steps` 表里，**不靠文档背顺序**：

| # | 步骤 | 为什么在这个位置 |
| --- | --- | --- |
| ① | `BattleSceneSetup.BuildAll` | `NewScene(EmptyScene)` 全量重建——它敢扔掉旧场景，因为后面每步都会把该补的补回来 |
| ② | `SceneArtBaker.BuildAll` | 场景套件烘焙：遍历套件注册表（`SceneKitBakeRegistry`，条目 = 挂 `SceneKitBaker` 特性的烘焙器）逐套烘件、写 kit、重建套件清单；任一套件失败则清单保持上一版 |
| ③ | `SceneAssetManifestBuilder.BuildAll` | 场景资产总清单 |
| ④ | `HudMinimapSceneSetup.WireMinimap` | 小地图窗体/内容子树（顶视底图 RawImage + 点位层）/引用增量接线，顺带校正顶视 PNG 导入参数并登记顶视平色 shader；必须在 ① 之后，否则被重建洗掉 |
| ⑤ | `BattleLookupWiring.WireScene` | 运行期查找清退的三条显式接线（`BattleCameraDriver.interaction` / `BattleHud.interaction` / `WaterSimulationDriver.sunLight`） |
| ⑥ | `ScenePrefabCollapse.CollapseBattle` | **折叠**：全部根收进载体根 → 存 `BattleRig.prefab` → 场景只留实例 |

```bash
U="F:/Unity/2022.3.62f1/Editor/Unity.exe"
P="F:/VSCode/pirate-crew-3d-unity/pirate-crew"

# 只重跑 Battle 子链（改战斗场景时的常用入口；日常走运行器：bash tools/headless/run.sh chain battle）
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod PirateCrew.EditorTools.BattleScenePipeline.BuildFromCommandLine -logFile -

# 整条资产管线（材质/字体/音频/角色全重建 + M1/M3 场景 + Battle 折叠）
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod PirateCrew.EditorTools.ArtGate.BuildAll -logFile -
```

**铁律**：`①` 是破坏性重建，**手工摆在场景里的任何东西都会被下一次重跑抹掉**——
折叠之后这条铁律的落点从场景移到了 Prefab：手工调整要写进生成器，或写进 Prefab 并接受
"下一次重跑链会覆盖它"。顺序与步骤数由 `Assets/Tests/Battle/SceneAssemblyContractTests.cs`
冻结，换序会红。

**步骤函数不终止进程**：装配步骤（连同它调用的每个 `BuildAll`）做完自己那步就返回，失败就抛异常；
`EditorApplication.Exit` 只属于顶层命令行入口。步骤里退出进程，等于把「我这步跑完了」说成
「整条链到此为止」——不报错，后面的步骤静默不跑。

## 三、折叠态契约（场景必须保持「纯实例」）

这条契约覆盖 `Battle` 与三个菜单屏（清单在 `ScenePrefabCollapse.Targets`）。两种形态共用同一条
「零覆盖」判据，根的构成不同：

- **Battle**：场景只有载体根 `BattleRig` 的一个 Prefab 实例，0 个裸对象；
- **菜单屏**：场景 = `Main Camera` + `EventSystem` 两个场景级裸根 + 该屏 Prefab 的一个实例。

折叠不是一次性动作，而是一条**要一直成立**的不变量：

1. 场景里**没有内容裸对象**——Battle 是 0 个，菜单屏只允许相机与 EventSystem 两个场景级根；
2. **恰好 1 个 Prefab 实例块**，源指向该场景对应的 Prefab；
3. 实例 **不带任何"非默认"覆盖**——覆盖会把接线/参数散回场景文件，正是折叠要消灭的状态。
4. **实例有没有覆盖，问引擎**：判定用 `PrefabUtility.HasPrefabInstanceAnyOverrides(实例, false)`，
   不在 YAML 文本里列白名单——引擎写实例时总会带几项等值的默认项，文本白名单会把它们误报成覆盖；
   而运行期解析后写回实例的值是真覆盖，文本白名单又看不出来。

为什么这条不变量值得守：折叠后往场景里写字段，等于把"接线知识"从 Prefab 挪回场景文件，
`ScenePrefabCollapse` 的校验会当场报出来，而不是等到某天发现"小地图又空了"。

```bash
# 只读校验（漂移 → 退出码 1）
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod PirateCrew.EditorTools.ScenePrefabCollapse.FromCommandLine \
  -collapseMode verify -logFile -

# 重新折叠（幂等：已折叠的场景会先完全解包再折，不会"实例套实例"）
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod PirateCrew.EditorTools.ScenePrefabCollapse.FromCommandLine \
  -collapseMode collapse -collapseTargets "Battle" -logFile -
```

同一组断言也在 EditMode 测试里跑（`SceneAssemblyContractTests`），
所以「只跑了装配链的一半」「有人往场景里手摆对象」都会当场红。

## 四、Battle 里有什么（三类，实测口径）

折叠不改变这三类的划分——它只改变了"落盘形态"（场景 → Prefab），划分本身照旧：

### (a) 稳定结构 —— 与关卡无关（14 个根）

`Main Camera` / `Directional Light` / `GlobalVolume` / `EventSystem` /
`BattleCanvas`(HUD 全树，含 `BattleHud`、`BattleMinimap`) /
`BattleController` / `TurnManager` / `BattleInteraction` / `BattleCameraDriver` / `TrajectoryPreview` /
`Team0_Red` / `Team1_Blue` / `Terrain`(BattleTerrainView) /
`SceneArt`(+ 子 `Ambient`：RuntimeSceneArt + AmbientDirector)。

### (b) 按关卡参数定尺寸的几何（1 个根）

`Water` 的位置与平面尺寸在装配时按兜底关（云端漫步）烘入，每侧再外扩一圈；`Main Camera` 的出厂机位
同样由竞技场尺寸推出。`Water` 的 Renderer 与 `WaterTessellator` 在烘焙期就禁用，这个物体只是常驻
`WaterSimulationDriver`（水模拟）的宿主——看得见的海面由场景件自带、运行期建（见 (c)）。运行期
`BattleController` 只把 `Water` 的高度设回本局水位，并按实际关卡重配水模拟域、校正远裁剪面
（`SetupBattleEnvironment`）。

### (c) 运行时生成（场景里只有根/容器，内容不落盘）

| 容器 | 生成者与时机 |
| --- | --- |
| `Terrain` | `BattleController` 建关卡源时调 `BattleTerrainView.RenderCollidersOnly`：按逻辑高度场给每个实心采样格建一个隐形碰撞块，只做物理地面，不渲染 |
| `SceneArt` | 开局 `BattleController.RebuildSceneArt` → `RuntimeSceneArt.RebuildFor(关卡号)`：按关卡资产的摆位表取 pieceId，经套件清单（`LevelSceneKitCatalog`）查到 prefab 实例化 |
| `Team0_Red` / `Team1_Blue` | `BattleController.SpawnTeams` 按关卡出生表实例化单位 |
| `BattleController` 下 | 弹体在发射时实例化 |

**切分原则**（改装配脚本前先对齐这条）：Prefab 持"结构 + 相对关系 + 资产引用"，外加一层**出厂兜底值**；
装配期不造内容；运行期只造"内容"（地形碰撞块、场景件、队伍，见上表）。

出厂兜底值是尺寸类的序列化值，**确实在 Prefab 里**，各管各的：

| `BattleRig.prefab` 里的字段 | 出厂值来源 | 运行期谁重配 |
| --- | --- | --- |
| `Water` 的位置 / 缩放 | 兜底关图幅 + 外扩 | XZ 与尺寸不重配；`BattleController.Start` 只把高度设回本局水位 |
| `Main Camera` 的机位 / 远裁剪 | 兜底关图幅推出的全场档 | `BattleCameraDriver` 接管位姿并切基准档；远裁剪面由 `SetupBattleEnvironment` 按本关校正 |
| `WaterSimulationDriver` 的域心 / 域边长 | 组件默认值，与本局图幅无关 | `SetupBattleEnvironment` 按本局图心与跨度重配，障碍掩码按本局地形实时烘 |
| `BattleMinimap` 的 `arenaWidth` / `arenaDepth` | 布局未生效时的回落值 | Start 时按本局图幅覆盖（`ApplyLevelContext`） |
| `AmbientDirector` 的 `arenaWidthCells` / `arenaDepthCells` | 装配期写入的兜底关瓦片数 | **不重配**：`groundPlane` 未接线，运行期吃的就是这份烘入值 |

所以要守的不是"Prefab 里没有关卡数据"，而是两条：内容不许烘进 Prefab；新增按关卡变化的字段时，
要么接上运行期重配，要么写明它只对兜底关成立。

## 五、改这个目录前先跑什么

```bash
# 转储当前场景接线（人读 txt + 机读 tsv + 统计 summary），产物默认落仓库根 external/scene-audit/
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod PirateCrew.EditorTools.SceneWiringAudit.DumpBattleFromCommandLine -logFile -

# 折叠前后的比对要加 -sceneAuditStripRoot <载体根名>，两侧路径才对齐
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod PirateCrew.EditorTools.SceneWiringAudit.DumpBattleFromCommandLine \
  -sceneAuditOut "<绝对目录>" -sceneAuditStripRoot BattleRig -logFile -

# 比对两次转储
"$U" -batchmode -nographics -quit -projectPath "$P" \
  -executeMethod PirateCrew.EditorTools.SceneWiringAudit.DiffFromCommandLine \
  -sceneAuditDiff "a.tsv;b.tsv" -logFile -
```

**改前 dump 一份、改后 dump 一份、Diff 一次：每条差异都必须能解释**（新增/删除/字段指向变化）。
这条流程是场景结构改动的验收标准，不是可选项。

日常走一键版：编辑器菜单 **PirateCrew/Audit/场景快照存档（Battle，自动比对上次）**（另有
「当前打开场景」版）——转储落进 external/scene-audit/`<场景名>`/`<时间戳>/`，并自动与同场景
上一次快照 Diff，摘要写在本次快照目录的 `diff-vs-<上次时间戳>.txt` 里。改动前快照一次、
改动后快照一次，即完成上面的验收流程；Battle 快照按载体根剥壳，折叠前后的快照可直接互比。

快照本体落在 gitignored 的 external/ 下，按工作台公约过期即弃、不入库；需要留档的是
**比对结论**——把「哪条差异、为什么」写进对应任务文档或交接档，而不是囤转储文件。

## 六、调试场景入口（开发构建）

主菜单的「调试场景」钮弹一张清单窗：**关卡**一组（关卡资产表全部关卡，点行 = 待战槽 + Battle）
+ **场景**一组（Build Settings 里登记、除五个外壳场景外的全部场景，点行 = 直接切场景）。

- 清单不另维护名单：场景行来自 `SceneUtility.GetScenePathByBuildIndex` 遍历登记表；分组、命名、
  排除规则在 `Scripts/UI/Debug/DebugSceneCatalog.cs`（纯 C#，契约测试 `DebugSceneCatalogTests`）。
  新场景登记进 `Editor/Build/BuildScenes.cs` 就出现在清单里，不用改 UI。
- 五个外壳场景（Bootstrapper / MainMenu / Battle / CrewManagement / LevelSelect）不进清单：
  它们是流程节点不是可跳目的地（Battle 要带待战关卡）。
- 「调试场景」「调试面板」两钮只在编辑器 / 开发构建存在：「调试场景」钮与清单窗由
  `MainMenuController.Awake` 运行时追加，**不进 Prefab**（发行包既无按钮也无清单窗）；
  「调试面板」是原来的调试菜单启动器（组件实摆 / 新建精灵 / 菜单栏 / 陈列廊）。
- 重烘主菜单：菜单 `PirateCrew/Scenes/重烘主菜单`，或无头
  `-executeMethod PirateCrew.EditorTools.SceneSetup.RebakeMainMenu`（只重建 MainMenu 场景 + prefab，
  不碰 Bootstrapper 与 Build Settings）。

实机图：[主菜单](../../../docs/images/ui-debug-scenes/mainmenu.png) ·
[清单窗](../../../docs/images/ui-debug-scenes/debugscenes.png)（1920 屏抓，艺术画布 960×540）。
