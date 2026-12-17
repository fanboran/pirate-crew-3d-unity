using CheckersBrawl.Data;

namespace CheckersBrawl.Battle
{
    /// <summary>棋子的开局角色来自携带物，不改外形或基础属性。双方与热座使用同一套发放。</summary>
    public static class BattleOpeningKit
    {
        // 同一轮选人就能在高空、低岸、搭台和接力之间取舍。小队不足四人时合并空席的职责。
        static readonly WeaponId[][] Sets =
        {
            new[] { WeaponId.Anchor, WeaponId.Banana, WeaponId.Boulder, WeaponId.Seagull },
            new[] { WeaponId.TidalWave, WeaponId.Dynamite, WeaponId.RumBottle },
            new[] { WeaponId.WoodenCrate, WeaponId.CherryBomb, WeaponId.Mine },
            new[] { WeaponId.GunpowderBarrel, WeaponId.ParachuteBomb, WeaponId.VoodooDoll }
        };

        public static void Apply(BattleTeam team)
        {
            if (team == null) return;
            var units = team.Characters;
            for (int slot = 0; slot < units.Count; slot++)
                if (units[slot] != null) ApplyTo(units[slot].Inventory, slot, units.Count);
        }

        /// <summary>只读枚举一个实战席位的岗位道具，含减员后并入该席的职责；不读取或改变棋子库存。</summary>
        public static System.Collections.Generic.IEnumerable<WeaponId> ForSeat(int slot, int count)
        {
            if (slot < 0 || slot >= count) yield break;
            for (int i = slot; i < System.Math.Max(count, Sets.Length); i += count)
                foreach (var id in Sets[i % Sets.Length])
                    if (WeaponAvailability.IsPlayable(id))
                        yield return id;
        }

        internal static void ApplyPersonalAnchor(WeaponInventory bag, int uses)
        {
            // 装备提供有限的额外库存；制式席位原有的那一发照旧，实际消耗沿用战斗背包。
            for (int i = 0; i < uses; ++i)
                bag.AddFiniteSupply(WeaponId.Anchor);
        }

        public static void ApplyTo(WeaponInventory bag, int slot, int count)
        {
            if (bag == null) return;
            foreach (var id in ForSeat(slot, count))
                if (!bag.Contains(id))
                    bag.AddFiniteSupply(id);
        }
    }
}
