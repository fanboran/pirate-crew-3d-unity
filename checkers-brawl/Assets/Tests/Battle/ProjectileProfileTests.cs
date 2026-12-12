using NUnit.Framework;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// <see cref="ProjectileProfile"/> 参数推导测试。
    ///
    /// 【单一弹体口径】全部 <see cref="WeaponId"/> 都映射到同一份标准小炸弹 profile
    /// （<see cref="StandardBombRules"/> 单一规则源，数值单源 <see cref="BalanceConfig.Defaults"/>）。
    /// 本文件逐条断言「任意武器 → 同一份标准参数」，以及 px→世界单位换算（1 单位 = 16px）。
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
        public void AnyWeapon_YieldsIdenticalStandardProfile()
        {
            ProjectileProfile reference = ProjectileProfile.FromStats(Stats(WeaponId.CherryBomb));

            foreach (WeaponId id in AllWeaponIds)
            {
                ProjectileProfile p = ProjectileProfile.FromStats(Stats(id));
                if (id != WeaponId.PiecesOfEight)
                {
                    Assert.AreEqual(reference.HalfWidth, p.HalfWidth, 1e-6f, id.ToString());
                    Assert.AreEqual(reference.HalfHeight, p.HalfHeight, 1e-6f, id.ToString());
                }
                Assert.AreEqual(reference.Mass, p.Mass, 1e-6f, id.ToString());
                Assert.AreEqual(reference.UsesGravity, p.UsesGravity, id.ToString());
                Assert.AreEqual(reference.GravityScale, p.GravityScale, 1e-6f, id.ToString());
                Assert.AreEqual(reference.TwangMax, p.TwangMax, 1e-6f, id.ToString());
                Assert.AreEqual(reference.HasExplosion, p.HasExplosion, id.ToString());
                Assert.AreEqual(reference.ExplosionSize, p.ExplosionSize, 1e-6f, id.ToString());
                Assert.AreEqual(reference.ExplosionMaxDamage, p.ExplosionMaxDamage, 1e-6f, id.ToString());
                Assert.AreEqual(ProjectileShape.Sphere, p.Shape, id.ToString());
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
            ProjectileProfile p = ProjectileProfile.FromStats(Stats(WeaponId.CherryBomb));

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
