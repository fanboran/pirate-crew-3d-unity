using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using CheckersBrawl.Core;
using CheckersBrawl.Settings;
using CheckersBrawl.Roguelike;
using UnityEngine;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// SaveManager / SaveFileIO 单元测试（EditMode）。
    ///
    /// 【隔离方式】每个用例建独立临时目录：SaveFileIO 直接构造，SaveManager 通过
    /// <see cref="SaveManager.SaveRootPath"/> 注入；[TearDown] 删除临时目录。
    ///
    /// 【覆盖边界】这里覆盖槽位 / 元数据 / 事件通知的同步契约与文件层健壮性
    /// （协程类行为本就需要 PlayMode，EditMode 不覆盖）。
    ///
    /// 【已知残余风险】转正走 File.Replace（SaveFileIO.WriteJsonAtomic）：为跨平台一致
    /// 会先删旧 .bak 再 Replace——若 Replace 中途失败，旧档已随 .bak 先删。构造该写失败
    /// 需要文件系统注入点，超出本测试范围，故只在此登记、不做硬测。
    /// </summary>
    public class SaveManagerTests
    {
        string _tempDir;
        GameObject _go;
        SaveManager _manager;
        SaveFileIO _io;

        [SetUp]
        public void SetUp()
        {
            EventBus.ClearAll();
            LogAssert.ignoreFailingMessages = false;
            // 迁移注册表是 static 状态：上个用例（尤其失败没走到 finally 的）不许泄漏进来
            SaveManager.MigrationSteps.Clear();

            _tempDir = Path.Combine(Path.GetTempPath(), "CheckersBrawlSaveTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            _io = new SaveFileIO(_tempDir);

            _go = new GameObject("SaveManagerUnderTest");
            _manager = _go.AddComponent<SaveManager>();
            _manager.SaveRootPath = _tempDir;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
            EventBus.ClearAll();
            SaveManager.MigrationSteps.Clear();

            if (_go != null)
                UnityEngine.Object.DestroyImmediate(_go);

            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, true);
            }
            catch (Exception)
            {
                // 临时目录清理失败不影响测试结论
            }
        }

        static SaveData MakeData(string key, string value)
        {
            var data = new SaveData();
            data.SetData(key, value);
            return data;
        }

        // ------------------------------------------------------------------
        // SaveData：data_manager 合并进来的键值容器
        // ------------------------------------------------------------------

        [Test]
        public void SaveData_SetGetData_RoundTrips()
        {
            var data = new SaveData();

            data.SetData("gold", "100");

            Assert.That(data.GetData("gold"), Is.EqualTo("100"));
            Assert.That(data.HasData("gold"), Is.True);
        }

        [Test]
        public void SaveData_SetData_SameKeyOverwrites()
        {
            var data = new SaveData();
            data.SetData("gold", "100");
            data.SetData("gold", "250");

            Assert.That(data.GetData("gold"), Is.EqualTo("250"));
            Assert.That(data.Data.Count, Is.EqualTo(1), "同一键不应产生重复条目");
        }

        [Test]
        public void SaveData_GetData_MissingKey_ReturnsDefault()
        {
            var data = new SaveData();

            Assert.That(data.GetData("missing"), Is.Null);
            Assert.That(data.GetData("missing", "fallback"), Is.EqualTo("fallback"));
        }

        [Test]
        public void SaveData_RemoveData_RemovesEntry()
        {
            var data = MakeData("gold", "100");

            Assert.That(data.RemoveData("gold"), Is.True);
            Assert.That(data.HasData("gold"), Is.False);
            Assert.That(data.RemoveData("gold"), Is.False);
        }

        [Test]
        public void SaveData_KvSurvivesJsonRoundTrip()
        {
            var data = MakeData("captain", "jack");
            data.SetData("gold", "100");

            Assert.That(_io.SaveSlot(1, data), Is.True);

            SaveData loaded = _io.LoadSlot(1);

            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.GetData("captain"), Is.EqualTo("jack"));
            Assert.That(loaded.GetData("gold"), Is.EqualTo("100"));
        }

        // ------------------------------------------------------------------
        // SaveFileIO：健壮性契约（.tmp 校验 + .bak 回滚）
        // ------------------------------------------------------------------

        [Test]
        public void SaveFileIO_SaveThenLoad_RoundTrips()
        {
            Assert.That(_io.SaveSlot(1, MakeData("k", "v")), Is.True);
            Assert.That(_io.SlotExists(1), Is.True);

            SaveData loaded = _io.LoadSlot(1);

            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.GetData("k"), Is.EqualTo("v"));
        }

        [Test]
        public void SaveFileIO_LoadMissingSlot_ReturnsNull()
        {
            Assert.That(_io.LoadSlot(99), Is.Null);
        }

        [Test]
        public void SaveFileIO_NegativeSlot_Throws()
        {
            // 槽位合法域 = [0, ∞)（SaveFileIO.MinSlot）；
            // 负号只会拼出无人读写的 slot_-1.json 孤儿文件，界外必须抛而不是静默拼路径。
            Assert.Throws<ArgumentOutOfRangeException>(() => _io.GetSlotPath(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => _io.SaveSlot(-1, MakeData("k", "v")));
            Assert.Throws<ArgumentOutOfRangeException>(() => _io.LoadSlot(-1));
        }

        [Test]
        public void SaveFileIO_NullOrEmptyRootPath_Throws()
        {
            // null / 空串根目录会让 Path.Combine 静默落进程当前目录，存档散落到随机工作区——
            // 构造期就抛，不留"看似可用"的实例。
            Assert.Throws<ArgumentNullException>(() => new SaveFileIO(null));
            Assert.Throws<ArgumentException>(() => new SaveFileIO(string.Empty));
        }

        [Test]
        public void SaveFileIO_Overwrite_CreatesBackupAndKeepsLatest()
        {
            Assert.That(_io.SaveSlot(1, MakeData("k", "old")), Is.True);
            Assert.That(_io.SaveSlot(1, MakeData("k", "new")), Is.True);

            SaveData loaded = _io.LoadSlot(1);
            Assert.That(loaded.GetData("k"), Is.EqualTo("new"), "正式文件应为最新版");

            string backupPath = _io.GetSlotPath(1) + SaveFileIO.BackupExtension;
            Assert.That(File.Exists(backupPath), Is.True, "覆盖时应生成 .bak");
            SaveData backup = JsonUtility.FromJson<SaveData>(File.ReadAllText(backupPath));
            Assert.That(backup.GetData("k"), Is.EqualTo("old"), ".bak 应为上一版");
        }

        [Test]
        public void SaveFileIO_Write_LeavesNoTempFileBehind()
        {
            // 转正语义（SaveFileIO.WriteJsonAtomic：.tmp 写入 → 回读校验 → 转正）的关键终态：
            // .tmp 只是写入中转，首写走 File.Move、覆盖走 File.Replace，两条路径转正后
            // .tmp 都必须消失——残留 .tmp 意味着写入中途断链，不能假装成功。
            Assert.That(_io.SaveSlot(1, MakeData("k", "v1")), Is.True);
            Assert.That(File.Exists(_io.GetSlotPath(1) + SaveFileIO.TempExtension), Is.False,
                "首写（Move 转正）后 .tmp 不应残留");

            Assert.That(_io.SaveSlot(1, MakeData("k", "v2")), Is.True);
            Assert.That(File.Exists(_io.GetSlotPath(1) + SaveFileIO.TempExtension), Is.False,
                "覆盖写（Replace 转正）后 .tmp 不应残留");
        }

        [Test]
        public void SaveFileIO_LoadCorruptedSlot_RollsBackToBackup()
        {
            Assert.That(_io.SaveSlot(1, MakeData("k", "v1")), Is.True); // 首次：无 .bak
            Assert.That(_io.SaveSlot(1, MakeData("k", "v2")), Is.True); // 第二次：.bak = v1

            string slotPath = _io.GetSlotPath(1);
            Assert.That(File.Exists(slotPath + SaveFileIO.BackupExtension), Is.True);

            // 解析失败路径会打 warning（JsonUtility 也可能自行记日志），此处只关心回滚结果
            LogAssert.ignoreFailingMessages = true;
            File.WriteAllText(slotPath, "{ 这不是合法 JSON");

            SaveData loaded = _io.LoadSlot(1);

            Assert.That(loaded, Is.Not.Null, "损坏后应能从 .bak 回滚");
            Assert.That(loaded.GetData("k"), Is.EqualTo("v1"), "回滚内容应为上一版");
        }

        [Test]
        public void SaveFileIO_LoadCorruptedSlotWithoutBackup_ReturnsNull()
        {
            File.WriteAllText(_io.GetSlotPath(2), "{ 坏文件");
            // 无 .bak 时回滚会打一条 error，本用例正是要断言该失败路径
            LogAssert.ignoreFailingMessages = true;

            Assert.That(_io.LoadSlot(2), Is.Null);
        }

        [Test]
        public void SaveFileIO_DeleteSlot_RemovesFileAndBackup()
        {
            _io.SaveSlot(1, MakeData("k", "v1"));
            _io.SaveSlot(1, MakeData("k", "v2"));

            Assert.That(_io.DeleteSlot(1), Is.True);
            Assert.That(_io.SlotExists(1), Is.False);
            Assert.That(File.Exists(_io.GetSlotPath(1) + SaveFileIO.BackupExtension), Is.False);
            Assert.That(_io.DeleteSlot(1), Is.False, "重复删除应返回 false");
        }

        // ------------------------------------------------------------------
        // SaveManager：槽位 / 元数据 / 事件
        // ------------------------------------------------------------------

        [Test]
        public void SaveManager_SaveThenLoad_RoundTrips()
        {
            Assert.That(_manager.SaveToSlot(1, MakeData("gold", "100"), "第一档"), Is.True);
            Assert.That(_manager.SlotExists(1), Is.True);

            SaveData loaded = _manager.LoadFromSlot(1);

            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.GetData("gold"), Is.EqualTo("100"));
            Assert.That(loaded.DisplayName, Is.EqualTo("第一档"));
            Assert.That(loaded.Version, Is.Not.Empty);
            Assert.That(loaded.SchemaVersion, Is.EqualTo(SaveManager.CurrentSchemaVersion),
                "写槽时盖上当前的存档结构版本");
            Assert.That(loaded.Timestamp, Is.GreaterThan(0));
        }

        [Test]
        public void SaveManager_LoadFromSlot_Missing_ReturnsNull()
        {
            LogAssert.ignoreFailingMessages = true;
            Assert.That(_manager.LoadFromSlot(42), Is.Null);
        }

        [Test]
        public void SaveManager_SaveToSlot_DefaultDisplayNameUsesSlotNumber()
        {
            Assert.That(_manager.SaveToSlot(3, MakeData("k", "v")), Is.True);

            // 语义判据：默认显示名由槽位号生成（措辞不锁）。
            Assert.That(_manager.LoadFromSlot(3).DisplayName, Does.Contain("3"));
        }

        [Test]
        public void SaveManager_SaveToSlot_NullData_ReturnsFalse()
        {
            LogAssert.ignoreFailingMessages = true;

            Assert.That(_manager.SaveToSlot(1, null, "x"), Is.False);
        }

        [Test]
        public void SaveManager_SaveToSlot_FiresLocalEventAndEventBus()
        {
            int localSlot = -1;
            int busSlot = -1;
            _manager.SaveCompleted += slot => localSlot = slot;

            Action<int> handler = slot => busSlot = slot;
            EventBus.Subscribe(SaveEvents.SaveCompleted, handler);

            try
            {
                Assert.That(_manager.SaveToSlot(5, MakeData("k", "v"), "五"), Is.True);
            }
            finally
            {
                EventBus.Unsubscribe(SaveEvents.SaveCompleted, handler);
            }

            Assert.That(localSlot, Is.EqualTo(5));
            Assert.That(busSlot, Is.EqualTo(5));
        }

        [Test]
        public void SaveManager_LoadFromSlot_FiresLocalEventAndEventBus()
        {
            _manager.SaveToSlot(6, MakeData("k", "v"), "六");

            int localSlot = -1;
            int busSlot = -1;
            _manager.LoadCompleted += slot => localSlot = slot;
            Action<int> handler = slot => busSlot = slot;
            EventBus.Subscribe(SaveEvents.LoadCompleted, handler);

            try
            {
                Assert.That(_manager.LoadFromSlot(6), Is.Not.Null);
            }
            finally
            {
                EventBus.Unsubscribe(SaveEvents.LoadCompleted, handler);
            }

            Assert.That(localSlot, Is.EqualTo(6));
            Assert.That(busSlot, Is.EqualTo(6));
        }

        [Test]
        public void SaveManager_Meta_ReflectsSaveAndListSlots_SortedAscending()
        {
            _manager.SaveToSlot(2, MakeData("k", "v2"), "档二");
            _manager.SaveToSlot(1, MakeData("k", "v1"), "档一");

            SlotMeta meta = _manager.GetSlotMeta(1);
            Assert.That(meta, Is.Not.Null);
            Assert.That(meta.DisplayName, Is.EqualTo("档一"));
            Assert.That(meta.Timestamp, Is.GreaterThan(0));

            List<SlotMeta> slots = _manager.ListSlots();
            Assert.That(slots.Count, Is.EqualTo(2));
            Assert.That(slots[0].Slot, Is.EqualTo(1), "应按槽位号升序");
            Assert.That(slots[1].Slot, Is.EqualTo(2));
        }

        [Test]
        public void SaveManager_GetSlotMeta_MissingSlot_ReturnsNull()
        {
            Assert.That(_manager.GetSlotMeta(42), Is.Null);
        }

        [Test]
        public void SaveManager_ListSlots_ReadsMetaOnly_NotSlotFiles()
        {
            Assert.That(_manager.SaveToSlot(1, MakeData("k", "v"), "档一"), Is.True);

            // 手动删掉槽位文件：元数据仍在（Unity 版设计：列表以 _meta.json 为唯一来源）
            File.Delete(Path.Combine(_tempDir, "slot_1.json"));

            Assert.That(_manager.SlotExists(1), Is.False);
            Assert.That(_manager.ListSlots().Count, Is.EqualTo(1));
            Assert.That(_manager.GetSlotMeta(1), Is.Not.Null);
        }

        [Test]
        public void SaveManager_DeleteSlot_RemovesFileAndMeta()
        {
            Assert.That(_manager.SaveToSlot(3, MakeData("k", "v"), "三"), Is.True);

            Assert.That(_manager.DeleteSlot(3), Is.True);
            Assert.That(_manager.SlotExists(3), Is.False);
            Assert.That(_manager.GetSlotMeta(3), Is.Null);
            Assert.That(_manager.DeleteSlot(3), Is.False, "重复删除应返回 false");
        }

        [Test]
        public void SaveManager_SaveToSlot_OverwritesOldSave()
        {
            _manager.SaveToSlot(1, MakeData("k", "old"), "旧档");
            _manager.SaveToSlot(1, MakeData("k", "new"), "新档");

            SaveData loaded = _manager.LoadFromSlot(1);
            Assert.That(loaded.GetData("k"), Is.EqualTo("new"));

            SlotMeta meta = _manager.GetSlotMeta(1);
            Assert.That(meta.DisplayName, Is.EqualTo("新档"));
            Assert.That(_manager.ListSlots().Count, Is.EqualTo(1), "覆盖不应产生新槽位");
        }

        [Test]
        public void SaveManager_SaveRootPath_Null_FallsBackToPersistentDataPath()
        {
            _manager.SaveRootPath = null;

            Assert.That(_manager.SaveRootPath, Does.Contain("saves"));
        }

        // ------------------------------------------------------------------
        // 结构版本校验与迁移表（读侧门卫）
        // ------------------------------------------------------------------

        /// <summary>结构版本号之前的档：没有 SchemaVersion 字段，读回为 0（最老的结构版本）。</summary>
        const string LegacySaveJson =
            "{\"Version\":\"0.3.0\",\"Timestamp\":1,\"DisplayName\":\"旧档\",\"Data\":[]}";

        [Test]
        public void SaveManager_LoadFromSlot_NewerSchema_ReturnsNullAndLogs()
        {
            // 手写一个"来自更新结构版本"的档——模拟用新版游戏存的档被旧版程序读到，
            // 必须拒绝而不是当旧档静默错读
            File.WriteAllText(_io.GetSlotPath(1),
                "{\"SchemaVersion\":999,\"Timestamp\":1,\"DisplayName\":\"未来档\",\"Data\":[]}");

            LogAssert.Expect(LogType.Error, new Regex("\\[SaveManager\\].*版本不受支持"));

            Assert.That(_manager.LoadFromSlot(1), Is.Null, "更新的存档结构版本必须拒绝读取");
            LogAssert.Expect(LogType.Error, new Regex("\\[SaveManager\\].*版本不受支持"));
            Assert.That(_manager.TryLoadSlotQuiet(1), Is.Null, "静默读档走同一套结构版本校验");
        }

        [Test]
        public void SaveManager_LoadFromSlot_NegativeSchema_ReturnsNull()
        {
            // 负的结构版本只可能来自损坏/手改的档：没有这一级的迁移步骤，同样拒绝而不是硬读
            File.WriteAllText(_io.GetSlotPath(1), "{\"SchemaVersion\":-1,\"Data\":[]}");

            LogAssert.Expect(LogType.Error, new Regex("\\[SaveManager\\].*缺少结构版本"));
            Assert.That(_manager.LoadFromSlot(1), Is.Null);
        }

        [Test]
        public void SaveManager_LoadFromSlot_LegacySchema_PassesThroughMigrationSteps()
        {
            // 档内的游戏版本号高于当前也不挡读：门卫只看存档结构版本（旧结构的档经迁移表升级）
            File.WriteAllText(_io.GetSlotPath(1),
                "{\"Version\":\"999.0.0\",\"Timestamp\":1,\"DisplayName\":\"旧档\",\"Data\":[]}");
            SaveManager.MigrationSteps.Add(data =>
            {
                data.SetData("migrated", "yes");
                return data;
            });

            SaveData loaded = _manager.LoadFromSlot(1);

            Assert.That(loaded, Is.Not.Null, "结构版本不高于当前的档应放行，游戏版本号不参与门卫");
            Assert.That(loaded.GetData("migrated"), Is.EqualTo("yes"), "旧结构版本的档应经迁移表升级");
            Assert.That(loaded.SchemaVersion, Is.EqualTo(SaveManager.CurrentSchemaVersion),
                "迁移后档的结构版本应升到当前");
        }

        [Test]
        public void SaveManager_LoadFromSlot_MissingMigrationStep_RejectsLoad()
        {
            // 迁移表缺了途中某一级：不许只盖版本号硬读（SetUp 已清空迁移表，0 → 1 无函数）
            File.WriteAllText(_io.GetSlotPath(1), LegacySaveJson);

            LogAssert.Expect(LogType.Error, new Regex("\\[SaveManager\\].*缺少结构版本"));

            Assert.That(_manager.LoadFromSlot(1), Is.Null, "缺迁移步骤时应拒绝读取");
        }

        [Test]
        public void SaveManager_MigrationSteps_NotAppliedToCurrentSchemaSave()
        {
            // 当前结构版本的档不需要迁移：迁移按档的结构版本逐级触发，表里挂了函数也不对它生效
            SaveManager.MigrationSteps.Add(data =>
            {
                data.SetData("migrated", "yes");
                return data;
            });

            Assert.That(_manager.SaveToSlot(1, MakeData("k", "v"), "档"), Is.True);

            SaveData loaded = _manager.LoadFromSlot(1);

            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.HasData("migrated"), Is.False, "当前结构版本的档不过迁移表");
            Assert.That(loaded.GetData("k"), Is.EqualTo("v"));
        }

        [Test]
        public void SaveManager_MigrationSteps_ReturnNull_RejectsLoad()
        {
            File.WriteAllText(_io.GetSlotPath(1), LegacySaveJson);
            SaveManager.MigrationSteps.Add(_ => null);

            LogAssert.Expect(LogType.Error, new Regex("\\[SaveManager\\].*迁移失败"));

            Assert.That(_manager.LoadFromSlot(1), Is.Null, "迁移步骤返回 null 视为失败，不吐半截档");
        }

        // ------------------------------------------------------------------
        // 写槽守卫
        // ------------------------------------------------------------------

        [Test]
        public void UnlockProgress_TwoMilestonesCommitOnceAndSurviveReset()
        {
            RoguelikeRunApi.Reset();
            try
            {
                int writes = 0, reads = 0;
                _manager.SaveCompleted += _ => writes++;
                _manager.LoadCompleted += _ => reads++;
                Assert.IsTrue(RoguelikeUnlockStore.TryRestore(_manager));
                Assert.IsFalse(_manager.SlotExists(RoguelikeUnlockStore.Slot));
                RoguelikeRunApi.StartNewRun();
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
                var binding = RoguelikeRunApi.BeginBattle(1, 4, true, false);
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new[] { true, false, false, false }));
                Assert.IsTrue(RoguelikeRunApi.HasUnsavedUnlocks);
                Assert.IsTrue(RoguelikeUnlockStore.TryFlush(_manager));

                RoguelikeRunApi.Reset();
                Assert.IsTrue(RoguelikeUnlockStore.TryRestore(_manager));
                Assert.IsFalse(RoguelikeRunApi.HasActiveRun);
                Assert.IsTrue(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel));
                Assert.IsTrue(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.FirstReviveSpent));
                Assert.IsTrue(RoguelikeRunApi.Unlocks.IsUnlocked(RoguelikeWeaponId.HeavyAnchor));
                RoguelikeRunApi.TryRecordMilestone(RoguelikeMilestone.ClearFirstLevel, out var duplicate);
                Assert.IsTrue(duplicate.AlreadyAchieved);
                Assert.IsTrue(RoguelikeUnlockStore.TryFlush(_manager));
                Assert.AreEqual(1, writes);
                Assert.AreEqual(0, reads);
            }
            finally { RoguelikeRunApi.Reset(); }
        }

        [TestCase("v999;milestones=1")]
        [TestCase("v1;weapons=999;frames=;attachments=;milestones=")]
        [TestCase("v1;weapons=")]
        [TestCase("invalid")]
        public void UnlockProgress_ProtectsUnknownPayloadAndRetriesByUnion(string invalid)
        {
            RoguelikeRunApi.Reset();
            try
            {
                const int slot = RoguelikeUnlockStore.Slot;
                var data = new SaveData();
                data.SetData("other", "keep");
                data.SetData(RoguelikeUnlockStore.Key, invalid);
                Assert.IsTrue(_manager.SaveToSlot(slot, data));
                byte[] before = File.ReadAllBytes(_io.GetSlotPath(slot));
                Assert.IsFalse(RoguelikeUnlockStore.TryRestore(_manager));
                RoguelikeRunApi.TryRecordMilestone(RoguelikeMilestone.FirstReviveSpent, out _);
                Assert.IsFalse(RoguelikeUnlockStore.TryFlush(_manager));
                Assert.IsTrue(RoguelikeRunApi.HasUnsavedUnlocks);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(_io.GetSlotPath(slot)));

                var previous = RoguelikeUnlockState.CreateDefault();
                previous.TryRecordMilestone(RoguelikeMilestone.ClearFirstLevel, out _);
                data.SetData(RoguelikeUnlockStore.Key, RoguelikeUnlockCodec.Encode(previous));
                Assert.IsTrue(_manager.SaveToSlot(slot, data));
                Assert.IsTrue(RoguelikeUnlockStore.TryFlush(_manager));
                Assert.IsFalse(RoguelikeRunApi.HasUnsavedUnlocks);
                var saved = _io.LoadSlot(slot);
                Assert.AreEqual("keep", saved.GetData("other"));
                Assert.IsTrue(RoguelikeUnlockCodec.TryDecode(saved.GetData(RoguelikeUnlockStore.Key), out var state));
                Assert.IsTrue(state.HasMilestone(RoguelikeMilestone.ClearFirstLevel));
                Assert.IsTrue(state.HasMilestone(RoguelikeMilestone.FirstReviveSpent));
            }
            finally { RoguelikeRunApi.Reset(); }
        }

        [Test]
        public void UnlockProgress_PreviewNeverCreatesSlot()
        {
            RoguelikeRunApi.Reset();
            try
            {
                var binding = RoguelikeRunApi.BeginBattle(1, 4, true, true);
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new bool[4]));
                Assert.IsTrue(RoguelikeUnlockStore.TryFlush(_manager));
                Assert.IsFalse(_manager.SlotExists(RoguelikeUnlockStore.Slot));
            }
            finally { RoguelikeRunApi.Reset(); }
        }

        [Test]
        public void SettingsCommit_MergesOnceWithoutLoadNotification()
        {
            Assert.IsTrue(SaveSlot9.TryUpdate(_manager, "设置", data => PixelScaleStore.WriteTo(data, 3)));
            int writes = 0, loads = 0;
            _manager.SaveCompleted += slot => { if (slot == SaveSlot9.Slot) writes++; };
            _manager.LoadCompleted += _ => loads++;

            Assert.IsTrue(SaveSlot9.TryUpdate(_manager, "设置", data =>
            {
                VideoSettingsStore.WriteTo(data, true, VideoSettingsStore.QualityHigh);
                data.SetData("audio.master", "0.5");
            }));

            Assert.AreEqual(1, writes);
            Assert.AreEqual(0, loads);
            var saved = _io.LoadSlot(SaveSlot9.Slot);
            Assert.AreEqual("0.5", saved.GetData("audio.master"));
            Assert.IsNotNull(saved.GetData(VideoSettingsStore.FullscreenKey));
            int scale = 0;
            Assert.IsTrue(PixelScaleStore.TryReadFrom(saved, ref scale));
            Assert.AreEqual(3, scale);
        }

        [Test]
        public void SettingsCommit_RefusesUnreadableSlotAndCanRetry()
        {
            string path = _io.GetSlotPath(SaveSlot9.Slot);
            const string future = "{\"SchemaVersion\":999}";
            File.WriteAllText(path, future);
            LogAssert.Expect(LogType.Error, new Regex("拒绝读取"));
            Assert.IsFalse(SaveSlot9.TryUpdate(_manager, "设置", _ => Assert.Fail("不可修改未读出的槽位")));
            Assert.AreEqual(future, File.ReadAllText(path));

            File.Delete(path);
            Assert.IsTrue(SaveSlot9.TryUpdate(_manager, "设置", data => data.SetData("retry", "ok")));
            Assert.AreEqual("ok", _io.LoadSlot(SaveSlot9.Slot).GetData("retry"));
        }

        [Test]
        public void SaveManager_SaveToSlot_NewerSchemaOnDisk_RefusesOverwrite()
        {
            const string future = "{\"SchemaVersion\":999,\"Timestamp\":1,\"DisplayName\":\"未来档\","
                                  + "\"Data\":[{\"Key\":\"k\",\"Value\":\"future\"}]}";
            File.WriteAllText(_io.GetSlotPath(1), future);
            int saveFired = 0;
            _manager.SaveCompleted += _ => saveFired++;

            LogAssert.Expect(LogType.Error, new Regex("\\[SaveManager\\].*拒绝覆盖"));

            Assert.That(_manager.SaveToSlot(1, MakeData("k", "old-app"), "旧版"), Is.False,
                "槽里是更新的档时不许覆盖");

            Assert.That(File.ReadAllText(_io.GetSlotPath(1)), Is.EqualTo(future), "原档原样保留");
            Assert.That(saveFired, Is.EqualTo(0), "被拒的写入不广播存档成功");
            Assert.That(_manager.GetSlotMeta(1), Is.Null, "被拒的写入不登记元数据");
        }

        [Test]
        public void SaveManager_SaveToSlot_OverwritesLegacySchemaSave_AndStampsCurrentSchema()
        {
            File.WriteAllText(_io.GetSlotPath(1), LegacySaveJson);

            Assert.That(_manager.SaveToSlot(1, MakeData("k", "new"), "新档"), Is.True,
                "旧结构版本的档不比当前新，照常可覆盖");

            SaveData loaded = _manager.LoadFromSlot(1);
            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.GetData("k"), Is.EqualTo("new"));
            Assert.That(loaded.SchemaVersion, Is.EqualTo(SaveManager.CurrentSchemaVersion));
        }

        [Test]
        public void SaveManager_SaveToSlot_UnreadableFileOnDisk_DoesNotBlockSave()
        {
            // 守卫读不出结构版本（损坏档）时放行：损坏档的处置归读侧的 .bak 回滚，不算"更新的档"
            File.WriteAllText(_io.GetSlotPath(1), "{ 这不是合法 JSON");
            LogAssert.ignoreFailingMessages = true;   // 解析损坏档产生的日志不在本用例的断言内

            Assert.That(_manager.SaveToSlot(1, MakeData("k", "v"), "档"), Is.True);
            Assert.That(_manager.LoadFromSlot(1).GetData("k"), Is.EqualTo("v"));
        }

        // ------------------------------------------------------------------
        // 旧产品名存档目录迁移
        // ------------------------------------------------------------------

        string MakeDir(string name)
        {
            string dir = Path.Combine(_tempDir, name);
            Directory.CreateDirectory(dir);
            return dir;
        }

        static void WriteSlot(string dir, string fileName, string value)
        {
            File.WriteAllText(Path.Combine(dir, fileName),
                "{\"Version\":\"0.3.0\",\"Timestamp\":1,\"Data\":[{\"Key\":\"k\",\"Value\":\"" + value + "\"}]}");
        }

        [Test]
        public void MigrateLegacySaveRoots_EmptyCurrent_CopiesSlotsWithBackupAndMeta()
        {
            string current = Path.Combine(_tempDir, "current");
            string legacy = MakeDir("legacy");
            WriteSlot(legacy, "slot_1.json", "v2");
            WriteSlot(legacy, "slot_1.json.bak", "v1");
            WriteSlot(legacy, "slot_2.json", "solo");   // 有档无 meta
            WriteSlot(legacy, "slot_x.json", "junk");   // 文件名不是合法槽位名
            File.WriteAllText(Path.Combine(legacy, "slot_1.json.tmp"), "写入中转，不该迁");
            File.WriteAllText(Path.Combine(legacy, "_meta.json"),
                "{\"Slots\":[{\"Slot\":1,\"DisplayName\":\"旧版进度\",\"Timestamp\":123}]}");

            int copied = SaveManager.MigrateLegacySaveRoots(current, new[] { legacy });

            Assert.That(copied, Is.EqualTo(2));
            Assert.That(File.Exists(Path.Combine(current, "slot_1.json")), Is.True);
            Assert.That(File.Exists(Path.Combine(current, "slot_1.json.bak")), Is.True, ".bak 随档带过来");
            Assert.That(File.Exists(Path.Combine(current, "slot_1.json.tmp")), Is.False, ".tmp 不迁");
            Assert.That(File.Exists(Path.Combine(current, "slot_2.json")), Is.True);
            Assert.That(File.Exists(Path.Combine(current, "slot_x.json")), Is.False, "非法槽位名不迁");

            // 旧目录原样保留
            Assert.That(File.Exists(Path.Combine(legacy, "slot_1.json")), Is.True);
            Assert.That(File.Exists(Path.Combine(legacy, "_meta.json")), Is.True);

            // 迁来的档走正式读档路径可用：结构版本缺省为 0，经迁移表升到当前；显示名随档迁入
            _manager.SaveRootPath = current;
            SaveManager.MigrationSteps.Add(data => data);
            SaveData loaded = _manager.LoadFromSlot(1);

            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.GetData("k"), Is.EqualTo("v2"));
            Assert.That(loaded.SchemaVersion, Is.EqualTo(SaveManager.CurrentSchemaVersion));
            Assert.That(_manager.GetSlotMeta(1).DisplayName, Is.EqualTo("旧版进度"));
            Assert.That(_manager.GetSlotMeta(1).Timestamp, Is.EqualTo(123));
            Assert.That(_manager.ListSlots().Count, Is.EqualTo(2), "有档无 meta 的槽位靠兜底行可见");
        }

        [Test]
        public void MigrateLegacySaveRoots_CurrentAlreadyHasSaves_DoesNothing()
        {
            // 玩家已在新目录下玩过：再搬旧档只会复活玩家亲手删掉的进度
            string current = MakeDir("current");
            string legacy = MakeDir("legacy");
            WriteSlot(current, "slot_9.json", "settings");
            WriteSlot(legacy, "slot_1.json", "progress");

            Assert.That(SaveManager.MigrateLegacySaveRoots(current, new[] { legacy }), Is.EqualTo(0));
            Assert.That(File.Exists(Path.Combine(current, "slot_1.json")), Is.False, "新目录已有档，不搬");
        }

        [Test]
        public void MigrateLegacySaveRoots_NewestLegacyWins_NeverOverwrites()
        {
            // 两个旧目录按"新 → 旧"给出：同一槽位取较新目录的，较旧目录只补缺的槽位
            string current = Path.Combine(_tempDir, "current");
            string newer = MakeDir("legacy-new");
            string older = MakeDir("legacy-old");
            WriteSlot(newer, "slot_1.json", "newer");
            WriteSlot(newer, "slot_9.json", "newer");
            WriteSlot(older, "slot_1.json", "older");
            WriteSlot(older, "slot_2.json", "older");

            int copied = SaveManager.MigrateLegacySaveRoots(current, new[] { newer, older });

            Assert.That(copied, Is.EqualTo(3));
            Assert.That(File.ReadAllText(Path.Combine(current, "slot_1.json")),
                Does.Contain("newer"), "同一槽位以较新的旧目录为准，已有的档不覆盖");
            Assert.That(File.Exists(Path.Combine(current, "slot_9.json")), Is.True);
            Assert.That(File.Exists(Path.Combine(current, "slot_2.json")), Is.True, "较旧目录补较新目录没有的槽位");
        }

        [Test]
        public void MigrateLegacySaveRoots_MissingLegacyRoot_IsNoop()
        {
            string current = Path.Combine(_tempDir, "current");

            Assert.That(SaveManager.MigrateLegacySaveRoots(
                current, new[] { Path.Combine(_tempDir, "不存在的旧目录") }), Is.EqualTo(0));
            Assert.That(Directory.Exists(current), Is.False, "没有档可迁时不建目录");
        }

        // ------------------------------------------------------------------
        // ListSlots「有档无 meta」兜底
        // ------------------------------------------------------------------

        [Test]
        public void SaveManager_ListSlots_SlotFileWithoutMeta_GetsFallbackRow()
        {
            // 手写槽位文件、不写 _meta.json：模拟元数据损坏/丢失后的"有档无名"——
            // 列表页空掉会让人误以为存档没了，兜底行必须让孤儿档可见
            File.WriteAllText(_io.GetSlotPath(7), "{\"Version\":\"0.3.0\",\"Data\":[]}");
            File.WriteAllText(_io.GetSlotPath(2), "{\"Version\":\"0.3.0\",\"Data\":[]}");

            List<SlotMeta> slots = _manager.ListSlots();

            Assert.That(slots.Count, Is.EqualTo(2), "两个孤儿档都应以兜底行出现在列表");
            Assert.That(slots[0].Slot, Is.EqualTo(2), "兜底行同样按槽位号升序");
            Assert.That(slots[0].DisplayName, Is.EqualTo("槽位 2"), "兜底显示名 = 写侧默认名");
            Assert.That(slots[0].Timestamp, Is.GreaterThan(0), "兜底时间戳取文件最后写入时间");
            Assert.That(slots[1].Slot, Is.EqualTo(7));
            Assert.That(slots[1].DisplayName, Is.EqualTo("槽位 7"));
        }

        [Test]
        public void SaveManager_ListSlots_MetaWins_NoDuplicateFallbackRow()
        {
            // meta 已登记的槽位不应因文件也存在而多出一行兜底（兜底只补"有档无 meta"）
            Assert.That(_manager.SaveToSlot(1, MakeData("k", "v"), "档一"), Is.True);

            List<SlotMeta> slots = _manager.ListSlots();

            Assert.That(slots.Count, Is.EqualTo(1));
            Assert.That(slots[0].DisplayName, Is.EqualTo("档一"));
        }
    }
}
