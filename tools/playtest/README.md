# 单局试玩摘要

从仓库根目录运行，把本次明确要分析的那一份文件传给脚本：

```powershell
py -3.12 tools/playtest/summarize_duel.py 'C:\路径\battle.tsv'
```

只读取指定的本地 TSV，结果打到终端。不寻找其他对局、不打开 Unity、不写额外文件、不上传。输入须是 [LocalDuelTrace.cs](../../checkers-brawl/Assets/Scripts/CheckersBrawl/Battle/LocalDuelTrace.cs) 的原表头。对局键不进摘要；真人、自动探针、电脑只按开局行原样识别。

- 红蓝回合由 `turn` 的 `side` 计数；先跳后用要求同一棋子、同一回合且确有两条动作。开局库存看 `spawn`，扣份看 `spend`，实际领取看 `receive`，不把「看到箱子内容」算领到。
- `depart` 配对 `land` 或 `out`；下层承接只认 `land band=lower`。离地附近同棋子有 `ThrowSelf` 或 `hit`，分别标主动跳或受伤伴随；两者并存或缺证时不归因。`impact` 只有效果中心，没有把它和某人受伤连起来的字段。HP 下降比较同棋子的已观察血量。
- 只把 `result` 认作比赛结算。`left-scene` 和 `quit` 分别说明离场、程序退出，无法断定是否主动。间隔用局内物理时间，不拿空白证明卡死，也不包括暂停后的现实等候。尾部不完整不替玩家补出结局。
- 观察用回合、局内秒、事件序号和日志实际坐标定位。棋子坐标是脚下，不是相机或渲染模型中心。

样例全为合成数据：

```powershell
py -3.12 -B -m unittest discover -s tools/playtest -v
```
