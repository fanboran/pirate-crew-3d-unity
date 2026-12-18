using CheckersBrawl.Core;

namespace CheckersBrawl.Roguelike
{
    /// <summary>当前冒险与局外解锁分别保存；运行中只在确认的出战节点写盘。</summary>
    public static class RoguelikeCheckpointStore
    {
        public const int Slot = 3;
        public const string Key = "roguelike.checkpoint";
        public static bool LastWriteFailed { get; private set; }

        public static bool CanContinue
        {
            get
            {
                var save = SaveManager.Instance;
                return save != null && save.SlotExists(Slot) &&
                    (save.TryLoadSlotQuiet(Slot)?.HasData(Key) ?? true);
            }
        }

        public static bool TryContinue()
        {
            var save = SaveManager.Instance;
            if (save == null || !save.SlotExists(Slot)) return false;
            var data = save.TryLoadSlotQuiet(Slot);
            if (data == null || !RoguelikeRunState.TryDecodeCheckpoint(data.GetData(Key), out var run))
                return false;
            return RoguelikeRunApi.TryRestoreCheckpoint(run);
        }

        internal static bool Record(RoguelikeRunState run)
        {
            var save = SaveManager.Instance;
            if (save == null || run == null || !run.CanCheckpoint) return false;
            var data = save.SlotExists(Slot) ? save.TryLoadSlotQuiet(Slot) : new SaveData();
            string next = run.EncodeCheckpoint();
            if (data == null || next == null)
            {
                LastWriteFailed = true;
                return false;
            }
            if (data.GetData(Key) == next)
            {
                LastWriteFailed = false;
                return true;
            }
            data.SetData(Key, next);
            LastWriteFailed = !save.SaveToSlot(Slot, data, "冒险出战检查点");
            if (LastWriteFailed) Log.Warn("[闯关] 未写入出战检查点，保留上一个可续档节点。");
            return !LastWriteFailed;
        }

        internal static void ClearCompleted(RoguelikeRunState run)
        {
            var save = SaveManager.Instance;
            if (save == null || run == null || !run.RunComplete || !save.SlotExists(Slot)) return;
            var data = save.TryLoadSlotQuiet(Slot);
            if (data == null || !RoguelikeRunState.TryDecodeCheckpoint(data.GetData(Key), out var saved)
                || saved.CheckpointId != run.CheckpointId) return;
            data.RemoveData(Key);
            LastWriteFailed = !save.SaveToSlot(Slot, data, "冒险已结束");
            if (LastWriteFailed) Log.Warn("[闯关] 未能清除已经结算的检查点。");
        }

        internal static void Reset() => LastWriteFailed = false;
    }
}
