namespace CheckersBrawl.Roguelike
{
    /// <summary>棋局契约。王冠是本场目标，不改变队伍、棋子身份和局外成长。</summary>
    public readonly struct RunObjective
    {
        public readonly bool GuardFirst;
        public readonly int EnemyCrowns;

        RunObjective(bool guardFirst, int enemyCrowns)
        {
            GuardFirst = guardFirst;
            EnemyCrowns = enemyCrowns;
        }

        public static RunObjective For(NodeType node, int chapter)
        {
            if (node == NodeType.Elite) return new RunObjective(true, 0);
            if (node != NodeType.Boss) return default;
            return new RunObjective(chapter == RoguelikeRules.ChapterCount, chapter == 1 ? 1 : 2);
        }

        // 保护目标和进攻目标分开计算。双方同一物理步失冠仍按单人同归于尽判负。
        public bool PlayerStanding(bool anyAlive, bool firstAlive) => anyAlive && (!GuardFirst || firstAlive);
        public bool RivalStanding(bool anyAlive, int crownsLeft) => anyAlive && (EnemyCrowns == 0 || crownsLeft > 0);
    }
}
