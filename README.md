# 跳棋乱斗 · Checkers Brawl

![云端漫步战斗全景](docs/images/readme/battle-cloudsea-wide.gif)

**把敌人的浮空岛轰进海里。** 带肉鸽与构筑要素的闯关游戏——闯关途中在路线之间做选择、一路构筑小队的武器库；每一关之内是回合制的平台跳跃投掷对战：自由镜头观战，点选你的单位，瞄准、投掷，看抛物线划过阳光下的云海，然后一炮把对手掀进天空的尽头。

> Unity 2022.3 · 等距像素卡通（PostLine 屏后描边线，唯一渲染路径）· 向 Nitrome《Mutiny》（中译《海盗军团抢宝藏》）致敬的 3D 学习重制 · 求职作品集项目（非商业）
>
> **[下载 Windows 版 Demo（Releases）](https://github.com/fanboran/pirate-crew-3d-unity/releases)** · 1P vs AI（AI 对手重建中，目前每回合只会结束回合）

[![Unity](https://img.shields.io/badge/Unity-2022.3-black?logo=unity)](https://unity.com)
[![URP](https://img.shields.io/badge/%E6%B8%B2%E6%9F%93-URP_14-blue)](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@14)
[![渲染](https://img.shields.io/badge/%E7%94%BB%E9%A3%8E-%E7%AD%89%E8%B7%9D%E5%83%8F%E7%B4%A0%E5%8D%A1%E9%80%9A-teal)](docs/技术/渲染/管线/渲染管线.md)
[![Demo](https://img.shields.io/badge/%E4%B8%8B%E8%BD%BD-Windows_Demo-orange)](https://github.com/fanboran/pirate-crew-3d-unity/releases/latest)

---

## 画面：等距像素卡通，而且是唯一的渲染路径

- **全场景统一像素化**：低分辨率渲染目标整数放大，3D 与 UI 同颗粒度——没有「3D 一套、界面一套」的混搭
- **每个物件都是像素物件**：自研 `PostLineToonLit` 物体着色 + 屏后描边线后处理，多档明暗 + 拜尔抖动 + 墨线与棱线 + 像素网格吸附（口径见[渲染管线文档](docs/技术/渲染/管线/渲染管线.md)）
- **角色是程序化低模单位**——定案风格，不许改的就是它；**场景资产走 Blender 无头管线建模入库**（`tools/blender/`），应用图标由海报流水线出图（[海报流水线](docs/技术/渲染/海报流水线.md)）
- 观感不是调出来的，是**迭代验收**出来的：播放器自截图 → 同机位比对 / 契约测试 → 修复 → 重拍，档案全部入库

## 战场：手作关卡

关卡由 Blender 模型与程序化几何装配，平台/地形按关卡设计摆位，不做方格拼接。
关卡清单登记四关：云端漫步一张正式关，加三张展示场（巨宝石金币岛 / 机械标准件示范 / 机械机关展示场），选关页全部列出；清单以 `checkers-brawl/Assets/Data/Levels/Resources/LevelCatalog.asset` 为准。

### ☁️ 云端漫步（关卡 1）

浅蓝海天上空，白色云台高低错落。主角云可驻一整队，掉下云 = 落水；距离、角度、力度全靠一条实时抛物线预览。

### 💎 巨宝石金币岛（展示场）

金币与巨宝石堆成的高台，红蓝两队在同一张图上抢落点；顶部小地图由实时顶视相机按固定比例直接绘制。

![巨宝石金币岛实机](docs/images/readme/battle-gem-map-1.png)

### 🏭 机械标准件示范（展示场）

厚切角烤漆机械件组成的 Y2K 生产甲板，红蓝两队围绕机关与堆场抢位。

![机械标准件示范实机](docs/images/readme/battle-mech-demo.png)

### ⚙️ 机械机关展示场（展示场）

深灰甲板上的六件可动机关（冲压线 / 开合碉堡 / 战车工厂 / 精炼厂 / 雷达塔 / 冷却塔），各按自己的节拍循环动作。

## 战斗：两态交互 + 米制投掷

| 状态 | 键位 |
| --- | --- |
| **自由镜头** | 按住右键转视角 / WASD 或方向键平移 / 中键拖动 / 滚轮连续缩放（1–4× 裁切放大）；左键点选单位 |
| **选中·浏览** | 选中只标记、不迁镜；左键点其他己方单位换人（未行动时） |
| **操作中 · 落点（默认）** | 鼠标移动定落点，左键点地 / 回车 / 屏幕确认钮执行；设置页可切到拖拽 |
| **操作中 · 拖拽** | A/D 方向角、W/S 仰角、Space/Shift 力度，回车或屏幕「发射」钮执行 |

- **回合规则忠实原版逆向结论**：每回合一名角色行动，先跳一次再攻击；开火即交回合；落水即死
- **弹道预览**：暖金像素光带沿弧线逐格 stamp，落点标记恒显；与实弹共用同一积分器与米制常量（单源 `StandardThrowRules` / `JumpRules`），按真实地形高度截断、不入地，并被单位与地形正常遮挡
- **镜头语言**：位姿全目标化 + 指数平滑（唯一瞬切点是开局落位）；单档 15 m 可见高度 + 滚轮 1–4× 裁切放大；操作中锁定焦点与取景，只开放右键环绕
- **武器系统重做中**：当前全部武器都落到同一份「标准小炸弹」行为（HUD 武器面板与选择流保留）；v0.3.0 时代的 17 武器表是重做的概念底稿
- **AI 对手重建中**：蓝队现在每回合只会结束回合，不会移动或攻击

## UI：以 Aseprite 参考库为唯一权威

观感与布局不照截图目测——控件语义出自 `theme.xml` 风格表，对话框走 `AseDialogLoader` 声明式装载，布局数字直接来自源库；像素纪律由代码控件库强制，不走 prefab 拼装。

- **组件体系**：面板七档色调 × 三态、凹槽（血条真实用法）、五色填充、语义件、页签、三态按钮，比例令牌逐件钉死
- **像素字体原生档四档**：16 / 12 / 10 / 8（16 = 正格点黑，其余为缝合像素），位图采样 + 图集 Point 过滤；没有的档不硬凑、绝不放大，字号不锚定艺术像素
- **战斗 HUD 墨盘化**：顶部实时小地图 + 回合提示盘，右下角操作提示，压世界层文字一律走按钮皮墨底盘，禁裸文字

*主菜单实拍（含可拖动调试菜单：组件实摆 / 新建精灵 / Aseprite 菜单栏 / 部件陈列廊 / 角色镜头调试场）：*

![主菜单与调试菜单](docs/images/readme/ui-menu.png)

*UI 组件陈列廊实机窗口（theme.xml 全量直切件，原生尺寸陈列 + 九宫切片标注）：*

![UI 组件陈列廊](docs/images/readme/ui-showcase.png)

## ⚓ 一局怎么走

现役包：主菜单 → 选关 → 回合制战斗 → 返回选关；编成与设置落盘在役。肉鸽闯关（路线选择、小队级构筑）尚未实装。

## 质量工程

这个仓库同时是一份**游戏客户端开发的工程作品集**——玩法之外，这些工程实践是本项目的另一半卖点：

- **纯 C# 核心 + 自研无头验证台**：战斗数值/回合规则刻意写成纯 C# 静态类，配套 harness（`dotnet` 直引 Unity 编译产物 + NUnit）——**不启动引擎**即可编译全工程并跑纯逻辑测试（秒级），多 agent 并行开发时绕开 `Library/` 独占锁
- **分级无头运行器 + 六步装配链**：战斗场景由一条命令无头重烘，场景折叠态（场景 = Prefab 实例）由 EditMode 契约测试冻结，改场景必跑接线转储比对
- **数值三层架构**：武器与单位数值以纯 C# Catalog 为唯一真值（可无头测试）→ ScriptableObject 序列化投影 → Editor 幂等生成器；关卡数据则以 `Assets/Data/Levels/` 的 SO 资产为唯一真源，golden JSON 逐字节对拍
- **视觉迭代闭环**：播放器自截图 → 同机位并帧比对 → 修复 → 重拍；出图工具在 `tools/scene-review/`，入库成片见 `docs/images/`
- **模块化架构**：asmdef 编译期强制模块边界，跨模块通信只走登记在册的 EventBus 事件契约
- **AI 辅助开发流程**：协调者 agent 把关关键模块、并行 subagent 按互斥文件域分工、无头内循环 + batchmode 外循环收口，决策全部落档 `docs/`
- 测试按改动面选档：纯逻辑走 harness，场景 / 渲染走 Unity Test Runner；全量只在重构后跑，以实跑结果为准

## 系统需求

| | 最低配置 | 推荐配置 |
|---|---|---|
| **操作系统** | Windows 10 64 位 | Windows 10/11 64 位 |
| **处理器** | 任意近五年 x64 双核 | 四核及以上 |
| **内存** | 4 GB | 8 GB |
| **显卡** | DirectX 11 兼容 | DirectX 11 兼容，2 GB 显存 |
| **存储** | 1 GB 可用空间 | 1 GB 可用空间 |

## 运行

**玩（推荐）**：从 [Releases](https://github.com/fanboran/pirate-crew-3d-unity/releases) 下载 zip，解压双击 `CheckersBrawl.exe`。

**从源码跑**：Unity Hub 打开 `checkers-brawl/` 子目录（**不是仓库根**），Unity 2022.3.62f1，Play `Bootstrapper` 场景。

**从源码构建播放器**：走本工程的出包链——先校验场景集、版本号与 PlayerSettings，再出包并落构建报告；命令见 [构建与发布手册](docs/项目/构建与发布手册.md) §1.2。

## 目录速览

```
checkers-brawl/Assets/
├── Scripts/
│   ├── Core/              # 引导器、EventBus、场景流转、存档
│   ├── CheckersBrawl/
│   │   ├── Data/          # 纯 C# 数值目录（武器/单位真值）+ 关卡与数值 SO 资产
│   │   ├── Combat/        # 战斗纯逻辑：弹道/爆炸/回合规则
│   │   ├── Battle/        # 组装层：MonoBehaviour 薄壳 + 相机/交互/场景装配
│   │   ├── SceneArt/      # 场景美术运行时件（云海/活物/浮岛）
│   │   ├── SceneArtBake/  # 程序化浮岛合成与烘焙（种子稳定复现）
│   │   └── Rendering/     # 像素化渲染（PostLine，独立 asmdef）
│   ├── Campaign/ CrewManagement/ UI/
├── Pixelart/              # 像素舞台试点（调试关装配）
├── Art/                   # Aseprite UI 参考库、字体、材质、Blender FBX
├── Editor/                # 六步装配链、ArtGate、资产生成器、截图器
├── Tests/                 # NUnit：EditMode 按域分目录 + PlayMode
└── Scenes/ Prefabs/ Resources/ Settings/
```

## 开发状态与路线图

- 🚧 **进行中**：武器系统重做（现为标准炸弹占位）、AI 对手重建、两态交互手感数值定案（实机走查）、像素化路径余项（资产翻新 / 暗部色与线宽裁决）
- ✅ **v0.4.0**：等距像素卡通确立为唯一渲染路径（全场景 + UI 同颗粒度）；天空之岛程序化浮岛接进正式战斗关；战斗 HUD 墨盘化；两态交互 + 投掷米制重立；废弃化工厂两关入库；UI 按 Aseprite 参考库全量复刻
- ✅ **v0.3.0**：17 武器、AI 对手、8 张大海域世界图、写实 PBR 时代——世界图已整删、AI 已随武器重做退役，17 武器表留作概念底稿
- 版本与发行说明以 [GitHub Releases](https://github.com/fanboran/pirate-crew-3d-unity/releases) 与 git tag 为准；上面只列到 v0.4.0
- 🔜 **下一步**：肉鸽闯关骨架（路线选择、过关构筑）、武器行为定案与 AI 对手、手感 juice（hit-stop / 屏震 / 运镜）
- 🗺️ **远期**：第二模式（局域网双人对战）、本地化、手柄支持

## 文档

| 要查什么 | 读哪个 |
| --- | --- |
| 项目状态与恢复入口 | [docs/项目/交接与恢复指南.md](docs/项目/交接与恢复指南.md) |
| 渲染管线口径 | [docs/技术/渲染/管线/渲染管线.md](docs/技术/渲染/管线/渲染管线.md) |
| 交互与操作规格 | [docs/技术/交互操作契约.md](docs/技术/交互操作契约.md)（设计层见 [docs/设计/操作与交互.md](docs/设计/操作与交互.md)） |
| 跨模块事件契约 | [docs/技术/架构/EventBus事件契约.md](docs/技术/架构/EventBus事件契约.md) |
| 出包 / 版本号 / CI | [docs/项目/构建与发布手册.md](docs/项目/构建与发布手册.md) |
| 玩法数值历史参考（原版逆向·已归档） | [docs/项目/归档/参考逆向/参考游戏逆向-海盗军团抢宝藏-静态.md](docs/项目/归档/参考逆向/参考游戏逆向-海盗军团抢宝藏-静态.md) |

## 致谢

- **Nitrome**——原版《Mutiny》的设计是本项目一切玩法规则的来源。本项目为个人学习性质的非商业重制，与 Nitrome 无关联；若版权方提出要求将立即下架。

## 许可证

本仓库的代码与文档以 [MIT License](LICENSE) 发布（Copyright © 2026 Boran Fan）。
