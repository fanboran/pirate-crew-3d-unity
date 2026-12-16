using System.Collections.Generic;
using NUnit.Framework;

namespace CheckersBrawl.Roguelike.Tests
{
    /// <summary>
    /// 三态弹药、出手扣减、归零销毁、补给、破规免消耗、构筑树使用方式质变与邻居装填。
    /// </summary>
    public class RoguelikeAmmoTests
    {
        [Test]
        public void Workshop_RestoresBothMissingDiceWithoutDuplicatingOthers()
        {
            var run = new RoguelikeRunState();
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id);
            run.TryGetWeapon(id, out var bag);
            Assert.That(run.TryPlayDie(id, 2, DieKind.D12, out _), Is.True);
            Assert.That(run.TryPlayDie(id, 2, DieKind.Percentile, out _), Is.True);
            var result = run.ApplyWorkshopOption(WorkshopOption.ReviveAndResupply);
            Assert.That(result.ResuppliedWeaponCount, Is.EqualTo(1));
            foreach (DieKind kind in System.Enum.GetValues(typeof(DieKind)))
                Assert.That(bag.DiceCount(kind), Is.EqualTo(1), kind.ToString());
        }

        [Test]
        public void GamblerDice_ConsumesThenRejectsDuplicate_AndResuppliesMissingDie()
        {
            var run = new RoguelikeRunState();
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id);
            run.TryGetWeapon(id, out WeaponInstanceState bag);
            Assert.That(bag.DiceCount(DieKind.D20), Is.EqualTo(1));

            Assert.That(run.TryPlayDie(id, 2, DieKind.D20, out _), Is.True);
            Assert.That(bag.DiceCount(DieKind.D20), Is.EqualTo(0));
            Assert.That(run.TryPlayDie(id, 2, DieKind.D20, out _), Is.False);
            Assert.That(bag.DiceCount(DieKind.D20), Is.EqualTo(0));

            run.ResolveVictory(new int[0]);
            Assert.That(bag.AmmoRemaining, Is.EqualTo(6));
            Assert.That(bag.DiceCount(DieKind.D20), Is.Zero);
            Assert.That(run.TryResupplyTotalAmmo(id, 1), Is.True);
            Assert.That(bag.DiceCount(DieKind.D20), Is.EqualTo(1));
        }

        [Test]
        public void GamblerDice_InstancesAreIndependent_AndRejectInvalidDieKind()
        {
            var run = new RoguelikeRunState();

            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int firstId);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int secondId);
            run.TryGetWeapon(firstId, out WeaponInstanceState firstBag);
            run.TryGetWeapon(secondId, out WeaponInstanceState secondBag);

            Assert.That(run.TryPlayDie(firstId, 2, DieKind.D20, out _), Is.True);
            Assert.That(firstBag.DiceCount(DieKind.D20), Is.EqualTo(0));
            Assert.That(secondBag.DiceCount(DieKind.D20), Is.EqualTo(1));

            Assert.That(run.TryPlayDie(secondId, 2, (DieKind)(-1), out _), Is.False);
            Assert.That(secondBag.DiceCount(DieKind.D20), Is.EqualTo(1));
        }

        [Test]
        public void Dice_FreeChoiceStillRequiresStock_AndLastDieRemovesSet()
        {
            var run = new RoguelikeRunState();
            RemoveAllFrames(run);
            Assert.That(run.TryAddFrame(BreakFrameId.PerpetualCore, 1, out _), Is.True);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id);
            Assert.That(run.TryPlayDie(run.Weapons[0].InstanceId, 1, DieKind.D4, out _), Is.False);
            Assert.That(run.TryPlayDie(id, 1, DieKind.D4, out var free), Is.True);
            Assert.That(free.FreeByRule, Is.True);
            Assert.That(free.AmmoRemainingAfter, Is.EqualTo(7));
            Assert.That(run.TryFireWeapon(id, 3), Is.True);
            Assert.That(run.TryPlayDie(id, 1, DieKind.D4, out _), Is.False);
            for (int i = 1; i <= (int)DieKind.Percentile; i++)
            {
                Assert.That(run.TryPlayDie(id, 3, (DieKind)i, out var spent), Is.True);
                Assert.That(spent.WeaponDestroyed, Is.EqualTo(i == (int)DieKind.Percentile));
            }
            Assert.That(run.TryGetWeapon(id, out _), Is.False);
        }

        [Test]
        public void Dice_ResupplyBalancesCopies_AndRejectsOverflow()
        {
            var run = new RoguelikeRunState();
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id);
            run.TryGetWeapon(id, out var bag);
            Assert.That(run.TryResupplyTotalAmmo(id, 14), Is.True);
            for (int i = 0; i < 3; ++i)
                Assert.That(run.TryPlayDie(id, 2, DieKind.Percentile, out _), Is.True);
            Assert.That(run.TryResupplyTotalAmmo(id, 4), Is.True);
            Assert.That(bag.DiceCount(DieKind.Percentile), Is.EqualTo(3));
            Assert.That(bag.DiceCount(DieKind.D4), Is.EqualTo(4));
            Assert.That(run.TryResupplyTotalAmmo(id, int.MaxValue), Is.False);
            Assert.That(bag.AmmoRemaining, Is.EqualTo(22));
        }

        [Test]
        public void InfiniteAmmo_NeverDecrements_AndWeaponStays()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            int cherryId = run.Weapons[0].InstanceId;

            for (int i = 0; i < 5; i++)
            {
                Assert.That(run.TryFireWeapon(cherryId, 2, out FireReport report), Is.True);
                Assert.That(report.Fired, Is.True);
                Assert.That(report.ConsumedAmmo, Is.False);
                Assert.That(report.FreeByRule, Is.False);
                Assert.That(report.WeaponDestroyed, Is.False);
                Assert.That(report.AmmoRemainingAfter, Is.EqualTo(-1));
            }

            Assert.That(run.TryGetWeapon(cherryId, out WeaponInstanceState weapon), Is.True);
            Assert.That(weapon.AmmoKind, Is.EqualTo(AmmoKind.Infinite));
            Assert.That(weapon.AmmoRemaining, Is.EqualTo(-1));
            Assert.That(weapon.IsInfinite, Is.True);
        }

        [Test]
        public void PerBattleAmmo_DecrementsToZero_BlocksFire_AndRefillsOnVictory()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.Molotov, out int molotovId), Is.True);
            Assert.That(run.TryGetWeapon(molotovId, out WeaponInstanceState molotov), Is.True);
            Assert.That(molotov.AmmoRemaining, Is.EqualTo(2));

            Assert.That(run.TryFireWeapon(molotovId, 2, out FireReport first), Is.True);
            Assert.That(first.ConsumedAmmo, Is.True);
            Assert.That(first.AmmoRemainingAfter, Is.EqualTo(1));

            Assert.That(run.TryFireWeapon(molotovId, 2, out FireReport second), Is.True);
            Assert.That(second.AmmoRemainingAfter, Is.EqualTo(0));

            Assert.That(run.TryFireWeapon(molotovId, 2, out FireReport blocked), Is.False);
            Assert.That(blocked.Fired, Is.False);
            Assert.That(run.TryGetWeapon(molotovId, out _), Is.True, "每关限量武器 0 发时不销毁，留在编成盘中");

            run.ResolveVictory(new int[0]);

            Assert.That(run.TryGetWeapon(molotovId, out molotov), Is.True);
            Assert.That(molotov.AmmoRemaining, Is.EqualTo(2), "过关后每关限量武器回满");
            Assert.That(run.TryFireWeapon(molotovId, 2, out _), Is.True);
        }

        [Test]
        public void TotalAmmo_Decrements_AndDestroysAtZero_LeavingNoEmptyShell()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.TidalWave, out int waveId), Is.True);
            int weaponCountBefore = run.WeaponCount;

            Assert.That(run.TryFireWeapon(waveId, 2, out FireReport first), Is.True);
            Assert.That(first.WeaponDestroyed, Is.False);
            Assert.That(first.AmmoRemainingAfter, Is.EqualTo(1));
            Assert.That(run.TryGetWeapon(waveId, out _), Is.True);

            Assert.That(run.TryFireWeapon(waveId, 2, out FireReport second), Is.True);
            Assert.That(second.ConsumedAmmo, Is.True);
            Assert.That(second.WeaponDestroyed, Is.True);
            Assert.That(second.AmmoRemainingAfter, Is.EqualTo(0));

            Assert.That(run.TryGetWeapon(waveId, out _), Is.False, "总数限量归零必须当场销毁");
            Assert.That(run.WeaponCount, Is.EqualTo(weaponCountBefore - 1));
            Assert.That(run.TryFireWeapon(waveId, 2, out _), Is.False);
        }

        [Test]
        public void TotalAmmo_ResupplyWorks_AndInvalidResupplyFails()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.BatteryPanel, out int batteryId), Is.True);
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.Molotov, out int molotovId), Is.True);
            int cherryId = run.Weapons[0].InstanceId;

            Assert.That(run.TryFireWeapon(batteryId, 2, out _), Is.True);
            Assert.That(run.TryGetWeapon(batteryId, out WeaponInstanceState battery), Is.True);
            Assert.That(battery.AmmoRemaining, Is.EqualTo(7));

            Assert.That(run.TryResupplyTotalAmmo(batteryId, 2), Is.True);
            Assert.That(battery.AmmoRemaining, Is.EqualTo(9));

            Assert.That(run.TryResupplyTotalAmmo(batteryId, 0), Is.False);
            Assert.That(run.TryResupplyTotalAmmo(batteryId, -3), Is.False);
            Assert.That(run.TryResupplyTotalAmmo(molotovId, 2), Is.False, "每关限量武器不走总数补给接口");
            Assert.That(run.TryResupplyTotalAmmo(cherryId, 2), Is.False, "无限弹药无需补给");
            Assert.That(run.TryResupplyTotalAmmo(99999, 2), Is.False);
            Assert.That(battery.AmmoRemaining, Is.EqualTo(9));
        }

        [Test]
        public void PerpetualCore_WaivesAmmoConsumption_ForPerBattleAndTotal()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            RemoveAllFrames(run);
            Assert.That(run.TryAddFrame(BreakFrameId.PerpetualCore, 1, out _), Is.True);
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.BatteryPanel, out int batteryId), Is.True);
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.Molotov, out int molotovId), Is.True);

            // 先在未覆盖的槽位 3 把总数限量打到剩 1 发。
            for (int i = 0; i < 7; i++)
                Assert.That(run.TryFireWeapon(batteryId, 3, out _), Is.True);
            Assert.That(run.TryGetWeapon(batteryId, out WeaponInstanceState battery), Is.True);
            Assert.That(battery.AmmoRemaining, Is.EqualTo(1));

            // 槽位 1 在永动核心（覆盖 1、2）下出手：不扣弹药、不销毁总数限量。
            Assert.That(run.TryFireWeapon(batteryId, 1, out FireReport coveredTotal), Is.True);
            Assert.That(coveredTotal.FreeByRule, Is.True);
            Assert.That(coveredTotal.ConsumedAmmo, Is.False);
            Assert.That(coveredTotal.WeaponDestroyed, Is.False);
            Assert.That(coveredTotal.AmmoRemainingAfter, Is.EqualTo(1));
            Assert.That(run.TryGetWeapon(batteryId, out _), Is.True);

            // 每关限量武器在覆盖下同样不扣。
            Assert.That(run.TryFireWeapon(molotovId, 2, out FireReport coveredPerBattle), Is.True);
            Assert.That(coveredPerBattle.FreeByRule, Is.True);
            Assert.That(coveredPerBattle.AmmoRemainingAfter, Is.EqualTo(2));

            // 未被覆盖的槽位照常扣减。
            Assert.That(run.TryFireWeapon(molotovId, 3, out FireReport uncovered), Is.True);
            Assert.That(uncovered.FreeByRule, Is.False);
            Assert.That(uncovered.ConsumedAmmo, Is.True);
            Assert.That(uncovered.AmmoRemainingAfter, Is.EqualTo(1));
        }

        [Test]
        public void SkyEye_ConvertsThrowToPoint_AndRespectsBuildTreeTransmutation()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            RemoveAllFrames(run);
            Assert.That(run.TryAddFrame(BreakFrameId.SkyEye, 0, out _), Is.True); // 覆盖 0、1
            int cherryId = run.Weapons[0].InstanceId;

            Assert.That(run.GetEffectiveModule(cherryId, 0), Is.EqualTo(WeaponModule.Point));
            Assert.That(run.GetEffectiveModule(cherryId, 2), Is.EqualTo(WeaponModule.Throw));

            Assert.That(run.TryUnlockBranch(cherryId, "cherry_point_drop"), Is.True);
            Assert.That(run.GetEffectiveModule(cherryId, 2), Is.EqualTo(WeaponModule.Point));

            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.DynamiteBarrel, out int barrelId), Is.True);
            Assert.That(run.GetEffectiveModule(barrelId, 2), Is.EqualTo(WeaponModule.Place));
            Assert.That(run.TryUnlockBranch(barrelId, "barrel_roll"), Is.True);
            Assert.That(run.GetEffectiveModule(barrelId, 2), Is.EqualTo(WeaponModule.Throw));
            Assert.That(run.GetEffectiveModule(barrelId, 0), Is.EqualTo(WeaponModule.Point),
                "滚桶抛投变抛投后，在天眼选点框内仍应转为任意选点");

            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.TidalWave, out int waveId), Is.True);
            Assert.That(run.GetEffectiveModule(waveId, 0), Is.EqualTo(WeaponModule.Wave),
                "全图推进不属于抛投，不被天眼改写");
            Assert.That(run.TryGetEffectiveModule(99999, 0, out _), Is.False);
            Assert.That(run.TryGetEffectiveModule(cherryId, 99, out _), Is.False);
        }

        [Test]
        public void BuildBranches_UnlockValidation_AndActiveEffects()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            int cherryId = run.Weapons[0].InstanceId;

            Assert.That(run.TryUnlockBranch(cherryId, "not_a_branch"), Is.False);
            Assert.That(run.TryUnlockBranch(cherryId, null), Is.False);
            Assert.That(run.TryUnlockBranch(99999, "cherry_point_drop"), Is.False);

            Assert.That(run.TryUnlockBranch(cherryId, "cherry_tri_split"), Is.True);
            Assert.That(run.HasUnlockedBranch(cherryId, "cherry_tri_split"), Is.True);
            Assert.That(run.TryUnlockBranch(cherryId, "cherry_tri_split"), Is.False, "分支不能重复解锁");

            IReadOnlyList<WeaponBuildEffect> effects = run.GetActiveBuildEffects(cherryId);
            Assert.That(effects.Count, Is.EqualTo(1));
            Assert.That(effects[0].Kind, Is.EqualTo(WeaponBuildEffectKind.ExtraSplit));
            Assert.That(effects[0].Value, Is.EqualTo(3));
            Assert.That(run.GetActiveBuildEffects(99999).Count, Is.EqualTo(0));
        }

        [Test]
        public void PersonalAnchorWeapon_IsOwnedByPiece_AndOnlyFiresOnOwnerSlot()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            int pieceAtSlot0 = run.Pieces[0].Id;
            Assert.That(run.TryAttachItem(pieceAtSlot0, AttachmentId.PersonalAnchor), Is.True);

            int ownedWeaponId = FindOwnedWeapon(run, pieceAtSlot0, RoguelikeWeaponId.HeavyAnchor);
            Assert.That(ownedWeaponId, Is.GreaterThan(0));
            Assert.That(run.TryGetWeapon(ownedWeaponId, out WeaponInstanceState weapon), Is.True);
            Assert.That(weapon.AmmoKind, Is.EqualTo(AmmoKind.PerBattle));
            Assert.That(weapon.AmmoRemaining, Is.EqualTo(2));

            Assert.That(run.TryFireWeapon(ownedWeaponId, 1), Is.False, "专属武器物件只能由归属棋子在自身槽位使用");

            Assert.That(run.TrySwapPieces(0, 3), Is.True);
            Assert.That(run.TryFireWeapon(ownedWeaponId, 0), Is.False);
            Assert.That(run.TryFireWeapon(ownedWeaponId, 3, out FireReport report), Is.True,
                "换位后专属武器随棋子走到槽位 3");
            Assert.That(report.AmmoRemainingAfter, Is.EqualTo(1));
        }

        [Test]
        public void NeighborReload_RestoresLeftNeighborOwnedPerBattleAmmo_Cyclically()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            RemoveAllFrames(run);
            int cherryId = run.Weapons[0].InstanceId;

            int pieceAtSlot0 = run.Pieces[0].Id;
            int pieceAtSlot3 = run.Pieces[3].Id;
            Assert.That(run.TryAttachItem(pieceAtSlot0, AttachmentId.PersonalAnchor), Is.True);
            Assert.That(run.TryAttachItem(pieceAtSlot3, AttachmentId.PersonalAnchor), Is.True);
            int anchor0 = FindOwnedWeapon(run, pieceAtSlot0, RoguelikeWeaponId.HeavyAnchor);
            int anchor3 = FindOwnedWeapon(run, pieceAtSlot3, RoguelikeWeaponId.HeavyAnchor);
            Assert.That(anchor0, Is.GreaterThan(0));
            Assert.That(anchor3, Is.GreaterThan(0));

            // 邻居装填框（焊死）放在槽位 1，覆盖槽位 1、2。
            Assert.That(run.TryAddFrame(BreakFrameId.NeighborReload, 1, out _), Is.True);

            // 先把槽位 0 棋子的重锚打空；槽位 0 不在装填框内，不会触发回填。
            Assert.That(run.TryFireWeapon(anchor0, 0), Is.True);
            Assert.That(run.TryFireWeapon(anchor0, 0), Is.True);
            Assert.That(run.TryGetWeapon(anchor0, out WeaponInstanceState anchor0State), Is.True);
            Assert.That(anchor0State.AmmoRemaining, Is.EqualTo(0));

            // 槽位 1 出手（被邻居装填框覆盖）→ 左侧相邻槽位 0 的棋子的每关限量武器 +1。
            Assert.That(run.TryFireWeapon(cherryId, 1, out FireReport reload), Is.True);
            Assert.That(reload.NeighborReloadedAmmo, Is.EqualTo(1));
            Assert.That(anchor0State.AmmoRemaining, Is.EqualTo(1));
            Assert.That(run.TryGetWeapon(anchor3, out WeaponInstanceState anchor3State), Is.True);
            Assert.That(anchor3State.AmmoRemaining, Is.EqualTo(2), "非左侧相邻棋子的专属武器不受影响");

            // 首尾循环：再放一个邻居装填框在槽位 3（覆盖 3、0）。
            Assert.That(run.TryAddFrame(BreakFrameId.NeighborReload, 3, out _), Is.True);
            Assert.That(run.TryFireWeapon(anchor3, 3), Is.True); // 槽位 3 被覆盖，但重锚自身开枪不触发自己
            Assert.That(anchor3State.AmmoRemaining, Is.EqualTo(1));

            // 槽位 0 出手：左侧循环相邻是槽位 3。
            Assert.That(run.TryFireWeapon(cherryId, 0, out FireReport cyclicReload), Is.True);
            Assert.That(cyclicReload.NeighborReloadedAmmo, Is.EqualTo(1));
            Assert.That(anchor3State.AmmoRemaining, Is.EqualTo(2), "首尾循环的左侧邻居应收到装填");
        }

        [Test]
        public void Fire_RejectsInvalidWeaponSlotAndExhaustedState()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.TryFireWeapon(99999, 0, out FireReport missing), Is.False);
            Assert.That(missing.Fired, Is.False);
            int cherryId = run.Weapons[0].InstanceId;
            Assert.That(run.TryFireWeapon(cherryId, -1, out _), Is.False);
            Assert.That(run.TryFireWeapon(cherryId, 4, out _), Is.False);

            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.Molotov, out int molotovId), Is.True);
            Assert.That(run.TryFireWeapon(molotovId, 2), Is.True);
            Assert.That(run.TryFireWeapon(molotovId, 2), Is.True);
            Assert.That(run.TryFireWeapon(molotovId, 2, out FireReport blocked), Is.False);
            Assert.That(blocked.Fired, Is.False);
        }

        [Test]
        public void RestorePerBattleAmmo_CapsAtMax_AndRejectsOtherKinds()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.Molotov, out int molotovId), Is.True);
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.TidalWave, out int waveId), Is.True);
            int cherryId = run.Weapons[0].InstanceId;

            Assert.That(run.TryFireWeapon(molotovId, 2), Is.True);
            Assert.That(run.RestorePerBattleAmmo(molotovId, 1), Is.EqualTo(1));
            Assert.That(run.RestorePerBattleAmmo(molotovId, 5), Is.EqualTo(0), "已满时恢复 0");
            Assert.That(run.RestorePerBattleAmmo(waveId, 1), Is.EqualTo(0));
            Assert.That(run.RestorePerBattleAmmo(cherryId, 1), Is.EqualTo(0));
            Assert.That(run.RestorePerBattleAmmo(99999, 1), Is.EqualTo(0));
            Assert.That(run.RestorePerBattleAmmo(molotovId, -1), Is.EqualTo(0));
        }

        static void RemoveAllFrames(RoguelikeRunState run)
        {
            while (run.FrameCount > 0)
                Assert.That(run.TryRemoveFrame(run.Frames[run.FrameCount - 1].InstanceId), Is.True);
        }

        static int FindOwnedWeapon(RoguelikeRunState run, int ownerPieceId, RoguelikeWeaponId weaponId)
        {
            for (int i = 0; i < run.Weapons.Count; i++)
            {
                WeaponInstanceState weapon = run.Weapons[i];
                if (weapon.OwnerPieceId == ownerPieceId && weapon.WeaponId == weaponId)
                    return weapon.InstanceId;
            }

            return 0;
        }
    }
}
