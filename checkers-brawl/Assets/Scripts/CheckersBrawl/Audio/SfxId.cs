namespace CheckersBrawl.Audio
{
    /// <summary>玩法与 UI 的音频槽位。对应资源命名见 <see cref="SfxCatalog.AssetFileName"/>。</summary>
    public enum SfxId
    {
        // ---------------- 战斗（Sfx） ----------------
        /// <summary>爆炸：低频冲击 + 噪声爆 + 尾音混响（大炮/炸药/樱桃炸弹/巨石）。</summary>
        Explosion = 0,

        /// <summary>木桶/木箱碎裂：木质腔体 + 多段木片断裂噪声。</summary>
        WoodCrack = 1,

        /// <summary>命中肉体：低频闷响 + 短促拍打噪声。</summary>
        FleshHit = 2,

        /// <summary>弹体入水：水花噪声 + 下沉气泡尾。</summary>
        WaterSplash = 3,

        /// <summary>投掷出手 whoosh：带通噪声呼啸（中心频率先升后降）。</summary>
        ThrowWhoosh = 4,

        /// <summary>落地弹跳：短促弹性音高下坠。</summary>
        Bounce = 5,

        /// <summary>石块滚动：低频隆隆 + 慢速摩擦调制。</summary>
        StoneRoll = 6,

        // 值 7 空缺：编号不复用（登记门禁按枚举成员逐一对账，允许编号有洞）。

        /// <summary>单位阵亡：下行低音号角（crew_died 无位置载荷，2D 播放）。</summary>
        CrewDown = 8,

        // ---------------- 场景 / 环境（Ambient） ----------------
        /// <summary>海浪循环（多段噪声调制，无缝循环）。</summary>
        WavesLoop = 9,

        /// <summary>海鸥鸣叫变体 1。</summary>
        SeagullCry1 = 10,

        /// <summary>海鸥鸣叫变体 2。</summary>
        SeagullCry2 = 11,

        /// <summary>海鸥鸣叫变体 3。</summary>
        SeagullCry3 = 12,

        /// <summary>风声循环（慢速阵风调制，无缝循环）。</summary>
        WindLoop = 13,

        // ---------------- 反馈（Sfx） ----------------
        /// <summary>单位选中：两音上行短提示。</summary>
        UnitSelect = 14,

        /// <summary>武器切换：点击 + 木扣声 + 第二下确认。</summary>
        WeaponSwitch = 15,

        /// <summary>回合开始：三音上行琶音。</summary>
        TurnStart = 16,

        /// <summary>回合结束：两音下行。</summary>
        TurnEnd = 17,

        /// <summary>危险提示（落水边缘）：急促双音警笛。</summary>
        DangerWarning = 18,

        // ---------------- UI（Sfx） ----------------
        /// <summary>按钮点击。</summary>
        UiClick = 19,

        /// <summary>面板展开：柔和上扫 whoosh。</summary>
        UiPanelOpen = 20,

        /// <summary>错误/禁用：低沉粗糙双音。</summary>
        UiError = 21,

        // ---------------- 结果（Music） ----------------
        /// <summary>胜利乐句槽位。</summary>
        VictoryJingle = 22,

        /// <summary>失败乐句槽位。</summary>
        DefeatJingle = 23,

        /// <summary>环境底床垫底循环；素材未提供时该层不播放。</summary>
        BedPad = 24,
    }
}
