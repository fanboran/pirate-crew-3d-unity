using NUnit.Framework;
using CheckersBrawl.Audio;
using CheckersBrawl.Core;
using CheckersBrawl.Settings;

namespace CheckersBrawl.Tests.Settings
{
    /// <summary>
    /// <see cref="SaveSlot9"/>（设置槽读改写模板）的契约测试：
    /// 槽号单一真源、空档兜底、模块之间互不覆盖。
    /// </summary>
    public sealed class SaveSlot9Tests
    {
        [Test]
        public void Slot_IsNine_AndAllStoresAliasIt()
        {
            Assert.AreEqual(9, SaveSlot9.Slot);
            Assert.AreEqual(SaveSlot9.Slot, AudioSettingsStore.SettingsSlot);
            Assert.AreEqual(SaveSlot9.Slot, VideoSettingsStore.SettingsSlot);
            Assert.AreEqual(SaveSlot9.Slot, PixelScaleStore.SettingsSlot);
        }

        [Test]
        public void LoadOrNew_NullSave_ReturnsEmptyData()
        {
            SaveData data = SaveSlot9.LoadOrNew(null, quiet: true);
            Assert.IsNotNull(data);
            Assert.IsNull(data.GetData(VideoSettingsStore.FullscreenKey));
        }

        [Test]
        public void Save_NullArguments_ReturnsFalse()
        {
            Assert.IsFalse(SaveSlot9.Save(null, new SaveData(), "设置"));
            Assert.IsFalse(SaveSlot9.Save(null, null, "设置"));
        }

        [Test]
        public void ModuleWrites_PreserveOtherModuleKeys()
        {
            var data = new SaveData();
            data.SetData(AudioSettingsStore.MasterKey, "0.4");
            data.SetData(AudioSettingsStore.MusicKey, "0.3");

            // 视频只写自己的键，不得清掉音频键。
            VideoSettingsStore.WriteTo(data, false, VideoSettingsStore.QualitySmooth);
            VideoSettingsStore.WriteDisplayTo(data, 1600, 900);

            // 像素比例只写自己的键，不得清掉音频 / 视频键。
            PixelScaleStore.WriteTo(data, 4);

            Assert.AreEqual("0.4", data.GetData(AudioSettingsStore.MasterKey));
            Assert.AreEqual("0.3", data.GetData(AudioSettingsStore.MusicKey));

            bool fullscreen = true;
            int quality = VideoSettingsStore.QualityHigh;
            Assert.IsTrue(VideoSettingsStore.TryReadFrom(data, ref fullscreen, ref quality));
            Assert.IsFalse(fullscreen);
            Assert.AreEqual(VideoSettingsStore.QualitySmooth, quality);

            int scale = PixelScaleStore.ScaleDefault;
            Assert.IsTrue(PixelScaleStore.TryReadFrom(data, ref scale));
            Assert.AreEqual(4, scale);
        }

        [Test]
        public void OtherModuleWrites_PreservePixelScaleKey()
        {
            // 反向：音频 / 视频模块落盘（读旧档 → 改自己的键 → 写回）不得清掉像素比例键。
            var data = new SaveData();
            PixelScaleStore.WriteTo(data, 3);

            data.SetData(AudioSettingsStore.MasterKey, "0.4");
            VideoSettingsStore.WriteTo(data, true, VideoSettingsStore.QualityHigh);

            Assert.AreEqual("0.4", data.GetData(AudioSettingsStore.MasterKey));
            int scale = PixelScaleStore.ScaleDefault;
            Assert.IsTrue(PixelScaleStore.TryReadFrom(data, ref scale));
            Assert.AreEqual(3, scale, "音频 / 视频写入不得抹掉像素比例键");
        }
    }
}
