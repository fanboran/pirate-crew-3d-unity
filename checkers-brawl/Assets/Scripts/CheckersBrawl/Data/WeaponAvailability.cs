namespace CheckersBrawl.Data
{
    /// <summary>
    /// 局内可下达完整操作的道具集合。持有、能否使用、AI 是否会操纵是不同条件。
    ///
    /// 【为什么放在 Data 而不是 UI】可玩性是武器内容口径，HUD/测试/关卡配装都要读同一份；
    /// 放在 UI 里会让编辑器构建器为了校验去引用 UI 程序集。
    /// </summary>
    public static class WeaponAvailability
    {
        /// <summary>该武器格是否可按（与库存是否拥有无关）。</summary>
        public static bool IsPlayable(WeaponId id)
        {
            return id == WeaponId.Cannonball || id == WeaponId.Dynamite
                || id == WeaponId.Banana || id == WeaponId.PiecesOfEight
                || id == WeaponId.WoodenCrate || id == WeaponId.GunpowderBarrel
                || id == WeaponId.Anchor || id == WeaponId.TidalWave
                || id == WeaponId.Mine || id == WeaponId.RumBottle
                || id == WeaponId.Boulder || id == WeaponId.VoodooDoll
                || id == WeaponId.CherryBomb || id == WeaponId.ParachuteBomb || id == WeaponId.Seagull;
        }
    }
}
