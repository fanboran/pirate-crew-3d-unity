using CheckersBrawl.OutlineLab;
using NUnit.Framework;

namespace CheckersBrawl.Tests
{
    public sealed class OutlineLabStateRulesTests
    {
        [TestCase(ShowcaseState.Normal,ShowcaseState.Normal)]
        [TestCase(ShowcaseState.Ready,ShowcaseState.Ready)]
        [TestCase(ShowcaseState.Selected,ShowcaseState.Selected)]
        [TestCase(ShowcaseState.Ready|ShowcaseState.Selected,ShowcaseState.Ready)]
        [TestCase(ShowcaseState.Locked|ShowcaseState.Ready,ShowcaseState.Locked)]
        [TestCase(ShowcaseState.Locked|ShowcaseState.Selected,ShowcaseState.Locked)]
        [TestCase(ShowcaseState.Locked|ShowcaseState.Hazard|ShowcaseState.Selected,ShowcaseState.Hazard)]
        public void OneSurfaceSignalWins(ShowcaseState flags,ShowcaseState expected)
        {
            Assert.AreEqual(expected,OutlineLabStateRules.Resolve(flags));
            Assert.AreEqual((flags&ShowcaseState.Selected)!=0,OutlineLabStateRules.ShowSelectionCorners(flags));
        }

        [Test]
        public void StaysAnEditorLabAndNeverActsAsAPlayableLevel()
        {
            Assert.AreEqual("Assets/Scenes/Lab/OutlineLab.unity",Core.SceneNames.PathOf(Core.SceneNames.OutlineLab));
            Assert.IsFalse(Core.SceneNames.IsShellScene(Core.SceneNames.OutlineLab));
        }
    }
}
