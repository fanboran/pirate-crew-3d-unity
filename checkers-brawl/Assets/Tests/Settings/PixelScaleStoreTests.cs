using System.Reflection;
using NUnit.Framework;
using CheckersBrawl.Audio;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Settings;

namespace CheckersBrawl.Tests.Settings
{
    /// <summary>
    /// <see cref="PixelScaleStore"/>（像素比例档纯键值层）的契约测试：
    /// 三档 {2, 3, 4} 与默认 2、可读性警告规则、读写往返、旧档非法值按默认处理、
    /// 画布 = 屏幕尺寸 ÷ 档位且每艺术像素恒为 1/36 米、不随屏高自动升档、与音频 / 视频键互不覆盖。
    /// </summary>
    public sealed class PixelScaleStoreTests
    {
        [Test]
        public void Tiers_AreTwoThreeFour_DefaultIsTwo()
        {
            Assert.AreEqual(2, PixelScaleStore.ScaleDefault);
            Assert.AreEqual(PixelScaleContract.PixelScaleDefault, PixelScaleStore.ScaleDefault,
                "默认档单一真源在 PixelScaleContract");
            Assert.AreEqual(2, PixelScaleStore.ScaleMin);
            Assert.AreEqual(4, PixelScaleStore.ScaleMax);
            Assert.AreEqual(SaveSlot9.Slot, PixelScaleStore.SettingsSlot,
                "像素比例与音频 / 视频设置同槽读改写（同一份设置数据）");
        }

        [Test]
        public void IsSelectable_AcceptsExactlyTheThreeTiers()
        {
            foreach (int scale in new[] { 2, 3, 4 })
                Assert.IsTrue(PixelScaleStore.IsSelectable(scale), "{0}× 应是可选档", scale);

            foreach (int scale in new[] { -1, 0, 1, 5, 8, 100 })
                Assert.IsFalse(PixelScaleStore.IsSelectable(scale), "{0}× 不应是可选档", scale);
        }

        [Test]
        public void NeedsReadabilityWarning_OnlyAboveTheDefaultTier()
        {
            Assert.IsFalse(PixelScaleStore.NeedsReadabilityWarning(2), "默认 2× 不需要警告");
            Assert.IsTrue(PixelScaleStore.NeedsReadabilityWarning(3), "3× 切过去之前必须先警告");
            Assert.IsTrue(PixelScaleStore.NeedsReadabilityWarning(4), "4× 切过去之前必须先警告");

            // 非法档根本应用不了，不算「需要警告」。
            foreach (int scale in new[] { 0, 1, 5 })
                Assert.IsFalse(PixelScaleStore.NeedsReadabilityWarning(scale));
        }

        [Test]
        public void Resolve_KeepsTiers_FallsBackToDefaultForAnythingElse()
        {
            Assert.AreEqual(2, PixelScaleStore.Resolve(2));
            Assert.AreEqual(3, PixelScaleStore.Resolve(3));
            Assert.AreEqual(4, PixelScaleStore.Resolve(4));

            foreach (int scale in new[] { -3, 0, 1, 5 })
                Assert.AreEqual(PixelScaleStore.ScaleDefault, PixelScaleStore.Resolve(scale),
                    "{0}× 不是三档之一，应回落默认档", scale);
        }

        [Test]
        public void WriteThenRead_RoundTripsAllThreeTiers()
        {
            foreach (int scale in new[] { 2, 3, 4 })
            {
                var data = new SaveData();
                PixelScaleStore.WriteTo(data, scale);

                int read = PixelScaleStore.ScaleDefault;
                Assert.IsTrue(PixelScaleStore.TryReadFrom(data, ref read));
                Assert.AreEqual(scale, read, "{0}× 往返应一致", scale);
            }
        }

        [Test]
        public void Read_MissingKey_ReturnsFalseAndKeepsCallerValue()
        {
            int scale = 3;
            Assert.IsFalse(PixelScaleStore.TryReadFrom(new SaveData(), ref scale));
            Assert.AreEqual(3, scale, "键缺失时保持调用方传入的原值");
        }

        [Test]
        public void Read_LegacyAutoOrOutOfRange_ValueMeansTheDefaultTier()
        {
            // 早期版本的「自动」档写的是 "auto"；越界值同理——都不是三档之一。
            foreach (string legacy in new[] { "auto", "0", "1", "5", "fast", "" })
            {
                var data = new SaveData();
                data.SetData(PixelScaleStore.ScaleKey, legacy);

                int scale = PixelScaleStore.ScaleDefault;   // 启动路径以默认档起读
                Assert.IsFalse(PixelScaleStore.TryReadFrom(data, ref scale), "旧值 \"{0}\" 不应被当成有档", legacy);
                Assert.AreEqual(2, scale, "旧值 \"{0}\" 应按默认 2× 处理", legacy);
            }
        }

        [Test]
        public void Write_InvalidTier_NormalizesToDefault()
        {
            var data = new SaveData();
            PixelScaleStore.WriteTo(data, 7);
            Assert.AreEqual("2", data.GetData(PixelScaleStore.ScaleKey));
        }

        [Test]
        public void PixelScale_DoesNotOverwriteAudioOrVideoKeys()
        {
            var shared = new SaveData();
            shared.SetData(AudioSettingsStore.MasterKey, "0.4");
            VideoSettingsStore.WriteTo(shared, fullscreen: true, qualityIndex: VideoSettingsStore.QualitySmooth);
            AimSettingsStore.WriteTo(shared, AimMode.Drag);

            PixelScaleStore.WriteTo(shared, 3);

            Assert.AreEqual("0.4", shared.GetData(AudioSettingsStore.MasterKey), "比例键写入不得抹掉音频键");

            bool fullscreen = false;
            int quality = VideoSettingsStore.QualityHigh;
            Assert.IsTrue(VideoSettingsStore.TryReadFrom(shared, ref fullscreen, ref quality));
            Assert.IsTrue(fullscreen, "比例键写入不得抹掉视频键");
            Assert.AreEqual(VideoSettingsStore.QualitySmooth, quality);

            AimMode aim = AimMode.Point;
            Assert.IsTrue(AimSettingsStore.TryReadFrom(shared, ref aim));
            Assert.AreEqual(AimMode.Drag, aim, "比例键写入不得抹掉操作键");

            int scale = PixelScaleStore.ScaleDefault;
            Assert.IsTrue(PixelScaleStore.TryReadFrom(shared, ref scale));
            Assert.AreEqual(3, scale);
        }

        [Test]
        public void Canvas_IsScreenDividedByTier_AndArtPixelStaysConstant()
        {
            // 1080p：2× → 960×540（可见 15 米）；3× → 640×360（10 米）；4× → 480×270（7.5 米）。
            var expectations = new (int Scale, int Width, int Height, float Meters)[]
            {
                (2, 960, 540, 15f),
                (3, 640, 360, 10f),
                (4, 480, 270, 7.5f),
            };

            foreach (var (scale, width, height, meters) in expectations)
            {
                CanvasMetrics canvas = PixelScaleContract.TargetCanvas(1920, 1080, scale);
                Assert.AreEqual(width, canvas.Width, "{0}× 画布宽", scale);
                Assert.AreEqual(height, canvas.Height, "{0}× 画布高", scale);
                Assert.IsTrue(canvas.IsExact, "1080p 下 {0}× 应是严格整数映射", scale);
                Assert.AreEqual(meters, PixelScaleContract.VisibleMetersForCanvas(canvas.Height), 1e-5f,
                    "{0}× 可见高度", scale);
            }

            Assert.AreEqual(1f / 36f, PixelScaleContract.ArtPixelMeters, 1e-7f,
                "每艺术像素恒为 1/36 米——不随档位变");
        }

        [Test]
        public void Store_HasNoAutoTiering()
        {
            // 不随屏幕高度自动升档：按屏高换算倍数的入口不得回来。
            Assert.IsNull(typeof(PixelScaleStore).GetMethod("AutoUnit",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static));
        }
    }
}
