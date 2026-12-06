namespace CheckersBrawl.Data
{
    /// <summary>
    /// 武器面板的**可玩集合**：现阶段只有炸弹（第一格）与八枚金币真正接通
    /// 投掷链；其余武器格只保留数据壳，面板上置灰不可按。
    ///
    /// 【为什么放在 Data 而不是 UI】可玩性是武器内容口径，HUD/测试/关卡配装都要读同一份；
    /// 放在 UI 里会让编辑器构建器为了校验去引用 UI 程序集。
    /// </summary>
    public static class WeaponAvailability
    {
        /// <summary>该武器格是否可按（与库存是否拥有无关）。</summary>
        public static bool IsPlayable(WeaponId id)
        {
            return id == WeaponId.Cannonball || id == WeaponId.PiecesOfEight;
        }
    }
}
