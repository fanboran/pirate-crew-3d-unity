using CheckersBrawl.Settings;

namespace CheckersBrawl.Battle
{
    /// <summary>战斗瞄准方式：落点选择（新默认）/ 拖拽三参数（旧模式）。</summary>
    public enum AimMode
    {
        /// <summary>鼠标落点选择：弧线与落点跟随指针，左键投出。</summary>
        Point = 0,

        /// <summary>拖拽三参数：A/D 方向、W/S 仰角、空格/Shift 力度、回车确认。</summary>
        Drag = 1,
    }

    /// <summary>瞄准方式的纯规则（无头可测）。</summary>
    public static class AimModeRules
    {
        /// <summary>在两种模式间切换。</summary>
        public static AimMode Toggle(AimMode mode)
        {
            return mode == AimMode.Point ? AimMode.Drag : AimMode.Point;
        }

        /// <summary>是否落点选择式。</summary>
        public static bool IsPoint(AimMode mode) => mode == AimMode.Point;
    }

    /// <summary>
    /// 瞄准方式的运行时读写：首次访问从设置槽 9 懒加载，之后走缓存；
    /// 设置页落盘后调用 <see cref="Invalidate"/>，下一场战斗读到新值。
    /// </summary>
    public static class AimSettings
    {
        static AimMode? _cached;

        /// <summary>当前瞄准方式；默认落点选择。</summary>
        public static AimMode Mode
        {
            get
            {
                if (!_cached.HasValue)
                {
                    _cached = AimSettingsStore.TryLoad(out AimMode loaded)
                        ? loaded
                        : AimSettingsStore.DefaultMode;
                }
                return _cached.Value;
            }
            set
            {
                _cached = value;
                AimSettingsStore.TrySave(value);
            }
        }

        /// <summary>切换并落盘，返回新模式。</summary>
        public static AimMode Toggle()
        {
            AimMode mode = AimModeRules.Toggle(Mode);
            Mode = mode;
            return mode;
        }

        /// <summary>设置页保存后丢弃缓存，下次读取走存档。</summary>
        public static void Invalidate()
        {
            _cached = null;
        }

        /// <summary>设置页预览用：只改缓存、不写盘（关面板时统一保存后再 Invalidate）。</summary>
        public static void SetCached(AimMode mode)
        {
            _cached = mode;
        }
    }
}
