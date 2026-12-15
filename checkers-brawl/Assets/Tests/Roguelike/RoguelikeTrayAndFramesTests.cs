using NUnit.Framework;

namespace CheckersBrawl.Roguelike.Tests
{
    /// <summary>
    /// 横排棋子、槽位固定步距、单体物件归属、多格覆盖框首尾循环/滑移/焊死、
    /// 全队框、八框效应聚合、永久减员后重算覆盖。
    /// </summary>
    public class RoguelikeTrayAndFramesTests
    {
        [Test]
        public void NewRun_HasFourPieces_FixedSlotWidth_InitialFrame_AndTenQuota()
        {
            RoguelikeRunState run = new RoguelikeRunState();

            Assert.That(run.PieceCount, Is.EqualTo(4));
            Assert.That(RoguelikeRules.MaxPieceCount, Is.EqualTo(6));
            Assert.That(RoguelikeRules.SlotWidth, Is.EqualTo(1f));
            Assert.That(run.ReviveQuota, Is.EqualTo(10));
            Assert.That(run.Pieces[0].Id, Is.EqualTo(1));
            Assert.That(run.Pieces[3].Id, Is.EqualTo(4));

            Assert.That(run.Weapons.Count, Is.EqualTo(1));
            Assert.That(run.Weapons[0].WeaponId, Is.EqualTo(RoguelikeWeaponId.CherryBomb));
            Assert.That(run.Weapons[0].AmmoKind, Is.EqualTo(AmmoKind.Infinite));

            Assert.That(run.FrameCount, Is.EqualTo(1));
            Assert.That(run.Frames[0].DefinitionId, Is.EqualTo(BreakFrameId.SkyEye));
            Assert.That(run.GetCoveredSlots(run.Frames[0].InstanceId), Is.EquivalentTo(new[] { 0, 1 }));

            Assert.That(run.CurrentChapter, Is.EqualTo(1));
            Assert.That(run.CurrentLevel, Is.EqualTo(1));
            Assert.That(run.CurrentStageIndex, Is.EqualTo(0));
            Assert.That(run.IsCurrentBossLevel, Is.False);
        }

        [Test]
        public void AddPiece_ReachesSix_ThenRejectsFurtherReinforcement()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.TryAddPiece(out int fifth), Is.True);
            Assert.That(run.TryAddPiece(out int sixth), Is.True);
            Assert.That(run.PieceCount, Is.EqualTo(6));
            Assert.That(fifth, Is.EqualTo(5));
            Assert.That(sixth, Is.EqualTo(6));

            Assert.That(run.TryAddPiece(out int seventh), Is.False);
            Assert.That(seventh, Is.EqualTo(0));
            Assert.That(run.PieceCount, Is.EqualTo(6));
            Assert.That(run.FindSlotOfPiece(sixth), Is.EqualTo(5));
        }

        [Test]
        public void SwapPieces_CarriesAttachments_ButFramesStayAnchoredToSlots()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            int pieceIdAtSlot0 = run.Pieces[0].Id;
            int frameId = run.Frames[0].InstanceId;

            Assert.That(run.TryAttachItem(pieceIdAtSlot0, AttachmentId.ArmorShell), Is.True);
            Assert.That(run.TryAttachItem(pieceIdAtSlot0, AttachmentId.PersonalAnchor), Is.True);

            Assert.That(run.TrySwapPieces(0, 2), Is.True);

            Assert.That(run.Pieces[0].Id, Is.Not.EqualTo(pieceIdAtSlot0));
            Assert.That(run.Pieces[2].Id, Is.EqualTo(pieceIdAtSlot0));
            Assert.That(run.GetAttachmentsAtSlot(2), Is.EquivalentTo(
                new[] { AttachmentId.ArmorShell, AttachmentId.PersonalAnchor }), "单体物件随棋子走");
            Assert.That(run.GetAttachmentsAtSlot(0).Count, Is.EqualTo(0));

            Assert.That(run.IsSlotCoveredByFrame(frameId, 0), Is.True);
            Assert.That(run.IsSlotCoveredByFrame(frameId, 1), Is.True);
            Assert.That(run.IsSlotCoveredByFrame(frameId, 2), Is.False, "覆盖框仍按槽位覆盖，不随棋子走");

            Assert.That(run.TryGetWeapon(FindOwnedWeapon(run, pieceIdAtSlot0), out WeaponInstanceState owned), Is.True);
            Assert.That(owned.OwnerPieceId, Is.EqualTo(pieceIdAtSlot0));

            Assert.That(run.TrySwapPieces(0, 99), Is.False);
            Assert.That(run.TrySwapPieces(-1, 0), Is.False);
        }

        [Test]
        public void Attachments_RespectMaxThree_AndRemovalCleansOwnedWeapon()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            int pieceId = run.Pieces[0].Id;

            Assert.That(run.TryAttachItem(pieceId, AttachmentId.ArmorShell), Is.True);
            Assert.That(run.TryAttachItem(pieceId, AttachmentId.SpringBoots), Is.True);
            Assert.That(run.TryAttachItem(pieceId, AttachmentId.PersonalAnchor), Is.True);
            Assert.That(run.TryAttachItem(pieceId, AttachmentId.SniperScope), Is.False, "每名棋子最多 3 件");
            Assert.That(run.GetAttachmentsAtSlot(0).Count, Is.EqualTo(3));

            Assert.That(run.TryGetAttachmentBonusesAtSlot(0, out AttachmentBonuses bonuses), Is.True);
            Assert.That(bonuses.MaxHealthBonus, Is.EqualTo(40));
            Assert.That(bonuses.ReducesKnockback, Is.True);
            Assert.That(bonuses.ExtraJumps, Is.EqualTo(1));
            Assert.That(bonuses.FreeReviveCount, Is.EqualTo(0));

            int ownedWeaponId = FindOwnedWeapon(run, pieceId);
            Assert.That(ownedWeaponId, Is.GreaterThan(0));

            Assert.That(run.TryRemoveAttachment(pieceId, AttachmentId.PersonalAnchor), Is.True);
            Assert.That(run.TryGetWeapon(ownedWeaponId, out _), Is.False, "移除贴身重锚应连带移除专属武器");
            Assert.That(run.GetAttachmentsAtSlot(0).Count, Is.EqualTo(2));

            Assert.That(run.TryRemoveAttachment(pieceId, AttachmentId.SniperScope), Is.False);
            Assert.That(run.TryRemoveAttachment(99999, AttachmentId.ArmorShell), Is.False);
            Assert.That(run.TryRemoveAttachment(pieceId, (AttachmentId)99), Is.False);
            Assert.That(run.TryAttachItem(pieceId, (AttachmentId)99), Is.False);
            Assert.That(run.TryAttachItem(99999, AttachmentId.ArmorShell), Is.False);
        }

        [Test]
        public void FrameCoverage_WrapsHeadToTail_ForTwoAndThreeWidthFrames()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            RemoveAllFrames(run);

            Assert.That(run.TryAddFrame(BreakFrameId.SkyEye, 3, out int skyId), Is.True);
            Assert.That(run.GetCoveredSlots(skyId), Is.EquivalentTo(new[] { 3, 0 }));

            Assert.That(run.TryAddFrame(BreakFrameId.PowerBounce, 2, out int bounceId), Is.True);
            Assert.That(run.GetCoveredSlots(bounceId), Is.EquivalentTo(new[] { 2, 3, 0 }));

            Assert.That(run.TrySlideFrame(skyId, 1), Is.True);
            Assert.That(run.GetCoveredSlots(skyId), Is.EquivalentTo(new[] { 0, 1 }));

            Assert.That(run.TrySlideFrame(skyId, -1), Is.True);
            Assert.That(run.GetCoveredSlots(skyId), Is.EquivalentTo(new[] { 3, 0 }), "向左滑一格应从首端回绕到末端");

            Assert.That(run.TrySlideFrame(skyId, -10), Is.True);
            Assert.That(run.GetCoveredSlots(skyId), Is.EquivalentTo(new[] { 1, 2 }));

            Assert.That(run.TrySlideFrame(99999, 1), Is.False);
            Assert.That(run.GetCoveredSlots(99999).Count, Is.EqualTo(0));
            Assert.That(run.IsSlotCoveredByFrame(99999, 0), Is.False);
            Assert.That(run.IsSlotCoveredByFrame(skyId, 9), Is.False);
        }

        [Test]
        public void WeldedFrame_CannotSlide_ButPiecesCanSwapInAndOut()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            RemoveAllFrames(run);
            Assert.That(run.TryAddFrame(BreakFrameId.PerpetualCore, 0, out int coreId), Is.True);
            int originalPieceAtSlot0 = run.Pieces[0].Id;

            Assert.That(run.TrySlideFrame(coreId, 1), Is.False, "焊死框不可滑移");
            Assert.That(run.Frames[0].SlotStart, Is.EqualTo(0));
            Assert.That(run.GetCoveredSlots(coreId), Is.EquivalentTo(new[] { 0, 1 }));

            Assert.That(run.TrySwapPieces(0, 2), Is.True);
            Assert.That(run.Pieces[2].Id, Is.EqualTo(originalPieceAtSlot0));
            Assert.That(run.GetCoveredSlots(coreId), Is.EquivalentTo(new[] { 0, 1 }),
                "焊死框位置不变，但棋子通过换位进出其范围");
            Assert.That(run.GetSlotEffects(0).NoAmmoConsume, Is.True);
            Assert.That(run.GetSlotEffects(2).NoAmmoConsume, Is.False);

            Assert.That(run.UnlockWeldedFrame(coreId), Is.True);
            Assert.That(run.Frames[0].IsWelded, Is.False);
            Assert.That(run.UnlockWeldedFrame(coreId), Is.False, "已解锁的框不重复撬");
            Assert.That(run.TrySlideFrame(coreId, 1), Is.True);
            Assert.That(run.Frames[0].SlotStart, Is.EqualTo(1));
            Assert.That(run.GetCoveredSlots(coreId), Is.EquivalentTo(new[] { 1, 2 }));

            Assert.That(run.TryAddFrame(BreakFrameId.SplitFrame, 0, out int freeId), Is.True);
            Assert.That(run.UnlockWeldedFrame(freeId), Is.False, "非焊死框无需撬锁");
            Assert.That(run.UnlockWeldedFrame(99999), Is.False);
        }

        [Test]
        public void TeamWideFrame_CoversAllSlots_IsUnique_AndProvidesAirdropBarrels()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            RemoveAllFrames(run);

            Assert.That(run.TryAddFrame(BreakFrameId.ArmsAirdrop, 2, out int airdropId), Is.True);
            Assert.That(run.Frames[0].IsTeamWide, Is.True);
            Assert.That(run.Frames[0].SlotStart, Is.EqualTo(0));
            Assert.That(run.GetCoveredSlots(airdropId), Is.EquivalentTo(new[] { 0, 1, 2, 3 }));
            for (int slot = 0; slot < 4; slot++)
                Assert.That(run.IsSlotCoveredByFrame(airdropId, slot), Is.True);

            Assert.That(run.TrySlideFrame(airdropId, 1), Is.False);
            Assert.That(run.TryAddFrame(BreakFrameId.ArmsAirdrop, 0, out _), Is.False, "全队框同定义只允许一个");
            Assert.That(run.GetLevelStartBarrelDropCount(), Is.EqualTo(2));

            Assert.That(run.TryAddFrame(BreakFrameId.DeathExplosion, 3, out int deathId), Is.True);
            Assert.That(run.GetCoveredSlots(deathId), Is.EquivalentTo(new[] { 3, 0, 1 }));
            Assert.That(run.GetSlotEffects(1).DeathExplosion, Is.True);
            Assert.That(run.GetSlotEffects(2).DeathExplosion, Is.False);
        }

        [Test]
        public void SlotEffects_AggregateAllEightFramesOnCoveredSlot()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            RemoveAllFrames(run);

            Assert.That(run.TryAddFrame(BreakFrameId.SkyEye, 0, out _), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.PerpetualCore, 0, out _), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.SplitFrame, 0, out _), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.EchoFuse, 0, out _), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.PowerBounce, 0, out _), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.DeathExplosion, 0, out _), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.NeighborReload, 0, out _), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.ArmsAirdrop, 0, out _), Is.True);

            SlotEffects covered = run.GetSlotEffects(0);
            Assert.That(covered.ForcesPointAim, Is.True);
            Assert.That(covered.NoAmmoConsume, Is.True);
            Assert.That(covered.ExtraSplit, Is.EqualTo(2));
            Assert.That(covered.EchoDetonation, Is.True);
            Assert.That(covered.ExtraBounce, Is.EqualTo(1));
            Assert.That(covered.BounceShockwave, Is.True);
            Assert.That(covered.DeathExplosion, Is.True);
            Assert.That(covered.NeighborReloadAmount, Is.EqualTo(1));
            Assert.That(RoguelikeRules.EchoDetonationDelaySeconds, Is.EqualTo(0.4f).Within(1e-6f));

            SlotEffects uncovered = run.GetSlotEffects(3);
            Assert.That(uncovered.ForcesPointAim, Is.False);
            Assert.That(uncovered.NoAmmoConsume, Is.False);
            Assert.That(uncovered.ExtraSplit, Is.EqualTo(0));
            Assert.That(uncovered.EchoDetonation, Is.False);
            Assert.That(uncovered.ExtraBounce, Is.EqualTo(0));
            Assert.That(uncovered.BounceShockwave, Is.False);
            Assert.That(uncovered.DeathExplosion, Is.False);
            Assert.That(uncovered.NeighborReloadAmount, Is.EqualTo(0));

            Assert.That(run.TryGetSlotEffects(99, out _), Is.False);
            Assert.Throws<System.ArgumentOutOfRangeException>(() => run.GetSlotEffects(99));
            Assert.That(run.GetLevelStartBarrelDropCount(), Is.EqualTo(2));
        }

        [Test]
        public void PermanentDeath_DestroysAttachmentsAndOwnedWeapon_AndRecalculatesFrameCoverage()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 0, initialPieceCount: 4);
            RemoveAllFrames(run);
            Assert.That(run.TryAddFrame(BreakFrameId.SkyEye, 3, out int frameId), Is.True);
            Assert.That(run.GetCoveredSlots(frameId), Is.EquivalentTo(new[] { 3, 0 }));

            int victimId = run.Pieces[3].Id; // 槽位 3 的棋子
            Assert.That(run.TryAttachItem(victimId, AttachmentId.ArmorShell), Is.True);
            Assert.That(run.TryAttachItem(victimId, AttachmentId.PersonalAnchor), Is.True);
            int ownedWeaponId = FindOwnedWeapon(run, victimId);
            Assert.That(ownedWeaponId, Is.GreaterThan(0));

            BattleResolution resolution = run.ResolveVictory(new[] { victimId });

            Assert.That(resolution.PermanentDeathPieceIds, Is.EquivalentTo(new[] { victimId }));
            Assert.That(resolution.RevivedPieceIds, Is.Empty);
            Assert.That(resolution.ReviveQuotaSpent, Is.EqualTo(0));
            Assert.That(resolution.DestroyedWeaponInstanceIds, Is.EquivalentTo(new[] { ownedWeaponId }));

            Assert.That(run.TryGetPiece(victimId, out _), Is.False);
            Assert.That(run.PieceCount, Is.EqualTo(3));
            Assert.That(run.GetAttachmentsAtSlot(3).Count, Is.EqualTo(0));
            Assert.That(run.TryGetWeapon(ownedWeaponId, out _), Is.False);

            Assert.That(run.Frames[0].SlotStart, Is.EqualTo(0), "3 % 3 = 0，覆盖框按新人数重算");
            Assert.That(run.GetCoveredSlots(frameId), Is.EquivalentTo(new[] { 0, 1 }),
                "横排缩短后首尾循环覆盖按新长度重算");
        }

        [Test]
        public void FrameCoverage_FewerSlotsThanFrameWidth_DoesNotDuplicateSlots()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 10, initialPieceCount: 1);
            RemoveAllFrames(run);

            Assert.That(run.TryAddFrame(BreakFrameId.PowerBounce, 0, out int bounceId), Is.True);
            Assert.That(run.GetCoveredSlots(bounceId), Is.EquivalentTo(new[] { 0 }), "3 格框盖 1 人时不应返回重复槽位");

            Assert.That(run.TryAddFrame(BreakFrameId.SplitFrame, 0, out int splitId), Is.True);
            Assert.That(run.GetCoveredSlots(splitId), Is.EquivalentTo(new[] { 0 }));

            RoguelikeRunState empty = new RoguelikeRunState(seed: 0, initialReviveQuota: 10, initialPieceCount: 0);
            Assert.That(empty.PieceCount, Is.EqualTo(0));
            Assert.That(empty.TryAddFrame(BreakFrameId.SkyEye, 0, out _), Is.False, "无棋子时不能放多格框");
            Assert.That(empty.TryGetSlotEffects(0, out _), Is.False);
        }

        static void RemoveAllFrames(RoguelikeRunState run)
        {
            while (run.FrameCount > 0)
                Assert.That(run.TryRemoveFrame(run.Frames[run.FrameCount - 1].InstanceId), Is.True);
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
