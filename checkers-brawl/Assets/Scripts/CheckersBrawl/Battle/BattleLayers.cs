namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗场景的层号契约（ProjectSettings/TagManager.asset 里按名登记）。
    ///
    /// 小地图相机只渲 <see cref="MinimapWorld"/>：关卡陈设实例化时整棵子树落到这一层，
    /// 单位、水面、UI、选中覆盖件都不在层内——小地图底图天然只有静态陈设，单位由点位层表达。
    /// </summary>
    public static class BattleLayers
    {
        /// <summary>地形碰撞代理层（8）：平台模型生成的 MeshCollider，供战斗物理查询使用。</summary>
        public const int Terrain = 8;

        /// <summary>地形碰撞代理层掩码。</summary>
        public const int TerrainMask = 1 << Terrain;

        /// <summary>小地图可见的关卡陈设层（30）。</summary>
        public const int MinimapWorld = 30;
    }
}
