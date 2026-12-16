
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
