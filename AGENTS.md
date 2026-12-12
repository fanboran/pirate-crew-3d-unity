### 注意事项

- **AGENT 最怕反者道之动**：不想让 AGENT 做什么，就连提都不要提，否定都不要否定。
- 使用中文回答问题，用中文写提交信息和 Git 日志。
- **出图一律给可点击链接**：回复中提到任何生成/导出的图片，必须写成 Markdown 链接（Windows 绝对路径用 `file:///F:/.../x.png`），不能只给纯文本路径。
- 参照游戏（Nitrome《Mutiny》/「海盗军团抢宝藏」）只作灵感库——只是灵感来源的游戏恰好是海盗题材，**本作无海盗/航海题材**；玩法借概念，地图/关卡一律自研。
- 角色模型不许改——现有程序化低模单位就是最终风格。
- 视觉改动的验收产物直接嵌在对话里（GIF / 对比图用 `![](file:///F:/...)`），不要只给路径；改完先出图给创始人看，再补验证；作废的抓帧、旧版 GIF 当场删。
- 耗时的活先说一声、放后台：烘场景 / 出包 / 全套测试都是分钟级命令，跑之前跟用户说一句，并用后台执行，别让他对着卡住的终端等；能靠读文件或秒级指令回答的问题就别跑费事的命令；等无头任务用后台完成通知，避免 `sleep` 轮询。
- 场景/环境建模走 Blender——凡带主题地形、建筑、山石、机关的场景资产一律由 Blender 无头管线建模后导入（`tools/blender/scene/`，FBX 入 `Assets/Art/Models/SceneKit/`），必须具有有机轮廓与多层结构细节；极简纯白模片只限无主题的纯材质/物理特性展台，不得在 C# 里用基础几何积木拼凑主题造物。
- 克制与例子纪律：创始人举出的视觉或机制例子用于校准质感方向，不把单个例子扩写为必做清单或无差别全局默认；高表现力效果（如流动炫彩/黑白描边、剧烈涌浪、镜头炫光等）须绑定明确场景基调或游戏语义（Buff、稀有度、掉落物、特定气候关卡）克制启用，保持作品内自然要素（如体积云、深度接触水体、真阴影）视觉语言统一。
- 视觉探索先精做 1~2 件样板过目，认可后再扩量；未过质量门禁的积木毛坯不交付。定案口径与踩坑直接修订进对应真源文档并清除过时表述，不依赖原始聊天记录或外部零散笔记传话。
- 应用图标走海报流水线的「红色单位头像」档：`PosterCapture.CaptureRedUnitHeadless` 出图 → `tools/poster/unit_icon.py` 写回 `checkers-brawl/Assets/Art/Textures/AppIcon.png`（口径见 [docs/技术/渲染/海报流水线.md](docs/技术/渲染/海报流水线.md)）；`tools/blender/icon/` 是备用管线。
- 被文档引用的图与档案包入库到 `docs/images/`。
- 渲染管线：**等距像素卡通**，唯一渲染路径 = **PostLine**（屏后描边线；CellShade 线已退役并删除，口径见 [docs/技术/渲染/管线/渲染管线.md](docs/技术/渲染/管线/渲染管线.md)）；新写的物体 shader 一律自带标准前向通道（`UniversalForward`）；3D 物理用内置 PhysX，寻路用 AI Navigation 包（NavMesh）。
- 任务描述不清或与架构原则冲突时主动提问，不做危险假设。
- 每次动手（改文件 / 跑命令 / 写文档）前，先用自己的话复述用户要求并预告接下来的动作与落点（改哪个文件、跑哪条命令、预期结果），让用户能当场发现理解偏差，不闷头执行。多步任务按阶段分段预告。
- **创始人纠正后先对齐再执行**：复述理解 + 拟执行动作给创始人过目，确认后才动手；过目内容对应他所纠正/询问的事，不夹带无关项。**豁免**：独立任务分支（worktree）上的改动直接执行、无需过目；仅主分支上的直接改动才需先过目。

### 复刻与参考参数纪律

- **先回读第一手资产，再谈“抄不到”**：复刻/对标类任务（水体、渲染、手感等）的参数优先从发行包序列化数据（UnityPy 读 `level0` / `sharedassets*` / `Refs`）、compute/shader 反汇编、C# 方法体回读。某一种元数据工具解不出，不等于参数不存在，不得据此直接自推。玩法/地图仍按上一条自研；本条只约束技术参数与显示定标。
- **参数对账表是单源**：每项原作参数登记「原作值 / 证据位置 / 本仓值 / 契约测试」。能静态恢复的必须对齐；确属运行时状态、静态不可恢复的，标「自推/不可恢复」并写理由。
- **禁止用自推参数盖原作偏差**：改参数前先跑对账；发现原作值与本仓不一致时先修原作值，不得用加阻尼/改波幅/改地形去掩盖。
- **验收标准**：契约测试 + 量化指标（如岸线 η 落差、质量/水位稳定）优先；成片只做最终确认，“比上一版好看”不算收口。
- **诊断先小后大**：先用早期转储/参数日志定位模拟层，再跑完整 capture；不要用渲染画面反推模拟参数。
- **场景设计与模拟参数分开**：地形剖面、布景、相机构图是本仓场景设计；g / 格距 / 速度上限 / 平流 / 阻尼 / 波幅等原作参数不得随手改。

### Git规范

- Git 提交格式：`类型(模块): 描述`，示例：`feat(checkers_brawl): 实现舰船接舷战状态机`。
- 查 GitHub 上的代码/仓库/README 用 WebFetch 或 `git clone --depth 1`；**不要用匿名 `curl` 硬打 `api.github.com`**（匿名限额 60 次/时，触发限流后连正常诊断都会被污染）。

### 调试规范

- Unity 编辑器路径：`F:\Unity\2022.3.62f1\Editor\Unity.exe`。
- **无头验证首选分级运行器**（单飞锁 / 日志落 `$TEMP` / 失败自动摘 error / `open`+`test` 两档 30 分钟结果缓存）：
  ```bash
  tools/headless/run.sh <open|test|build|chain|harness|bridge|menu|unlock> [参数]
  ```
  - `open` — 整工程可打开验证（分钟级）。**只在改了 manifest / Packages / ProjectSettings / 程序集定义 / .meta 结构后跑**；仅改 C# 或资产内容用 `harness` 档。
  - `test [EditMode|PlayMode] [过滤器]` — Unity Test Framework，默认 EditMode。过滤器是**测试名子串**（如 `BattleSceneWiringTests`），可只跑一块；纯 C# 域测试优先 `harness` 档（秒级）。
  - `build <类名.方法名> [透传参数…]` — 无头构建/烘培（如 `BuildScript.BuildFromCommandLineArgs`），建议后台发起。
  - `chain <链名|步骤列表> [透传参数…]` — 一次 Unity 启动按序串跑多步 Editor 装配，省掉每件一次冷启动；链名在 `HeadlessChain` 注册表里定义（`full` / `battle`）。**不带缓存**——装配会改场景/资产。
  - `harness <All|Data|Combat|DataEditor|Battle|Runtime> [过滤器…]` — 代理 `external/harness/run.sh`，不开 Unity、绕开 Library 独占锁。
  - `bridge <命令>` / `menu <菜单路径>` — 驱动**常驻编辑器**（`CommandBridge.cs`）执行命令：`ping` / `state` / `refresh` / `recompile` / `call <类全名.方法名>` / `chain <链名>` / `menu <菜单路径>`，不启动 Unity、不抢锁；编辑器没开本工程时明确报错，不会静默。
  - `unlock` — 清 `Temp/UnityLockfile` 僵尸锁的兜底；有 Unity 进程在跑时拒绝。
  - 出图（抓帧）不在运行器里——它各档一律 `-nographics`；出图走 `bash tools/scene-review/capture.sh`
    （零参数 = 基准图 `temp/scene-review/canonical/battle.png`；变体必须带名字，目录带参数名标记；
    放大用 `PC3D_CAPTURE_ZOOM=<连续倍数 1–4>`（管线内缩放，与游戏同一套）；无头 Unity 带图形设备，打印 Shader error 条数；GIF / 拼图 / 对齐比分用同目录三个脚本）。
- 启动次数是成本，用例数量不是：单次 Unity 冷启动 ≈2.5 分钟，而 EditMode 1300 条用例本体只要 ≈16 秒，同 HEAD + 同工作区重跑命令即命中缓存（强制真跑加 `PC3D_NO_CACHE=1`）。一次验收**不默认 open/EditMode/PlayMode 三档全跑**；按改动面选档的口径见 [docs/技术/无头验证与启动成本优化.md](docs/技术/无头验证与启动成本优化.md) §6。
- **测试按需跑，严禁例行化；完工即报**（创始人 2026-10-08 定）：改完就报完工，不拿测试当完工的前提，不让创始人等测试。默认不跑测试；交付只需要两样——改完能编译，和改动直接相关的那几条测试过（按测试名过滤，只跑那一块）。全量（验证台 All、EditMode / PlayMode 全量、装配链）只在大删除、大重构之后跑一次，跑之前先说要跑什么、为什么、大概多久，由创始人定。文档 / 图 / 改名 / 注释 / 明确的加性代码一律不跑。子代理一视同仁：任务书里默认不写全量验收，协调者不在子代理跑完后再补跑一遍。把「改完随手跑一遍」「再跑一遍兜底」当默认动作，是让创始人干等的浪费。
- 直接调 Unity 的等价命令（不经运行器手动跑时）：
  ```bash
  # 无头验证项目完整性，退出码 0 = 工程可打开
  "F:/Unity/2022.3.62f1/Editor/Unity.exe" -batchmode -nographics -quit -projectPath "F:/VSCode/pirate-crew-3d-unity/checkers-brawl" -logFile -
  # 无头跑测试（PlayMode 把 testPlatform 换掉；test-results 写系统临时目录，跑测产物不落 external/）
  "F:/Unity/2022.3.62f1/Editor/Unity.exe" -batchmode -nographics -projectPath "F:/VSCode/pirate-crew-3d-unity/checkers-brawl" -runTests -testPlatform EditMode -testResults "$TEMP/pc3d-test-results.xml" -logFile -
  ```
- **batchmode 铁律**：必须显式带 `-projectPath` 且加 `-nographics`。缺 `-projectPath` 会打开 EditorPrefs 里的"最近工程"（可能污染/锁住别的项目——本项目曾因此产生杀不死的僵尸进程卡住 `Temp/UnityLockfile`，只能重启机器清理）；验证类命令一律加 `-nographics`（当前环境不加时曾在 GfxDevice 创建处卡住）；唯一的例外是出图——`capture.sh` 必须带图形设备，由被调方法自行退出。一次只跑一个 Unity 进程。
- 无头验证台（不入库）：`external/harness/` 用 `dotnet` 引用 Unity 已编译程序集 + NuGet NUnit，**不启动 Unity 就能编译工程源码并跑纯 C# 测试**，多 agent 并行时绕开 Library 独占锁。边界：`GameObject` / `MonoBehaviour` / `ScriptableObject` 的实例化走原生 `ECall`，脱离 Unity 运行时必抛 `SecurityException`；所以战斗数值/回合规则这类核心逻辑**刻意写成纯 C# 静态类**以便无头测试，MonoBehaviour 胶水层仍由 batchmode 收口。用法与手工副本配方（必须显式传 `-p:ProjectRoot`，否则副本反查不到工程根会"0 错误"空转）详见 `external/harness/README.md`。
- 验收优先不出包
- 尽量不要靠模拟点击
- 用户电脑会睡眠（创始人要睡觉、会离开）：后台任务和子代理的墙钟时长里含睡眠时间，不能据此判断「跑得慢」或「卡死」，也不要当异常写进汇报；通宵挂机的任务被睡眠打断后，醒来先看进程和日志，再决定续等还是重跑。

### Worktree 公约（并行分支工作台）

- 独立任务一律开 worktree 干：`git worktree add temp/<目录名> -b <分支名>`。worktree 统一放仓库根 `temp/` 下（已被根 .gitignore 的 `[Tt]emp/` 规则整体忽略，不会污染主仓 git status）。
- 一个任务 = 一个 worktree = 一个分支；多 subagent 并行时天然文件域隔离，比口头约定文件域更可靠。
- 任务收官（已合并/已废弃）后 `git worktree remove temp/<目录名>` 清理，别让 temp/ 堆尸体。
- worktree 是完整检出：Unity 首次打开会各自重新导入 Library（分钟级）；Library 锁按目录隔离，不同 worktree 可各跑一个 Unity，但同一 worktree 内仍一次只能一个 Unity 进程。
- 在 worktree 里跑无头验证台必须显式指工程根：`external/harness/run.sh` 加`-p:ProjectRoot=<worktree绝对路径>/checkers-brawl`（经 `run.sh harness` 调用时会自动回退到主检出的验证台并补上这个参数）。

### 文档写作规范

- 专门记录变更的文档（`docs/项目/待办事项.md` 的归档区）可以写变更过程与提交哈希，普通文档只写「是什么 / 怎么设计 / 为什么这么设计」，不写「什么时候改的 / 之前是什么」这类变更记录，比如“（2026-09-22变更）”。Git 本身就是文档的历史版本。
- 代码注释同理：只写「这段是什么 / 为什么这么写」，不写沿革（原来怎样、哪次改的），也不写工作包标签（`I2`、`L2` 这类只有当时的工作包才解得开的缩写）——要指代某段工作就写它做了什么。沿革与标签只活在交接档和归档里。
- 凡是 AI 生成、未经创始人过目的在`docs/设计/`文档里的内容，须在所在文档标注「提案/待定」。
- 设计文档不要涉及在技术文档才该干的关于具体代码字段的内容。
- 任何修订的内容都要直接根据内容直接修正原文，不要在原文旁边另起一行。
- 感到文档混乱时就要重构文档，不要打补丁式修正，以逐条为单位，假设整个文件夹内所有条目都在一个大文档里，你会怎么进行拆分。也就是不受原有的若干个文件和文件名束缚，要系统性重构，按内容本身重新划界。
- 修改设计的时候不要在设计文档下面单开文件夹，而是直接逐条根据要求修正原设计文档，只有真的全新的新功能才开新文档。
- 添加新设计一般不直接新建文件夹，文件夹是单文件装不下时候才开始细分的，文件名尽量简要，路径已经说明的信息就不用在文件名里重复。包括含义详尽的字样也无需出现。
- 措辞要精简，压缩即智能。
- 技术类文档无需归档，过时直接根除。
- 机器事实不进散文：测试数量、包版本、分支名、文件清单等可从仓库推导的事实，文档只写"以 X 为准"（Test Runner 实跑 / `Packages/xxx.json` / git），不写具体数值——防漂移。
- `README.md` 只有文件夹内文件较多且不同质化时才写，否则文件夹名就够用了，不需要额外说明。有时文件夹内有总结性的文件了也不用。

### 会话交接（长任务跨对话）

- 改进待办项：`docs/项目/待办事项.md` 只放**一行一条的索引**，每个任务的详情放
  `docs/项目/待办/<任务名>.md`（**一任务一文件**，格式 `# 标题` + `> 一句话现状/卡点` + `## 详情`）；
  任务收官时把该文件移入 `docs/项目/待办/归档/`，并在该目录 `README.md` 的清单里加一行
（索引文件只留一个指向归档目录的入口）。
- 交接档统一放 `docs/项目/交接/<主题名>.md`**不带日期**，
  [docs/项目/交接与恢复指南.md](docs/项目/交接与恢复指南.md) 是长期知识库（决策史/踩坑史/口径）
- 交接前更新该任务的交接档，在 [docs/项目/交接/活跃任务登记.md](docs/项目/交接/活跃任务登记.md) 同步对应行（待创始人人工验收的产物写完整 Windows 绝对路径，让他能直接粘贴进资源管理器）
- 不需要立即做的更新到[docs/项目/待办事项.md](docs/项目/待办事项.md)
- 任务彻底收官后交接档移入 `docs/项目/交接/归档/`；审计快照类用完直接删。
- 审计报告统一归 `docs/项目/审计/`：一份审计一文件（同类型复审加日期后缀），必须写审计基准（commit 哈希+日期）、方法范围与未覆盖区，代码引用 `文件:行号`；对象已不存在或被新报告取代的移 `审计/归档/`，归档报告只作沿革查证、不得再当现行问题清单引用。
- 多 subagent 并行写文件时文件域必须互不重叠，只读审计、摸底调研不算重叠，确需同域并行的写任务，可按 Worktree 公约各开独立分支规避。涉及 Unity 的验证（batchmode）由协调者串行执行——Library 锁是独占资源，一次只能一个 Unity 进程。

### 文档导航

| 要做什么 | 读哪个 |
| --- | --- |
| **新会话恢复入口** | [docs/项目/交接与恢复指南.md](docs/项目/交接与恢复指南.md)（项目状态 / 关键决策 / 遗留 TODO / 恢复顺序） |
| 当前待办索引 / 已完成归档 | [docs/项目/待办事项.md](docs/项目/待办事项.md)（一行一条；详情在 [docs/项目/待办/](docs/项目/待办/)，一任务一文件；已完成的在 [docs/项目/待办/归档/](docs/项目/待办/归档/)，清单见其 README） |
| **架构怎么分层、代码该放哪** | [docs/技术/架构/架构总览.md](docs/技术/架构/架构总览.md)（程序集 / 目录 / 场景接线 / 改动落点导航） |
| **改 UI（组件/排版/列表/对话框）前查口径** | `checkers-brawl/Assets/Art/Sprites/UI/Aseprite/theme.xml` + `sheet.png`（**Aseprite 参考库 = UI 唯一权威**；量测与署名见 [docs/images/ui-pixel-ref/README.md](docs/images/ui-pixel-ref/README.md)）；复刻承载三层与调试面板见 [架构总览 §8.1](docs/技术/架构/架构总览.md)（对话框声明原封拷贝在 `checkers-brawl/Assets/Resources/AseWidgets/`，`AseDialogLoader` 装载） |
| 查玩法数值的历史记录（公式/武器表/回合规则/AI 伪代码） | [docs/项目/归档/参考逆向/参考游戏逆向-海盗军团抢宝藏-静态.md](docs/项目/归档/参考逆向/参考游戏逆向-海盗军团抢宝藏-静态.md)（2D 原版 Flash 逆向，**已归档**：只作玩法数值与关卡灵感，不再是设计依据） |
| 加跨模块事件 / 查事件契约 | [docs/技术/架构/EventBus事件契约.md](docs/技术/架构/EventBus事件契约.md)（事件名与载荷登记表） |
| **改 Battle 场景 / 装配链前必读** | [checkers-brawl/Assets/Scenes/README.md](checkers-brawl/Assets/Scenes/README.md)（**折叠态契约** / **六步装配链** / 改前必跑转储比对） |
| **做 / 翻新一张关卡场景（质量样板 = 云端漫步）** | [docs/项目/关卡制作.md](docs/项目/关卡制作.md)（六阶段流程 / 契约速查 / 像素管线下的美术硬约束 / 质量标尺 / 已定裁决 / 按症状查坑 / 出图工具） |
| **做 / 改 Steam 商店图（胶囊/标题/海报场景）** | [docs/技术/渲染/海报流水线.md](docs/技术/渲染/海报流水线.md)（摄影场景系统 / 3D 字骨标题铁律 / 六档口径 / 命令与避坑；成品在 `docs/images/poster/`） |
| **做视频宣发 / 查五平台策略与发布记录** | `external/video/`（**独立私有库** `checkers-brawl-video`，主库 `external/` 已忽略、需单独 clone；策略真源 `strategy/宣发策略.md`，发布档案 `records/发布记录.md`，录制清单 `strategy/录制清单.md`） |
| **开始把游戏做成完整版（下一阶段任务书）** | [docs/项目/交接/完整版迭代.md](docs/项目/交接/完整版迭代.md)（创始人的目标与约束 / 游戏设定的第一手速写 / 设计空缺 / 起手顺序） |
| **复刻/对标原作参数前** | [实验水体 §2.4 对账表](docs/技术/渲染/管线/实验水体.md) + [Sandcastle 逆向 §8.2 可恢复性分级](docs/技术/渲染/调研/Sandcastle水体逆向.md)（先回读第一手资产，再判断“抄不到”） |
| 查其他文档（设计/技术/审计/项目分类总目录） | [docs/README.md](docs/README.md) |

***

## 架构与目录

分层 / 程序集依赖 / 模块划分 / 目录结构的**权威口径**在 [docs/技术/架构/架构总览.md](docs/技术/架构/架构总览.md)，
本文件不重复——判断「代码该放哪、模块怎么连」直接读它。只留两条别处没有的铁律：

- 仓库根放文档与规则，Unity 工程本体在 `checkers-brawl/` 子目录（Unity Hub 打开的是它，不是仓库根）。
- `external/` 是工作台（gitignored）：参照库 / harness 母本 / 逆向材料 / Blender 建模源；跑测产物禁入，公约见 [UnityAPI陷阱与参照库公约.md](docs/技术/架构/UnityAPI陷阱与参照库公约.md) §3。
