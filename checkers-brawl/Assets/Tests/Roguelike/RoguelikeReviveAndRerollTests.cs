using NUnit.Framework;

namespace CheckersBrawl.Roguelike.Tests
{
    /// <summary>
    /// 复活额度、急救备件、永久减员、过关弹药回满、战利品重骰与战败结算。
    /// </summary>
    public class RoguelikeReviveAndRerollTests
    {
        [Test]
        public void DefaultQuota_IsTen_AndEachFallenCostsOne()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.ReviveQuota, Is.EqualTo(RoguelikeRules.InitialReviveQuota));
            Assert.That(run.ReviveQuota, Is.EqualTo(10));

            BattleResolution resolution = run.ResolveVictory(new[] { 1, 2 });

            Assert.That(resolution.ReviveQuotaSpent, Is.EqualTo(2));
            Assert.That(resolution.ReviveQuotaAfter, Is.EqualTo(8));
            Assert.That(resolution.RevivedPieceIds, Is.EquivalentTo(new[] { 1, 2 }));
            Assert.That(resolution.PermanentDeathPieceIds, Is.Empty);
            Assert.That(run.ReviveQuota, Is.EqualTo(8));
            Assert.That(run.PieceCount, Is.EqualTo(4));
        }

        [Test]
        public void FirstAidKit_FreeRevivesWithoutQuota_AndDestroysItself()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 5, initialPieceCount: 4);
            Assert.That(run.TryAttachItem(1, AttachmentId.ArmorShell), Is.True);
            Assert.That(run.TryAttachItem(1, AttachmentId.FirstAidKit), Is.True);

            BattleResolution first = run.ResolveVictory(new[] { 1 });

            Assert.That(first.FirstAidKitUsedPieceIds, Is.EquivalentTo(new[] { 1 }));
            Assert.That(first.RevivedPieceIds, Is.EquivalentTo(new[] { 1 }));
            Assert.That(first.ReviveQuotaSpent, Is.EqualTo(0));
            Assert.That(run.ReviveQuota, Is.EqualTo(5));
            Assert.That(run.Pieces[0].HasAttachment(AttachmentId.FirstAidKit), Is.False, "急救备件触发后销毁");
            Assert.That(run.Pieces[0].HasAttachment(AttachmentId.ArmorShell), Is.True, "其他物件不受影响");

            BattleResolution second = run.ResolveVictory(new[] { 1 });
            Assert.That(second.ReviveQuotaSpent, Is.EqualTo(1));
            Assert.That(run.ReviveQuota, Is.EqualTo(4));
            Assert.That(second.FirstAidKitUsedPieceIds, Is.Empty);
        }

        [Test]
        public void FirstAidKit_WorksEvenAtZeroQuota_ThenNextDeathIsPermanent()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 0, initialPieceCount: 4);
            Assert.That(run.TryAttachItem(1, AttachmentId.FirstAidKit), Is.True);

            BattleResolution first = run.ResolveVictory(new[] { 1 });
            Assert.That(first.FirstAidKitUsedPieceIds, Is.EquivalentTo(new[] { 1 }));
            Assert.That(first.RevivedPieceIds, Is.EquivalentTo(new[] { 1 }));
            Assert.That(run.ReviveQuota, Is.EqualTo(0));
            Assert.That(run.PieceCount, Is.EqualTo(4));

            BattleResolution second = run.ResolveVictory(new[] { 1 });
            Assert.That(second.PermanentDeathPieceIds, Is.EquivalentTo(new[] { 1 }));
            Assert.That(second.RevivedPieceIds, Is.Empty);
            Assert.That(run.ReviveQuota, Is.EqualTo(0));
            Assert.That(run.TryGetPiece(1, out _), Is.False);
            Assert.That(run.PieceCount, Is.EqualTo(3));
        }

        [Test]
        public void QuotaZero_PermanentDeath_RemovesPieceAndDestroysAttachmentsAndOwnedWeapons()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 0, initialPieceCount: 4);
            Assert.That(run.TryAttachItem(1, AttachmentId.ArmorShell), Is.True);
            Assert.That(run.TryAttachItem(1, AttachmentId.PersonalAnchor), Is.True);
            int ownedWeaponId = FindOwnedWeapon(run, 1);
            Assert.That(ownedWeaponId, Is.GreaterThan(0));

            BattleResolution resolution = run.ResolveVictory(new[] { 1, 2 });

            Assert.That(resolution.PermanentDeathPieceIds, Is.EquivalentTo(new[] { 1, 2 }));
            Assert.That(resolution.RevivedPieceIds, Is.Empty);
            Assert.That(resolution.DestroyedWeaponInstanceIds, Is.EquivalentTo(new[] { ownedWeaponId }));
            Assert.That(run.PieceCount, Is.EqualTo(2));
            Assert.That(run.Pieces[0].Id, Is.EqualTo(3));
            Assert.That(run.Pieces[1].Id, Is.EqualTo(4));
            Assert.That(run.TryGetWeapon(ownedWeaponId, out _), Is.False);
            Assert.That(run.ReviveQuota, Is.EqualTo(0));
        }

        [Test]
        public void ResolveVictory_FewerQuotaThanDeaths_UsesLeftToRightOrder()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 1, initialPieceCount: 4);

            BattleResolution resolution = run.ResolveVictory(new[] { 4, 2 });

            Assert.That(resolution.RevivedPieceIds, Is.EquivalentTo(new[] { 2 }),
                "按横排从左到右结算：槽位 1 的棋子 2 先消耗最后 1 点额度");
            Assert.That(resolution.PermanentDeathPieceIds, Is.EquivalentTo(new[] { 4 }));
            Assert.That(resolution.ReviveQuotaSpent, Is.EqualTo(1));
            Assert.That(run.ReviveQuota, Is.EqualTo(0));
            Assert.That(run.PieceCount, Is.EqualTo(3));
            Assert.That(run.Pieces[0].Id, Is.EqualTo(1));
            Assert.That(run.Pieces[1].Id, Is.EqualTo(2));
            Assert.That(run.Pieces[2].Id, Is.EqualTo(3));
        }

        [Test]
        public void ResolveVictory_RefillsPerBattleAmmo_KeepsTotalAmmo_AndOpensLoot()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.Molotov, out int molotovId), Is.True);
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.BatteryPanel, out int batteryId), Is.True);

            Assert.That(run.TryFireWeapon(molotovId, 2), Is.True);
            Assert.That(run.TryFireWeapon(molotovId, 2), Is.True);
            Assert.That(run.TryFireWeapon(batteryId, 2), Is.True);
            Assert.That(run.TryGetWeapon(molotovId, out WeaponInstanceState molotov), Is.True);
            Assert.That(molotov.AmmoRemaining, Is.EqualTo(0));

            run.ResolveVictory(new int[0]);

            Assert.That(molotov.AmmoRemaining, Is.EqualTo(2), "每关限量武器过关回满");
            Assert.That(run.TryGetWeapon(batteryId, out WeaponInstanceState battery), Is.True);
            Assert.That(battery.AmmoRemaining, Is.EqualTo(7), "总数限量武器跨关保留余量");
            Assert.That(run.HasPendingLoot, Is.True);
            Assert.That(run.CanRerollLoot, Is.True);

            run.ClearPendingLoot();
            Assert.That(run.HasPendingLoot, Is.False);
            Assert.That(run.CanRerollLoot, Is.False);
        }

        [Test]
        public void ResolveVictory_IgnoresDuplicateAndUnknownFallenIds()
        {
            RoguelikeRunState run = new RoguelikeRunState();

            BattleResolution resolution = run.ResolveVictory(new[] { 1, 1, 999, 0, -5 });

            Assert.That(resolution.RevivedPieceIds, Is.EquivalentTo(new[] { 1 }));
            Assert.That(resolution.ReviveQuotaSpent, Is.EqualTo(1));
            Assert.That(run.ReviveQuota, Is.EqualTo(9));
            Assert.That(resolution.PermanentDeathPieceIds, Is.Empty);

            // null 视为无人阵亡。
            BattleResolution none = run.ResolveVictory(null);
            Assert.That(none.RevivedPieceIds, Is.Empty);
            Assert.That(run.ReviveQuota, Is.EqualTo(9));
        }

        [Test]
        public void Reroll_CostsOneQuota_OncePerSettlement_AndFailsAtZero()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 2, initialPieceCount: 4);
            Assert.That(run.TryRerollLoot(), Is.False, "不在战利品选择阶段不可重骰");
            Assert.That(run.ReviveQuota, Is.EqualTo(2));

            run.ResolveVictory(new int[0]);
            Assert.That(run.CanRerollLoot, Is.True);

            Assert.That(run.TryRerollLoot(), Is.True);
            Assert.That(run.ReviveQuota, Is.EqualTo(1));
            Assert.That(run.TryRerollLoot(), Is.False, "单次结算只能重骰一次");
            Assert.That(run.ReviveQuota, Is.EqualTo(1));

            run.ResolveVictory(new int[0]); // 新一次结算，重骰次数重置
            Assert.That(run.TryRerollLoot(), Is.True);
            Assert.That(run.ReviveQuota, Is.EqualTo(0));
            Assert.That(run.CanRerollLoot, Is.False);
            Assert.That(run.TryRerollLoot(), Is.False);

            run.ResolveVictory(new int[0]);
            Assert.That(run.HasPendingLoot, Is.True);
            Assert.That(run.CanRerollLoot, Is.False, "额度为 0 时无法重骰");
            Assert.That(run.TryRerollLoot(), Is.False);
            Assert.That(run.ReviveQuota, Is.EqualTo(0));
        }

        [Test]
        public void ResolveDefeat_EndsRun_AndBlocksPreparingNextRoute()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            run.ResolveVictory(new int[0]);
            Assert.That(run.PrepareNextRoute(), Is.True);
            Assert.That(run.RouteDoors.Count, Is.GreaterThan(0));

            BattleResolution defeat = run.ResolveDefeat();

            Assert.That(run.RunFailed, Is.True);
            Assert.That(run.RunComplete, Is.True);
            Assert.That(run.HasPendingLoot, Is.False);
            Assert.That(run.RouteDoors.Count, Is.EqualTo(0));
            Assert.That(run.PrepareNextRoute(), Is.False);
            Assert.That(defeat.ReviveQuotaAfter, Is.EqualTo(run.ReviveQuota));
        }

        static int FindOwnedWeapon(RoguelikeRunState run, int ownerPieceId)
        {
            for (int i = 0; i < run.Weapons.Count; i++)
            {
                if (run.Weapons[i].OwnerPieceId == ownerPieceId)
                    return run.Weapons[i].InstanceId;
            }

            return 0;
        }
    }
}
