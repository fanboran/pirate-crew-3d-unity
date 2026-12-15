using CheckersBrawl.Core;

namespace CheckersBrawl.Roguelike
{
    /// <summary>正式闯关的局外解锁。只保存已获得的内容，局内数据由当前会话持有。</summary>
    public static class RoguelikeUnlockStore
    {
        public const int Slot = 2;
        public const string Key = "roguelike.unlocks";

        [GameBootstrap(GameBootstrapPhase.Initialize, order: 45)]
        public static void Install()
        {
            if (!TryRestore(SaveManager.Instance))
                Log.Warn("[闯关] 解锁进度读取失败，保留原档。");
        }

        public static bool TryRestore(SaveManager save)
        {
            return TryReadAndMerge(save, out _);
        }

        // 失败重试前重新读取。可恢复旧档中的成就和本次会话新获的成就都要保留。
        static bool TryReadAndMerge(SaveManager save, out SaveData data)
        {
            data = null;
            if (save == null)
                return false;
            if (!save.SlotExists(Slot))
            {
                data = new SaveData();
                return true;
            }

            data = save.TryLoadSlotQuiet(Slot);
            if (data == null)
                return false;
            if (!data.HasData(Key))
                return true;
            // 专用槽只接受本写入器的完整格式。宽松解码会忽略未知字段与编号，回写前须保证无损。
            string raw = data.GetData(Key);
            if (!RoguelikeUnlockCodec.TryDecode(raw, out var saved)
                || RoguelikeUnlockCodec.Encode(saved) != raw)
                return false;

            RoguelikeRunApi.Unlocks.MergeFrom(saved);
            return true;
        }

        public static bool TryFlush(SaveManager save)
        {
            if (!RoguelikeRunApi.HasUnsavedUnlocks)
                return true;
            if (!TryReadAndMerge(save, out var data))
                return false;

            string snapshot = RoguelikeRunApi.SaveUnlocks();
            if (data.GetData(Key) != snapshot)
            {
                data.SetData(Key, snapshot);
                if (!save.SaveToSlot(Slot, data, "闯关解锁"))
                    return false;
            }

            // 保存完成事件允许同步监听器发放其它解锁，只确认本次提交的快照。
            if (RoguelikeRunApi.SaveUnlocks() == snapshot)
                RoguelikeRunApi.HasUnsavedUnlocks = false;
            return !RoguelikeRunApi.HasUnsavedUnlocks;
        }
    }
}
