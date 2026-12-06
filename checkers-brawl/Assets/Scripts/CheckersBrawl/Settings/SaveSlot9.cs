using CheckersBrawl.Core;

namespace CheckersBrawl.Settings
{
    /// <summary>
    /// 设置槽（槽 9）的读改写模板，音频 / 视频 / 像素档共用。
    ///
    /// 【为什么要有它】槽里是多个模块键值的并集（<c>audio.*</c> / <c>video.*</c>），
    /// 任何模块落盘都必须「读旧档 → 只改自己的键 → 写回」；各写一份模板时，
    /// 少读一次或换错读取通道就会把别模块的设置整片抹掉。
    ///
    /// 【纯/脏分层】本类只做槽位读写编排，键的业务语义留在各自 Store；
    /// <c>quiet</c> 走 <see cref="SaveManager.TryLoadSlotQuiet"/>（保存前的合并读，不广播
    /// <c>LoadCompleted</c>），非 quiet 走 <see cref="SaveManager.LoadFromSlot"/>。
    /// </summary>
    public static class SaveSlot9
    {
        /// <summary>设置槽编号（音频 / 视频 / 像素档共用）。</summary>
        public const int Slot = 9;

        /// <summary>
        /// 读槽并返回可改写的存档数据；槽不存在或读取失败时返回新空档。
        /// 调用方只需往返回对象里写自己的键，再交给 <see cref="Save"/>。
        /// </summary>
        public static SaveData LoadOrNew(SaveManager save, bool quiet)
        {
            if (save == null || !save.SlotExists(Slot))
                return new SaveData();

            SaveData data = quiet ? save.TryLoadSlotQuiet(Slot) : save.LoadFromSlot(Slot);
            return data ?? new SaveData();
        }

        /// <summary>写回槽 9（保留 data 里其它模块的键）。displayName 由各模块沿用原有槽位名。</summary>
        public static bool Save(SaveManager save, SaveData data, string displayName)
        {
            return save != null && data != null && save.SaveToSlot(Slot, data, displayName);
        }
    }
}
