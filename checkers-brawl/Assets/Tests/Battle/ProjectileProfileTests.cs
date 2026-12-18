using NUnit.Framework;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// <see cref="ProjectileProfile"/> 参数推导测试。
    ///
    /// 【单一弹体口径】全部 <see cref="WeaponId"/> 共用同一份标准抛掷弹物理/尺寸参数
    /// （<see cref="StandardBombRules"/> 单一规则源，数值单源 <see cref="BalanceConfig.Defaults"/>）；
    /// 爆炸参数按武器数值表解析，无爆炸数据的占位武器回落标准炸弹。
    /// 本文件逐条断言「任意武器 → 同一份标准物理参数 + 逐武器爆炸参数」，
    /// 以及 px→世界单位换算（1 单位 = 16px）。
    /// </summary>
    [TestFixture]
    public class ProjectileProfileTests
    {
        static WeaponStats Stats(WeaponId id) => WeaponCatalog.Get(id);

        static readonly WeaponId[] AllWeaponIds =
        {
            WeaponId.Cannonball, WeaponId.CherryBomb, WeaponId.Dynamite, WeaponId.Boulder,
            WeaponId.Banana, WeaponId.Mine, WeaponId.ParachuteBomb, WeaponId.RumBottle,
            WeaponId.PiecesOfEight, WeaponId.GunpowderBarrel, WeaponId.WoodenCrate,
            WeaponId.Anchor, WeaponId.Seagull, WeaponId.TidalWave,
            WeaponId.VoodooDoll, WeaponId.Cannon, WeaponId.SweepingFlame,
        };

        // ------------------------------------------------------------------
        // 任意武器 → 同一份标准炸弹参数
        // ------------------------------------------------------------------

        [Test]
        public void AnyWeapon_YieldsIdenticalStandardPhysicalProfile()
        {
            ProjectileProfile reference = ProjectileProfile.FromStats(Stats(WeaponId.CherryBomb));

            foreach (WeaponId id in AllWeaponIds)
            {
                ProjectileProfile p = ProjectileProfile.FromStats(Stats(id));
                if (id != WeaponId.PiecesOfEight && id != WeaponId.Boulder)
                {
                    Assert.AreEqual(reference.HalfWidth, p.HalfWidth, 1e-6f, id.ToString());
                    Assert.AreEqual(reference.HalfHeight, p.HalfHeight, 1e-6f, id.ToString());
                }
                Assert.AreEqual(id == WeaponId.Boulder ? Stats(id).Weight : reference.Mass, p.Mass, 1e-6f, id.ToString());
                Assert.AreEqual(reference.UsesGravity, p.UsesGravity, id.ToString());
                Assert.AreEqual(reference.GravityScale, p.GravityScale, 1e-6f, id.ToString());
                Assert.AreEqual(reference.TwangMax, p.TwangMax, 1e-6f, id.ToString());
                Assert.AreEqual(id != WeaponId.Boulder, p.HasExplosion, id.ToString());
                Assert.AreEqual(ProjectileShape.Sphere, p.Shape, id.ToString());
            }
        }

        [Test]
        public void ExplosionParams_FollowWeaponCatalog_WithStandardFallback()
        {
            // 保留逐武器差异：profile 的爆炸参数与实弹结算走同一个解析入口，不再全部固定为标准炸弹。
            ProjectileProfile cherry = ProjectileProfile.FromStats(Stats(WeaponId.CherryBomb));
            Assert.AreEqual(20f, cherry.ExplosionSize, 1e-6f);
            Assert.AreEqual(40f, cherry.ExplosionMaxDamage, 1e-6f);

            ProjectileProfile dynamite = ProjectileProfile.FromStats(Stats(WeaponId.Dynamite));
            Assert.AreEqual(105f, dynamite.ExplosionSize, 1e-6f);
            Assert.AreEqual(70f, dynamite.ExplosionMaxDamage, 1e-6f);

            ProjectileProfile barrel = ProjectileProfile.FromStats(Stats(WeaponId.GunpowderBarrel));
            Assert.AreEqual(55f, barrel.ExplosionSize, 1e-6f);
            Assert.AreEqual(30f, barrel.ExplosionMaxDamage, 1e-6f);

            // 无爆炸数据的占位武器回落标准炸弹口径。
            ProjectileProfile crate = ProjectileProfile.FromStats(Stats(WeaponId.WoodenCrate));
            Assert.AreEqual(StandardBombRules.ExplosionSize, crate.ExplosionSize, 1e-6f);
            Assert.AreEqual(StandardBombRules.ExplosionMaxDamage, crate.ExplosionMaxDamage, 1e-6f);

            foreach (WeaponId id in AllWeaponIds)
            {
                WeaponStats stats = Stats(id);
                ProjectileTriggerRules.ResolveExplosionParams(
                    stats, out float expectedSize, out float expectedDamage);
                ProjectileProfile p = ProjectileProfile.FromStats(stats);
                Assert.AreEqual(expectedSize, p.ExplosionSize, 1e-6f, id.ToString());
                Assert.AreEqual(expectedDamage, p.ExplosionMaxDamage, 1e-6f, id.ToString());
            }
        }

        [Test]
        public void PiecesOfEight_UsesThinCoinCollider()
        {
            ProjectileProfile p = ProjectileProfile.FromStats(Stats(WeaponId.PiecesOfEight));

            Assert.AreEqual(ProjectileProfile.CoinHalfWidth, p.HalfWidth, 1e-6f);
            Assert.AreEqual(ProjectileProfile.CoinHalfHeight, p.HalfHeight, 1e-6f);
            Assert.AreEqual(ProjectileProfile.CoinHalfWidth, p.HalfDepth, 1e-6f);
            Assert.AreEqual(0.84f, p.ColliderWidth, 1e-6f, "大金币直径 0.84 m");
            Assert.AreEqual(0.09f, p.ColliderHeight, 1e-6f, "薄金币碰撞高 0.09 m，不悬空");
        }

        [Test]
        public void StandardProfile_MatchesStandardBombRules()
        {
            ProjectileProfile p = ProjectileProfile.FromStats(Stats(WeaponId.Cannonball));

            float half = LevelGeometry.PixelsToUnits(StandardBombRules.HalfSizePixels);
            // 8 / 16 = 0.5 世界单位；全宽 1.0
            Assert.AreEqual(half, p.HalfWidth, 1e-6f);
            Assert.AreEqual(half, p.HalfHeight, 1e-6f);
            Assert.AreEqual(half, p.HalfDepth, 1e-6f);
            Assert.AreEqual(1.0f, p.ColliderWidth, 1e-6f);
            Assert.AreEqual(1.0f, p.ColliderHeight, 1e-6f);
            Assert.AreEqual(1.0f, p.ColliderDepth, 1e-6f);

            // 重量/重力：标准口径 = 角色自重同档，恒吃重力
            Assert.AreEqual(StandardBombRules.Weight, p.Mass, 1e-6f);
            Assert.IsTrue(p.UsesGravity);
            Assert.AreEqual(StandardBombRules.Weight, p.GravityScale, 1e-6f);

            // 初速上限 = 米制满力初速 30 m/s（字面量锁：StandardThrowRules 常量改了这里要红）
            Assert.AreEqual(30f, p.TwangMax, 1e-6f);
        }

        // ------------------------------------------------------------------
        // 爆炸口径单源（StandardBombRules → BalanceConfig.Defaults）
        // ------------------------------------------------------------------

        [Test]
        public void StandardExplosion_ValuesComeFromBalanceDefaults()
        {
            // 无爆炸数据的占位武器回落标准炸弹，用来锁标准口径的单源值。
            ProjectileProfile p = ProjectileProfile.FromStats(Stats(WeaponId.WoodenCrate));

            // 口径契约的字面量锁：标准炸弹爆炸尺寸 30（半径 35px）、爆心伤害 50。
            // 期望值不取自生产常量——常量被改成别的数时本用例要红（改口径必须同步改这里）。
            Assert.IsTrue(p.HasExplosion);
            Assert.AreEqual(30f, p.ExplosionSize, 1e-6f, "标准炸弹爆炸尺寸应为 30");
            Assert.AreEqual(50f, p.ExplosionMaxDamage, 1e-6f, "标准炸弹爆心伤害应为 50");

            // 单源一致性：生产常量与 profile 也必须停在同两个字面量上。
            Assert.AreEqual(30f, BalanceConfig.Defaults.StandardBombExplosionSize, 1e-6f);
            Assert.AreEqual(50f, BalanceConfig.Defaults.StandardBombDamage, 1e-6f);
            Assert.AreEqual(30f, StandardBombRules.ExplosionSize, 1e-6f);
            Assert.AreEqual(50f, StandardBombRules.ExplosionMaxDamage, 1e-6f);
        }

        // ------------------------------------------------------------------
        // 寿命投影仍消费目录数据锚（LimitedToTurn / MaxReuses）
        // ------------------------------------------------------------------

        [Test]
        public void LifetimeProjection_StillReadsCatalogAnchors()
        {
            // LimitedToTurn=true 的武器（如 cherryBomb）→ 非常驻；false（如 mine）→ 常驻投影。
            Assert.IsFalse(ProjectileProfile.FromStats(Stats(WeaponId.CherryBomb)).IsPersistent);
            Assert.IsTrue(ProjectileProfile.FromStats(Stats(WeaponId.Mine)).IsPersistent);

            // 复用次数投影：piecesOfEight 目录记 8 → 8；普通武器 → 1。
            Assert.AreEqual(8, ProjectileProfile.FromStats(Stats(WeaponId.PiecesOfEight)).ReuseCount);
            Assert.AreEqual(1, ProjectileProfile.FromStats(Stats(WeaponId.CherryBomb)).ReuseCount);
        }

        // ------------------------------------------------------------------
        // 放置/掩体路径已收敛为通用抛掷
        // ------------------------------------------------------------------

        [Test]
        public void NoWeapon_IsPlaceable_Anymore()
        {
            foreach (WeaponId id in AllWeaponIds)
            {
                ProjectileProfile p = ProjectileProfile.FromStats(Stats(id));
                Assert.IsFalse(p.IsPlaceable, id.ToString());
                Assert.AreEqual(0, p.PlaceableCount, id.ToString());
                Assert.IsTrue(p.HitsTiles, id.ToString());
            }
        }
    }
}
