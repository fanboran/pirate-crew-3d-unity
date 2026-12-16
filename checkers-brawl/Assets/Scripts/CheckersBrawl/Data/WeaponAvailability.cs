namespace CheckersBrawl.Data
{
    /// <summary>
    /// 武器面板与补给共享的可玩集合：接触炮弹、停稳爆炸的炸药、可跳弹与点击触发的香蕉、
    /// 可多回合复用的八枚金币；未接完整行为的武器不供应。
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
                || id == WeaponId.Banana || id == WeaponId.PiecesOfEight;
        }
    }
}
