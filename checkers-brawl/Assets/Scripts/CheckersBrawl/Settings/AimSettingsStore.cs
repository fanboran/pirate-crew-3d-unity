using CheckersBrawl.Battle;
using CheckersBrawl.Core;

namespace CheckersBrawl.Settings
{
    /// <summary>
    /// 瞄准方式的持久化（与音频/视频同槽 9，各写各的键）。
    ///
    /// 【为什么不走 PlayerPrefs】本项目设置统一走 <see cref="SaveManager"/> + <see cref="SaveData"/>，
    /// PlayerPrefs 没有任何既有用法；引入第二套存储会让「恢复默认/跨启动」出现两条真源。
    ///
    /// 【键】<c>gameplay.aimMode</c>：<c>"point"</c>（落点选择，默认）/ <c>"drag"</c>（拖拽三参数）。
    /// 旧档没有该键时保持默认，不影响音频/视频键。
    /// </summary>
    public static class AimSettingsStore
    {
        /// <summary>与音频/视频共用的设置槽位（编号见 <see cref="SaveSlot9"/>）。</summary>
        public const int SettingsSlot = SaveSlot9.Slot;

        /// <summary>槽位显示名。</summary>
        public const string SettingsDisplayName = "操作设置";

        /// <summary>瞄准方式键。</summary>
        public const string AimModeKey = "gameplay.aimMode";

        /// <summary>出厂默认：落点选择式。</summary>
        public const AimMode DefaultMode = AimMode.Point;

        /// <summary>把瞄准方式写入存档数据（纯函数，不落盘）。</summary>
        public static void WriteTo(SaveData data, AimMode mode)
        {
            if (data == null)
                return;
            data.SetData(AimModeKey, mode == AimMode.Drag ? "drag" : "point");
        }

        /// <summary>从存档数据读取瞄准方式（纯函数）；键缺失/非法返回 false 并保持原值。</summary>
        public static bool TryReadFrom(SaveData data, ref AimMode mode)
        {
            if (data == null)
                return false;

            string raw = data.GetData(AimModeKey);
            if (raw == "point")
            {
                mode = AimMode.Point;
                return true;
            }
            if (raw == "drag")
            {
                mode = AimMode.Drag;
                return true;
            }
            return false;
        }

        /// <summary>从设置槽读取；无存档/无 SaveManager 时返回 false（调用方用默认值）。</summary>
        public static bool TryLoad(out AimMode mode)
        {
            mode = DefaultMode;
            SaveManager save = SaveManager.Instance;
            if (save == null)
                return false;

            SaveData data = SaveSlot9.LoadOrNew(save, quiet: true);
            return TryReadFrom(data, ref mode);
        }

        /// <summary>读改写落盘：只改 <see cref="AimModeKey"/>，保留同槽的 audio.* / video.* 键。</summary>
        public static bool TrySave(AimMode mode)
        {
            SaveManager save = SaveManager.Instance;
            if (save == null)
                return false;

            SaveData data = SaveSlot9.LoadOrNew(save, quiet: true);
            WriteTo(data, mode);
            return SaveSlot9.Save(save, data, SettingsDisplayName);
        }
    }
}
