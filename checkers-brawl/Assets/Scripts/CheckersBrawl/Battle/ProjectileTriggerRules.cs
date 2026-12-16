using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using DataTrigger = CheckersBrawl.Data.WeaponTrigger;
using CombatTrigger = CheckersBrawl.Combat.WeaponTrigger;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 武器引爆判定的桥接（纯 C#）。
    ///
    /// 【为什么要桥接】数值层 <see cref="WeaponStats.Trigger"/> 用 <see cref="DataTrigger"/>
    /// （[Flags]，一件武器可并列多个触发条件，如 banana = OnRest | OnClick）；
    /// 而 §5.2 的判定规则实现（已有 86 条测试）在 <see cref="WeaponTriggerRules.ShouldDetonate"/>，
    /// 它只接受单个 <see cref="CombatTrigger"/>。本类负责把 flags 拆成五个单值触发类，
    /// 逐个复用 <see cref="WeaponTriggerRules.ShouldDetonate"/>（<b>不另写一套判定</b>），
    /// 任一为真即引爆。
    ///
    /// 【覆盖 §5.2 五类触发】
    ///   接触即爆   DataTrigger.OnContact      → CombatTrigger.Contact
    ///   静止引爆   DataTrigger.OnRest         → CombatTrigger.AtRest
    ///   点击引爆   DataTrigger.OnClick        → CombatTrigger.Click
    ///   邻近引信   DataTrigger.ProximityFuse  → CombatTrigger.ProximityFuse
    ///   被爆炸命中 DataTrigger.OnExplosionHit → CombatTrigger.BlastContact
    ///   OnPlace / Special / None 不产生主动引爆（放置与专用机制各自处理）。
    ///
    /// 【出处】静态逆向文档 §5.2「触发/引爆条件」列。
    /// </summary>
    public static class ProjectileTriggerRules
    {
        /// <summary>本帧是否应引爆（对 flags 里每个触发类取 OR）。</summary>
        public static bool ShouldDetonateThisFrame(DataTrigger trigger, in TriggerContext context)
        {
            if (Has(trigger, DataTrigger.OnContact)
                && WeaponTriggerRules.ShouldDetonate(CombatTrigger.Contact, context))
                return true;

            if (Has(trigger, DataTrigger.OnRest)
                && WeaponTriggerRules.ShouldDetonate(CombatTrigger.AtRest, context))
                return true;

            if (Has(trigger, DataTrigger.OnClick)
                && WeaponTriggerRules.ShouldDetonate(CombatTrigger.Click, context))
                return true;

            if (Has(trigger, DataTrigger.ProximityFuse)
                && WeaponTriggerRules.ShouldDetonate(CombatTrigger.ProximityFuse, context))
                return true;

            if (Has(trigger, DataTrigger.OnExplosionHit)
                && WeaponTriggerRules.ShouldDetonate(CombatTrigger.BlastContact, context))
                return true;

            return false;
        }

        /// <summary>是否具备「被爆炸命中即爆」的连锁触发（火药桶）。</summary>
        public static bool CanChainFromBlast(DataTrigger trigger)
        {
            return Has(trigger, DataTrigger.OnExplosionHit);
        }

        /// <summary>是否具备点击触发（banana 的玩家点击引爆）。</summary>
        public static bool HasClickTrigger(DataTrigger trigger)
        {
            return Has(trigger, DataTrigger.OnClick);
        }

        /// <summary>是否具备邻近引信（mine）。</summary>
        public static bool HasProximityFuse(DataTrigger trigger)
        {
            return Has(trigger, DataTrigger.ProximityFuse);
        }

        /// <summary>是否具备静止触发（dynamite / banana）。</summary>
        public static bool HasRestTrigger(DataTrigger trigger)
        {
            return Has(trigger, DataTrigger.OnRest);
        }

        /// <summary>地雷邻近感应半径（60px 折算世界米）。</summary>
        public static float ProximityRadiusUnits => LevelGeometry.PixelsToUnits(60f);

        /// <summary>地雷引信总帧数（60 帧 @ 25Hz）。</summary>
        public const int ProximityFuseFrames = 60;

        /// <summary>地雷部署初期忽略感应帧数（10 帧 @ 25Hz）。</summary>
        public const int ProximityIgnoreFrames = 10;

        /// <summary>
        /// 按武器数值表解析引爆范围与最大伤害：
        /// 武器自身配置了爆炸参数时使用其数值；无爆炸参数的过渡占位武器回落标准炸弹默认档。
        /// </summary>
        public static void ResolveExplosionParams(
            in WeaponStats stats, out float explosionSize, out float explosionMaxDamage)
        {
            if (stats.Id == WeaponId.Boulder)
            {
                explosionSize = explosionMaxDamage = 0f;
                return;
            }
            if (stats.HasExplosion)
            {
                explosionSize = stats.ExplosionSize;
                explosionMaxDamage = stats.ExplosionMaxDamage;
                return;
            }

            explosionSize = StandardBombRules.ExplosionSize;
            explosionMaxDamage = StandardBombRules.ExplosionMaxDamage;
        }

        /// <summary>
        /// 推进一物理步的邻近引信状态（纯逻辑，供 <see cref="WeaponProjectile"/> 与单测复用）：
        ///   1. 初始忽略期内递减忽略计数，不点燃；
        ///   2. 忽略期结束后，若有移动中单位进入感应半径，点燃引信并装填 <see cref="ProximityFuseFrames"/>；
        ///   3. 引信点燃后逐帧递减至 0。
        /// </summary>
        public static void StepProximityFuse(
            ref bool fuseArmed,
            ref int fuseFramesRemaining,
            ref int ignoreFramesRemaining,
            bool anyMovingCrewInRange)
        {
            if (ignoreFramesRemaining > 0)
            {
                ignoreFramesRemaining--;
                return;
            }

            if (!fuseArmed && anyMovingCrewInRange)
            {
                fuseArmed = true;
                fuseFramesRemaining = ProximityFuseFrames;
                return;
            }

            if (fuseArmed && fuseFramesRemaining > 0)
                fuseFramesRemaining--;
        }

        static bool Has(DataTrigger value, DataTrigger flag)
        {
            return (value & flag) != 0;
        }
    }
}
