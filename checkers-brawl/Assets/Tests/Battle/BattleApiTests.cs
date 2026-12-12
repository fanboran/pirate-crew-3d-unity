using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Combat;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// UI → 玩法门面（<see cref="BattleApi"/>）的无头钉子：**未注入战斗对象**时的降级口径——
    /// 查询返回未绑定句柄 / 默认值，命令一律不生效，HUD / 小地图靠它免判空。
    ///
    /// 【为什么不注入真对象】三个注入对象都是 MonoBehaviour（场景接线），无头构造必抛 ECall；
    /// 注入后的读数与命令只是逐属性转发，由 PlayMode 的 HUD 接线测试收口。
    /// </summary>
    public class BattleApiTests
    {
        // 复位入口是 internal：测试程序集看不到，走反射（与复位链测试同一写法），无头验证台下同样成立。
        private static void Reset()
        {
            typeof(BattleApi)
                .GetMethod("ResetStatics", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, null);
        }

        [Test]
        public void Unbound_QueriesReturnUnboundViewsAndDefaults()
        {
            Reset();

            Assert.IsFalse(BattleApi.IsBound);
            Assert.IsFalse(BattleApi.IsMatchDecided);
            Assert.IsFalse(BattleApi.CurrentTeam.IsBound);
            Assert.AreEqual(0, BattleApi.CurrentTeam.UnitCount);
            Assert.IsFalse(BattleApi.Team(0).IsBound);
            Assert.AreEqual(-1, BattleApi.Team(1).IndexOf(default));
            Assert.IsFalse(BattleApi.Selection.IsBound);
            Assert.IsFalse(BattleApi.Selection.HasUnit);
            Assert.IsFalse(BattleApi.Selection.IsSelectedIdle);
            Assert.IsFalse(BattleApi.Selection.IsOperationActive);
            Assert.IsFalse(BattleApi.Aim.TargetClamped);
            Assert.IsFalse(BattleApi.Aim.PathObstructed);
            Assert.IsFalse(BattleApi.Aim.ImpactIsWater);
            Assert.AreEqual(0f, BattleApi.Aim.HorizontalDistance);
            Assert.AreEqual(default(ThrowParams), BattleApi.Aim.Params);
        }

        [Test]
        public void Unbound_ViewsAndCommandsAreInert()
        {
            Reset();

            BattleUnitView unit = BattleApi.Selection.Unit;
            BattleTeamView team = BattleApi.Team(0);
            Assert.IsFalse(unit.IsValid);
            Assert.AreEqual(-1, unit.CrewId);
            Assert.AreEqual(0, unit.Health);
            Assert.IsFalse(unit.Alive);
            Assert.IsFalse(unit.CanThrow);
            Assert.IsFalse(unit.OwnsWeapon(0));
            Assert.IsFalse(unit.TryGetEquippedWeapon(out int weaponId));
            Assert.AreEqual(-1, weaponId);
            Assert.IsFalse(unit.TryGetWeaponSlot(0, out _));
            Assert.IsNull(unit.Focus);
            Assert.AreEqual(Vector3.zero, unit.Position);
            Assert.IsFalse(team.UnitAt(0).IsValid);

            Assert.IsFalse(BattleApi.SelectWeapon(0));
            BattleApi.SelectThrowSelf();
            BattleApi.EndGo();
            BattleApi.ConfirmOperation();
            BattleApi.CancelOperation();
        }

        [Test]
        public void UnitView_ValueEqualityFollowsSource()
        {
            // 构造器是 internal：拿两个「未绑定」的公开句柄比对（都由空来源构造，应与 default 相等）。
            BattleUnitView none = BattleApi.Selection.Unit;
            Assert.IsFalse(none.IsValid);
            Assert.AreEqual(none, default(BattleUnitView));
            Assert.AreEqual(none.GetHashCode(), default(BattleUnitView).GetHashCode());
            Assert.AreEqual(none, BattleApi.Team(0).UnitAt(0));
        }

        [Test]
        public void CollectCrewsUnder_ToleratesMissingRoots()
        {
            var into = new List<BattleUnitView>();
            BattleApi.CollectCrewsUnder(null, into);
            BattleApi.CollectCrewsUnder(new Transform[] { null, null }, into);
            BattleApi.CollectCrewsUnder(new Transform[0], null);
            Assert.AreEqual(0, into.Count);
        }

        [Test]
        public void ResetStatics_IsRegisteredInBootstrapChain()
        {
            // 关闭 Domain Reload 时静态引用跨播放存活：复位入口必须挂在唯一入口的发现链里。
            var method = typeof(BattleApi).GetMethod(
                "ResetStatics", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "BattleApi.ResetStatics 被改名/删除了（复位链断了）");
            Assert.That(
                method.GetCustomAttributes(typeof(GameBootstrapAttribute), false), Is.Not.Empty,
                "BattleApi.ResetStatics 丢了 [GameBootstrap]，关闭 Domain Reload 后门面会带着上一局的引用");
        }
    }
}
