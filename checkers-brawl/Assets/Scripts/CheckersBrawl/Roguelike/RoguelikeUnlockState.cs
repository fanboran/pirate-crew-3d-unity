using System;
using System.Collections.Generic;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 一个里程碑解锁的掉落池物品集合。
    /// </summary>
    public readonly struct RoguelikeUnlockBundle
    {
        static readonly RoguelikeWeaponId[] NoWeapons = Array.Empty<RoguelikeWeaponId>();
        static readonly BreakFrameId[] NoFrames = Array.Empty<BreakFrameId>();
        static readonly AttachmentId[] NoAttachments = Array.Empty<AttachmentId>();

        public RoguelikeUnlockBundle(
            RoguelikeWeaponId[] weapons,
            BreakFrameId[] frames,
            AttachmentId[] attachments)
        {
            Weapons = weapons ?? NoWeapons;
            Frames = frames ?? NoFrames;
            Attachments = attachments ?? NoAttachments;
        }

        public IReadOnlyList<RoguelikeWeaponId> Weapons { get; }

        public IReadOnlyList<BreakFrameId> Frames { get; }

        public IReadOnlyList<AttachmentId> Attachments { get; }

        public bool IsEmpty => Weapons.Count == 0 && Frames.Count == 0 && Attachments.Count == 0;
    }

    /// <summary>
    /// 局外解锁规则：默认初始池与里程碑扩充映射。
    ///
    /// 【提案/待定】设计只要求「达成里程碑永久解锁新武器框 / 破规框 / 单体物件」，
    /// 未逐项指定里程碑对应哪件物品；本表把目录里除默认初始池外的全部物品均摊到 6 个里程碑，
    /// 保证可解锁全集 = 目录全集（测试钉死），表现层可替换具体映射。
    /// </summary>
    public static class RoguelikeUnlockRules
    {
        static readonly RoguelikeUnlockBundle Defaults = new RoguelikeUnlockBundle(
            new[] { RoguelikeWeaponId.CherryBomb, RoguelikeWeaponId.Molotov, RoguelikeWeaponId.DynamiteBarrel },
            new[] { BreakFrameId.SkyEye, BreakFrameId.SplitFrame },
            new[] { AttachmentId.ArmorShell, AttachmentId.FirstAidKit });

        static readonly RoguelikeUnlockBundle ClearFirstLevel = new RoguelikeUnlockBundle(
            new[] { RoguelikeWeaponId.HeavyAnchor },
            new[] { BreakFrameId.PerpetualCore },
            new[] { AttachmentId.SpringBoots });

        static readonly RoguelikeUnlockBundle BarrelChain = new RoguelikeUnlockBundle(
            new[] { RoguelikeWeaponId.Boulder },
            new[] { BreakFrameId.EchoFuse },
            new[] { AttachmentId.BlastFuse });

        static readonly RoguelikeUnlockBundle FirstRevive = new RoguelikeUnlockBundle(
            new[] { RoguelikeWeaponId.GamblerDice },
            new[] { BreakFrameId.DeathExplosion },
            new[] { AttachmentId.PersonalAnchor });

        static readonly RoguelikeUnlockBundle RuleBreak = new RoguelikeUnlockBundle(
            new[] { RoguelikeWeaponId.VoodooDoll },
            new[] { BreakFrameId.PowerBounce },
            new[] { AttachmentId.SniperScope });

        static readonly RoguelikeUnlockBundle ChapterBoss = new RoguelikeUnlockBundle(
            new[]
            {
                RoguelikeWeaponId.BatteryPanel, RoguelikeWeaponId.BananaBouncer,
                RoguelikeWeaponId.ProximityMine,
            },
            new[] { BreakFrameId.NeighborReload },
            Array.Empty<AttachmentId>());

        static readonly RoguelikeUnlockBundle CompleteRun = new RoguelikeUnlockBundle(
            new[] { RoguelikeWeaponId.TacticalCrate, RoguelikeWeaponId.TidalWave },
            new[] { BreakFrameId.ArmsAirdrop },
            Array.Empty<AttachmentId>());

        static readonly RoguelikeUnlockBundle Empty = new RoguelikeUnlockBundle(null, null, null);

        /// <summary>默认初始解锁池。</summary>
        public static RoguelikeUnlockBundle DefaultBundle => Defaults;

        /// <summary>取某里程碑对应的解锁包；未知里程碑返回空包。</summary>
        public static RoguelikeUnlockBundle GetBundle(RoguelikeMilestone milestone)
        {
            switch (milestone)
            {
                case RoguelikeMilestone.ClearFirstLevel:
                    return ClearFirstLevel;
                case RoguelikeMilestone.BarrelChainReaction:
                    return BarrelChain;
                case RoguelikeMilestone.FirstReviveSpent:
                    return FirstRevive;
                case RoguelikeMilestone.UseRuleBreakOrTransmutation:
                    return RuleBreak;
                case RoguelikeMilestone.DefeatChapterBoss:
                    return ChapterBoss;
                case RoguelikeMilestone.CompleteRun:
                    return CompleteRun;
                default:
                    return Empty;
            }
        }
    }

    /// <summary>
    /// 里程碑尝试结果：是否有效、是否已达成、本次新解锁的物品。
    /// </summary>
    public sealed class RoguelikeMilestoneResult
    {
        readonly List<RoguelikeWeaponId> _newWeapons = new List<RoguelikeWeaponId>();
        readonly List<BreakFrameId> _newFrames = new List<BreakFrameId>();
        readonly List<AttachmentId> _newAttachments = new List<AttachmentId>();

        internal RoguelikeMilestoneResult(RoguelikeMilestone milestone, bool valid)
        {
            Milestone = milestone;
            Valid = valid;
        }

        public bool Valid { get; }

        public RoguelikeMilestone Milestone { get; }

        public bool AlreadyAchieved { get; internal set; }

        public IReadOnlyList<RoguelikeWeaponId> NewlyUnlockedWeapons => _newWeapons;

        public IReadOnlyList<BreakFrameId> NewlyUnlockedFrames => _newFrames;

        public IReadOnlyList<AttachmentId> NewlyUnlockedAttachments => _newAttachments;

        public bool HasNewUnlocks =>
            _newWeapons.Count > 0 || _newFrames.Count > 0 || _newAttachments.Count > 0;

        internal List<RoguelikeWeaponId> NewWeaponsMutable => _newWeapons;

        internal List<BreakFrameId> NewFramesMutable => _newFrames;

        internal List<AttachmentId> NewAttachmentsMutable => _newAttachments;
    }

    /// <summary>
    /// 局外持久化解锁进度：已解锁的武器框 / 破规框 / 单体物件与已达成的里程碑。
    /// 纯 C# 可序列化模型，编码/校验交给 <see cref="RoguelikeUnlockCodec"/>。
    /// </summary>
    public sealed class RoguelikeUnlockState
    {
        readonly HashSet<RoguelikeWeaponId> _weapons = new HashSet<RoguelikeWeaponId>();
        readonly HashSet<BreakFrameId> _frames = new HashSet<BreakFrameId>();
        readonly HashSet<AttachmentId> _attachments = new HashSet<AttachmentId>();
        readonly HashSet<RoguelikeMilestone> _milestones = new HashSet<RoguelikeMilestone>();

        /// <summary>空解锁状态（不含默认池）。</summary>
        public RoguelikeUnlockState()
        {
        }

        /// <summary>创建带默认初始解锁池的状态。</summary>
        public static RoguelikeUnlockState CreateDefault()
        {
            var state = new RoguelikeUnlockState();
            state.ApplyDefaultPool();
            return state;
        }

        public IReadOnlyCollection<RoguelikeWeaponId> UnlockedWeapons => _weapons;

        public IReadOnlyCollection<BreakFrameId> UnlockedFrames => _frames;

        public IReadOnlyCollection<AttachmentId> UnlockedAttachments => _attachments;

        public IReadOnlyCollection<RoguelikeMilestone> AchievedMilestones => _milestones;

        internal void MergeFrom(RoguelikeUnlockState other)
        {
            _weapons.UnionWith(other._weapons);
            _frames.UnionWith(other._frames);
            _attachments.UnionWith(other._attachments);
            _milestones.UnionWith(other._milestones);
        }

        public int UnlockCount => _weapons.Count + _frames.Count + _attachments.Count;

        public bool IsUnlocked(RoguelikeWeaponId id)
        {
            return _weapons.Contains(id);
        }

        public bool IsUnlocked(BreakFrameId id)
        {
            return _frames.Contains(id);
        }

        public bool IsUnlocked(AttachmentId id)
        {
            return _attachments.Contains(id);
        }

        public bool Unlock(RoguelikeWeaponId id)
        {
            return Enum.IsDefined(typeof(RoguelikeWeaponId), id) && _weapons.Add(id);
        }

        public bool Unlock(BreakFrameId id)
        {
            return Enum.IsDefined(typeof(BreakFrameId), id) && _frames.Add(id);
        }

        public bool Unlock(AttachmentId id)
        {
            return Enum.IsDefined(typeof(AttachmentId), id) && _attachments.Add(id);
        }

        public bool HasMilestone(RoguelikeMilestone milestone)
        {
            return _milestones.Contains(milestone);
        }

        /// <summary>只登记里程碑标记、不发放解锁包（反序列化已持久化状态用）。</summary>
        internal bool UnlockMilestoneRaw(RoguelikeMilestone milestone)
        {
            return Enum.IsDefined(typeof(RoguelikeMilestone), milestone) && _milestones.Add(milestone);
        }

        /// <summary>
        /// 记录里程碑并发放对应解锁包。未知里程碑返回 false。
        /// 已达成过的里程碑幂等返回 true（AlreadyAchieved = true，无新解锁）。
        /// </summary>
        public bool TryRecordMilestone(RoguelikeMilestone milestone, out RoguelikeMilestoneResult result)
        {
            if (!Enum.IsDefined(typeof(RoguelikeMilestone), milestone))
            {
                result = new RoguelikeMilestoneResult(milestone, false);
                return false;
            }

            var outcome = new RoguelikeMilestoneResult(milestone, true);
            if (_milestones.Contains(milestone))
            {
                outcome.AlreadyAchieved = true;
                result = outcome;
                return true;
            }

            _milestones.Add(milestone);
            RoguelikeUnlockBundle bundle = RoguelikeUnlockRules.GetBundle(milestone);

            for (int i = 0; i < bundle.Weapons.Count; i++)
            {
                if (Unlock(bundle.Weapons[i]))
                    outcome.NewWeaponsMutable.Add(bundle.Weapons[i]);
            }

            for (int i = 0; i < bundle.Frames.Count; i++)
            {
                if (Unlock(bundle.Frames[i]))
                    outcome.NewFramesMutable.Add(bundle.Frames[i]);
            }

            for (int i = 0; i < bundle.Attachments.Count; i++)
            {
                if (Unlock(bundle.Attachments[i]))
                    outcome.NewAttachmentsMutable.Add(bundle.Attachments[i]);
            }

            result = outcome;
            return true;
        }

        /// <summary>清空全部内容并恢复默认初始池。</summary>
        public void ResetToDefault()
        {
            _weapons.Clear();
            _frames.Clear();
            _attachments.Clear();
            _milestones.Clear();
            ApplyDefaultPool();
        }

        void ApplyDefaultPool()
        {
            RoguelikeUnlockBundle bundle = RoguelikeUnlockRules.DefaultBundle;
            for (int i = 0; i < bundle.Weapons.Count; i++)
                Unlock(bundle.Weapons[i]);
            for (int i = 0; i < bundle.Frames.Count; i++)
                Unlock(bundle.Frames[i]);
            for (int i = 0; i < bundle.Attachments.Count; i++)
                Unlock(bundle.Attachments[i]);
        }
    }
}
