# Windows Demo 构建

**只在创始人明确要包时交付。** 交付版本取请求时最新稳定 `main`；不要等未验证代码进主线，也不交付 `dev` 的开发中间态。常规迭代走内部验证，试玩和录制不在循环中。见[构建与发布手册](../项目/构建与发布手册.md#1-出包)。

接到请求时记录 `git rev-parse --verify refs/heads/main` 的完整输出为环境变量 `DELIVERY_MAIN`。从指向该提交的干净检出根目录运行（Git Bash）。下列检查防止在研发树误打包；原主工作树若有未提交文件，不清理、不带入。

```bash
set -eu
: "${DELIVERY_MAIN:?请先记录接到请求时的稳定 main 完整提交号}"
test "$(git rev-parse HEAD)" = "$DELIVERY_MAIN"
git merge-base --is-ancestor "$DELIVERY_MAIN" refs/heads/main
test -z "$(git status --porcelain --untracked-files=all)"
stamp="$(git rev-parse --short HEAD)-$(date +%Y%m%d-%H%M%S)"
out="external/build/demo/$stamp/win64"
bash tools/headless/run.sh build CheckersBrawl.EditorTools.BuildSystem.BuildScript.BuildFromCommandLineArgs \
  -buildFlavor release -buildTarget win64 -buildScenes demo -buildScriptingBackend mono -buildNoZip -buildClean \
  -buildOutput "$out" -buildReport "external/build/demo/$stamp/build-report.json" \
  -buildCommit "$DELIVERY_MAIN" -buildBranch main
```

交付取干净构建。核实报告中的 `gitCommit` 等于 `DELIVERY_MAIN`、`gitBranch` 为 `main`；若构建前主线已前移，仍按接单时锁定的提交，不切换到未经本次核对的源码。增量命中有时只给出成功状态，实际打入资源表为空，此时报告为 Rejected；不能以日志里的 Build Successful 或存在 exe 代替。换全新输出目录并使用 -buildClean 重建，只操作自己的隔离工作树。

在已导入且依赖包缓存齐全的工作树可离线执行；刚开的工作树缺少锁定的 Git/UPM 包缓存会在 Unity 打开时失败，与打包开关无关。使用已激活的项目 Unity 和 Windows Mono 播放器模块。构建会按发布预设写入 PlayerSettings，适合独立干净工作树。

`demo` 只有 Bootstrapper → MainMenu/Battle/CrewManagement/LevelSelect；选关仍在正式 Battle 装配各自关卡资产，独立图鉴、实验场、截图试点不进场景集。不重写编辑器的 Build Settings；常规 release/development 场景集与 ZIP 默认不变。Release 不显示开发菜单；普通双击进主菜单，`-bootBattle` 仅在显式传参时走同一个正式 Battle，不能用它代替双击启动检查。

构建成功后直接运行 `win64/CheckersBrawl.exe`，可双击启动，交付保留同目录 Data 和 DLL，不单取 exe，也不生成 ZIP。输出目录必须是新的或空的；报告列出实际入包的大资源与被拒绝项，用于核对图鉴/实验资源夹带，不以源文件大小代替包体。共用的运行时材质、菜单图和玩法预制体应保留。当前 Demo 没有登记正式游戏录音，遇到 `Resources/CheckersBrawlAudio` 下的声音或实际入包的非外壳场景会拒绝，不会自动删除资产；正式录音投产时同步更新该 Demo 打包审计规则。

验收以**实际 exe**为准：脱网普通双击到主菜单，确认无图鉴/开发入口，从选关进入一场正式对局 → 能操作 → 能结算；同时看 `build-report.json` 的场景、`result`、`forbiddenPackedAssets`、大资源和 `Player.log`。包内关卡玩法是否成熟由项目的 Demo 验收负责，不由打包成功替代。

## 单局人机观察

普通双击不会记录对局。玩家明确选择开一局并记录后，在同一发行目录以 `-bootBattle 8 -duelRecord <单局键>` 启动实战；`8` 是千嶂飞练，红方是人、蓝方是电脑。键为 8–62 位 ASCII 字母、数字、短横线或下划线；每次用不同键，例如 `ink-日期时间`（把日期时间换成数字）。不接受任意文件路径，也不覆盖旧记录。

- 本次进程的存档与正常游戏隔离，记录只覆盖第一局，写到 `%LOCALAPPDATA%\CheckersBrawl\Duels\match-<单局键>\battle.tsv`。只记对局事件，不录桌面、按键、音视频，不上传。结算后停写；非正常结束的记录不能当作结算。
- 左键选红棋；可先跳再用同一枚棋子的道具，直接用道具则结束该轮行动。P 暂停，Esc 依次取消当前操作、取消选中、请求离场；从命令行直达的关卡没有上一页，离开时回主菜单。
- 在工程根用 `py -3.12 -X utf8 tools/playtest/summarize_duel.py "<明确指定的单局 battle.tsv 路径>"` 只读汇总。日志秒数是局内时间，不是人在等待的墙钟时间；事件前后相邻不能证明命中归因，缺少二次动作记录也不能推断用户意图。
- 发布自检单独运行：`-batchmode -bootBattle 8 -duelRecord check-ink-<唯一数字> -duelProbe` 并指定本机日志。批处理、专用键前缀、探针开关三者同时成立，才由测试程序代红方发起一次合法行动并让过后续回合。检查实际结算栏、回到主菜单且历史为空、退出码零；这不是玩家试玩，也不证明点击区域没有遮挡。真人启动绝不加探针参数。
- 菜单实机探针只在同一组自检开关上额外加 `-duelFromMenu`：`-batchmode -bootBattle 7 -duelRecord check-menu-<唯一数字> -duelProbe -duelFromMenu`。关号仅定位实际选关行，启动仍是主菜单；从现役按钮进入、滚动列表并经 UGUI 命中选关，保留原实战探针首发/CPU/结算，然后点击真实按钮回选关与主菜单。以 `[LocalDuelMenu] success=true`、输出目录与退出码零为准；自检每次随机后缀隔离存档，并保留原因日志。

## Windows 冒险流程（只用于内部验收）

普通包不包含测试类。验证暂停、认输和新开局要另起一份专用 EXE，不能给普通包拼接参数冒充。这是内部的隔离验证，不是创始人请求的普通包。仅复用首段的构建参数格式；不要套用交付专用的 `DELIVERY_MAIN` 或伪标 `-buildBranch main`，按测试检出的真实完整 SHA 和分支写报告，另改三项：

* 入口为 `CheckersBrawl.EditorTools.BuildSystem.BuildScript.BuildWindows64AdventureQaFromCommandLineArgs`。
* 输出为 `temp/internal-qa/<新批次>/win64`，报告为 `temp/internal-qa/<同批次>/build-report.json`。整个批次目录必须尚不存在；保持 Release / Demo / Win64 Mono、全清构建、不压缩。只给本次 BuildPlayer 注入 `PC3D_WIN_ADVENTURE_QA`，不写全局 scripting defines。
* 验证对象是 `CheckersBrawl-AdventureQA.exe`，不是可交付的 `CheckersBrawl.exe`。测试进程串行、隐藏，在自己的批次里各写独立 `-logFile`，不要占用玩家窗口或真实进度。

```text
-batchmode -force-d3d11 -screen-width 1280 -screen-height 720 -screen-fullscreen 0
-duelProbe -duelFromMenu -bootBattle 1 -duelRecord check-adventure-<本次唯一标识>
-duelAdventureProbe
```

1. 先**省去最后一项**做负例。要求 `refused_before_save`、退出码 45，不能进入服务装配或菜单。入口和备用启动都要拦住；只检查一条报错不足以证明安全退出。
2. 再用新键和所有参数做正例。要求 `guard=isolated_before_save` 先于装配；实际从主菜单进冒险，用真射线、库存、对手回合，走 Esc 原消费路径并先取消，再确认放弃；结算返回，再从全新一局进入首战。退出码 0 和 `success=true result=conceded_not_cleared` 是这条受控流程通过，不是自然败退或通关。它不发送操作系统按键，不测物理键盘。

## 极夜转镜取样

普通包的 L6 菜单探针额外传 `-duelOrbitProbe`，有图形设备，1280×720，不能加 `-nographics`。仅从该次 `[LocalDuelOrbit]` 给出的路径读取 `snow-orbit.csv` 和 `snow-orbit-summary.txt`。同位置、同视幅、相近方位比较静止和转动，分开有无小地图。每个有效样本只允许主相机一次开始/结束、一次 PostLine；没有真实渲染、重复或覆盖不足须标无效。CPU 提交用时不等于 GPU 帧时、显示器帧率或真人流畅度。

无显示循环的机器可在以上参数外再加 `-duelOrbitOffscreen`。这是明确分开的离屏试验，不是显示器帧率或真人实测。只在第 6 关、真实菜单路径和有效隔离标志齐全时进入；沿用正式场景主相机和 PostLine 画面，停止自动绘制、复用一个 1280×720 目标。先写无效预检，首次单相机提交必须完整，异步读回也须非空且不是纯色。设备丢失、回读无效、重复提交或缺测时停止并留失败原因，不重复冲击图形设备。只读本次日志指向的隔离目录；常规验收不要加这两个取样标志。

## 运行时地形碰撞与正式入口验收

Battle 场景的各关地形由套件真实件上的 `TerrainSurfaceMarker` 声明，播放器进入战场才生成 MeshCollider。不能以编辑器里能站、FBX 入包报告有文件或场景可见代替可站证明。若碰撞引用的是 FBX 子网格，`ModelImporter.isReadable` 必须开启（同一个 FBX 的子网格共享导入设置）；独立碰撞网格也应保留可读 CPU 数据。套件注册表按真实引用固化，Release 预检逐标记阻止缺件、无地形及不可读碰撞源。与判定无关的背景、实验场和摆设不打开全局读写。

正式战场在组队之前应用关卡环境。碰撞或装配失败发 `BattleEvents.SetupFailed`，不是开局、胜负或战败；不刷新比分/扣额度、不启空回合。有退回页面走返回栈，直启且无栈回主菜单，不压失败战场回栈。

验收顺序：

1. EditMode `ReleaseTerrainMeshImportTests` 检查正式目录的实际碰撞网格引用，包括初始休眠的交换机活动平台。
2. PlayMode `ReleaseMapReentryTests` 经主菜单选交换机、换图热座、重回自由战，查真实棋子站面/镜头/局别与旧海岸活物；同时注入缺套件，查错误一次、没有伪胜负、安全回选关、恢复后重进。
3. Windows Release 同一新构建至少走 L7 的菜单路线和直接开战探针。诊断以真实出生、回合/结算以及没有 `CollisionMeshData ... non-accessible` 为准。探针只代表自动路径，不能顶替手动按键、导航与可读性验收。
