namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 肉鸽局级常量与纯规则小工具。
    ///
    /// 【不变量】
    ///   · 横排槽宽是固定的逻辑步距（<see cref="SlotWidth"/>），不随人数增减拉伸；
    ///   · 开局棋子数、上限、复活额度、章节结构都是常量，只能由工坊/结算规则修改运行态。
    /// </summary>
    public static class RoguelikeRules
    {
        /// <summary>开局棋子数。</summary>
        public const int InitialPieceCount = 4;

        /// <summary>横排棋子数上限（局内扩编上限）。</summary>
        public const int MaxPieceCount = 6;

        /// <summary>每名棋子最多可挂载的单体物件数。</summary>
        public const int MaxAttachmentsPerPiece = 3;

        /// <summary>
        /// 横排单格逻辑宽（固定步距，单位化后为 1）。表现层按此常量映射世界/像素尺寸，
        /// 不因人数变化改变单格宽度。
        /// </summary>
        public const float SlotWidth = 1f;

        /// <summary>开局复活额度。</summary>
        public const int InitialReviveQuota = 10;

        public static int OpeningQuota(RunOpening opening) => opening switch
        {
            RunOpening.Standard => InitialReviveQuota,
            RunOpening.Boots => InitialReviveQuota - 2,
            RunOpening.Dice => InitialReviveQuota - 3,
            _ => -1
        };

        /// <summary>重骰战利品消耗的复活额度。</summary>
        public const int RerollQuotaCost = 1;

        /// <summary>单次战后结算内允许重骰的次数。</summary>
        public const int MaxRerollsPerSettlement = 1;

        /// <summary>章节数。</summary>
        public const int ChapterCount = 3;

        /// <summary>每章关数。</summary>
        public const int LevelsPerChapter = 4;

        /// <summary>章末 Boss 所在的章节内关序号（1 基）。</summary>
        public const int BossLevelWithinChapter = 4;

        /// <summary>完整一局的战斗关总数。</summary>
        public const int TotalBattleLevels = ChapterCount * LevelsPerChapter;

        /// <summary>战后路线门最少可选数。</summary>
        public const int MinRouteDoors = 2;

        /// <summary>战后路线门最多可选数。</summary>
        public const int MaxRouteDoors = 3;

        /// <summary>工坊选项③的复活额度增量。</summary>
        public const int WorkshopReviveQuotaBonus = 3;

        /// <summary>工坊选项③给每把总数限量武器补充的弹药。</summary>
        public const int WorkshopTotalAmmoBonus = 2;

        /// <summary>工坊选项④的小队增援人数。</summary>
        public const int WorkshopReinforcementCount = 1;

        /// <summary>回响引信框二次引爆的延迟（秒）。</summary>
        public const float EchoDetonationDelaySeconds = 0.4f;

        /// <summary>欧几里得取模：结果恒落在 [0, modulus)。</summary>
        public static int Mod(int value, int modulus)
        {
            if (modulus <= 0)
                return 0;

            int result = value % modulus;
            return result < 0 ? result + modulus : result;
        }

        /// <summary>槽位下标是否在 [0, slotCount) 内。</summary>
        public static bool IsValidSlot(int slot, int slotCount)
        {
            return slot >= 0 && slot < slotCount;
        }
    }
}
