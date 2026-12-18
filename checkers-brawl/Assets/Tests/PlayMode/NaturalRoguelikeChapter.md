
# 自然冒险长测

`NaturalRoguelikeChapterTests` 单独跑，不纳入例行 PlayMode。它从主菜单、冒险出战行及结算返回钮出入，红队保持玩家控制，蓝队使用现役 AI。固定入局种子通过出战钮使用的同一个 `StartNewRun` 命令注入，不写当前章节、奖励或胜败。自动策略只计算屏幕上可做的落点和装备选择；除在现有 `ReviewPointAimWorldTarget` 端替代鼠标射线外，实际选棋、选跳跃/武器/骰子、确认及过回合和玩家共用入口。模拟候选不推动真实棋子。

```powershell
$env:PC3D_NATURAL_ROGUE='1'
$env:PC3D_NATURAL_ROGUE_SEED='70232'
$env:PC3D_NATURAL_ROGUE_SPEED='4'
bash tools/headless/run.sh test PlayMode NaturalRoguelikeChapterTests
```

也可以只过滤 `PlayerInput_ChapterOneNaturallyReachesAndBeatsTheBoss` 或 `PlayerInput_NaturalDefeatExposesFreshRestartWithoutOldLoot`。设 `PC3D_NATURAL_ROGUE_ELITE=1` 走精英门，`PC3D_NATURAL_ROGUE_NO_WORKSHOP=1` 不做整备。章一最多四战；以自然双 AI 已见的用时估计，常见单章约一至两分钟（不含 Unity 起动）。慢局受真实时间、战斗时钟与回合三重上限。失败探针对红方只做合法结束回合，再点实际结算 “返回” 与新开冒险。重开新种子由游戏自行产生并记录。

判断以日志 `[RogueNatural]` 为准：每战可追首发、双方行动、回合末站位、命中后 HP、失去支撑的落水、场外及血量出局、领取和路线。自然失败会让章一用例失败并保留已胜地图；不可把绿色的注胜用例或 “到达首领但打输” 当完整通关。自动驾驶失败本身不证明人类无法通关。备份的真实存档不读写；本用例改用系统临时独立存档目录以复盘，结束后还原存档根，不删除报告。默认不跑此组，也不能替代主线玩家手感验证。

## 第三章首战：侧移探针（显式开启）

R187（`%TEMP%/pc3d-demo-visual187.log`、`.xml`）的种子 70232 先胜八战，3-1 极夜红方只有 2 炮、0 跳；110.040 固定步秒内经过 27.506 墙钟秒，仍有双方行动。因此记录的是该自动策略的推进中断，不是游戏卡死。R184 的同类日志曾在 3-1 自然取胜，不应把 3-1 写成硬性关卡阻塞。

* `PC3D_NATURAL_ROGUE_SIDE_STEP=1` 仅在 `PC3D_NATURAL_ROGUE_SHOT_FIRST=1` 的战术探针下有效；会使用现有蓝棋血条与轮廓验证。原默认策略不变。已有出手、推进或换视图有效时不走兜底；只从当前已读到的轮廓找新增安全炮窗，并且每回合最多评估一次。没有轮廓、合法侧落点或新增炮窗，仍可能结束回合，不为绿色而盲跳。
* **先小复演，后长跑**：`AdventureLateGateTests.SecondBoss_FirstRedMayFall_ThenRewardAndThirdChapter` 可先实走二章结算至 3-1 整备；`PlayerInput_PolarEliteOpeningComparesFirstBlueReply`（`PC3D_POLAR_ELITE_OPENING=1`）可单独验证极夜内台真实落点与保留同棋出手，本用例布置的是 1-3 精英阳性对照，不能当 3-1 或侧移兜底的成绩。要隔离复演 R187 的 3-1，使用记录里该战的种子、关前编成/挂件和骰组/地图在隔离夹具中布置，然后经 `PlayFromRealButton` 从「确认出战」实走最先连续过牌的两三个红回合；固定落点只属于夹具对照，不放进自然策略。当前未提供该 R187 夹具的独立测试过滤器。
* 自然长测 A/B：只清除或开启 `PC3D_NATURAL_ROGUE_SIDE_STEP`，其余保持 `PC3D_NATURAL_FULL_RUN=1`、`PC3D_NATURAL_ROGUE_POLICY=tactical`、`PC3D_NATURAL_ROGUE_SEED=70232`、`PC3D_NATURAL_ROGUE_SHOT_FIRST=1`、`PC3D_NATURAL_RUN_CHOICES=1`、`PC3D_NATURAL_STATION=1`、`PC3D_NATURAL_PACING=1`，两边都设 `PC3D_NATURAL_ROGUE_ENEMY_TAB=1` 和 `PC3D_NATURAL_ROGUE_VISIBLE_SILHOUETTE=1` 保持取景同口径。PlayMode 过滤 `PlayerInput_FullRunReportsNaturalOutcomeAndRestarts`。同一战以「侧移评估 → 实落有承托且可同棋出手 → 已发真实同棋动作/正常投掷结论」为证。只有预演有炮窗、跳了但没再投、长局普通败退、夹具绿灯，都不算自然通关。
