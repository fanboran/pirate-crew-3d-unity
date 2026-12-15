using System;
using NUnit.Framework;

namespace CheckersBrawl.Roguelike.Tests
{
    /// <summary>
    /// 局外解锁模型、里程碑扩充与纯字符串编解码（往返 / 确定性 / v0 迁移 / 版本校验 / 非法输入）。
    /// </summary>
    public class RoguelikeUnlockTests
    {
        [Test]
        public void DefaultPool_ContainsStarterSet_AndMilestonesStartEmpty()
        {
            RoguelikeUnlockState state = RoguelikeUnlockState.CreateDefault();

            Assert.That(state.IsUnlocked(RoguelikeWeaponId.CherryBomb), Is.True);
            Assert.That(state.IsUnlocked(RoguelikeWeaponId.Molotov), Is.True);
            Assert.That(state.IsUnlocked(RoguelikeWeaponId.DynamiteBarrel), Is.True);
            Assert.That(state.IsUnlocked(BreakFrameId.SkyEye), Is.True);
            Assert.That(state.IsUnlocked(BreakFrameId.SplitFrame), Is.True);
            Assert.That(state.IsUnlocked(AttachmentId.ArmorShell), Is.True);
            Assert.That(state.IsUnlocked(AttachmentId.FirstAidKit), Is.True);

            Assert.That(state.UnlockedWeapons.Count, Is.EqualTo(3));
            Assert.That(state.UnlockedFrames.Count, Is.EqualTo(2));
            Assert.That(state.UnlockedAttachments.Count, Is.EqualTo(2));
            Assert.That(state.UnlockCount, Is.EqualTo(7));
            Assert.That(state.AchievedMilestones.Count, Is.EqualTo(0));
        }

        [Test]
        public void Milestones_UnlockBundles_Idempotently_AndCoverEntireCatalog()
        {
            RoguelikeUnlockState state = RoguelikeUnlockState.CreateDefault();
            RoguelikeMilestone[] milestones =
            {
                RoguelikeMilestone.ClearFirstLevel,
                RoguelikeMilestone.BarrelChainReaction,
                RoguelikeMilestone.FirstReviveSpent,
                RoguelikeMilestone.UseRuleBreakOrTransmutation,
                RoguelikeMilestone.DefeatChapterBoss,
                RoguelikeMilestone.CompleteRun,
            };

            for (int i = 0; i < milestones.Length; i++)
            {
                RoguelikeMilestone milestone = milestones[i];
                Assert.That(state.TryRecordMilestone(milestone, out RoguelikeMilestoneResult first), Is.True);
                Assert.That(first.Valid, Is.True);
                Assert.That(first.AlreadyAchieved, Is.False);
                Assert.That(first.HasNewUnlocks, Is.True, milestone + " 应解锁至少一件物品");
                Assert.That(state.HasMilestone(milestone), Is.True);

                int countAfterFirst = state.UnlockCount;
                Assert.That(state.TryRecordMilestone(milestone, out RoguelikeMilestoneResult again), Is.True);
                Assert.That(again.Valid, Is.True);
                Assert.That(again.AlreadyAchieved, Is.True);
                Assert.That(again.HasNewUnlocks, Is.False);
                Assert.That(state.UnlockCount, Is.EqualTo(countAfterFirst), "重复记录里程碑不得重复发放");
            }

            Assert.That(state.UnlockedWeapons.Count, Is.EqualTo(RoguelikeCatalog.Weapons.Count));
            Assert.That(state.UnlockedFrames.Count, Is.EqualTo(RoguelikeCatalog.Frames.Count));
            Assert.That(state.UnlockedAttachments.Count, Is.EqualTo(RoguelikeCatalog.Attachments.Count));
            Assert.That(state.AchievedMilestones.Count, Is.EqualTo(milestones.Length));

            Assert.That(state.TryRecordMilestone((RoguelikeMilestone)99, out RoguelikeMilestoneResult invalid), Is.False);
            Assert.That(invalid.Valid, Is.False);
            Assert.That(state.AchievedMilestones.Count, Is.EqualTo(milestones.Length));
        }

        [Test]
        public void UnlockMutators_ValidateAndDeduplicate()
        {
            var state = new RoguelikeUnlockState();
            Assert.That(state.UnlockCount, Is.EqualTo(0));
            Assert.That(state.IsUnlocked(RoguelikeWeaponId.CherryBomb), Is.False);

            Assert.That(state.Unlock(RoguelikeWeaponId.CherryBomb), Is.True);
            Assert.That(state.Unlock(RoguelikeWeaponId.CherryBomb), Is.False);
            Assert.That(state.Unlock((RoguelikeWeaponId)99), Is.False);
            Assert.That(state.Unlock(BreakFrameId.SkyEye), Is.True);
            Assert.That(state.Unlock(BreakFrameId.SkyEye), Is.False);
            Assert.That(state.Unlock((BreakFrameId)(-1)), Is.False);
            Assert.That(state.Unlock(AttachmentId.ArmorShell), Is.True);
            Assert.That(state.Unlock(AttachmentId.ArmorShell), Is.False);
            Assert.That(state.Unlock((AttachmentId)99), Is.False);

            Assert.That(state.IsUnlocked(RoguelikeWeaponId.CherryBomb), Is.True);
            Assert.That(state.IsUnlocked(BreakFrameId.SkyEye), Is.True);
            Assert.That(state.IsUnlocked(AttachmentId.ArmorShell), Is.True);
            Assert.That(state.UnlockCount, Is.EqualTo(3));

            state.ResetToDefault();
            Assert.That(state.UnlockCount, Is.EqualTo(7));
            Assert.That(state.AchievedMilestones.Count, Is.EqualTo(0));
        }

        [Test]
        public void Codec_RoundTripsAllCategories_Deterministically()
        {
            RoguelikeUnlockState state = RoguelikeUnlockState.CreateDefault();
            Assert.That(state.TryRecordMilestone(RoguelikeMilestone.ClearFirstLevel, out _), Is.True);
            Assert.That(state.TryRecordMilestone(RoguelikeMilestone.DefeatChapterBoss, out _), Is.True);

            string encoded = RoguelikeUnlockCodec.Encode(state);
            Assert.That(encoded, Does.StartWith("v1;weapons="));
            Assert.That(encoded, Does.Contain(";frames="));
            Assert.That(encoded, Does.Contain(";attachments="));
            Assert.That(encoded, Does.Contain(";milestones="));
            Assert.That(RoguelikeUnlockCodec.Encode(state), Is.EqualTo(encoded), "同一状态编码必须确定");

            Assert.That(RoguelikeUnlockCodec.TryDecode(encoded, out RoguelikeUnlockState decoded, out string error), Is.True, error);
            Assert.That(error, Is.Empty);
            Assert.That(decoded.UnlockedWeapons, Is.EquivalentTo(state.UnlockedWeapons));
            Assert.That(decoded.UnlockedFrames, Is.EquivalentTo(state.UnlockedFrames));
            Assert.That(decoded.UnlockedAttachments, Is.EquivalentTo(state.UnlockedAttachments));
            Assert.That(decoded.AchievedMilestones, Is.EquivalentTo(state.AchievedMilestones));
            Assert.That(RoguelikeUnlockCodec.Encode(decoded), Is.EqualTo(encoded));

            Assert.Throws<ArgumentNullException>(() => RoguelikeUnlockCodec.Encode(null));
        }

        [Test]
        public void Codec_LegacyV0_MigratesByReadingSameFields()
        {
            const string legacy = "weapons=0,4;frames=0;attachments=4";

            Assert.That(RoguelikeUnlockCodec.TryDecode(legacy, out RoguelikeUnlockState state, out string error), Is.True, error);
            Assert.That(state.IsUnlocked(RoguelikeWeaponId.CherryBomb), Is.True);
            Assert.That(state.IsUnlocked(RoguelikeWeaponId.Boulder), Is.True);
            Assert.That(state.UnlockedWeapons.Count, Is.EqualTo(2));
            Assert.That(state.IsUnlocked(BreakFrameId.SkyEye), Is.True);
            Assert.That(state.IsUnlocked(AttachmentId.FirstAidKit), Is.True);
            Assert.That(state.AchievedMilestones.Count, Is.EqualTo(0));

            string reEncoded = RoguelikeUnlockCodec.Encode(state);
            Assert.That(reEncoded, Does.StartWith("v1;"));
        }

        [Test]
        public void Codec_FiltersUnknownIds_IgnoresUnknownKeys_AndDeduplicates()
        {
            const string raw =
                "v1;weapons=0,999,0;frames=2,500;attachments=4,777;milestones=99;futureKey=1,2";

            Assert.That(RoguelikeUnlockCodec.TryDecode(raw, out RoguelikeUnlockState state, out string error), Is.True, error);
            Assert.That(state.UnlockedWeapons.Count, Is.EqualTo(1));
            Assert.That(state.IsUnlocked(RoguelikeWeaponId.CherryBomb), Is.True);
            Assert.That(state.UnlockedFrames.Count, Is.EqualTo(1));
            Assert.That(state.IsUnlocked(BreakFrameId.SplitFrame), Is.True);
            Assert.That(state.UnlockedAttachments.Count, Is.EqualTo(1));
            Assert.That(state.IsUnlocked(AttachmentId.FirstAidKit), Is.True);
            Assert.That(state.AchievedMilestones.Count, Is.EqualTo(0));
        }

        [Test]
        public void Codec_EmptyState_RoundTrips()
        {
            var empty = new RoguelikeUnlockState();
            string encoded = RoguelikeUnlockCodec.Encode(empty);
            Assert.That(encoded, Is.EqualTo("v1;weapons=;frames=;attachments=;milestones="));

            Assert.That(RoguelikeUnlockCodec.TryDecode(encoded, out RoguelikeUnlockState decoded, out string error), Is.True, error);
            Assert.That(decoded.UnlockCount, Is.EqualTo(0));
            Assert.That(decoded.AchievedMilestones.Count, Is.EqualTo(0));
        }

        [Test]
        public void Codec_RejectsMalformedAndFutureVersions()
        {
            string[] invalidRaw =
            {
                null,
                "",
                "   ",
                "v2;weapons=0",
                "v-1;weapons=0",
                "vabc;weapons=0",
                "garbage",
                "v1;weapons",
                "v1;weapons=abc",
                "v1;weapons=-1",
                "v1;weapons=1,2,3,x",
                "v1;=1",
                "v1;weapons=0;;weapons", // 空段可跳过，但末尾缺 '=' 仍判定非法
            };

            for (int i = 0; i < invalidRaw.Length; i++)
            {
                Assert.That(
                    RoguelikeUnlockCodec.TryDecode(invalidRaw[i], out RoguelikeUnlockState state, out string error),
                    Is.False, "非法输入应被拒绝：" + (invalidRaw[i] ?? "<null>"));
                Assert.That(state, Is.Null);
                Assert.That(error, Is.Not.Empty);
            }

            Assert.That(RoguelikeUnlockCodec.TryDecode("v2;weapons=0", out _, out string versionError), Is.False);
            Assert.That(versionError, Does.Contain("版本"));
        }
    }
}
