using UnityEngine;

namespace CheckersBrawl.Data
{
    /// <summary>
    /// 全局平衡常数的 ScriptableObject 汇总。
    ///
    /// 【口径】默认值为本工程设计值：爆炸常数与帧率有已裁决文档背书
    ///         （爆炸见 <c>docs/技术/3D空间模型对齐.md</c> §5、帧率见同文 §3）；
    ///         摩擦/弹跳默认、inactivity 阈值、得分系数、角色 AABB
    ///         为 <b>【提案/待定】</b>——尚无已裁决文档为其取值背书。
    ///
    /// 【单一来源】默认值只写在嵌套的 <see cref="Defaults"/> 里；
    /// SO 字段的初值引用它，生成器调用 <see cref="ApplyDefaults"/> 做幂等覆盖；
    /// 运行时规则类（ScoreRules / TurnRules / LevelGeometry / CrewCatalog）的常量也引用它，
    /// 全工程不出现第二份数值。
    /// </summary>
    [CreateAssetMenu(menuName = "CheckersBrawl/Data/平衡常数", fileName = "BalanceConfig")]
    public class BalanceConfig : ScriptableObject
    {
        /// <summary>平衡常数的真值来源（纯 C#，无头验证台可断言）。</summary>
        public static class Defaults
        {
            /// <summary>§5.3：爆炸半径 <c>radius = size/2 + 20</c>。</summary>
            public const float ExplosionRadiusPadding = 20f;

            /// <summary>§5.3：击退系数 <c>k = 0.06 * falloff * maxDamage</c>。</summary>
            public const float KnockbackCoefficient = 0.06f;

            /// <summary>§5.3：击退水平分量倍率（<c>dir * 5k</c>）。</summary>
            public const float KnockbackHorizontal = 5f;

            /// <summary>§5.3：击退垂直分量倍率（<c>dir * 5k - 6k</c>，总是额外上抛）。</summary>
            public const float KnockbackVertical = 6f;

            /// <summary>默认摩擦（【提案/待定】）。</summary>
            public const float DefaultFriction = 2f;

            /// <summary>默认弹跳（【提案/待定】）。</summary>
            public const float DefaultBounce = 0.2f;

            /// <summary>全局 inactivity 超过 10 帧（≈0.4s 无活动）推进回合（【提案/待定】）。</summary>
            public const int InactivityFramesToAdvance = 10;

            /// <summary>§1：原版帧率 25 fps（所有"每帧"量纲都基于它）。</summary>
            public const int OriginalFps = 25;

            /// <summary>关卡得分 <c>floor(平均血量*20 - 回合数*25)</c> 的血量权重（【提案/待定】）。</summary>
            public const float ScoreHealthWeight = 20f;

            /// <summary>回合数惩罚系数（每回合 -25）（【提案/待定】）。</summary>
            public const float ScoreTurnPenalty = 25f;

            /// <summary>得分下限系数（下限 = 关卡序号 × 10）（【提案/待定】）。</summary>
            public const float ScoreFloorPerLevel = 10f;

            /// <summary>角色 AABB 半宽（【提案/待定】）。</summary>
            public const float CharHalfWidth = 6f;

            /// <summary>角色 AABB 半高（【提案/待定】）。</summary>
            public const float CharHalfHeight = 8f;

        // ---- 标准炸弹口径 ----
        // 全部 WeaponId 共用的标准小炸弹：爆炸尺寸与爆心伤害。消费方是
        // Combat/StandardBombRules（唯一入口），武器重做定稿后只改这里。
        /// <summary>标准炸弹爆炸尺寸参数：radius = size/2 + ExplosionRadiusPadding。
        /// 【提案/待定】取值使半径恰为一格（32px = 2 m）：小炸弹的杀伤圈以格为量级，
        /// 爆心所在格及相邻半格内受击，不越过邻格中线太深。</summary>
        public const float StandardBombExplosionSize = 24f;

            /// <summary>标准炸弹爆心最大伤害（满血 100 的两发线）。
            /// 【已裁决：当前维持占位档；伤害 50 有逆向 §5.2 樱桃系基准背书，武器重做定稿时再裁】。</summary>
            public const float StandardBombDamage = 50f;
        }

        [Header("爆炸（§5.3）")]
        [SerializeField, Tooltip("爆炸半径附加量：radius = size/2 + 本值。§5.3：20。")]
        float explosionRadiusPadding = Defaults.ExplosionRadiusPadding;

        [SerializeField, Tooltip("击退系数 k = 系数 × falloff × maxDamage。§5.3：0.06。")]
        float knockbackCoefficient = Defaults.KnockbackCoefficient;

        [SerializeField, Tooltip("击退水平分量倍率（dir × 5k）。§5.3：5。")]
        float knockbackHorizontal = Defaults.KnockbackHorizontal;

        [SerializeField, Tooltip("击退垂直分量倍率（dir × 5k - 6k，总是额外上抛）。§5.3：6。")]
        float knockbackVertical = Defaults.KnockbackVertical;

        [Header("物理默认")]
        [SerializeField, Tooltip("默认摩擦（【提案/待定】）：2。")]
        float defaultFriction = Defaults.DefaultFriction;

        [SerializeField, Tooltip("默认弹跳（【提案/待定】）：0.2。")]
        float defaultBounce = Defaults.DefaultBounce;

        [Header("回合与帧率（§3.1 / §1）")]
        [SerializeField, Tooltip("全局 inactivity 达 N 帧（≈0.4s 无活动）后推进回合（【提案/待定】）：10。")]
        int inactivityFramesToAdvance = Defaults.InactivityFramesToAdvance;

        [SerializeField, Tooltip("原版帧率。§1：25 fps。")]
        int originalFps = Defaults.OriginalFps;

        [Header("分数")]
        [SerializeField, Tooltip("关卡得分血量权重：floor(平均血量 × 本值 - 回合数 × 惩罚)（【提案/待定】）：20。")]
        float scoreHealthWeight = Defaults.ScoreHealthWeight;

        [SerializeField, Tooltip("关卡得分回合惩罚系数（每回合 -25）（【提案/待定】）。")]
        float scoreTurnPenalty = Defaults.ScoreTurnPenalty;

        [SerializeField, Tooltip("得分下限系数（下限 = 关卡序号 × 本值）（【提案/待定】）。")]
        float scoreFloorPerLevel = Defaults.ScoreFloorPerLevel;

        [Header("角色 AABB")]
        [SerializeField, Tooltip("角色 AABB 半宽（【提案/待定】）。")]
        float charHalfWidth = Defaults.CharHalfWidth;

        [SerializeField, Tooltip("角色 AABB 半高（【提案/待定】）。")]
        float charHalfHeight = Defaults.CharHalfHeight;

        // 只读访问器
        public float ExplosionRadiusPadding => explosionRadiusPadding;
        public float KnockbackCoefficient => knockbackCoefficient;
        public float KnockbackHorizontal => knockbackHorizontal;
        public float KnockbackVertical => knockbackVertical;
        public float DefaultFriction => defaultFriction;
        public float DefaultBounce => defaultBounce;
        public int InactivityFramesToAdvance => inactivityFramesToAdvance;
        public int OriginalFps => originalFps;
        public float ScoreHealthWeight => scoreHealthWeight;
        public float ScoreTurnPenalty => scoreTurnPenalty;
        public float ScoreFloorPerLevel => scoreFloorPerLevel;
        public float CharHalfWidth => charHalfWidth;
        public float CharHalfHeight => charHalfHeight;

        /// <summary>把全部字段重置为 <see cref="Defaults"/> 的真值（生成器幂等覆盖用）。</summary>
        public void ApplyDefaults()
        {
            explosionRadiusPadding = Defaults.ExplosionRadiusPadding;
            knockbackCoefficient = Defaults.KnockbackCoefficient;
            knockbackHorizontal = Defaults.KnockbackHorizontal;
            knockbackVertical = Defaults.KnockbackVertical;
            defaultFriction = Defaults.DefaultFriction;
            defaultBounce = Defaults.DefaultBounce;
            inactivityFramesToAdvance = Defaults.InactivityFramesToAdvance;
            originalFps = Defaults.OriginalFps;
            scoreHealthWeight = Defaults.ScoreHealthWeight;
            scoreTurnPenalty = Defaults.ScoreTurnPenalty;
            scoreFloorPerLevel = Defaults.ScoreFloorPerLevel;
            charHalfWidth = Defaults.CharHalfWidth;
            charHalfHeight = Defaults.CharHalfHeight;
        }
    }
}
