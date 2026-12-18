using System;
using System.Collections;
using System.IO;
using System.Linq;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace CheckersBrawl.Tests
{
    public sealed class CampaignResumeMenuTests
    {
        string _originalRoot, _testRoot;

        [UnityTearDown]
        public IEnumerator RestoreSaveRoot()
        {
            if (_testRoot != null)
            {
                RoguelikeRunApi.AbandonRun();
                PendingLevel.ClearPending();
                if (SaveManager.Instance != null) SaveManager.Instance.SaveRootPath = _originalRoot;
                if (Directory.Exists(_testRoot)) Directory.Delete(_testRoot, true);
                _testRoot = null;
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExistingCheckpointCanContinueWithoutOverwritingDuringPreparation()
        {
            if (!Application.isBatchMode || !Environment.GetCommandLineArgs().Any(
                    a => string.Equals(a, "-runTests", StringComparison.OrdinalIgnoreCase)))
                Assert.Ignore("该存档用例只在启动即隔离存档的 Unity 批测进程运行。");

            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneFlowTests.WaitForService<SaveManager>();
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            _originalRoot = SaveManager.Instance.SaveRootPath;
            StringAssert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(_originalRoot));
            _testRoot = Path.Combine(Path.GetTempPath(), "pc3d-checkpoint-menu-" + Guid.NewGuid().ToString("N"));
            SaveManager.Instance.SaveRootPath = _testRoot;

            const int oldSeed = -1812180652;
            var maps = PendingLevel.RunMaps();
            Assert.That(maps, Is.Not.Empty);
            var saved = RoguelikeRunApi.StartNewRun(oldSeed, maps);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(saved.CurrentMapNumber));
            // 只丢会话；其后走真正主菜单、选关、模态和可点击入口。
            RoguelikeRunApi.AbandonRun();
            Assert.IsTrue(RoguelikeCheckpointStore.CanContinue);

            Submit("BattleButton");
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();
            Assert.IsNull(GameObject.Find("EnterRunBattle"), "不能从旧档选择页不经确认直接覆盖出战");

            Submit("RestartSavedRun");
            var stack = UnityEngine.Object.FindObjectOfType<UiModalStack>();
            Assert.NotNull(stack);
            var dialog = stack.TopRoot;
            Assert.AreEqual("RestartSavedRunConfirm", dialog.name);
            var copy = dialog.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "Message");
            StringAssert.Contains("出战会覆盖", copy.text);
            Submit(dialog.GetComponentsInChildren<Button>(true).Single(b => b.name == "CancelButton"));
            Assert.IsFalse(RoguelikeRunApi.HasPlayerRun);
            Assert.IsTrue(RoguelikeCheckpointStore.CanContinue);
            yield return null;

            Submit("RestartSavedRun");
            Submit(stack.TopRoot.GetComponentsInChildren<Button>(true).Single(b => b.name == "OkButton"));
            yield return null;
            Assert.IsTrue(RoguelikeRunApi.HasPlayerRun);
            Assert.AreNotSame(saved, RoguelikeRunApi.Run);
            Assert.AreNotEqual(oldSeed, RoguelikeRunApi.Run.Seed);
            Assert.IsTrue(RoguelikeCheckpointStore.CanContinue, "仅调整新整备不能覆盖旧档");

            Submit("ContinueSavedRun");
            yield return null;
            Assert.AreEqual(SceneNames.LevelSelect, SceneManager.GetActiveScene().name);
            Assert.AreEqual(oldSeed, RoguelikeRunApi.Run.Seed);
            Assert.AreEqual(saved.CurrentMapNumber, RoguelikeRunApi.Run.CurrentMapNumber);
            Assert.AreEqual(saved.ReviveQuota, RoguelikeRunApi.Run.ReviveQuota);
            Assert.IsFalse(RoguelikeRunApi.BattleRequested, "继续只到整备，不能自动出战");
            Assert.IsNotNull(GameObject.Find("EnterRunBattle"));
        }

        static void Submit(string name)
        {
            var target = GameObject.Find(name);
            Assert.NotNull(target, name);
            Submit(target.GetComponent<Button>());
        }

        static void Submit(Button button)
        {
            Assert.NotNull(button);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), button.name);
            Assert.IsNotNull(EventSystem.current);
            Assert.IsTrue(ExecuteEvents.Execute(button.gameObject,
                new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler), button.name);
        }
    }
}
