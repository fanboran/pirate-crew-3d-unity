using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Visual.Tests
{
    /// <summary>
    /// <see cref="CrewVisualCatalog"/> 断言：调色板与材质角色。
    /// 战斗符号的 UI 短名映射由 <c>UiSkin.CrewKey</c> 独立承担，见 UiSkinTests。
    /// </summary>
    [TestFixture]
    public class CrewVisualCatalogTests
    {
        [Test]
        public void TeamColors_MatchStaticDoc()
        {
            // 静态文档:721 红 #FF3A29 / 蓝 #3366FF。
            Assert.That(CrewVisualCatalog.TeamRed.r, Is.EqualTo(1.000f).Within(0.01f));
            Assert.That(CrewVisualCatalog.TeamRed.g, Is.EqualTo(0.228f).Within(0.01f));
            Assert.That(CrewVisualCatalog.TeamRed.b, Is.EqualTo(0.161f).Within(0.01f));

            Assert.That(CrewVisualCatalog.TeamBlue.r, Is.EqualTo(0.200f).Within(0.01f));
            Assert.That(CrewVisualCatalog.TeamBlue.g, Is.EqualTo(0.400f).Within(0.01f));
            Assert.That(CrewVisualCatalog.TeamBlue.b, Is.EqualTo(1.000f).Within(0.01f));
        }

        [Test]
        public void RoleColors_TeamColorStaysOnCloth()
        {
            // 阵营色只落在布料上：球头木色与两队阵营色都拉得开，换队时头部不会读成同一种色。
            Assert.AreEqual(CrewVisualCatalog.TeamRed, CrewVisualCatalog.RoleColor(CrewMaterialRole.TeamCloth));
            Assert.AreEqual(CrewVisualCatalog.Wood, CrewVisualCatalog.RoleColor(CrewMaterialRole.Wood));

            foreach (Color team in new[] { CrewVisualCatalog.TeamRed, CrewVisualCatalog.TeamBlue })
            {
                float distance = Mathf.Abs(CrewVisualCatalog.Wood.r - team.r)
                                 + Mathf.Abs(CrewVisualCatalog.Wood.g - team.g)
                                 + Mathf.Abs(CrewVisualCatalog.Wood.b - team.b);
                Assert.Greater(distance, 0.05f, "球头木色与阵营色过近，会读出'一团色'");
            }
        }

        [Test]
        public void Roles_AreContiguousFromZero()
        {
            // 材质按 (int)role 进数组（CrewVisualRig.For）：枚举值必须从 0 起连续，
            // 否则装配侧取到空槽。
            var values = (CrewMaterialRole[])System.Enum.GetValues(typeof(CrewMaterialRole));
            for (int i = 0; i < values.Length; i++)
                Assert.AreEqual(i, (int)values[i]);
            Assert.AreEqual("Crew" + CrewMaterialRole.Wood, CrewVisualCatalog.MaterialFileName(CrewMaterialRole.Wood));
        }
    }
}
