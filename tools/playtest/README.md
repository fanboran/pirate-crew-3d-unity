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

## 千嶂飞练：一镜到底回合对照

在隔离的 Windows QA 工程，用带图形设备的 `-batchmode` 单独运行 PlayMode
`CheckersBrawl.Tests.UncutFormalTurnTests.L08_InkPass_UncutRedJumpThrowBlueAndRed`。
逐帧记录 1280×720、游戏原速、24 fps；没有桌面或音轨。环境变量 `PC3D_UNCUT_TURN=1`
启用，`PC3D_UNCUT_TURN_DIR` 指定本次本机输出根，两次分别新建子目录。
默认不点飞行中的香蕉；仅另一轮加 `PC3D_UNCUT_REMOTE=1`，沿同一开局、同一出手动作，
用生产指针投递一次战场点击。它不是命中或损血测试，任何效果仍须战斗事件作证。

- `timeline.tsv` 标出选棋、释放、蓝方进攻、受伤、出界与恢复红方操作。远程点击的排队帧
  和引爆事件分开记录；无引爆、无落水或无出界事件，都不从画面或空白补记。
- `hud.tsv` 按变化记录生产 HUD 的有效文本，供对回画面，不从游戏逻辑推导提示语。
- `projection.tsv` 用真实 Battle 相机投影，每帧记录棋子队号、队内席位（从 1 起）、中心像素与
  深度，坐标原点在画幅左下。包围范围与画幅相交只说明没有被镜头完全裁出去，不等于未被地形遮挡；
  掉出镜头和真实退出棋盘不是同一件事。

将参数指向具体的已完成子目录（可选 `-FfmpegPath` 指向本机 FFmpeg）：

```powershell
& ./tools/playtest/join_uncut_frames.ps1 -RunDirectory 'C:/路径/L08-uncut-本次子目录'
```

脚本核对 `complete` 和所有连续原帧，编码后逐帧解码验证，未补帧、裁剪或重定时，不覆盖旧成片。

同一提交先后复拍不点/再次点按两条，编码前检查真实输入、逐发回执、出手前主体与击退跟拍。传入两份各自含 TSV 和连续原帧的目录，不能用旧手顺缺列的材料替代：

```powershell
py -3.12 -X utf8 tools/playtest/check_uncut_turn.py --require-exit-id 'C:/路径/L08-uncut-自然' 'C:/路径/L08-uncut-remote-点按'
```

此检查专用于 L8 红跳、投香蕉、蓝方回应、再选红棋。逐字段核两边的真实释放和预判，不只比较四舍五入后的坐标。蓝方预告的棋须在出手前连续 6 帧及出手帧中心入画。至少一条须有同一蓝方投掷回执明确归属的红棋从受击到淘汰，沿途逐帧中心及出局点都不能离屏；没观察到时记为未验证，不把没有击退的样本当通过。检查不代表模型没被其他东西遮住、字一定看得清或发布版帧率达标，仍要看原片。

新片用 `--require-exit-id` 同时核对退场牌的棋号、落水/出界原因和余血；旧片缺编号时只能去掉这项复核历史。相邻镜头步长变化（米）与受击棋中心最大位移（屏幕像素，含真实飞行）要分开读。只有同为 1280×720、24 帧，且受击者、起落点和运动相同，才适合比较两个版本的镜头。自然轨与点按轨仍逐字段严格对比首发，不能用看起来差不多的两次独立投掷替代。


## Windows 正式 Demo 七图冒烟取证

用同一份实际出包根下的 **Release** 报告和 **Win64** 游戏。出包前记下时间和本次构建提交，出包成功后在 Windows PowerShell 运行一条命令：

~~~powershell
# 出包前。必须是打包请求实际指定的完整提交，不要从旧包报告倒推。
$builtAfterUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss'Z'")
$expectedCommit = '<本次出包请求使用的 40 位 SHA>'

# 出包后，指向本次实际输出根。
$build = 'F:\绝对路径\本次构建根'
py -3.12 -X utf8 -B tools/playtest/release_seven_map.py run --report "$build\build-report.json" --exe "$build\win64\CheckersBrawl.exe" --expect-commit $expectedCommit --built-after $builtAfterUtc
~~~

- 默认立即返回新目录里的 **summary.md** 和后台 PID，七图严格串行。汇总固定七行，随每图更新；同目录有 JSON、报告副本、各图原始 Player 日志、已核身份的对局 TSV 副本和 supervisor 日志。未收尾、后台被打断或少一张图，都不是整批通过。CI 可加 **--foreground** 等待结果，只有七图流程与目标图形条件均通过才返回 0。默认后台模式的 0 仅表示调度成功。
- **--dry-run** 只校验并打印命令，不启动、不写新目录。无报告、QA/非 Demo、版本来源未知、路径或提交不一致、报告/关键文件不在本次时间窗口，均在启动前拒绝；运行中报告或 Player 关键文件替换则停止。构建报告不是签名，不能替代对产物来源的确认。
- 游戏窗口隐藏，使用 D3D11/WARP、1280×720、正式菜单探针。日志须依次证明四次指针点击和返回场景深度；TSV 须证明红方确实耗用 Cannonball 并出手、蓝方回应及自然结算。红方只投一次，之后让回合：败局可通过**流程**验收，不支持难度判断。渲染器以实际 Player 日志为准，带了 WARP 参数但日志回报物理显卡时明确标注条件不符。
- 不搜索对局、不碰玩家存档、不改游戏、包或配置。每图使用全新的探针键，只读该图独立日志明确指向的对应随机 QA 目录中的 **battle.tsv**；拒绝普通对局、不同键和重定向路径。游戏自己在该隔离 QA 目录下写探针专用数据。日志超时、中断、缺字段、缺点击或非零退出各有记录，不猜未发生的操作。

旧 QA 只读对照只接收指定 TEMP 探针日志与原启动时的唯一 check 键，不启动 Player；只有独立保存的退出码和墙钟时长才另加 **--exit-code** / **--wall-seconds**：

~~~powershell
py -3.12 -X utf8 -B tools/playtest/release_seven_map.py inspect --report "$build\build-report.json" --exe "$build\win64\CheckersBrawl.exe" --expect-commit $expectedCommit --level 7 --key '<原启动的 check- 键>' --log "$env:TEMP\pc3d-demo-check98-l7.log"
~~~
