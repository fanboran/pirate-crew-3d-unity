using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Data;
using CheckersBrawl.SceneArt;
using UnityEngine;
using UnityEngine.TestTools;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// 关卡数据资产的**内容门禁**（无头可跑）：资产文本 ↔ golden JSON 的等价、
    /// 全部资产过校验器、以及关卡内容零漂移的冻结期望值。
    ///
    /// 【三层证据】
    ///   ① 载体一致性：`Assets/Data/**/*.asset` 的正文 == golden JSON 经同一写出器渲染的正文
    ///      （逐字节；行尾归一化）。它保证"资产是唯一真源"这句话可机器复核，而不是口号。
    ///   ② 数据自洽/玩法硬约束：<see cref="LevelAssetRules"/>（与编辑器校验器同一份实现）。
    ///   ③ **语义零漂移**：下面这张冻结期望值表独立于资产与 golden JSON——
    ///      即使资产与 golden JSON 被同源漂移，这里也会红。
    ///      改关卡内容属于设计裁决，必须同时更新这张表和 golden JSON。
    /// </summary>
    public class LevelAssetTests
    {
        // ------------------------------------------------------------------
        // ① 载体一致性
        // ------------------------------------------------------------------

        [Test]
        public void GoldenJson_ExistsForEveryAsset()
        {
            string[] names = LevelAssetNames();
            string dataRoot = DataRootPath();
            for (int i = 0; i < names.Length; i++)
            {
                string path = LevelGolden(dataRoot, names[i]);
                Assert.That(File.Exists(path), Is.True, "缺 golden JSON：" + path);
            }
        }

        [Test]
        public void Assets_MatchGoldenJson_ByteForByte()
        {
            string[] names = LevelAssetNames();
            string dataRoot = DataRootPath();
            int checkedFiles = 0;

            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                LevelAssetPayload payload = ReadLevelPayload(dataRoot, name);
                string expected = LevelAssetYaml.WriteLevel(payload, name, LevelScriptGuid());
                AssertSameText(dataRoot + "/Levels/" + name + ".asset", expected);
                checkedFiles++;
            }

            Assert.That(checkedFiles, Is.EqualTo(names.Length));
        }

        /// <summary>
        /// golden JSON 的确定性：载荷 → 文本 → 载荷 → 文本必须逐字节一致
        /// （写出与回读无损）。
        /// </summary>
        [Test]
        public void GoldenJson_RoundTripIsStable()
        {
            string[] names = LevelAssetNames();
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                string first = LevelAssetJson.Write(ReadLevelPayload(DataRootPath(), name));
                LevelAssetPayload again = LevelAssetJson.ReadLevel(first);
                Assert.That(again, Is.Not.Null, name + " 回读失败");
                Assert.That(LevelAssetJson.Write(again), Is.EqualTo(first),
                    name + " golden JSON 往返不稳定");
            }
        }

        // ------------------------------------------------------------------
        // ①' schema 校验：代差资产按坏数据拒绝（LevelAssetJson 读侧）
        // ------------------------------------------------------------------

        [Test]
        public void GoldenJson_SchemaMismatch_RejectedAsBadData()
        {
#if UNITY_EDITOR
            // 读入口留痕一条 Error（LogAssert 按序消费），返回 null 走既有坏数据路径。
            // 无头域整体让位：schema 拒绝走 Log.Error 直通 Debug.LogError，ECall 脱离 Unity 运行时
            // 必抛 SecurityException（harness 边界），EditMode 为权威判定环境。
            LogAssert.Expect(LogType.Error, new Regex("\\[LevelAssetJson\\].*schema"));

            Assert.That(LevelAssetJson.ReadLevel("{\"schema\": 999, \"kind\": \"level\"}"), Is.Null,
                "schema 高于当前版本的关卡资产必须拒绝，不能拿旧语义当新语义错读");
#else
            Assert.Ignore("schema 拒绝留痕走 Debug.LogError，无头域 ECall 必抛，EditMode 为权威判定");
#endif
        }

        [Test]
        public void GoldenJson_SchemaCurrent_MinimalPayloadAccepted()
        {
            // 对照组：schema 等于当前版本的最小载荷能通过校验——证明上面的拒绝只来自 schema
            // （版本号引用 LevelAssetSchema.Version，版本递增时本用例不红）
            string schema = LevelAssetSchema.Version.ToString();

            Assert.That(LevelAssetJson.ReadLevel("{\"schema\": " + schema + ", \"kind\": \"level\"}"),
                Is.Not.Null, "当前 schema 的最小载荷应通过读侧校验");
        }

        // ------------------------------------------------------------------
        // ② 加载路径与内容门禁
        // ------------------------------------------------------------------

        /// <summary>
        /// 关卡数据的加载通道：**编辑器/播放器走 Unity 资产清单，无头验证台走 golden JSON**。
        ///
        /// 这两条通道由 <c>LevelAssetLibrary</c> 自己选（<c>Resources.Load</c> 是原生 ECall，
        /// 脱离 Unity 运行时必抛 <c>SecurityException</c>），所以期望值随环境而变，用
        /// <c>UNITY_EDITOR</c> 区分——EditMode 测试定义它，无头验证台不定义。
        /// 断言强度不变：两条通道都必须给出**非空**的关卡集合（空库 = 数据没装上，判红）。
        /// </summary>
        [Test]
        public void Library_LoadedFrom_MatchesEnvironment_WithCatalogCounts()
        {
            // 先触达数据（惰性加载在首次取用时发生），再断言来源——LoadedFrom 在加载前恒为 None。
            int levels = LevelAssetLibrary.Levels.Count;

#if UNITY_EDITOR
            Assert.That(LevelAssetLibrary.LoadedFrom, Is.EqualTo(LevelAssetLibrary.Source.UnityAssets),
                "编辑器/播放器读的应是 Unity 资产清单：" + LevelAssetLibrary.Diagnostic);
#else
            Assert.That(LevelAssetLibrary.LoadedFrom, Is.EqualTo(LevelAssetLibrary.Source.GoldenJson),
                "无头验证台读的应是 golden JSON：" + LevelAssetLibrary.Diagnostic);
#endif
            Assert.That(levels, Is.GreaterThan(0), "关卡库为空——门禁拒绝空跑");
        }

        /// <summary>
        /// golden JSON 兜底通道**单独**钉一遍，两条环境都跑：强制跳过 Unity 资产清单后，
        /// 数据必须仍能凑齐同一批关卡，且每关的**实质内容**（关卡号 / 名称 / 尺幅 / 水位 /
        /// 单位布阵 / 军火 / 高度场摘要 / 烘焙件）与资产清单通道逐字一致——只比 assetName
        /// 会放过"名字对、内容漂了"的兜底通道。
        /// 没有这条，兜底通道就只在无头环境被间接覆盖，Unity 侧坏了没人知道。
        /// </summary>
        [Test]
        public void Library_ForcedGoldenJson_YieldsSameContentAsCatalog()
        {
            var catalogSignatures = new Dictionary<int, string>();
            for (int i = 0; i < LevelAssetLibrary.Levels.Count; i++)
            {
                LevelAssetPayload payload = LevelAssetLibrary.Levels[i];
                catalogSignatures.Add(payload.levelNumber, LevelSignature(payload));
            }
            Assert.That(catalogSignatures, Is.Not.Empty, "资产清单通道读到的关卡集合为空——门禁拒绝空跑");

            LevelAssetLibrary.ForceGoldenJsonOnly(true);
            try
            {
                // 先读一次关卡列表触发懒加载，来源才有意义（刚重置、未加载时来源是 None）。
                var goldenSignatures = new Dictionary<int, string>();
                for (int i = 0; i < LevelAssetLibrary.Levels.Count; i++)
                {
                    LevelAssetPayload payload = LevelAssetLibrary.Levels[i];
                    goldenSignatures.Add(payload.levelNumber, LevelSignature(payload));
                }
                Assert.That(LevelAssetLibrary.LoadedFrom, Is.EqualTo(LevelAssetLibrary.Source.GoldenJson),
                    "强制 golden 通道后来源应变成 golden JSON：" + LevelAssetLibrary.Diagnostic);
                Assert.That(goldenSignatures.Keys, Is.EquivalentTo(catalogSignatures.Keys),
                    "golden JSON 的关卡号集合应与资产清单一致");

                foreach (var pair in catalogSignatures)
                {
                    Assert.That(goldenSignatures.TryGetValue(pair.Key, out string golden), Is.True,
                        "golden JSON 缺关卡 " + pair.Key);
                    Assert.That(golden, Is.EqualTo(pair.Value),
                        "关卡 " + pair.Key + " 的 golden 通道内容与资产清单不一致：\n"
                        + "golden " + golden + "\n资产   " + pair.Value);
                }
            }
            finally
            {
                LevelAssetLibrary.ForceGoldenJsonOnly(false);
            }
        }

        [Test]
        public void Catalog_IsOrderedByLevelNumber()
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            Assert.That(levels.Count, Is.GreaterThan(0), "关卡库为空——门禁拒绝空跑");
            for (int i = 1; i < levels.Count; i++)
                Assert.That(levels[i].levelNumber, Is.GreaterThan(levels[i - 1].levelNumber));
        }

        [Test]
        public void AllLevels_PassContentGate()
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            Assert.That(levels.Count, Is.GreaterThan(0), "关卡库为空——门禁拒绝空跑");
            for (int i = 0; i < levels.Count; i++)
            {
                LevelAssetPayload payload = levels[i];
                AssertProblems(payload.assetName, payload.assetName, LevelAssetRules.Problems(payload));
            }
        }

        // ------------------------------------------------------------------
        // ③ 语义零漂移：冻结期望值
        // ------------------------------------------------------------------

        /// <summary>
        /// 关卡（现存样板关）骨架：关卡号|资产名|显示名|尺幅（米）|waterWorldY
        /// ‖编成（符号/队/世界 x/世界 z/luck）‖军火‖地图岛形（岛数/顶高总和/加权摘要）‖烘焙件。
        /// 数值出处：各关设计文档 docs/设计/关卡/NN-*.md。
        /// 现役关卡的关卡号按升序排列；**库里每一关都必须在表内**——新增关卡不登记签名即判红，
        /// 否则"冻结快照"会随新关加入而悄悄失去覆盖。
        ///
        /// 地图岛形摘要按岛数与顶面和表达，岛形数据有任何改动都会体现为摘要变化。
        /// </summary>
        static readonly string[] FrozenLevelSignatures =
        {
            // L1 云端漫步：7 座云台（海水切片场景），红队 4 人 South、蓝队 3 人 North；
            // terrain/units 由 rebuild_cloudsea_terrain.py 生成。
            "1|cloud_walk|云端漫步|40x30|-0.4||units=redCrew/0/23/23.5/5;redCrew/0/25/23.5/5;redCrew/0/23/26.5/5;redCrewCaptain/0/25/26.5/5;cabinBoy/1/15.5/6.5/1;cabinBoy/1/18.5/6.5/1;cabinBoyCaptain/1/17/3/1|air=Dynamite:10|terrain=7/35.5|pieces=1/CloudField",
            "5|sunfall|熔日天炉|64x64|-0.4||units=redCrew/0/40.556/18.565/5;redCrew/0/45.916/32.905/5;redCrew/0/52.732/27.262/5;redCrewCaptain/0/38.725/11.572/5;soldier/1/25.049/29.971/5;oldCrew/1/12.625/35.281/5;cabinBoy/1/22.716/51.735/5;soldierCaptain/1/25.933/39.693/5|air=Dynamite:10|terrain=51/202.51|pieces=1/Sunfall",
            "6|polar_orrery|极夜星仪|92x74|-0.4||units=redCrew/0/34.9/42.7/5;redCrew/0/67.1/45.5/5;redCrew/0/54.55/24.3/5;redCrewCaptain/0/25.15/46.5/5;cabinBoy/1/26.4/34.7/5;cabinBoy/1/57.8/50/5;cabinBoy/1/33/27.3/5;cabinBoyCaptain/1/64.55/26/5|air=Dynamite:10|terrain=22/115.7|pieces=1/PolarOrrery",
            "7|switchyard|零号交换机|64x64|-0.4||units=redCrewCaptain/0/24.858/12.413/5;cabinBoyCaptain/1/12.413/24.858/5;redCrew/0/52.718/22.454/5;cabinBoy/1/22.454/52.718/5;redCrew/0/39.142/51.587/5;cabinBoy/1/51.587/39.142/5;redCrew/0/11.282/41.546/5;cabinBoy/1/41.546/11.282/5|air=Dynamite:10|terrain=28/45.25|pieces=1/Switchyard",
            "8|ink_pass|千嶂飞练|80x80|-0.4||units=redCrewCaptain/0/54.142/18.787/5;cabinBoyCaptain/1/40.707/30.808/5;redCrew/0/36.464/20.908/5;cabinBoy/1/23.029/34.343/5;redCrew/0/24.797/55.91/5;cabinBoy/1/32.222/39.293/5;redCrew/0/65.456/35.757/5;cabinBoy/1/35.757/58.385/5|air=Dynamite:10|terrain=27/120.5|pieces=1/InkPass",
            "9|flywheel|飞轮总装厂|68x68|-0.4||units=redCrewCaptain/0/28.3/22.9/5;cabinBoyCaptain/1/37.8/46.9/5;redCrew/0/43.9/14.1/5;cabinBoy/1/11/42.4/5;redCrew/0/50.9/17.85/5;cabinBoy/1/29.7/52.7/5;redCrew/0/48/34.05/5;cabinBoy/1/50.4/44.5/5|air=Dynamite:10|terrain=24/84|pieces=1/Flywheel",
            "11|sand_rift|鸣沙悬日|88x88|-0.4||units=redCrewCaptain/0/58.849/24.908/5;cabinBoyCaptain/1/36.929/48.243/5;redCrew/0/10.059/55.314/5;cabinBoy/1/45.414/21.373/5;redCrew/0/45.414/53.899/5;cabinBoy/1/64.506/36.222/5;redCrew/0/68.042/45.414/5;cabinBoy/1/35.515/68.042/5|air=Dynamite:10|terrain=15/52.5|pieces=1/SandRift",
        };

        /// <summary>
        /// 冻结表逐行对账：每一行都必须能在库里找到**同号**关卡，且签名逐字一致；
        /// 反向要求库里每一关都在表内（覆盖完整，新增关卡必须登记冻结签名）。
        /// </summary>
        [Test]
        public void Levels_MatchFrozenLegacySignature()
        {
            Assert.That(FrozenLevelSignatures.Length, Is.GreaterThan(0), "冻结表为空");

            var frozenNumbers = new HashSet<int>();
            for (int i = 0; i < FrozenLevelSignatures.Length; i++)
            {
                string row = FrozenLevelSignatures[i];
                int bar = row.IndexOf('|');
                Assert.That(bar, Is.GreaterThan(0), "冻结表第 " + i + " 行缺关卡号前缀");
                Assert.That(int.TryParse(row.Substring(0, bar), out int frozenNumber), Is.True,
                    "冻结表第 " + i + " 行的关卡号不是整数");
                frozenNumbers.Add(frozenNumber);
            }

            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            var uncovered = new List<int>();
            for (int i = 0; i < levels.Count; i++)
            {
                if (!frozenNumbers.Contains(levels[i].levelNumber))
                    uncovered.Add(levels[i].levelNumber);
            }
            Assert.That(uncovered, Is.Empty,
                "现役关卡未登记冻结签名（新增关卡必须补表）：关卡 " + string.Join("、", uncovered));

            for (int i = 0; i < FrozenLevelSignatures.Length; i++)
            {
                string expected = FrozenLevelSignatures[i];
                int bar = expected.IndexOf('|');
                Assert.That(bar, Is.GreaterThan(0), "冻结表第 " + i + " 行缺关卡号前缀");
                Assert.That(int.TryParse(expected.Substring(0, bar), out int levelNumber), Is.True,
                    "冻结表第 " + i + " 行的关卡号不是整数");
                Assert.That(LevelAssetLibrary.TryGetLevel(levelNumber, out LevelAssetPayload payload), Is.True,
                    "冻结表里的关卡 " + levelNumber + " 在关卡库里不存在");

                string actual = LevelSignature(payload);
                Assert.That(actual, Is.EqualTo(expected),
                    levelNumber + " 的骨架与冻结快照不一致（语义漂移）：\n实际 " + actual + "\n期望 " + expected);
            }
        }

        // ------------------------------------------------------------------
        // 关卡来源解析
        // ------------------------------------------------------------------

        /// <summary>
        /// 解析优先级：① 出图覆盖 → ② 待战关卡 → ③ 兜底关 1。
        /// 第 ② 级的待战槽行为在 <c>ShowcaseLevelSelectionTests</c>。
        /// </summary>
        [Test]
        public void LevelSourceResolver_PriorityIsUnchanged()
        {
            // ① -artReviewLevel 覆盖命中关卡资产。
            LevelSource overridden = LevelSourceResolver.Resolve(1, 0);
            Assert.That(overridden, Is.Not.Null);
            Assert.That(overridden.LevelNumber, Is.EqualTo(1));
            Assert.That(overridden.Notice, Is.Null, "覆盖命中时不该有回落告警");

            // ② 无覆盖 + 待战关卡 → 走该关。
            LevelSource pending = LevelSourceResolver.Resolve(0, 1);
            Assert.That(pending, Is.Not.Null);
            Assert.That(pending.LevelNumber, Is.EqualTo(1));
            Assert.That(pending.Notice, Is.Null);

            // ②' 覆盖给坏关号时仍占住通道：不改走待战关卡，落兜底并留告警。
            LevelSource badOverride = LevelSourceResolver.Resolve(int.MaxValue, 1);
            Assert.That(badOverride.LevelNumber, Is.EqualTo(LevelSourceResolver.FallbackLevelNumber));
            Assert.That(badOverride.Notice, Is.Not.Null, "坏覆盖号必须留回落告警");

            // ③ 无覆盖 + 无待战 → 兜底关卡 1（并提示）。
            LevelSource fallback = LevelSourceResolver.Resolve(0, 0);
            Assert.That(fallback.LevelNumber, Is.EqualTo(LevelSourceResolver.FallbackLevelNumber));
            Assert.That(fallback.Notice, Is.Not.Null, "兜底必须留下提示（原来的 LogWarning 语义）");
        }

        [Test]
        public void LevelSourceResolver_PlanAndWaterComeFromSource()
        {
            LevelSource level = LevelSourceResolver.Resolve(1, 0);
            Assert.That(level.Plan, Is.Not.Null);
            Assert.That(level.Plan.WidthCells, Is.EqualTo(ShowcaseLevels.WidthCells));
            Assert.That(level.Plan.DepthCells, Is.EqualTo(ShowcaseLevels.DepthCells));
            Assert.That(level.WaterWorldY, Is.EqualTo(LevelGeometry.WaterSurfaceY));
        }

        // ------------------------------------------------------------------
        // 签名与辅助
        // ------------------------------------------------------------------

        /// <summary>
        /// 关卡资产名（从 <see cref="LevelAssetLibrary.Levels"/> 派生：新增一关不必改本文件）。
        /// 空库当场判红——名单派生自空数据源时，遍历用例会一次都不跑而变成空跑绿灯。
        /// </summary>
        static string[] LevelAssetNames()
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            Assert.That(levels.Count, Is.GreaterThan(0), "关卡库为空——门禁拒绝空跑");
            var names = new string[levels.Count];
            for (int i = 0; i < levels.Count; i++)
                names[i] = levels[i].assetName;
            return names;
        }

        static string LevelSignature(LevelAssetPayload p)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(p.levelNumber).Append('|').Append(p.assetName).Append('|').Append(p.displayName)
              .Append('|').Append(Number(p.sizeX)).Append('x').Append(Number(p.sizeZ)).Append('|')
              .Append(Number(p.waterWorldY)).Append("||units=");

            for (int i = 0; i < p.units.Count; i++)
            {
                LevelUnit u = p.units[i];
                if (i > 0)
                    sb.Append(';');
                sb.Append(u.typeName).Append('/').Append(u.teamIndex).Append('/')
                  .Append(Number(u.x)).Append('/').Append(Number(u.z)).Append('/').Append(u.luck);
            }

            // 地形数据摘要：岛数量与逐岛顶高，供冻结快照对账（不再依赖已删除的栅格化高度场）。
            int islandCount = p.terrain.islands != null ? p.terrain.islands.Count : 0;
            float topSum = 0f;
            for (int i = 0; i < islandCount; i++)
                topSum += p.terrain.islands[i].topY;

            sb.Append("|air=").Append(Stacks(p.airdropPool))
              .Append("|terrain=").Append(islandCount).Append('/').Append(Number(topSum))
              .Append("|pieces=");

            for (int i = 0; i < p.bakedPieces.Count; i++)
            {
                if (i > 0)
                    sb.Append(';');
                sb.Append(p.bakedPieces[i].pieceId).Append('/').Append(p.bakedPieces[i].instanceName);
            }
            return sb.ToString();
        }

        static string Stacks(List<WeaponStack> stacks)
        {
            if (stacks == null)
                return string.Empty;
            var parts = new List<string>(stacks.Count);
            for (int i = 0; i < stacks.Count; i++)
                parts.Add(((WeaponId)stacks[i].id) + ":" + stacks[i].count);
            return string.Join("|", parts);
        }

        static string Number(float value) => LevelAssetJson.Number(value);

        static void AssertProblems(string label, string what, List<string> problems)
        {
            var fatal = new List<string>();
            for (int i = 0; i < problems.Count; i++)
            {
                // 【告警】是【提案/待定】的尺度口径，只报数不判死（判死后每次调平衡都要改测试）。
                if (!problems[i].StartsWith("【告警】", System.StringComparison.Ordinal))
                    fatal.Add(problems[i]);
            }
            Assert.That(fatal, Is.Empty, what + " 未通过内容门禁：" + string.Join(" ; ", fatal));
        }

        static void AssertSameText(string path, string expected)
        {
            Assert.That(File.Exists(path), Is.True, "缺资产文件：" + path);
            string actual = File.ReadAllText(path).Replace("\r\n", "\n");
            Assert.That(actual, Is.EqualTo(expected.Replace("\r\n", "\n")),
                path + " 的正文与 golden JSON 的确定性渲染不一致（有人在 Inspector 里手改过资产？）");
        }

        static string DataRootPath()
        {
            string root = LevelAssetLibrary.DataRootPath;
            Assert.That(root, Is.Not.Null, "找不到 Assets/Data（无头测试需要 golden JSON 才能断言）");
            return root.Replace('\\', '/');
        }

        static string LevelGolden(string dataRoot, string name) => dataRoot + "/Levels/_golden/" + name + ".json";

        static LevelAssetPayload ReadLevelPayload(string dataRoot, string name)
        {
            LevelAssetPayload payload = LevelAssetJson.ReadLevel(File.ReadAllText(LevelGolden(dataRoot, name)));
            Assert.That(payload, Is.Not.Null, name + " golden JSON 解析失败");
            return payload;
        }

        static string LevelScriptGuid() =>
            LevelAssetYaml.GuidFor("Assets/Scripts/CheckersBrawl/Data/Levels/LevelDefinition.cs");

        static bool PointInIsland(float x, float z, TerrainIsland island)
        {
            if (island.outline == null || !PointInPolygon(x, z, island.outline))
                return false;
            if (island.holes != null && island.holes.Count >= 6 && PointInPolygon(x, z, island.holes))
                return false;
            return true;
        }

        static bool PointInPolygon(float x, float z, List<float> ring)
        {
            bool inside = false;
            int count = ring.Count / 2;
            int j = count - 1;
            for (int i = 0; i < count; i++)
            {
                float xi = ring[i * 2], zi = ring[i * 2 + 1];
                float xj = ring[j * 2], zj = ring[j * 2 + 1];
                if ((zi > z) != (zj > z) && x < (xj - xi) * (z - zi) / (zj - zi) + xi)
                    inside = !inside;
                j = i;
            }
            return inside;
        }

        // ------------------------------------------------------------------
        // ④ 逐格高度（v4 类体素）：读写往返 / 缺席语义 / 校验器
        // ------------------------------------------------------------------

        /// <summary>带逐格高度的合法关卡载荷（岛 0..8 × 0..6，网格 col 0..4 / row 0..3 全覆盖）。</summary>
        static LevelAssetPayload HeightFixturePayload()
        {
            return new LevelAssetPayload
            {
                levelNumber = 99,
                assetName = "height_fixture",
                displayName = "逐格高度fixture",
                sizeX = 8f,
                sizeZ = 6f,
                waterWorldY = LevelGeometry.WaterSurfaceY,
                terrain = new TerrainShape
                {
                    blockWorldHeight = 0.5f,
                    islands = new List<TerrainIsland>
                    {
                        new TerrainIsland
                        {
                            topY = 14f,
                            outline = new List<float> { 0f, 0f, 8f, 0f, 8f, 6f, 0f, 6f },
                            heightCol0 = 0,
                            heightRow0 = 0,
                            heightCols = 4,
                            heightRows = 3,
                            heights = new List<float>
                            {
                                13.5f, 14f, 14.5f, 14f,
                                14f, 14.5f, 14f, 13.5f,
                                14.5f, 14f, 13.5f, 14f,
                            },
                        },
                    },
                },
            };
        }

        [Test]
        public void HeightsJson_RoundTripIsStable_AndFieldsSurvive()
        {
            // schema v4：带逐格高度的载荷 Write → Read → Write 逐字节一致（重复烘焙不产生 diff），
            // 且字段（网格四角 + 行主序数组）完整往返。
            string first = LevelAssetJson.Write(HeightFixturePayload());
            Assert.That(first, Does.Contain("\"schema\": " + LevelAssetSchema.Version),
                "写侧必须是当前 schema 版本");
            Assert.That(first, Does.Contain("\"heights\""), "逐格高度字段应写进 golden JSON");

            LevelAssetPayload again = LevelAssetJson.ReadLevel(first);
            Assert.That(again, Is.Not.Null, "当前 schema 的载荷回读失败");

            TerrainIsland island = again.terrain.islands[0];
            Assert.That(island.HasHeights, Is.True);
            Assert.That(island.heightCol0, Is.EqualTo(0));
            Assert.That(island.heightRow0, Is.EqualTo(0));
            Assert.That(island.heightCols, Is.EqualTo(4));
            Assert.That(island.heightRows, Is.EqualTo(3));
            CollectionAssert.AreEqual(HeightFixturePayload().terrain.islands[0].heights, island.heights,
                "逐格高度数组（行主序）必须逐值往返");
            Assert.That(LevelAssetJson.Write(again), Is.EqualTo(first), "第二次写出必须逐字节一致");

            // 资产 YAML 渲染同样携带逐格高度（「资产 == golden JSON」门禁的载体侧）。
            string yaml = LevelAssetYaml.WriteLevel(again, "height_fixture", LevelScriptGuid());
            Assert.That(yaml, Does.Contain("heightCol0: 0"), "YAML 侧缺逐格高度字段");
            Assert.That(yaml, Does.Contain("heights:"));
        }

        [Test]
        public void HeightsJson_AbsentKeepsFlatTop_AndWrittenWithoutField()
        {
            // 缺席语义：不带（或带空）逐格高度的载荷读回仍无高度（HasHeights = false），
            // 写出的 JSON 不含 "heights" 键——现役关卡的 golden 除 schema 行外零改动靠这条。
            var payload = HeightFixturePayload();
            TerrainIsland absent = payload.terrain.islands[0];
            absent.heights = new List<float>();   // 空数组 = 缺席
            payload.terrain.islands[0] = absent;

            string json = LevelAssetJson.Write(payload);
            Assert.That(json, Does.Not.Contains("\"heights\""), "缺席岛不得写 heights 键");

            LevelAssetPayload again = LevelAssetJson.ReadLevel(json);
            Assert.That(again.terrain.islands[0].HasHeights, Is.False, "空数组读回应保持缺席");
        }

        [Test]
        public void HeightsRules_PassOnWellFormedGrid()
        {
            var payload = HeightFixturePayload();
            payload.units.Add(new LevelUnit("redCrew", 0, 2f, 2f, 5,
                new List<WeaponStack>()));   // 校验器要求有单位（站格 (2,2) 在岛内）
            payload.units.Add(new LevelUnit("cabinBoy", 1, 4f, 4f, 1, new List<WeaponStack>()));

            var problems = LevelAssetRules.Problems(payload);
            Assert.That(problems.FindAll(p => p.Contains("逐格高度")), Is.Empty,
                "合法逐格高度不应报问题：" + string.Join(" ; ", problems));
        }

        [Test]
        public void HeightsRules_FlagLengthMismatch_CoverageGap_AndDataHole()
        {
            // 长度与包围盒不符：结构层（IsWellFormed）直接判不自洽，整张载荷按坏数据拒绝。
            var badLength = HeightFixturePayload();
            TerrainIsland tooFew = badLength.terrain.islands[0];
            tooFew.heightCols = 5;   // 5×3 ≠ 12
            badLength.terrain.islands[0] = tooFew;
            Assert.That(badLength.terrain.IsWellFormed, Is.False, "长度不符 = 结构不自洽");
            Assert.That(LevelAssetRules.Problems(badLength),
                Has.Some.Contains("岛形地形不自洽"), "长度不符必须报红");

            // 网格未盖住轮廓包围盒（结构自洽但覆盖有缺口）。
            var badCover = HeightFixturePayload();
            TerrainIsland shifted = badCover.terrain.islands[0];
            shifted.heightCol0 = 1;   // 盖世界 2..10，缺轮廓 0..2 一段
            badCover.terrain.islands[0] = shifted;
            Assert.That(badCover.terrain.IsWellFormed, Is.True, "前置：覆盖缺口不破坏结构自洽");
            Assert.That(LevelAssetRules.Problems(badCover),
                Has.Some.Contains("未盖住轮廓包围盒"), "覆盖缺口必须报红");

            // 岛内数据洞（格中心在轮廓内但高度 0）。
            var badHole = HeightFixturePayload();
            badHole.terrain.islands[0].heights[1 + 1 * 4] = 0f;   // 格 (1,1) 中心 (3,3) 在岛内
            Assert.That(LevelAssetRules.Problems(badHole),
                Has.Some.Contains("数据洞"), "岛内 0 高度格必须报红");

            // 值越上限。
            var badValue = HeightFixturePayload();
            badValue.terrain.islands[0].heights[0] = 99f;
            Assert.That(LevelAssetRules.Problems(badValue),
                Has.Some.Contains("超出"), "超上限值必须报红");
        }

        // ------------------------------------------------------------------
        // ⑤ 内洞（扁平单环，D4）：Unity 不序列化嵌套 List，环结构只能放一层
        // ------------------------------------------------------------------

        [Test]
        public void HolesJson_FlatRing_RoundTrips_AndExcludesInside()
        {
            // 环岛：外环 0..8 × 0..6，洞 2..6 × 2..4（扁平单环）。
            var payload = HeightFixturePayload();
            TerrainIsland island = payload.terrain.islands[0];
            island.heights = null;   // 本用例只看轮廓 + 洞
            island.holes = new List<float> { 2f, 2f, 6f, 2f, 6f, 4f, 2f, 4f };
            payload.terrain.islands[0] = island;

            string json = LevelAssetJson.Write(payload);
            Assert.That(json, Does.Contain("\"holes\": [2, 2, 6, 2, 6, 4, 2, 4]"),
                "内洞必须是单层扁平数组（与 outline 同一写法；嵌套环列表 Unity 不序列化）");

            LevelAssetPayload again = LevelAssetJson.ReadLevel(json);
            Assert.That(again, Is.Not.Null, "带洞载荷回读失败");
            CollectionAssert.AreEqual(island.holes, again.terrain.islands[0].holes, "内洞环必须逐值往返");
            Assert.That(again.terrain.IsWellFormed, Is.True);

            // 洞内无地面、环带内实心（even-odd 判定吃扁平环）。
            Assert.That(PointInIsland(4f, 3f, again.terrain.islands[0]),
                Is.False, "洞内点不算岛内");
            Assert.That(PointInIsland(1f, 1f, again.terrain.islands[0]),
                Is.True, "环带点仍是岛内");

            // 资产 YAML 同样携带扁平洞（「资产 == golden JSON」门禁的载体侧）。
            string yaml = LevelAssetYaml.WriteLevel(again, "height_fixture", LevelScriptGuid());
            Assert.That(yaml, Does.Contain("holes:"), "YAML 侧缺内洞字段");
        }

        [Test]
        public void HolesJson_AbsentWritesNoKey_EmptyMeansNoHole()
        {
            // 现役关卡全部无洞：缺席不写键（golden 零改动）；空环读回 = 无洞（缺席口径同 heights）。
            string json = LevelAssetJson.Write(HeightFixturePayload());
            Assert.That(json, Does.Not.Contains("\"holes\""), "无洞岛不得写 holes 键");

            var payload = HeightFixturePayload();
            TerrainIsland island = payload.terrain.islands[0];
            island.holes = new List<float>();
            payload.terrain.islands[0] = island;

            string written = LevelAssetJson.Write(payload);
            Assert.That(written, Does.Not.Contains("\"holes\""), "空环 = 无洞，同样不写键");

            LevelAssetPayload again = LevelAssetJson.ReadLevel(written);
            Assert.That(again.terrain.islands[0].holes.Count, Is.EqualTo(0), "空环读回仍是无洞");
        }

        // ------------------------------------------------------------------
        // ⑥ 语义校验规则：出生点重叠 / 摆位件越界 / 出生质心【告警】
        // ------------------------------------------------------------------

        [Test]
        public void SpawnRules_FlagOverlappingUnits()
        {
            var payload = HeightFixturePayload();
            payload.units.Add(new LevelUnit("redCrew", 0, 2f, 2f, 5, new List<WeaponStack>()));
            payload.units.Add(new LevelUnit("cabinBoy", 1, 2.5f, 2.5f, 1, new List<WeaponStack>()));

            Assert.That(LevelAssetRules.Problems(payload), Has.Some.Contains("出生点重叠"),
                "两个单位的水平 AABB 相交必须报红");
        }

        [Test]
        public void BakedPieceRules_FlagOutOfBounds()
        {
            var payload = HeightFixturePayload();
            payload.bakedPieces.Add(new BakedPieceEntry
            {
                pieceId = 1,
                instanceName = "out_of_bounds",
                x = 99f,
                y = 0f,
                z = 2f,
            });

            Assert.That(LevelAssetRules.Problems(payload), Has.Some.Contains("落在场外"),
                "摆位件落在场地外必须报红");
        }

        [Test]
        public void SpawnRules_FlagCentroidDistanceWarning()
        {
            var payload = HeightFixturePayload();
            payload.sizeX = 200f;
            payload.sizeZ = 200f;
            payload.units.Add(new LevelUnit("redCrew", 0, 2f, 2f, 5, new List<WeaponStack>()));
            payload.units.Add(new LevelUnit("cabinBoy", 1, 150f, 2f, 1, new List<WeaponStack>()));

            Assert.That(LevelAssetRules.Problems(payload), Has.Some.StartsWith("【告警】"),
                "双方出生质心间距超过 120 m 必须产生【告警】");
        }
    }
}
