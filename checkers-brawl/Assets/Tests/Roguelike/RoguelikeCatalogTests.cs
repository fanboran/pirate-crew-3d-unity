using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace CheckersBrawl.Roguelike.Tests
{
    /// <summary>
    /// 目录数据测试：12 武器 / 5 操作模组 / 三态初始弹药 / 构筑树质变 / 8 破规框 /
    /// 6 单体物件 / 常数词条 / 工坊四选项 / 非法 id 查询。
    /// </summary>
    public class RoguelikeCatalogTests
    {
        [Test]
        public void Weapons_ContainsTwelve_AcrossAllFiveModules()
        {
            Assert.That(RoguelikeCatalog.Weapons.Count, Is.EqualTo(12));

            var ids = new HashSet<RoguelikeWeaponId>();
            var modules = new HashSet<WeaponModule>();
            for (int i = 0; i < RoguelikeCatalog.Weapons.Count; i++)
            {
                WeaponDefinition weapon = RoguelikeCatalog.Weapons[i];
                Assert.That(ids.Add(weapon.Id), Is.True, "武器 id 重复：" + weapon.Id);
                modules.Add(weapon.BaseModule);
                Assert.That(weapon.DisplayName, Is.Not.Null.And.Not.Empty);
                Assert.That(weapon.Branches.Count, Is.GreaterThan(0), weapon.DisplayName + " 缺少构筑树分支");
            }

            Assert.That(modules, Is.EquivalentTo(new[]
            {
                WeaponModule.Throw,
                WeaponModule.Point,
                WeaponModule.Place,
                WeaponModule.Lock,
                WeaponModule.Wave,
            }));
        }

        [Test]
        public void WeaponAmmoKinds_MatchDesignTable()
        {
            AssertWeapon(RoguelikeWeaponId.CherryBomb, WeaponModule.Throw, AmmoKind.Infinite, 0);
            AssertWeapon(RoguelikeWeaponId.Molotov, WeaponModule.Throw, AmmoKind.PerBattle, 2);
            AssertWeapon(RoguelikeWeaponId.DynamiteBarrel, WeaponModule.Place, AmmoKind.PerBattle, 2);
            AssertWeapon(RoguelikeWeaponId.HeavyAnchor, WeaponModule.Point, AmmoKind.PerBattle, 2);
            AssertWeapon(RoguelikeWeaponId.Boulder, WeaponModule.Throw, AmmoKind.PerBattle, 2);
            AssertWeapon(RoguelikeWeaponId.BatteryPanel, WeaponModule.Throw, AmmoKind.Total, 8);
            AssertWeapon(RoguelikeWeaponId.VoodooDoll, WeaponModule.Lock, AmmoKind.PerBattle, 2);
            AssertWeapon(RoguelikeWeaponId.GamblerDice, WeaponModule.Throw, AmmoKind.Total, 7);
            AssertWeapon(RoguelikeWeaponId.BananaBouncer, WeaponModule.Throw, AmmoKind.PerBattle, 2);
            AssertWeapon(RoguelikeWeaponId.ProximityMine, WeaponModule.Throw, AmmoKind.PerBattle, 2);
            AssertWeapon(RoguelikeWeaponId.TacticalCrate, WeaponModule.Place, AmmoKind.PerBattle, 2);
            AssertWeapon(RoguelikeWeaponId.TidalWave, WeaponModule.Wave, AmmoKind.Total, 2);

            Assert.That(RoguelikeCatalog.CountWeaponsByAmmoKind(AmmoKind.Infinite), Is.EqualTo(1));
            Assert.That(RoguelikeCatalog.CountWeaponsByAmmoKind(AmmoKind.PerBattle), Is.EqualTo(8));
            Assert.That(RoguelikeCatalog.CountWeaponsByAmmoKind(AmmoKind.Total), Is.EqualTo(3));
        }

        [Test]
        public void BuildTrees_HaveUsageTransmutationBranches_WithExpectedTargets()
        {
            AssertBranch(RoguelikeWeaponId.CherryBomb, "cherry_point_drop", true, WeaponModule.Point);
            AssertBranch(RoguelikeWeaponId.CherryBomb, "cherry_tri_split", false, WeaponModule.Throw);
            AssertBranch(RoguelikeWeaponId.CherryBomb, "cherry_rubber_fuse", false, WeaponModule.Throw);

            AssertBranch(RoguelikeWeaponId.Molotov, "molotov_skyfire", true, WeaponModule.Point);
            AssertBranch(RoguelikeWeaponId.Molotov, "molotov_oil_barrel", false, WeaponModule.Throw);

            AssertBranch(RoguelikeWeaponId.DynamiteBarrel, "barrel_double", false, WeaponModule.Place);
            AssertBranch(RoguelikeWeaponId.DynamiteBarrel, "barrel_roll", true, WeaponModule.Throw);

            AssertBranch(RoguelikeWeaponId.Boulder, "boulder_meteor", true, WeaponModule.Point);
            AssertBranch(RoguelikeWeaponId.Boulder, "boulder_crystal", false, WeaponModule.Throw);

            AssertBranch(RoguelikeWeaponId.BananaBouncer, "banana_precise", true, WeaponModule.Point);
            AssertBranch(RoguelikeWeaponId.BananaBouncer, "banana_five_petals", false, WeaponModule.Throw);

            Assert.That(RoguelikeCatalog.TryGetBranch(RoguelikeWeaponId.CherryBomb, "cherry_tri_split", out WeaponBuildBranch split), Is.True);
            Assert.That(ContainsEffect(split, WeaponBuildEffectKind.ExtraSplit, 3), Is.True);

            Assert.That(RoguelikeCatalog.TryGetBranch(RoguelikeWeaponId.CherryBomb, "cherry_rubber_fuse", out WeaponBuildBranch rubber), Is.True);
            Assert.That(ContainsEffect(rubber, WeaponBuildEffectKind.ExtraBounce, 2), Is.True);
            Assert.That(ContainsEffect(rubber, WeaponBuildEffectKind.BounceShockwave, 1), Is.True);
        }

        [Test]
        public void BuildTrees_AllBranchesHaveUniqueIds_AndAllMutationsStayWithinKnownKinds()
        {
            for (int w = 0; w < RoguelikeCatalog.Weapons.Count; w++)
            {
                WeaponDefinition weapon = RoguelikeCatalog.Weapons[w];
                var branchIds = new HashSet<string>();
                for (int b = 0; b < weapon.Branches.Count; b++)
                {
                    WeaponBuildBranch branch = weapon.Branches[b];
                    Assert.That(string.IsNullOrEmpty(branch.Id), Is.False, weapon.DisplayName + " 分支 id 为空");
                    Assert.That(branchIds.Add(branch.Id), Is.True,
                        weapon.DisplayName + " 分支 id 重复：" + branch.Id);
                    Assert.That(branch.Effects.Count, Is.GreaterThan(0));

                    for (int e = 0; e < branch.Effects.Count; e++)
                    {
                        WeaponBuildEffect effect = branch.Effects[e];
                        Assert.That(Enum.IsDefined(typeof(WeaponBuildEffectKind), effect.Kind), Is.True);
                        if (effect.Kind == WeaponBuildEffectKind.ChangeModule)
                        {
                            Assert.That(Enum.IsDefined(typeof(WeaponModule), effect.Value), Is.True,
                                "模组质变的取值必须是合法 WeaponModule");
                        }
                        else
                        {
                            Assert.That(effect.Value, Is.GreaterThan(0),
                                "常数效应必须携带正整数常数：" + branch.Id + "/" + effect.Kind);
                        }
                    }
                }
            }
        }

        [Test]
        public void Frames_ContainEight_WithExpectedShapesAndLockStates()
        {
            Assert.That(RoguelikeCatalog.Frames.Count, Is.EqualTo(8));

            BreakFrameDefinition skyEye = RoguelikeCatalog.GetFrame(BreakFrameId.SkyEye);
            Assert.That(skyEye.SlotWidth, Is.EqualTo(2));
            Assert.That(skyEye.IsWelded, Is.False);
            Assert.That(skyEye.IsTeamWide, Is.False);
            Assert.That(skyEye.EffectKind, Is.EqualTo(FrameEffectKind.ForcePointAim));

            BreakFrameDefinition core = RoguelikeCatalog.GetFrame(BreakFrameId.PerpetualCore);
            Assert.That(core.SlotWidth, Is.EqualTo(2));
            Assert.That(core.IsWelded, Is.True);
            Assert.That(core.EffectKind, Is.EqualTo(FrameEffectKind.NoAmmoConsume));

            BreakFrameDefinition split = RoguelikeCatalog.GetFrame(BreakFrameId.SplitFrame);
            Assert.That(split.SlotWidth, Is.EqualTo(2));
            Assert.That(split.EffectKind, Is.EqualTo(FrameEffectKind.ExtraSplit));
            Assert.That(split.Value, Is.EqualTo(2));

            Assert.That(RoguelikeCatalog.GetFrame(BreakFrameId.EchoFuse).EffectKind,
                Is.EqualTo(FrameEffectKind.EchoDetonation));
            Assert.That(RoguelikeCatalog.GetFrame(BreakFrameId.EchoFuse).SlotWidth, Is.EqualTo(2));

            BreakFrameDefinition bounce = RoguelikeCatalog.GetFrame(BreakFrameId.PowerBounce);
            Assert.That(bounce.SlotWidth, Is.EqualTo(3));
            Assert.That(bounce.EffectKind, Is.EqualTo(FrameEffectKind.ExtraBounceWithShockwave));
            Assert.That(bounce.Value, Is.EqualTo(1));

            BreakFrameDefinition death = RoguelikeCatalog.GetFrame(BreakFrameId.DeathExplosion);
            Assert.That(death.SlotWidth, Is.EqualTo(3));
            Assert.That(death.EffectKind, Is.EqualTo(FrameEffectKind.DeathExplosion));

            BreakFrameDefinition neighbor = RoguelikeCatalog.GetFrame(BreakFrameId.NeighborReload);
            Assert.That(neighbor.SlotWidth, Is.EqualTo(2));
            Assert.That(neighbor.IsWelded, Is.True);
            Assert.That(neighbor.EffectKind, Is.EqualTo(FrameEffectKind.NeighborReload));
            Assert.That(neighbor.Value, Is.EqualTo(1));

            BreakFrameDefinition airdrop = RoguelikeCatalog.GetFrame(BreakFrameId.ArmsAirdrop);
            Assert.That(airdrop.IsTeamWide, Is.True);
            Assert.That(airdrop.SlotWidth, Is.EqualTo(0));
            Assert.That(airdrop.IsWelded, Is.False);
            Assert.That(airdrop.EffectKind, Is.EqualTo(FrameEffectKind.AirdropBarrels));
            Assert.That(airdrop.Value, Is.EqualTo(2));
        }

        [Test]
        public void Attachments_ContainSix_WithExpectedConstants()
        {
            Assert.That(RoguelikeCatalog.Attachments.Count, Is.EqualTo(6));

            AttachmentDefinition armor = RoguelikeCatalog.GetAttachment(AttachmentId.ArmorShell);
            Assert.That(armor.MaxHealthBonus, Is.EqualTo(40));
            Assert.That(armor.ReducesKnockback, Is.True);

            AttachmentDefinition boots = RoguelikeCatalog.GetAttachment(AttachmentId.SpringBoots);
            Assert.That(boots.ExtraJumps, Is.EqualTo(1));

            AttachmentDefinition scope = RoguelikeCatalog.GetAttachment(AttachmentId.SniperScope);
            Assert.That(scope.BoostsThrowSpeed, Is.True);
            Assert.That(scope.ThrowAndExplosionDamageBonus, Is.EqualTo(12));

            AttachmentDefinition fuse = RoguelikeCatalog.GetAttachment(AttachmentId.BlastFuse);
            Assert.That(fuse.ExplosionLeavesMines, Is.EqualTo(1));

            AttachmentDefinition kit = RoguelikeCatalog.GetAttachment(AttachmentId.FirstAidKit);
            Assert.That(kit.IsConsumable, Is.True);
            Assert.That(kit.FreeReviveOnce, Is.True);

            AttachmentDefinition anchor = RoguelikeCatalog.GetAttachment(AttachmentId.PersonalAnchor);
            Assert.That(anchor.HasAttachedWeapon, Is.True);
            Assert.That(anchor.AttachedWeaponId, Is.EqualTo(RoguelikeWeaponId.HeavyAnchor));
            Assert.That(anchor.AttachedWeaponAmmoKind, Is.EqualTo(AmmoKind.PerBattle));
            Assert.That(anchor.AttachedWeaponAmmoCount, Is.EqualTo(2));
        }

        [Test]
        public void ConstantAffixes_ArePositiveIntegerConstants_NotPercentReskins()
        {
            Assert.That(RoguelikeCatalog.ConstantAffixes.Count, Is.GreaterThanOrEqualTo(3));

            bool sawBounce = false;
            bool sawSplit = false;
            bool sawBarrel = false;
            var ids = new HashSet<string>();

            for (int i = 0; i < RoguelikeCatalog.ConstantAffixes.Count; i++)
            {
                ConstantAffixDefinition affix = RoguelikeCatalog.ConstantAffixes[i];
                Assert.That(ids.Add(affix.Id), Is.True);
                Assert.That(affix.Value, Is.GreaterThan(0));
                Assert.That(affix.EffectKind, Is.Not.EqualTo(WeaponBuildEffectKind.ChangeModule));

                if (affix.EffectKind == WeaponBuildEffectKind.ExtraBounce && affix.Value == 2)
                    sawBounce = true;
                if (affix.EffectKind == WeaponBuildEffectKind.ExtraSplit && affix.Value == 3)
                    sawSplit = true;
                if (affix.EffectKind == WeaponBuildEffectKind.ExtraPlacement && affix.Value == 1)
                    sawBarrel = true;
            }

            Assert.That(sawBounce, Is.True, "缺少 +2 弹跳常数词条");
            Assert.That(sawSplit, Is.True, "缺少 分裂 3 颗 常数词条");
            Assert.That(sawBarrel, Is.True, "缺少 多放 1 桶 常数词条");
        }

        [Test]
        public void WorkshopOptions_CoverAllChoices()
        {
            Assert.That(RoguelikeCatalog.WorkshopOptions.Count, Is.EqualTo(5));

            var options = new HashSet<WorkshopOption>();
            for (int i = 0; i < RoguelikeCatalog.WorkshopOptions.Count; i++)
            {
                WorkshopOptionDefinition definition = RoguelikeCatalog.WorkshopOptions[i];
                Assert.That(options.Add(definition.Option), Is.True);
                Assert.That(definition.DisplayName, Is.Not.Empty);
            }

            Assert.That(options, Is.EquivalentTo(new[]
            {
                WorkshopOption.OpenWeldedFrame,
                WorkshopOption.FreeBuildBranch,
                WorkshopOption.ReviveAndResupply,
                WorkshopOption.ReinforceSquad,
                WorkshopOption.NewDiceSet,
            }));
        }

        [Test]
        public void CatalogLookups_InvalidIds_ReturnFalseOrThrow()
        {
            Assert.That(RoguelikeCatalog.TryGetWeapon((RoguelikeWeaponId)999, out _), Is.False);
            Assert.That(RoguelikeCatalog.TryGetFrame((BreakFrameId)(-1), out _), Is.False);
            Assert.That(RoguelikeCatalog.TryGetAttachment((AttachmentId)999, out _), Is.False);
            Assert.That(RoguelikeCatalog.TryGetBranch(RoguelikeWeaponId.CherryBomb, "missing", out _), Is.False);
            Assert.That(RoguelikeCatalog.TryGetBranch(RoguelikeWeaponId.CherryBomb, null, out _), Is.False);

            Assert.Throws<ArgumentOutOfRangeException>(() => RoguelikeCatalog.GetWeapon((RoguelikeWeaponId)999));
            Assert.Throws<ArgumentOutOfRangeException>(() => RoguelikeCatalog.GetFrame((BreakFrameId)999));
            Assert.Throws<ArgumentOutOfRangeException>(() => RoguelikeCatalog.GetAttachment((AttachmentId)(-1)));
        }

        static void AssertWeapon(
            RoguelikeWeaponId id, WeaponModule module, AmmoKind ammoKind, int ammoCount)
        {
            WeaponDefinition weapon = RoguelikeCatalog.GetWeapon(id);
            Assert.That(weapon.BaseModule, Is.EqualTo(module), weapon.DisplayName + " 初始模组");
            Assert.That(weapon.AmmoKind, Is.EqualTo(ammoKind), weapon.DisplayName + " 弹药形态");
            Assert.That(weapon.AmmoCount, Is.EqualTo(ammoCount), weapon.DisplayName + " 弹药数");
        }

        static void AssertBranch(
            RoguelikeWeaponId weaponId, string branchId, bool expectsTransmutation, WeaponModule expectedCurrentModule)
        {
            Assert.That(RoguelikeCatalog.TryGetBranch(weaponId, branchId, out WeaponBuildBranch branch), Is.True,
                "找不到分支 " + weaponId + "/" + branchId);
            Assert.That(branch.IsUsageTransmutation, Is.EqualTo(expectsTransmutation),
                branchId + " 是否使用方式级质变");
            Assert.That(branch.IsUsageTransmutation, Is.EqualTo(expectsTransmutation));
            if (expectsTransmutation)
                Assert.That(branch.TransmutesTo(expectedCurrentModule), Is.True);
            else
                Assert.That(branch.TransmutesTo(expectedCurrentModule), Is.False);
        }

        static bool ContainsEffect(WeaponBuildBranch branch, WeaponBuildEffectKind kind, int value)
        {
            for (int i = 0; i < branch.Effects.Count; i++)
            {
                if (branch.Effects[i].Kind == kind && branch.Effects[i].Value == value)
                    return true;
            }

            return false;
        }
    }
}
