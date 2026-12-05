namespace PirateCrew.UI
{
    /// <summary>
    /// 全界面中文文案表（**唯一来源**）。
    ///
    /// 【出处】docs/设计/UI设计语言.md §6.2–§6.9 逐条落地；每条文案的出处/标注见规范表。
    /// 【纪律】
    ///   · 任何用户可见文本都必须从这里取，禁止在控制器 / 构建器里散落字符串字面量；
    ///   · 含 {0} 的是 <c>string.Format</c> 模板，配套格式化函数在 <see cref="UiTextRules"/>；
    ///   · 全表为纯 C# 常量，可在无头验证台做「无英文残留」断言（见 Tests/UI/UiStringsTests.cs）。
    /// 【例外】品牌名「3D」、按键字母（Esc / WASD / E / W / S）与版本号数字按规范保留半角，
    ///         它们是文案规范明确允许的例外（§6.1）。
    /// </summary>
    public static class UiStrings
    {
        // ==================================================================
        // 通用（§6.8）
        // ==================================================================

        /// <summary>通用：确定。</summary>
        public const string Confirm = "确定";

        /// <summary>通用：取消。</summary>
        public const string Cancel = "取消";

        /// <summary>通用：否。</summary>
        public const string No = "否";

        /// <summary>通用：关闭。</summary>
        public const string Close = "关闭";

        /// <summary>通用：确认弹窗标题（theme window 标题带用）。</summary>
        public const string ConfirmTitle = "确认";

        /// <summary>通用：返回。</summary>
        public const string Back = "返回";

        /// <summary>通用：返回主菜单。</summary>
        public const string BackToMainMenu = "返回主菜单";

        /// <summary>通用：退出本局确认弹窗正文（返回目标按来源不同，不写死页面名）。</summary>
        public const string BackConfirm = "确定要退出本局吗？本局进度不会保留。";

        // ==================================================================
        // 队伍与术语（§6.1 术语统一）
        // ==================================================================

        /// <summary>红队。</summary>
        public const string TeamRed = "红队";

        /// <summary>蓝队。</summary>
        public const string TeamBlue = "蓝队";

        // ==================================================================
        // 主菜单（§6.2）
        // ==================================================================

        /// <summary>主菜单标题（品牌名，不带技术后缀）。</summary>
        public const string MainTitle = "跳棋乱斗";

        /// <summary>主菜单：进入战斗（非战役快捷入口）。</summary>
        public const string MainBattle = "进入战斗";

        /// <summary>主菜单：单位管理。</summary>
        public const string MainCrew = "单位管理";

        /// <summary>主菜单：设置。</summary>
        public const string MainSettings = "设置";

        /// <summary>主菜单：调试场景（场景清单窗：关卡表全部关卡 + Build Settings 登记的全部非外壳场景）。</summary>
        public const string MainDebugScenes = "调试场景";

        /// <summary>主菜单：退出游戏（危险态）。</summary>
        public const string MainQuit = "退出游戏";

        /// <summary>主菜单左下版本号**前缀**。数字一律运行时取 <c>Application.version</c>
        /// （= bundleVersion，构建期派生自 Editor/Build/BuildVersion.Current 单一真源）——
        /// 文案里不得写死版本数字（会与真源漂移）。</summary>
        public const string MainVersionPrefix = "版本";

        /// <summary>主菜单：退出确认弹窗正文。</summary>
        public const string MainQuitConfirm = "确定要退出游戏吗？";

        /// <summary>主菜单：把像素比例调到 3× / 4× 之前的可读性警告弹窗正文（两行）。</summary>
        public const string MainPixelScaleWarning = "像素变粗，可能看不清。\n确定要改吗？";

        /// <summary>主菜单状态：设置已保存。</summary>
        public const string MainStatusSettingsSaved = "设置已保存。";

        // —— 调试场景清单（开发构建；主菜单「调试场景」）——

        /// <summary>清单窗标题带。</summary>
        public const string DebugScenesTitle = "调试场景";

        /// <summary>清单分组：关卡（关卡资产表）。</summary>
        public const string DebugScenesGroupLevels = "关卡";

        /// <summary>清单分组：场景（Build Settings 登记的非外壳场景）。</summary>
        public const string DebugScenesGroupScenes = "场景";

        // ==================================================================
        // 单位管理（§6.3）
        // ==================================================================

        /// <summary>单位管理标题。</summary>
        public const string CrewTitle = "单位管理";

        /// <summary>单位管理：名册列表窗体的标题带文字。</summary>
        public const string CrewRosterTitle = "单位名册";

        /// <summary>单位管理顶部概况模板。</summary>
        public const string CrewSummaryFormat = "编成 {0}/{1}：{2}　已拥有 {3}/{4}　总星数 {5}";

        /// <summary>单位管理：未编成占位。</summary>
        public const string CrewSummaryEmpty = "（未编成）";

        /// <summary>单位管理行文本模板（未解锁）。</summary>
        public const string CrewRowLockedFormat = "{0}　（累计 {1} 星后招募）";

        /// <summary>单位管理按钮：选择关卡。</summary>
        public const string CrewLevelSelect = "选择关卡";

        /// <summary>单位管理按钮：保存进度。</summary>
        public const string CrewSave = "保存进度";

        /// <summary>单位管理状态：换下。</summary>
        public const string CrewStatusRemovedFormat = "已把 {0} 换下。";

        /// <summary>单位管理状态：编入。</summary>
        public const string CrewStatusEnlistedFormat = "已把 {0} 编入阵容。";

        /// <summary>单位管理状态：满编。</summary>
        public const string CrewStatusFullFormat = "编成上限 {0} 人，先换下一名再编入。";

        /// <summary>单位管理状态：空名册。</summary>
        public const string CrewStatusEmptyRoster = "至少要编入 1 名单位才能出战。";

        /// <summary>单位管理状态：存档成功。</summary>
        public const string CrewStatusSavedFormat = "已保存进度到槽位 {0}。";

        /// <summary>单位管理状态：存档失败（去 Bootstrapper 术语）。</summary>
        public const string CrewStatusSaveFailed = "存档不可用，请从主菜单重新进入。";

        /// <summary>单位管理状态：新单位加入。</summary>
        public const string CrewStatusNewCrewFormat = "新单位加入：{0}";

        /// <summary>单位管理状态：通关。</summary>
        public const string CrewStatusClearedFormat = "{0} 通关（{1} 星），经验已发放给编成阵容。";

        /// <summary>单位管理状态：挑战失败。</summary>
        public const string CrewStatusFailedFormat = "{0} 挑战失败，编成保留，可再战。";

        // ==================================================================
        // 六职业描述（§6.3；描述取自 GDD §5.2）
        // ==================================================================

        /// <summary>职业描述：列兵。</summary>
        public const string CrewSailorDesc = "均衡基准，没有特技，什么都能干。";

        /// <summary>职业描述：炮手。</summary>
        public const string CrewGunnerDesc = "双重爆破：同时扔出 2 个炸弹，第二颗偏移 ±15%。";

        /// <summary>职业描述：狙击手。</summary>
        public const string CrewSniperDesc = "精准射击：消耗 2 行动点，换一次无弹道下坠的直线射击。";

        /// <summary>职业描述：钩子手。</summary>
        public const string CrewHookerDesc = "抓钩位移：沿直线快速移动到目标点（无弧线）。";

        /// <summary>职业描述：纵火狂。</summary>
        public const string CrewArsonistDesc = "火焰路径：移动后原地留下持续 2 回合的火焰区域。";

        /// <summary>职业描述：骷髅兵。</summary>
        public const string CrewSkeletonDesc = "不死之身：被击杀后 1 回合原地复活一次（50% 生命）。";

        // ==================================================================
        // 选关（§6.4）
        // ==================================================================

        /// <summary>选关标题。</summary>
        public const string LevelTitle = "单人战役";

        /// <summary>选关：关卡列表窗体的标题带文字。</summary>
        public const string LevelListTitle = "关卡列表";

        /// <summary>选关顶部信息模板。</summary>
        public const string LevelHeaderFormat = "{0}　第 {1}/{2} 章　总星数 {3}/{4}";

        /// <summary>选关章节页签模板。</summary>
        public const string LevelChapterFormat = "第 {0} 章";

        /// <summary>选关动作：再战。</summary>
        public const string LevelReplay = "再战";

        /// <summary>选关状态：新单位加入。</summary>
        public const string LevelStatusNewCrewFormat = "新单位已加入名册：{0}";

        /// <summary>选关状态：出战加载说明（与实际行为一致：选哪关加载哪关）【AI 提案/待定】。</summary>
        public const string LevelStatusFixedArena = "提示：出战会加载所选关卡的竞技场，结算记到该关。";

        // —— 大海域页签 ——

        /// <summary>选关页章节名。</summary>
        public const string LevelTabWorldSeas = "出海";

        /// <summary>选关页页头（列表按关卡号升序；{0} = 关数）。</summary>
        public const string LevelSelectHeaderFormat = "共 {0} 关";

        /// <summary>选关状态：样板关号取不到关卡资产（数据异常兜底，正常流程不可达）。</summary>
        public const string LevelStatusShowcaseMissing = "样板关卡数据缺失，请重启游戏。";

        /// <summary>关卡名模板（15 关统一用「第 N 关」，花名待定）。</summary>
        public const string LevelNameFormat = "第 {0} 关";

        /// <summary>章节名 1（GDD §关卡章节）。</summary>
        public const string Chapter1 = "第一章 · 加勒比新手海域";

        /// <summary>章节名 2。</summary>
        public const string Chapter2 = "第二章 · 黄金航线";

        /// <summary>章节名 3。</summary>
        public const string Chapter3 = "第三章 · 传奇宝藏";

        // ==================================================================
        // 战斗 HUD（§6.5）
        // ==================================================================

        /// <summary>玩家回合提示模板。</summary>
        public const string BattleTurnYouFormat = "玩家 {0}，该你了";

        /// <summary>电脑回合提示。</summary>
        public const string BattleTurnAi = "电脑回合，行动中……";

        /// <summary>抛自己按钮（r12 用户裁决：对外文案叫"跳跃"，机制仍是抛出自己）。</summary>
        public const string BattleThrowSelf = "跳跃";

        /// <summary>结束回合按钮。</summary>
        public const string BattleEndGo = "结束回合";

        /// <summary>力度数字模板（操作中读数，不标「力度」二字）。</summary>
        public const string BattleStrengthFormat = "{0}%";

        /// <summary>操作 HUD 的方向角读数标签。</summary>
        public const string BattleYawLabel = "方向";

        /// <summary>操作 HUD 的仰角读数标签。</summary>
        public const string BattleElevationLabel = "仰角";

        /// <summary>操作 HUD 的仰角读数模板（度）。</summary>
        public const string BattleElevationFormat = "{0}°";

        /// <summary>操作确认按钮（回车同义；2 字动宾）。</summary>
        public const string BattleConfirmOperation = "发射";

        /// <summary>操作取消按钮（Esc 同义）。</summary>
        public const string BattleCancelOperation = "取消";

        /// <summary>武器列表标题。</summary>
        public const string BattleWeaponListTitle = "选择武器";

        /// <summary>操作 HUD 面板标题（操作中态）。</summary>
        public const string BattleOperationTitle = "操作中";

        /// <summary>状态指示钮文字：自由镜头态（交互操作契约 §G1）。</summary>
        public const string BattleStateFreeCamera = "自由镜头";

        /// <summary>「居中」按钮文字（右上角状态指示钮旁的显式聚焦入口）。</summary>
        public const string BattleCenter = "居中";

        /// <summary>状态指示钮文字：选中 · 浏览态。</summary>
        public const string BattleStateSelected = "已选中单位";

        /// <summary>状态指示钮文字：操作中态模板（{0} = 跳跃或武器名）。</summary>
        public const string BattleStateOperationFormat = "{0} · 操作中";

        /// <summary>状态指示钮文字：执行中态。</summary>
        public const string BattleStateExecuting = "执行中";

        /// <summary>状态指示钮文字：暂停态。</summary>
        public const string BattleStatePaused = "已暂停";

        /// <summary>操作提示裸字（屏幕右下贴边，无底盘，静态常驻两行）：
        /// 新玩家的基础操作引导，不随交互状态刷新（交互操作契约 §G2）。</summary>
        public const string BattleSideHint = "左键选中 / 投掷 · 右键旋转\n中键平移 · 滚轮缩放";

        /// <summary>小地图面板标题。</summary>
        public const string BattleMinimapTitle = "地图";

        /// <summary>HUD 左下暂停钮的短文案（紧凑文字钮；快捷键提示交给工具提示与按键位记忆）。</summary>
        public const string BattlePause = "暂停";

        /// <summary>暂停面板标题。</summary>
        public const string BattlePauseTitle = "已暂停";

        /// <summary>暂停面板动作：继续游戏。</summary>
        public const string BattleResume = "继续游戏";

        /// <summary>暂停 / 结算动作：再来一局（重载本关）。</summary>
        public const string BattleRestart = "再来一局";

        /// <summary>血条阵亡 pip 的占位符号（半角乘号；符号不是文案，写入与死亡标记判断同取本条）。</summary>
        public const string DeadMark = "×";

        // ==================================================================
        // 结算（§6.7）
        // ==================================================================

        /// <summary>胜利（1P 模式玩家胜）。</summary>
        public const string SettlementWin = "胜 利";

        /// <summary>玩家 1 获胜（2P）。</summary>
        public const string SettlementWinP1 = "玩家 1 获胜";

        /// <summary>玩家 2 获胜（2P）。</summary>
        public const string SettlementWinP2 = "玩家 2 获胜";

        /// <summary>平局。</summary>
        public const string SettlementDraw = "平 局";

        /// <summary>挑战失败。</summary>
        public const string SettlementFail = "挑战失败";

        /// <summary>结算窗体的标题带文字（窗框名，区别于窗内胜负大字）。</summary>
        public const string SettlementPanelTitle = "战斗结算";

        /// <summary>结算行：关卡。</summary>
        public const string SettlementRowLevelFormat = "关卡　{0}";

        /// <summary>结算行：评分。</summary>
        public const string SettlementRowScoreFormat = "评分　{0}";

        /// <summary>结算行：星级。</summary>
        public const string SettlementRowStarsFormat = "星级　{0}/{1}";

        /// <summary>结算行：新招募。</summary>
        public const string SettlementRowUnlockFormat = "新招募　{0}";

        /// <summary>结算行：首次通关。</summary>
        public const string SettlementRowFirstClear = "首次通关　是";

        /// <summary>结算动作：返回选关。</summary>
        public const string SettlementBackToSelect = "返回选关";

        /// <summary>星级规则提示。</summary>
        public const string SettlementStarRuleHint =
            "通关得 1 星；阵亡不超过 1 人得 2 星；全员存活且拾取所有宝箱得 3 星。";

        // ==================================================================
        // 设置（§6.8；音量/画质/窗口模式均已真接线，存储走设置槽位 9）
        // ==================================================================

        /// <summary>设置标题。</summary>
        public const string SettingsTitle = "设置";

        /// <summary>设置项：总音量（乘在全部分类之上）。</summary>
        public const string SettingsFieldVolumeMaster = "总音量";

        /// <summary>设置项：音效音量。</summary>
        public const string SettingsFieldVolumeSfx = "音效";

        /// <summary>设置项：音乐音量。</summary>
        public const string SettingsFieldVolumeMusic = "音乐";

        /// <summary>设置项：环境音音量。</summary>
        public const string SettingsFieldVolumeAmbient = "环境";

        /// <summary>设置项：画质档（高画质=PC_Balanced / 流畅=PC_Performant）。</summary>
        public const string SettingsFieldQuality = "画质";

        /// <summary>设置项：高画质（默认）。</summary>
        public const string SettingsOptionQualityHigh = "高画质";

        /// <summary>设置项：流畅（低配档）。</summary>
        public const string SettingsOptionQualitySmooth = "流畅";

        /// <summary>设置项：窗口模式。</summary>
        public const string SettingsFieldWindowMode = "窗口模式";

        /// <summary>设置项：全屏。</summary>
        public const string SettingsOptionFullscreen = "全屏";

        /// <summary>设置项：窗口。</summary>
        public const string SettingsOptionWindowed = "窗口";

        /// <summary>设置项：像素比例（1 艺术像素占几个屏幕像素；档位真源 PixelScaleStore）。</summary>
        public const string SettingsFieldPixelScale = "像素比例";

        /// <summary>设置项：像素比例 2×（默认档，1080p → 960×540）。</summary>
        public const string SettingsOptionPixelScale2 = "2×";

        /// <summary>设置项：像素比例 3×（1080p → 640×360）。</summary>
        public const string SettingsOptionPixelScale3 = "3×";

        /// <summary>设置项：像素比例 4×（1080p → 480×270）。</summary>
        public const string SettingsOptionPixelScale4 = "4×";

        /// <summary>设置项：分辨率锁定。</summary>
        public const string SettingsFieldResolution = "分辨率";

        /// <summary>设置项：分辨率跟随当前/原生（不锁定）。</summary>
        public const string SettingsOptionResolutionFollow = "跟随系统";

        /// <summary>设置项：分辨率占位（装配期定宽用；刷新时被实际 "宽×高" 覆写）。</summary>
        public const string SettingsOptionResolutionPlaceholder = "0000×0000";

        /// <summary>设置分组：音频（theme separator_label 蓝字分组线）。</summary>
        public const string SettingsGroupAudio = "音频";

        /// <summary>设置分组：视频（theme separator_label 蓝字分组线）。</summary>
        public const string SettingsGroupVideo = "视频";

        /// <summary>设置分组：操作（theme separator_label 蓝字分组线）。</summary>
        public const string SettingsGroupGameplay = "操作";

        /// <summary>设置项：瞄准方式。</summary>
        public const string SettingsFieldAimMode = "瞄准方式";

        /// <summary>设置项：落点选择式（鼠标指哪落哪）。</summary>
        public const string SettingsOptionAimPoint = "落点";

        /// <summary>设置项：拖拽三参数式（方向/仰角/力度）。</summary>
        public const string SettingsOptionAimDrag = "拖拽";

        /// <summary>设置动作：恢复默认。</summary>
        public const string SettingsRestore = "恢复默认";

        /// <summary>设置提示：音量改动在关闭面板时保存（避免拖动滑条写盘）。</summary>
        public const string SettingsSaveHint = "改动将在关闭设置时自动保存。";
    }
}
