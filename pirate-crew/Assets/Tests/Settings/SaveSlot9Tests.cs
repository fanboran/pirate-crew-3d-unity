using NUnit.Framework;
using PirateCrew.Audio;
using PirateCrew.Core;
using PirateCrew.Settings;

namespace PirateCrew.Tests.Settings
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

            Assert.AreEqual("0.4", data.GetData(AudioSettingsStore.MasterKey));
            Assert.AreEqual("0.3", data.GetData(AudioSettingsStore.MusicKey));

            bool fullscreen = true;
            int quality = VideoSettingsStore.QualityHigh;
            Assert.IsTrue(VideoSettingsStore.TryReadFrom(data, ref fullscreen, ref quality));
            Assert.IsFalse(fullscreen);
            Assert.AreEqual(VideoSettingsStore.QualitySmooth, quality);
        }
    }
}
