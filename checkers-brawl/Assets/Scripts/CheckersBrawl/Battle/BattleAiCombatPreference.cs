using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>只看玩家也知道的血量、目标标识与现有装备，不读取未来战果、箱内物品或 RNG。</summary>
    public readonly struct BattleAiTarget
    {
        public readonly Vector3 Pivot;
        public readonly int Health, MaxHealth, CrewId;
        public readonly bool HasCrown;

        public BattleAiTarget(Vector3 pivot, int health, int maxHealth, bool hasCrown, int crewId = -1)
        {
            Pivot = pivot;
            Health = Mathf.Max(1, health);
            MaxHealth = Mathf.Max(Health, maxHealth);
            HasCrown = hasCrown;
            CrewId = crewId;
        }
    }

    public readonly struct BattleAiObjective
    {
        public readonly bool HuntCrown, ProtectCrown;
        public BattleAiObjective(bool huntCrown, bool protectCrown)
        {
            HuntCrown = huntCrown;
            ProtectCrown = protectCrown;
        }
    }

    internal static class BattleAiCombatPreference
    {
        internal static float TargetWeight(in BattleAiTarget target, in BattleAiObjective objective)
        {
            float wounded = 1f - (float)target.Health / target.MaxHealth;
            return 1f + wounded * .20f + (target.HasCrown && objective.HuntCrown ? .72f : 0f);
        }

        internal static float RiskWeight(in BattleAiActor actor, in BattleAiObjective objective)
            => actor.HasCrown && objective.ProtectCrown ? 1.95f : 1f;

        internal static float ShotValue(in BattleAiTarget target, in BattleAiObjective objective,
            float damage, float ringOut, int ammo)
        {
            bool keyTarget = target.HasCrown && objective.HuntCrown;
            float credit = Mathf.Min(damage, target.Health) * (keyTarget ? 1.43f : 1f);
            // 不是拿目标全部生命去凑伤害。留足浮点和命中误差，可信的收尾才有明显优先级。
            if (damage >= target.Health + 1f)
                credit += keyTarget ? 55f : 15f;
            credit += (keyTarget ? 22f : 13f) * ringOut;
            float cost = ammo == int.MaxValue ? 0f : ammo <= 1 ? 9f : ammo <= 3 ? 6f : 3.5f;
            return Mathf.Max(.05f, credit - cost);
        }

        internal static float SupplyValue(in BattleAiActor actor, in BattleAiObjective objective,
            float originRisk, float arrivalRisk, float nearestEnemyAtArrival)
        {
            bool crown = actor.HasCrown && objective.ProtectCrown;
            if (nearestEnemyAtArrival < (crown ? 6.0f : 2.4f) ||
                arrivalRisk > (crown ? .15f : .43f) ||
                arrivalRisk > originRisk + (crown ? .03f : .20f))
                return float.NegativeInfinity;

            int reserves = 0;
            for (int i = 0; i < actor.Inventory.Count; i++)
            {
                if (!actor.Inventory.TryGetWeaponAt(i, out WeaponId id) || id == WeaponId.Cannonball ||
                    !BattleAiRules.CanPlanThrow(id))
                    continue;
                reserves += Mathf.Min(4, actor.Inventory.UsesRemainingAt(i));
            }

            // 未开箱只按「未知的一至三件奖励」计。替代安全炮法的价值有限，最后一冠不是默认搬运工。
            float stockValue = reserves == 0 ? 16f : reserves <= 2 ? 11.5f : 7f;
            return stockValue + Mathf.Max(0f, originRisk - arrivalRisk) * 12f - 12f * arrivalRisk -
                (crown ? 7f : 0f);
        }
    }
}
