namespace CheckersBrawl.Battle
{
    /// <summary>只能在行动者本回合内延续的同组金币；付费库存与剩余弹数是两回事。</summary>
    internal struct CoinVolley
    {
        public int Remaining { get; private set; }

        public bool TryRelease(WeaponInventory inventory, bool mayStart)
        {
            if (Remaining == 0)
            {
                if (!mayStart || inventory == null || !inventory.TryTakeEquippedCoinPack(out int shots))
                    return false;
                Remaining = shots;
            }

            Remaining--;
            return true;
        }

        public void Finish() => Remaining = 0;
    }
}
