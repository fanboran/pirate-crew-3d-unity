namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 武器底层操作模组。构筑树与破规框只改写「使用方式」，不改写这套模组集合本身。
    /// </summary>
    public enum WeaponModule
    {
        /// <summary>抛投：按抛物线投出。</summary>
        Throw = 0,

        /// <summary>任意选点：直接指定落点。</summary>
        Point = 1,

        /// <summary>放置常驻：在当前站位放下跨回合物件。</summary>
        Place = 2,

        /// <summary>直线锁定：锁定一个敌方目标再结算。</summary>
        Lock = 3,

        /// <summary>全图推进：沿全图低高度带推进。</summary>
        Wave = 4,
    }

    /// <summary>
    /// 弹药寿命三态。
    /// </summary>
    public enum AmmoKind
    {
        /// <summary>无限弹药：永久存在，任意次数使用。</summary>
        Infinite = 0,

        /// <summary>每把限量：单场战斗限量，过关后自动回满。</summary>
        PerBattle = 1,

        /// <summary>总数限量：跨关累计消耗，归零当场销毁。</summary>
        Total = 2,
    }

    /// <summary>
    /// 肉鸽局使用 12 把武器 id（与既有战斗层 WeaponId 独立，避免把两套规则混在一起）。
    /// </summary>
    public enum RoguelikeWeaponId
    {
        /// <summary>樱桃炸弹（保底直爆弹）。</summary>
        CherryBomb = 0,

        /// <summary>莫洛托夫（触地蔓延火焰）。</summary>
        Molotov = 1,

        /// <summary>炸药桶（放置跨回合常驻桶）。</summary>
        DynamiteBarrel = 2,

        /// <summary>重锚天降（无视地形垂直砸落）。</summary>
        HeavyAnchor = 3,

        /// <summary>碾压巨石（重型滚石）。</summary>
        Boulder = 4,

        /// <summary>电池板（高频小电爆）。</summary>
        BatteryPanel = 5,

        /// <summary>巫毒娃娃（锁定抛飞）。</summary>
        VoodooDoll = 6,

        /// <summary>赌徒骰组（掷骰定伤）。</summary>
        GamblerDice = 7,

        /// <summary>香蕉弹跳弹（高弹跳分裂）。</summary>
        BananaBouncer = 8,

        /// <summary>感应地雷（跨回合感应陷阱）。</summary>
        ProximityMine = 9,

        /// <summary>战术木箱（常驻掩体）。</summary>
        TacticalCrate = 10,

        /// <summary>潮汐巨浪（全图推进水墙）。</summary>
        TidalWave = 11,
    }

    /// <summary>
    /// 单武器构筑树分支的效应种类。所有数值都是常数词条（加发数/加弹跳/加分裂颗数），
    /// 不使用百分比换皮。
    /// </summary>
    public enum WeaponBuildEffectKind
    {
        /// <summary>改写使用方式；Value 为 <see cref="WeaponModule"/> 的枚举值。</summary>
        ChangeModule = 0,

        /// <summary>落地额外分裂小弹；Value 为颗数。</summary>
        ExtraSplit = 1,

        /// <summary>弹跳次数增加；Value 为次数。</summary>
        ExtraBounce = 2,

        /// <summary>每次弹跳触发小冲击波（布尔效应，Value 仅作标记）。</summary>
        BounceShockwave = 3,

        /// <summary>落点额外生成常驻炸药桶；Value 为个数。</summary>
        SpawnExtraBarrel = 4,

        /// <summary>单次多放物件；Value 为额外个数。</summary>
        ExtraPlacement = 5,

        /// <summary>左右额外降下重锚；Value 为额外个数。</summary>
        ExtraSecondAnchor = 6,

        /// <summary>大幅扩大震飞范围。</summary>
        ExpandKnockback = 7,

        /// <summary>停下时剧烈爆炸。</summary>
        ExplodeOnStop = 8,

        /// <summary>命中追加跳跃电弧；Value 为段数。</summary>
        ChainArcBonus = 9,

        /// <summary>落水短路半径扩大。</summary>
        WaterShortRadiusBonus = 10,

        /// <summary>目标落地时原地爆炸。</summary>
        ExplodeOnLand = 11,

        /// <summary>同步抛飞最近友军；Value 为连带人数。</summary>
        FlingNearestAlly = 12,

        /// <summary>消除掷 1 哑弹。</summary>
        RemoveDud = 13,

        /// <summary>高点追加重锚；Value 为个数。</summary>
        HighRollExtraAnchor = 14,

        /// <summary>一次连投多颗；Value 为颗数。</summary>
        DoubleCast = 15,

        /// <summary>引爆前把附近敌人拉向爆心。</summary>
        PullEnemies = 16,

        /// <summary>被击碎时触发高伤殉爆。</summary>
        ExplodeOnBreak = 17,

        /// <summary>连续推进多道巨浪；Value 为道数。</summary>
        DoubleWave = 18,
    }

    /// <summary>
    /// 8 个多格破规覆盖框 id。
    /// </summary>
    public enum BreakFrameId
    {
        /// <summary>天眼选点框（2 格）。</summary>
        SkyEye = 0,

        /// <summary>永动核心（2 格·焊死）。</summary>
        PerpetualCore = 1,

        /// <summary>子母分裂框（2 格）。</summary>
        SplitFrame = 2,

        /// <summary>回响引信框（2 格）。</summary>
        EchoFuse = 3,

        /// <summary>强力弹跳框（3 格）。</summary>
        PowerBounce = 4,

        /// <summary>亡语自爆框（3 格）。</summary>
        DeathExplosion = 5,

        /// <summary>邻居装填框（2 格·焊死）。</summary>
        NeighborReload = 6,

        /// <summary>军火空投（全队通栏）。</summary>
        ArmsAirdrop = 7,
    }

    /// <summary>
    /// 破规覆盖框的规则效应种类。
    /// </summary>
    public enum FrameEffectKind
    {
        /// <summary>罩住棋子的所有抛投武器改为任意选点。</summary>
        ForcePointAim = 0,

        /// <summary>罩住棋子出手不消耗弹药（含总数限量）。</summary>
        NoAmmoConsume = 1,

        /// <summary>爆破武器落地额外分裂；Value 为颗数。</summary>
        ExtraSplit = 2,

        /// <summary>爆炸后延迟触发第二次引爆。</summary>
        EchoDetonation = 3,

        /// <summary>抛投武器弹跳增加且每次弹跳触发小冲击波；Value 为增加次数。</summary>
        ExtraBounceWithShockwave = 4,

        /// <summary>棋子阵亡时原地引爆高伤炸弹。</summary>
        DeathExplosion = 5,

        /// <summary>每次出手为左侧相邻棋子恢复每关限量弹药；Value 为发数。</summary>
        NeighborReload = 6,

        /// <summary>每关开局在战场投放常驻炸药桶；Value 为个数。</summary>
        AirdropBarrels = 7,
    }

    /// <summary>
    /// 6 个单单位直挂物件 id。
    /// </summary>
    public enum AttachmentId
    {
        /// <summary>铁甲护壳。</summary>
        ArmorShell = 0,

        /// <summary>弹簧靴。</summary>
        SpringBoots = 1,

        /// <summary>狙击目镜。</summary>
        SniperScope = 2,

        /// <summary>爆破引信。</summary>
        BlastFuse = 3,

        /// <summary>急救备件（单次消耗）。</summary>
        FirstAidKit = 4,

        /// <summary>贴身重锚（专属武器物件）。</summary>
        PersonalAnchor = 5,
    }

    /// <summary>
    /// 路线门节点强度/类型。
    /// </summary>
    public enum NodeType
    {
        /// <summary>普通战斗。</summary>
        Normal = 0,

        /// <summary>精英战斗。</summary>
        Elite = 1,

        /// <summary>整备工坊（非战斗节点）。</summary>
        Workshop = 2,

        /// <summary>章末 Boss 战。</summary>
        Boss = 3,
    }

    /// <summary>
    /// 4 套大地图立体岛群主题。
    /// </summary>
    public enum MapTheme
    {
        /// <summary>云端漫步。</summary>
        CloudWalk = 0,

        /// <summary>暮秋樱庭。</summary>
        AutumnGarden = 1,

        /// <summary>极光冰川。</summary>
        AuroraGlacier = 2,

        /// <summary>炽沙风蚀台。</summary>
        BurningSand = 3,
    }

    /// <summary>
    /// 路线门明示的奖励类型。
    /// </summary>
    public enum RewardType
    {
        /// <summary>新武器框。</summary>
        NewWeaponFrame = 0,

        /// <summary>破规框与单体物件。</summary>
        BreakFrameOrAttachment = 1,

        /// <summary>武器构筑树进化。</summary>
        BuildTreeUpgrade = 2,

        /// <summary>增援与备件。</summary>
        ReinforceOrSpare = 3,
    }

    /// <summary>
    /// 整备工坊四选一的选项。
    /// </summary>
    public enum WorkshopOption
    {
        /// <summary>① 撬开一个焊死框（解除锁头）。</summary>
        OpenWeldedFrame = 0,

        /// <summary>② 免费进化任意武器框的构筑树。</summary>
        FreeBuildBranch = 1,

        /// <summary>③ 复活额度 +3 并补充全部总数限量武器 +2 发。</summary>
        ReviveAndResupply = 2,

        /// <summary>④ 小队增援 +1 棋子（上限 6）。</summary>
        ReinforceSquad = 3,
    }

    /// <summary>
    /// 局外解锁里程碑。达成后永久扩充后续闯关掉落池。
    /// </summary>
    public enum RoguelikeMilestone
    {
        /// <summary>通关第 1 关。</summary>
        ClearFirstLevel = 0,

        /// <summary>触发炸药桶连环殉爆。</summary>
        BarrelChainReaction = 1,

        /// <summary>首次消耗复活额度。</summary>
        FirstReviveSpent = 2,

        /// <summary>使用破规框或质变武器。</summary>
        UseRuleBreakOrTransmutation = 3,

        /// <summary>击败章末 Boss。</summary>
        DefeatChapterBoss = 4,

        /// <summary>通关完整 12 关。</summary>
        CompleteRun = 5,
    }
}
