using System;
using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Audio;

namespace CheckersBrawl.Tests.Audio
{
    public class AudioClipLookupTests
    {
        [Test]
        public void EmptyProjectReadsOnlyExpectedPathsAndReturnsSilence()
        {
            var queried = new List<string>();
            string[] clips = AudioClipLookup.Load(SfxId.Explosion, path =>
            {
                queried.Add(path);
                return (string)null;
            });
            Assert.That(clips, Is.Empty);
            CollectionAssert.AreEqual(new[]
            {
                "CheckersBrawlAudio/SfxExplosion",
                "CheckersBrawlAudio/SfxExplosion_2",
                "CheckersBrawlAudio/SfxExplosion_3"
            }, queried);
        }

        [Test]
        public void SuppliedRecordingAndVariantsAreUsedWithoutAssumingContiguity()
        {
            var recordings = new Dictionary<string, string>
            {
                { "CheckersBrawlAudio/SfxThrowWhoosh", "用户录制主片" },
                { "CheckersBrawlAudio/SfxThrowWhoosh_4", "第四变奏" }
            };
            string[] clips = AudioClipLookup.Load(SfxId.ThrowWhoosh,
                path => recordings.TryGetValue(path, out string clip) ? clip : null);
            CollectionAssert.AreEqual(new[] { "用户录制主片", "第四变奏" }, clips);
        }

        [Test]
        public void MissingPrimaryDoesNotBlockARecordedVariation()
        {
            string[] clips = AudioClipLookup.Load(SfxId.WoodCrack,
                path => path == "CheckersBrawlAudio/SfxWoodCrack_2" ? "木箱变奏" : null);
            CollectionAssert.AreEqual(new[] { "木箱变奏" }, clips);
        }

        [TestCase(SfxId.UiClick, "CheckersBrawlAudio/SfxUiClick")]
        [TestCase(SfxId.VictoryJingle, "CheckersBrawlAudio/MusicVictoryJingle")]
        [TestCase(SfxId.BedPad, "CheckersBrawlAudio/AmbientBedPad")]
        public void OneClipCuesLoadOnePathWithTheExistingBusPrefix(SfxId id, string path)
        {
            var queried = new List<string>();
            var recording = new object();
            var clips = AudioClipLookup.Load(id, name =>
            {
                queried.Add(name);
                return recording;
            });
            CollectionAssert.AreEqual(new[] { path }, queried);
            Assert.That(clips, Is.EqualTo(new[] { recording }));
        }

        [Test]
        public void EverySlotHasPlaybackParametersAndUniqueResourceName()
        {
            var seen = new HashSet<string>();
            foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            {
                SfxRecipe cue = SfxCatalog.Get(id);
                Assert.That(cue.Id, Is.EqualTo(id));
                Assert.That(cue.Category, Is.Not.EqualTo(AudioCategory.Master));
                Assert.That(cue.DurationSeconds, Is.GreaterThan(0d), id.ToString());
                Assert.That(cue.DefaultVolume, Is.InRange(0f, 1f), id.ToString());
                if (cue.Spatial == SpatialMode.ThreeD)
                    Assert.That(cue.MaxDistance, Is.GreaterThan(cue.MinDistance), id.ToString());

                AudioClipLookup.Load(id, path =>
                {
                    Assert.That(seen.Add(path), Is.True, path);
                    return (string)null;
                });
            }

            Assert.That(SfxCatalog.Count, Is.EqualTo(Enum.GetValues(typeof(SfxId)).Length));
        }
    }
}
