using UnityEngine;

namespace CheckersBrawl.Visual
{
    /// <summary>
    /// 部件材质角色。每个角色对应一份**共享材质资产**（`Assets/Art/Materials/Crew/`），
    /// 由 <c>CrewVisualPrefabBuilder</c> 逐角色生成——枚举里留一个角色，装配链就出一份材质。
    ///
    /// 【阵营色纪律】只有 <see cref="TeamCloth"/> 走阵营色（红 #FF3A29 / 蓝 #3366FF），
    /// 且运行时由 <c>UnitOutlineBinder</c> 用 MaterialPropertyBlock 写 <c>_BaseColor</c> 覆盖；
    /// 球头的木色不跟阵营变。
    /// </summary>
    public enum CrewMaterialRole
    {
        /// <summary>Body 圆台的阵营色布料——运行时按队伍改 _BaseColor。</summary>
        TeamCloth = 0,

        /// <summary>Head 圆球的木色 #D4A76A。</summary>
        Wood = 1,
    }

    /// <summary>
    /// 单位视觉调色板与材质角色取色。纯 C# 静态类，无头验证台可断言。
    /// （职业外观为单一档；战斗符号的 UI 短名映射由 <c>UiSkin.CrewKey</c> 独立承担。）
    /// </summary>
    public static class CrewVisualCatalog
    {

        // ------------------------------------------------------------------
        // 调色板（docs/设计/美术.md / §3.1；造型规范 §2.1）
        // 注：直接取 hex 的 0-1 归一化值，不做 sRGB→Linear 转换——与本工程既有材质
        //     （BattleSceneSetup 里的 new Color(...)）保持同一口径；若日后统一色彩空间，
        //     应整体迁移而不是只改角色。
        // ------------------------------------------------------------------

        /// <summary>红队阵营色 #FF3A29（静态文档:721）。</summary>
        public static readonly Color TeamRed = new Color(1.000f, 0.228f, 0.161f, 1f);

        /// <summary>蓝队阵营色 #3366FF（静态文档:721）。</summary>
        public static readonly Color TeamBlue = new Color(0.200f, 0.400f, 1.000f, 1f);

        /// <summary>木 #D4A76A（gdd.md:820 木材暗档到中间调之间取中间调）。</summary>
        public static readonly Color Wood = new Color(0.831f, 0.655f, 0.416f, 1f);

        // ------------------------------------------------------------------
        // 材质角色取色
        // ------------------------------------------------------------------

        /// <summary>取材质角色的基础色；<see cref="CrewMaterialRole.TeamCloth"/> 默认给红队色（运行时被 MPB 覆盖）。</summary>
        public static Color RoleColor(CrewMaterialRole role)
        {
            switch (role)
            {
                case CrewMaterialRole.TeamCloth: return TeamRed;
                case CrewMaterialRole.Wood: return Wood;
                default: return Color.white;
            }
        }

        /// <summary>材质角色名 → 资产文件名（不含扩展名）。</summary>
        public static string MaterialFileName(CrewMaterialRole role)
        {
            return "Crew" + role;
        }

    }
}
