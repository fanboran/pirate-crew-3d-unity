# Windows Demo 构建

从准备构建的工作树根运行（Git Bash）：

```bash
stamp="$(git rev-parse --short HEAD)-$(date +%Y%m%d-%H%M%S)"
out="external/build/demo/$stamp/win64"
bash tools/headless/run.sh build CheckersBrawl.EditorTools.BuildSystem.BuildScript.BuildFromCommandLineArgs \
  -buildFlavor release -buildTarget win64 -buildScenes demo -buildScriptingBackend mono -buildNoZip \
  -buildOutput "$out" -buildReport "external/build/demo/$stamp/build-report.json" \
  -buildCommit "$(git rev-parse HEAD)" -buildBranch "$(git rev-parse --abbrev-ref HEAD)"
```

在已导入且依赖包缓存齐全的工作树可离线执行；刚开的工作树缺少锁定的 Git/UPM 包缓存会在 Unity 打开时失败，与打包开关无关。使用已激活的项目 Unity 和 Windows Mono 播放器模块。构建会按发布预设写入 PlayerSettings，适合独立干净工作树。

`demo` 只有 Bootstrapper → MainMenu/Battle/CrewManagement/LevelSelect；选关仍在正式 Battle 装配各自关卡资产，独立图鉴、实验场、截图试点不进场景集。不重写编辑器的 Build Settings；常规 release/development 场景集与 ZIP 默认不变。Release 不显示开发菜单；普通双击进主菜单，`-bootBattle` 仅在显式传参时走同一个正式 Battle，不能用它代替双击启动检查。

构建成功后直接运行 `win64/CheckersBrawl.exe`，可双击启动，交付保留同目录 Data 和 DLL，不单取 exe，也不生成 ZIP。输出目录必须是新的或空的；报告列出实际入包的大资源与被拒绝项，用于核对图鉴/实验资源夹带，不以源文件大小代替包体。共用的运行时材质、菜单图和玩法预制体应保留。当前 Demo 没有登记正式游戏录音，遇到 `Resources/CheckersBrawlAudio` 下的声音或实际入包的非外壳场景会拒绝，不会自动删除资产；正式录音投产时同步更新该 Demo 打包审计规则。

验收以**实际 exe**为准：脱网普通双击到主菜单，确认无图鉴/开发入口，从选关进入一场正式对局 → 能操作 → 能结算；同时看 `build-report.json` 的场景、`result`、`forbiddenPackedAssets`、大资源和 `Player.log`。包内关卡玩法是否成熟由项目的 Demo 验收负责，不由打包成功替代。

