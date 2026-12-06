using System.Globalization;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;

namespace CheckersBrawl.Settings
{
    /// <summary>
    /// **像素比例档**的纯键值层（设置槽 9，与音频 / 视频 / 操作设置读改写共存）。
    ///
    /// 【档语义】「1 艺术像素 = N 屏幕像素」，可选档 = {2, 3, 4}，默认 2。画布 = 屏幕尺寸 ÷ 档位
    /// （1080p：2× → 960×540、3× → 640×360、4× → 480×270）。每艺术像素恒为
    /// <see cref="PixelScaleContract.ArtPixelMeters"/>（1/36 米）——档位只决定颗粒在屏幕上多粗、
    /// 同屏看得到多少米，不是另一种美术颗粒。档位**不随屏幕高度自动升档**，只由玩家在设置页选。
    ///
    /// 【可读性警告】3× / 4× 的画布行数少，界面与战场都更粗、同屏范围更小——切过去之前必须先警告
    /// （<see cref="NeedsReadabilityWarning"/>），玩家确认后才生效。
    ///
    /// 【纯/脏分层】读写只碰 <see cref="SaveData"/> 键值，不碰引擎（同 <see cref="VideoSettingsStore"/>）；
    /// 应用与落盘时机在 <c>PixelScaleService</c>（运行时）。
    /// </summary>
    public static class PixelScaleStore
    {
        /// <summary>与音频 / 视频设置共用的设置槽位（读改写，互不覆盖；编号见 <see cref="SaveSlot9"/>）。</summary>
        public const int SettingsSlot = SaveSlot9.Slot;

        /// <summary>槽位显示名（与视频设置同名——像素比例是视频分组里的一项）。</summary>
        public const string SettingsDisplayName = VideoSettingsStore.SettingsDisplayName;

        /// <summary>比例键（值 "2" / "3" / "4"；其它值——含早期「自动」档留下的 "auto"——读入即视为没有设置）。</summary>
        public const string ScaleKey = "video.pixelScale";

        /// <summary>档位下界。</summary>
        public const int ScaleMin = 2;

        /// <summary>档位上界（1080p 下画布 480×270）。</summary>
        public const int ScaleMax = 4;

        /// <summary>默认档 2×。</summary>
        public const int ScaleDefault = PixelScaleContract.PixelScaleDefault;

        /// <summary>档位合法性（纯函数）：是否是可选的三档之一。</summary>
        public static bool IsSelectable(int scale)
        {
            return scale >= ScaleMin && scale <= ScaleMax;
        }

        /// <summary>归一到合法档（纯函数）：合法档原样返回，其余（越界、0、负数）回落默认档。</summary>
        public static int Resolve(int scale)
        {
            return IsSelectable(scale) ? scale : ScaleDefault;
        }

        /// <summary>该档是否需要可读性警告（纯函数）：3× / 4× 需要，默认 2× 不需要。</summary>
        public static bool NeedsReadabilityWarning(int scale)
        {
            return IsSelectable(scale) && scale > ScaleDefault;
        }

        /// <summary>把档位写入存档数据（纯函数，不落盘）。非合法档归一到默认档。</summary>
        public static void WriteTo(SaveData data, int scale)
        {
            if (data == null)
                return;

            data.SetData(ScaleKey, Resolve(scale).ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// 从存档数据读档（纯函数）。键缺失、或值不是三档之一时返回 false 并保持传入原值——
        /// 调用方以默认档起读，旧档里的「自动」等非法值于是按默认 2× 处理。
        /// </summary>
        public static bool TryReadFrom(SaveData data, ref int scale)
        {
            if (data == null)
                return false;

            string raw = data.GetData(ScaleKey);
            if (string.IsNullOrEmpty(raw))
                return false;

            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                && IsSelectable(parsed))
            {
                scale = parsed;
                return true;
            }

            return false;
        }

        /// <summary>从设置槽读取；无存档 / 无 SaveManager / 档里没有合法档位时返回 false（调用方用默认档）。</summary>
        public static bool TryLoad(out int scale)
        {
            scale = ScaleDefault;
            SaveManager save = SaveManager.Instance;
            if (save == null)
                return false;

            SaveData data = SaveSlot9.LoadOrNew(save, quiet: true);
            return TryReadFrom(data, ref scale);
        }

        /// <summary>读改写落盘：只改 <see cref="ScaleKey"/>，保留同槽里音频 / 视频 / 操作设置的键。</summary>
        public static bool TrySave(int scale)
        {
            SaveManager save = SaveManager.Instance;
            if (save == null)
                return false;

            SaveData data = SaveSlot9.LoadOrNew(save, quiet: true);
            WriteTo(data, scale);
            return SaveSlot9.Save(save, data, SettingsDisplayName);
        }
    }
}
