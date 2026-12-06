using NUnit.Framework;
using CheckersBrawl.Audio;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Settings;

namespace CheckersBrawl.Tests.Settings
{
    /// <summary>
    /// 瞄准方式设置（槽 9 的 <c>gameplay.aimMode</c>）的纯函数契约：
    /// 默认落点、读写往返、旧档缺键、与音频/视频键互不覆盖。
    /// </summary>
    public sealed class AimSettingsStoreTests
    {
        [Test]
        public void Slot_AliasesSettingsSlotNine()
        {
            Assert.AreEqual(SaveSlot9.Slot, AimSettingsStore.SettingsSlot);
            Assert.AreEqual(AimMode.Point, AimSettingsStore.DefaultMode);
        }

        [Test]
        public void WriteTo_TryReadFrom_RoundTripsBothModes()
        {
            var data = new SaveData();

            AimSettingsStore.WriteTo(data, AimMode.Drag);
            AimMode mode = AimMode.Point;
            Assert.IsTrue(AimSettingsStore.TryReadFrom(data, ref mode));
            Assert.AreEqual(AimMode.Drag, mode);

            AimSettingsStore.WriteTo(data, AimMode.Point);
            Assert.IsTrue(AimSettingsStore.TryReadFrom(data, ref mode));
            Assert.AreEqual(AimMode.Point, mode);
        }

        [Test]
        public void MissingOrInvalidKey_KeepsCurrentValue()
        {
            var data = new SaveData();
            AimMode mode = AimMode.Drag;

            Assert.IsFalse(AimSettingsStore.TryReadFrom(data, ref mode));
            Assert.AreEqual(AimMode.Drag, mode, "旧档没有瞄准键时保持调用方默认");

            data.SetData(AimSettingsStore.AimModeKey, "nonsense");
            Assert.IsFalse(AimSettingsStore.TryReadFrom(data, ref mode));
            Assert.AreEqual(AimMode.Drag, mode);
        }

        [Test]
        public void AimWrite_PreservesAudioAndVideoKeys()
        {
            var data = new SaveData();
            data.SetData(AudioSettingsStore.MasterKey, "0.4");
            VideoSettingsStore.WriteTo(data, fullscreen: false, VideoSettingsStore.QualitySmooth);

            AimSettingsStore.WriteTo(data, AimMode.Drag);

            Assert.AreEqual("0.4", data.GetData(AudioSettingsStore.MasterKey));
            Assert.AreEqual("0", data.GetData(VideoSettingsStore.FullscreenKey));
            Assert.AreEqual("drag", data.GetData(AimSettingsStore.AimModeKey));
        }
    }
}
