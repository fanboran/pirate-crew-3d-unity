using NUnit.Framework;
using PirateCrew.EditorTools;
using UnityEngine;

namespace PirateCrew.ArtReview.Tests
{
    /// <summary>
    /// 评审机位表契约：锁定两侧共用的 slug / Offset / Fov / 顺序，并验证播放器侧确实从共享表派生。
    /// 编辑器侧 ArtReviewCapture 引用的是同一个 <see cref="ArtReviewShots"/> 类型，不另持数据。
    /// </summary>
    [TestFixture]
    public class ArtReviewShotsTests
    {
        const float Tolerance = 1e-4f;

        static ArtReviewShot Enabled(string slug)
        {
            foreach (ArtReviewShot shot in ArtReviewShots.Enabled())
            {
                if (shot.Slug == slug)
                    return shot;
            }

            Assert.Fail("共享机位表里没有启用的机位：" + slug);
            return null;
        }

        [Test]
        public void Enabled_OrderIsStable()
        {
            string[] expected =
            {
                "battle-45",
                "arena-overview",
                "side-profile",
                "sea-shore",
                "terrain-high",
                "hud-fullscreen",
                "unit-closeup",
            };

            var actual = ArtReviewShots.Enabled();
            Assert.AreEqual(expected.Length, actual.Count, "机位数量变化必须同时更新契约测试");
            for (int i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i], actual[i].Slug, "第 " + i + " 个机位顺序漂移");
        }

        // 四个重点机位的几何锁定：与播放器侧 `-artReviewOut` 采集的取景一致。
        [TestCase("arena-overview", 0f, 34f, 22f, 55f)]
        [TestCase("side-profile", -30f, 8f, 10f, 55f)]
        [TestCase("sea-shore", -19f, 2.2f, 11.5f, 60f)]
        [TestCase("terrain-high", -14f, 10f, 16f, 55f)]
        public void DriftedShots_LockOffsetAndFov(string slug, float x, float y, float z, float fov)
        {
            ArtReviewShot shot = Enabled(slug);
            Assert.AreEqual(x, shot.Offset.x, Tolerance, slug + ".Offset.x");
            Assert.AreEqual(y, shot.Offset.y, Tolerance, slug + ".Offset.y");
            Assert.AreEqual(z, shot.Offset.z, Tolerance, slug + ".Offset.z");
            Assert.AreEqual(fov, shot.Fov, Tolerance, slug + ".Fov");
        }

        [Test]
        public void PlayerBuildSharedShots_DerivesFromSharedTable()
        {
            var arenaCenter = new Vector3(25f, 0f, 8.5f);
            var teamSpawnMidpoint = new Vector3(33.23f, 1.2f, 9.3f);

            PlayerArtCapture.SharedShot[] built =
                PlayerArtCapture.BuildSharedShots(arenaCenter, teamSpawnMidpoint);

            int expectedCount = 0;
            foreach (ArtReviewShot preset in ArtReviewShots.Enabled())
            {
                if (preset.Pivot == ArtReviewPivot.SelectedUnit)
                    continue; // 特写由 BuildShots 在选中单位后追加

                Assert.Less(expectedCount, built.Length, "播放器少出了共享机位：" + preset.Slug);
                PlayerArtCapture.SharedShot shot = built[expectedCount];

                Vector3 pivot = preset.Pivot == ArtReviewPivot.WorldOrigin
                    ? Vector3.zero
                    : arenaCenter;
                Vector3 lookTarget = preset.AimAtTeamSpawnMidpoint
                    ? teamSpawnMidpoint
                    : pivot + preset.LookAtOffset;

                Assert.AreEqual(preset.Slug, shot.Name, "播放器机位顺序必须与共享表一致");
                Assert.AreEqual(preset.ShowHud, shot.HudVisible, preset.Slug + ".ShowHud");
                AssertVector(pivot + preset.Offset, shot.Position, preset.Slug + ".Position");
                AssertVector(lookTarget, shot.LookTarget, preset.Slug + ".LookTarget");
                Assert.AreEqual(preset.Fov, shot.Fov, Tolerance, preset.Slug + ".Fov");
                expectedCount++;
            }

            Assert.AreEqual(expectedCount, built.Length, "播放器多出了共享表之外的经典机位");
        }

        static void AssertVector(Vector3 expected, Vector3 actual, string label)
        {
            Assert.AreEqual(expected.x, actual.x, Tolerance, label + ".x");
            Assert.AreEqual(expected.y, actual.y, Tolerance, label + ".y");
            Assert.AreEqual(expected.z, actual.z, Tolerance, label + ".z");
        }
    }
}
