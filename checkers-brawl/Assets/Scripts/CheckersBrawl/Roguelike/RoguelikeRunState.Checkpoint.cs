using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CheckersBrawl.Roguelike
{
    public sealed partial class RoguelikeRunState
    {
        const int CheckpointVersion = 1;
        const int MaxCheckpointChars = 65536;
        int _diceDraws;
        internal Guid CheckpointId { get; private set; } = Guid.NewGuid();

        // A departure checkpoint is durable. Physics, active projectiles and unfinished
        // reward/door dialogs are deliberately not part of this version's contract.
        internal bool CanCheckpoint => CurrentMapNumber > 0 && !RunComplete && !RunFailed &&
            !HasPendingLoot && !HasPendingRoute && !WorkshopPending && PieceCount > 0;

        internal string EncodeCheckpoint()
        {
            if (!CanCheckpoint) return null;
            using var bytes = new MemoryStream();
            using var w = new BinaryWriter(bytes, Encoding.UTF8, true);
            w.Write(CheckpointVersion);
            w.Write(Seed);
            w.Write(CheckpointId.ToByteArray());
            w.Write(_diceDraws);
            w.Write(CurrentChapter);
            w.Write(CurrentLevel);
            w.Write(CurrentMapNumber);
            w.Write((int)CurrentNode);
            w.Write(CurrentReward.HasValue ? (int)CurrentReward.Value : -1);
            w.Write(_workshopChapter);
            w.Write(_unvisitedCount);
            w.Write(_promised.Left);
            w.Write(_promised.Right);
            w.Write(_mapRotation.Count);
            foreach (int map in _mapRotation) w.Write(map);
            w.Write((int)Opening);
            w.Write(OpeningLocked);
            w.Write(BootsOwner);
            w.Write(_openingSet);
            w.Write(ReviveQuota);
            w.Write(_lootRerollsUsedThisSettlement);
            w.Write(_nextPieceId);
            w.Write(_nextFrameInstanceId);
            w.Write(_nextWeaponInstanceId);
            w.Write(_nextDiceSetNumber);
            w.Write(PieceCount);
            foreach (var piece in Pieces)
            {
                w.Write(piece.Id);
                w.Write(piece.Attachments.Count);
                foreach (var item in piece.Attachments) w.Write((int)item);
            }
            w.Write(FrameCount);
            foreach (var frame in Frames)
            {
                w.Write(frame.InstanceId);
                w.Write((int)frame.DefinitionId);
                w.Write(frame.SlotStart);
                w.Write(frame.WeldedUnlocked);
            }
            w.Write(WeaponCount);
            foreach (var bag in Weapons)
            {
                w.Write(bag.InstanceId);
                w.Write((int)bag.WeaponId);
                w.Write(bag.OwnerPieceId);
                w.Write(bag.DiceSetNumber);
                w.Write(bag.AmmoRemaining);
                if (bag.WeaponId == RoguelikeWeaponId.GamblerDice)
                    for (int i = 0; i <= (int)DieKind.Percentile; i++) w.Write(bag.DiceCount((DieKind)i));
                w.Write(bag.UnlockedBranches.Count);
                foreach (string branch in bag.UnlockedBranches) w.Write(branch);
            }
            w.Write(Preparation != null);
            if (Preparation != null)
            {
                w.Write(Preparation.Bag?.InstanceId ?? 0);
                w.Write(Preparation.PieceId);
                w.Write((int)Preparation.Item);
                w.Write(Preparation.Paid);
            }
            w.Flush();
            return Convert.ToBase64String(bytes.ToArray());
        }

        static int Range(BinaryReader r, int min, int max)
        {
            int value = r.ReadInt32();
            Require(value >= min && value <= max);
            return value;
        }

        static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("Invalid adventure checkpoint");
        }

        internal static bool TryDecodeCheckpoint(string encoded, out RoguelikeRunState state)
        {
            state = null;
            if (string.IsNullOrEmpty(encoded) || encoded.Length > MaxCheckpointChars) return false;
            try
            {
                using var bytes = new MemoryStream(Convert.FromBase64String(encoded));
                using var r = new BinaryReader(bytes, Encoding.UTF8);
                if (r.ReadInt32() != CheckpointVersion) return false;
                var run = new RoguelikeRunState(r.ReadInt32()) { CheckpointId = new Guid(r.ReadBytes(16)) };
                Require(run.CheckpointId != Guid.Empty);
                run._diceDraws = Range(r, 0, 1000000);
                run.CurrentChapter = Range(r, 1, RoguelikeRules.ChapterCount);
                run.CurrentLevel = Range(r, 1, RoguelikeRules.LevelsPerChapter);
                run.CurrentMapNumber = Range(r, 1, int.MaxValue);
                run.CurrentNode = (NodeType)r.ReadInt32();
                Require(Enum.IsDefined(typeof(NodeType), run.CurrentNode) && run.CurrentNode != NodeType.Workshop);
                int reward = r.ReadInt32();
                Require(reward == -1 || Enum.IsDefined(typeof(RewardType), reward));
                run.CurrentReward = reward == -1 ? (RewardType?)null : (RewardType)reward;
                run._workshopChapter = Range(r, 0, RoguelikeRules.ChapterCount);
                run._unvisitedCount = Range(r, 0, 256);
                run._promised = (Range(r, 0, int.MaxValue), Range(r, 0, int.MaxValue));
                int count = Range(r, 1, 256);
                for (int i = 0; i < count; i++)
                {
                    int map = Range(r, 1, int.MaxValue);
                    Require(!run._mapRotation.Contains(map));
                    run._mapRotation.Add(map);
                }
                Require(run._mapRotation.Contains(run.CurrentMapNumber) && run._unvisitedCount < count
                    && (run._promised.Left == 0 || run._mapRotation.Contains(run._promised.Left))
                    && (run._promised.Right == 0 || run._mapRotation.Contains(run._promised.Right)));
                run.Opening = (RunOpening)r.ReadInt32();
                Require(Enum.IsDefined(typeof(RunOpening), run.Opening));
                run.OpeningLocked = r.ReadBoolean();
                run.BootsOwner = Range(r, 0, int.MaxValue);
                run._openingSet = Range(r, 0, int.MaxValue);
                run.ReviveQuota = Range(r, 0, int.MaxValue);
                run._lootRerollsUsedThisSettlement = Range(r, 0, 1);
                run._nextPieceId = Range(r, 1, int.MaxValue);
                run._nextFrameInstanceId = Range(r, 1, int.MaxValue);
                run._nextWeaponInstanceId = Range(r, 1, int.MaxValue);
                run._nextDiceSetNumber = Range(r, 1, int.MaxValue);

                run._pieces.Clear();
                count = Range(r, 1, RoguelikeRules.MaxPieceCount);
                for (int i = 0; i < count; i++)
                {
                    int id = Range(r, 1, run._nextPieceId - 1);
                    Require(!run.TryGetPiece(id, out _));
                    var piece = new PieceState(id);
                    int slots = Range(r, 0, RoguelikeRules.MaxAttachmentsPerPiece);
                    for (int j = 0; j < slots; j++)
                    {
                        var item = (AttachmentId)r.ReadInt32();
                        Require(RoguelikeCatalog.TryGetAttachment(item, out _));
                        piece.AttachmentsMutable.Add(item);
                    }
                    run._pieces.Add(piece);
                }

                run._frames.Clear();
                var ids = new HashSet<int>();
                count = Range(r, 0, 512);
                for (int i = 0; i < count; i++)
                {
                    int id = Range(r, 1, run._nextFrameInstanceId - 1);
                    var frame = (BreakFrameId)r.ReadInt32();
                    Require(ids.Add(id) && RoguelikeCatalog.TryGetFrame(frame, out _));
                    run._frames.Add(new FrameState(id, frame, Range(r, 0, run.PieceCount - 1), r.ReadBoolean()));
                }

                run._weapons.Clear();
                ids.Clear();
                var diceSets = new HashSet<int>();
                count = Range(r, 0, 512);
                for (int i = 0; i < count; i++)
                {
                    int id = Range(r, 1, run._nextWeaponInstanceId - 1);
                    var weapon = (RoguelikeWeaponId)r.ReadInt32();
                    int owner = Range(r, 0, run._nextPieceId - 1);
                    int number = Range(r, 0, run._nextDiceSetNumber - 1);
                    Require(ids.Add(id) && (owner == 0 || run.TryGetPiece(owner, out _)) &&
                        RoguelikeCatalog.TryGetWeapon(weapon, out _) &&
                        (weapon == RoguelikeWeaponId.GamblerDice ? number > 0 && diceSets.Add(number) : number == 0));
                    var bag = new WeaponInstanceState(id, weapon, owner, number);
                    int remaining = r.ReadInt32();
                    int[] dice = null;
                    if (weapon == RoguelikeWeaponId.GamblerDice)
                    {
                        dice = new int[(int)DieKind.Percentile + 1];
                        for (int j = 0; j < dice.Length; j++) dice[j] = Range(r, 0, int.MaxValue);
                    }
                    Require(bag.RestoreCheckpointAmmo(remaining, dice));
                    run._weapons.Add(bag);
                    int branches = Range(r, 0, 32);
                    for (int j = 0; j < branches; j++)
                        Require(run.TryUnlockBranch(id, r.ReadString()));
                }

                if (r.ReadBoolean())
                {
                    int id = Range(r, 0, run._nextWeaponInstanceId - 1);
                    int owner = Range(r, 1, run._nextPieceId - 1);
                    var item = (AttachmentId)r.ReadInt32();
                    bool paid = r.ReadBoolean();
                    run.TryGetWeapon(id, out var bag);
                    Require(run.CanEquipForBattle(owner, item) &&
                        (bag == null ? paid : bag.WeaponId == RoguelikeWeaponId.GamblerDice && bag.OwnerPieceId == 0) &&
                        (paid || bag != null && bag.DiceCount(DieKind.D4) > 0 && bag.DiceCount(DieKind.D6) > 0));
                    run.Preparation = new BattlePreparation(bag, owner, item) { Paid = paid };
                }
                Require(bytes.Position == bytes.Length && run.CanCheckpoint);
                // System.Random.Next(1, <=101) consumes exactly one sample, as does Next().
                for (int i = 0; i < run._diceDraws; i++) run._diceRandom.Next();
                state = run;
                return true;
            }
            catch (Exception e) when (e is IOException || e is FormatException ||
                e is InvalidDataException || e is ArgumentException)
            {
                return false;
            }
        }
    }
}
