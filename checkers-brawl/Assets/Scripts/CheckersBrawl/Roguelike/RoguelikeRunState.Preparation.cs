namespace CheckersBrawl.Roguelike
{
    /// <summary>只占用这一战的临时战备，与贴身挂件分开。绑定棋号，不绑定队列席位。</summary>
    public sealed class BattlePreparation
    {
        internal BattlePreparation(WeaponInstanceState bag, int pieceId, AttachmentId item)
        {
            Bag = bag;
            PieceId = pieceId;
            Item = item;
        }

        public WeaponInstanceState Bag { get; }
        public int PieceId { get; }
        public AttachmentId Item { get; }
        public bool Paid { get; internal set; }
    }

    public sealed partial class RoguelikeRunState
    {
        public BattlePreparation Preparation { get; private set; }

        // 先拿没有进化的共享组；永远不拼两套，也不拆其他棋子的私库存。
        internal WeaponInstanceState PreparationBag()
        {
            WeaponInstanceState candidate = null;
            foreach (var bag in Weapons)
            {
                if (bag.WeaponId != RoguelikeWeaponId.GamblerDice || bag.OwnerPieceId != 0 ||
                    bag.DiceCount(DieKind.D4) == 0 || bag.DiceCount(DieKind.D6) == 0) continue;
                if (!bag.HasBranch(RoguelikeCatalog.DoubleRollBranch) &&
                    !bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch)) return bag;
                candidate ??= bag;
            }
            return candidate;
        }

        internal bool Reserve(WeaponInstanceState bag, int pieceId, AttachmentId item)
        {
            if (Preparation != null || !CanEquipForBattle(pieceId, item) ||
                bag == null || bag != PreparationBag()) return false;
            Preparation = new BattlePreparation(bag, pieceId, item);
            return true;
        }

        internal bool CanEquipForBattle(int pieceId, AttachmentId item) =>
            (item == AttachmentId.ArmorShell || item == AttachmentId.SpringBoots) &&
            TryGetPiece(pieceId, out var pawn) && !pawn.HasAttachment(item);

        internal bool CancelPreparation()
        {
            if (Preparation == null || Preparation.Paid) return false;
            Preparation = null;
            return true;
        }

        // 只有预约、阵营、地图和编成已核实才扣骰。中途未结算重进沿用已付款项。
        internal bool PayForBattle()
        {
            var order = Preparation;
            if (order == null || order.Paid) return true;
            if (!CanEquipForBattle(order.PieceId, order.Item) ||
                order.Bag != PreparationBag() || !order.Bag.TryTradeSmallDice()) return false;
            if (order.Bag.AmmoRemaining == 0) TryRemoveWeapon(order.Bag.InstanceId);
            order.Paid = true;
            return true;
        }
    }
}
