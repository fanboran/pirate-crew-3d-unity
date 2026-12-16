using System.Collections;
using System.Linq;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed class OpeningSpawnSupportTests
    {
        [UnityTest]
        public IEnumerator SevenFormalMapsKeepTheEntireFreeBattleRosterSupportedWithoutInputs()
        {
            HeadlessFrustumNoise.Suppress();
            ArtReviewCaptureOverride.LevelNumber = 0;
            RoguelikeRunApi.Reset();
            foreach (int level in new[] { 1, 5, 6, 7, 8, 9, 11 })
            {
                Assert.IsTrue(PendingLevel.SetPending(level), $"待战关卡 {level}");
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                var battle = Object.FindObjectOfType<BattleController>();
                Assert.NotNull(battle, $"关卡 {level} 缺 BattleController");
                Assert.AreEqual(level, battle.LevelNumber);
                battle.GetTeam(0).AiControlled = false;
                battle.GetTeam(1).AiControlled = false;

                var entireRoster = battle.AllCrews.ToArray();
                Assert.AreEqual(battle.Plan.Entries.Count, entireRoster.Length, $"关卡 {level} 实际生成整队");
                Assert.Greater(entireRoster.Length, 0);
                var supported = new bool[entireRoster.Length];
                // 1.4 秒，覆盖旧录像在开局未输入时失足的窗口。
                for (int tick = 0; tick < 35; tick++)
                {
                    yield return new WaitForFixedUpdate();
                    for (int i = 0; i < entireRoster.Length; i++)
                    {
                        var unit = entireRoster[i];
                        Assert.IsTrue(unit != null && unit.Alive && !unit.Drowned,
                            $"关卡 {level} 无输入第 {tick + 1} 个物理步有棋子落水或失效，序号 {i}");
                        supported[i] |= unit.IsGrounded;
                    }
                }
                Assert.IsTrue(supported.All(value => value), $"关卡 {level} 无输入开局仍有棋子从未站稳");
                Debug.Log($"[OpeningSpawn] level={level} stable 35 ticks: "
                    + $"{entireRoster.Count(u => u.TeamIndex == 0)}+{entireRoster.Count(u => u.TeamIndex == 1)}");
            }
        }

        [TearDown]
        public void ClearPending()
        {
            PendingLevel.ClearPending();
        }
    }
}
