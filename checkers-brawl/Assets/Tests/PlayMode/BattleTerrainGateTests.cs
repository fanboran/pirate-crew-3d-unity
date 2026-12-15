using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data.Levels;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 项目级全关运行时地形门禁：遍历 <see cref="LevelAssetLibrary.Levels"/> 覆盖全部已登记关卡，
    /// 不按关卡号写死用例。验证每关运行时生成 Terrain 层碰撞代理、每个出生点命中可站面且高于水面、
    /// 单位实例化数量与出战计划一致。新增关卡只要登记进关卡库与套件清单就自动纳入本门禁。
    /// </summary>
    public class BattleTerrainGateTests
    {
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            HeadlessFrustumNoise.Suppress();
            PendingLevel.ClearPending();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PendingLevel.ClearPending();
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllLevels_HaveTerrainColliders_AndSupportedSpawns()
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            Assert.Greater(levels.Count, 0, "关卡库至少应登记一张关卡");

            var seen = new HashSet<int>();
            for (int i = 0; i < levels.Count; i++)
            {
                LevelAssetPayload level = levels[i];
                int levelNumber = level.levelNumber;
                string tag = "关卡 " + levelNumber + "（" + level.displayName + "）";
                Assert.IsTrue(seen.Add(levelNumber), tag + " 在关卡库中重复登记");
                Assert.IsTrue(PendingLevel.SetPending(levelNumber), tag + " 应能设为待战关卡");

                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                yield return null;
                yield return null;
                yield return null;

                BattleController controller = Object.FindObjectOfType<BattleController>();
                Assert.IsNotNull(controller, tag + " Battle 场景加载后应有 BattleController");
                Assert.AreEqual(levelNumber, controller.LevelNumber, tag + " 应加载待战关卡");

                MeshCollider[] colliders = Object.FindObjectsOfType<MeshCollider>();
                int terrainColliderCount = 0;
                float topY = controller.WaterWorldY;
                for (int c = 0; c < colliders.Length; c++)
                {
                    MeshCollider collider = colliders[c];
                    if (collider == null || collider.gameObject.layer != BattleLayers.Terrain)
                        continue;
                    terrainColliderCount++;
                    topY = Mathf.Max(topY, collider.bounds.max.y);
                }
                Assert.Greater(terrainColliderCount, 0,
                    tag + " 未生成 Terrain 层碰撞代理（检查内容 prefab 的 TerrainSurfaceMarker 声明与套件装配）");

                BattlePlan plan = controller.Plan;
                Assert.IsNotNull(plan, tag + " 应生成出战计划");
                Assert.Greater(plan.Entries.Count, 0, tag + " 出战计划不应为空");
                Assert.AreEqual(plan.Entries.Count, controller.AllCrews.Count,
                    tag + " 实例化单位数应等于出战计划条目数");

                float fromY = topY + 5f;
                float maxDistance = fromY + 200f;
                for (int e = 0; e < plan.Entries.Count; e++)
                {
                    SpawnPlanEntry entry = plan.Entries[e];
                    Vector3 origin = new Vector3(entry.WorldPosition.x, fromY, entry.WorldPosition.z);
                    Assert.IsTrue(
                        Physics.Raycast(origin, Vector3.down, out RaycastHit hit, maxDistance,
                            BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore),
                        tag + " 出生点 #" + e + "（" + entry.TypeName + " "
                        + entry.WorldPosition.x + "," + entry.WorldPosition.z
                        + "）向下打不到 Terrain 碰撞代理");
                    Assert.Greater(hit.point.y, controller.WaterWorldY,
                        tag + " 出生点 #" + e + "（" + entry.TypeName + "）落地高度 "
                        + hit.point.y + " 低于水位 " + controller.WaterWorldY);
                }

                for (int c = 0; c < controller.AllCrews.Count; c++)
                {
                    CrewBase crew = controller.AllCrews[c];
                    Assert.IsNotNull(crew, tag + " 单位 #" + c + " 为空");
                    Assert.Greater(crew.transform.position.y, controller.WaterWorldY,
                        tag + " 单位 #" + c + " 出生后在水下");
                }
            }
        }
    }
}
