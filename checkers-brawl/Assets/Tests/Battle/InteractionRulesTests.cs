using NUnit.Framework;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// InteractionRules 测试 = 交互操作契约 §A/§C 的可执行形式：
    /// 两态状态机转移表（T1–T8）与 Esc 矩阵逐条钉死。
    /// </summary>
    [TestFixture]
    public class InteractionRulesTests
    {
        // ------------------------------------------------------------------
        // 转移表（交互操作契约 §A：T1–T8）
        // ------------------------------------------------------------------

        [Test]
        public void T1_FreeCamera_SelectUnit_GoesSelectedIdle()
        {
            Assert.AreEqual(
                InteractionState.SelectedIdle,
                InteractionRules.Advance(InteractionState.FreeCamera, InteractionTrigger.SelectUnit));
        }

        [Test]
        public void T2_SelectedIdle_Deselect_GoesFreeCamera()
        {
            Assert.AreEqual(
                InteractionState.FreeCamera,
                InteractionRules.Advance(InteractionState.SelectedIdle, InteractionTrigger.Deselect));
        }

        [Test]
        public void T3_SelectedIdle_SwitchUnit_StaysSelectedIdle()
        {
            // 换人：状态不变、单位换（合法性由 TurnRules.CanSwitchSelection 把关，不在此层）
            Assert.AreEqual(
                InteractionState.SelectedIdle,
                InteractionRules.Advance(InteractionState.SelectedIdle, InteractionTrigger.SwitchUnit));
        }

        [Test]
        public void T4_SelectedIdle_StartOperation_GoesOperationActive()
        {
            Assert.AreEqual(
                InteractionState.OperationActive,
                InteractionRules.Advance(InteractionState.SelectedIdle, InteractionTrigger.StartOperation));
        }

        [Test]
        public void T5_OperationActive_CancelOperation_GoesSelectedIdle()
        {
            Assert.AreEqual(
                InteractionState.SelectedIdle,
                InteractionRules.Advance(InteractionState.OperationActive, InteractionTrigger.CancelOperation));
        }

        [Test]
        public void T6_OperationActive_ConfirmOperation_GoesExecuting()
        {
            Assert.AreEqual(
                InteractionState.Executing,
                InteractionRules.Advance(InteractionState.OperationActive, InteractionTrigger.ConfirmOperation));
        }

        [Test]
        public void T7_Executing_SettledCanAct_GoesSelectedIdle()
        {
            // 抛自己落定后仍有武器行动 → 回浏览（continueTurn）
            Assert.AreEqual(
                InteractionState.SelectedIdle,
                InteractionRules.Advance(InteractionState.Executing, InteractionTrigger.SettledCanAct));
        }

        [Test]
        public void T8_Executing_SettledDone_GoesFreeCamera()
        {
            // 用武器/结束回合 → 回合推进 → 自由镜头
            Assert.AreEqual(
                InteractionState.FreeCamera,
                InteractionRules.Advance(InteractionState.Executing, InteractionTrigger.SettledDone));
        }

        [Test]
        public void SelectedIdle_EndGo_GoesFreeCamera()
        {
            Assert.AreEqual(
                InteractionState.FreeCamera,
                InteractionRules.Advance(InteractionState.SelectedIdle, InteractionTrigger.EndGo));
        }

        [Test]
        public void OperationActive_Deselect_GoesFreeCamera()
        {
            // 编排层清理路径（单位死亡/退场）：操作中直接回自由镜头
            Assert.AreEqual(
                InteractionState.FreeCamera,
                InteractionRules.Advance(InteractionState.OperationActive, InteractionTrigger.Deselect));
        }

        [Test]
        public void IllegalTriggers_KeepState()
        {
            // 防御式：非法组合保持原状态（如自由镜头按确认、执行中开操作）
            Assert.AreEqual(InteractionState.FreeCamera,
                InteractionRules.Advance(InteractionState.FreeCamera, InteractionTrigger.ConfirmOperation));
            Assert.AreEqual(InteractionState.FreeCamera,
                InteractionRules.Advance(InteractionState.FreeCamera, InteractionTrigger.StartOperation));
            Assert.AreEqual(InteractionState.Executing,
                InteractionRules.Advance(InteractionState.Executing, InteractionTrigger.StartOperation));
            Assert.AreEqual(InteractionState.Executing,
                InteractionRules.Advance(InteractionState.Executing, InteractionTrigger.None));
            Assert.AreEqual(InteractionState.OperationActive,
                InteractionRules.Advance(InteractionState.OperationActive, InteractionTrigger.SelectUnit));
        }

        // ------------------------------------------------------------------
        // Esc 矩阵（交互操作契约 §C：优先级自上而下）
        // ------------------------------------------------------------------

        [Test]
        public void EscC1_ConfirmDialogOpen_ClosesDialog_EvenWhilePausedOrOperating()
        {
            Assert.AreEqual(EscAction.CloseDialog,
                InteractionRules.ResolveEsc(confirmDialogOpen: true, paused: true,
                    InteractionState.OperationActive));
            Assert.AreEqual(EscAction.CloseDialog,
                InteractionRules.ResolveEsc(true, false, InteractionState.FreeCamera));
        }

        [Test]
        public void EscC2_PausedNotDialog_Resumes()
        {
            Assert.AreEqual(EscAction.ResumePause,
                InteractionRules.ResolveEsc(false, true, InteractionState.OperationActive));
            Assert.AreEqual(EscAction.ResumePause,
                InteractionRules.ResolveEsc(false, true, InteractionState.FreeCamera));
        }

        [Test]
        public void EscC3_OperationActive_CancelsOperation()
        {
            Assert.AreEqual(EscAction.CancelOperation,
                InteractionRules.ResolveEsc(false, false, InteractionState.OperationActive));
        }

        [Test]
        public void EscC4_SelectedIdle_Deselects()
        {
            Assert.AreEqual(EscAction.DeselectUnit,
                InteractionRules.ResolveEsc(false, false, InteractionState.SelectedIdle));
        }

        [Test]
        public void EscC5_FreeCamera_OpensBackConfirm()
        {
            Assert.AreEqual(EscAction.OpenBackConfirm,
                InteractionRules.ResolveEsc(false, false, InteractionState.FreeCamera));
            // 执行中不归 Esc 层管（落定由活动性判定驱动），兜底也是退出确认
            Assert.AreEqual(EscAction.OpenBackConfirm,
                InteractionRules.ResolveEsc(false, false, InteractionState.Executing));
        }

        // ------------------------------------------------------------------
        // 相机归属（相机行为契约 #1 的纯函数形式）
        // ------------------------------------------------------------------

        [Test]
        public void CameraOrbit_FreeCameraSelectedIdleAndOperationActive()
        {
            Assert.IsTrue(InteractionRules.CameraAcceptsOrbit(InteractionState.FreeCamera));
            Assert.IsTrue(InteractionRules.CameraAcceptsOrbit(InteractionState.SelectedIdle));
            Assert.IsTrue(InteractionRules.CameraAcceptsOrbit(InteractionState.OperationActive),
                "操作中开放右键拖拽转方位（瞄准观察;焦点锁定不变）");
            Assert.IsFalse(InteractionRules.CameraAcceptsOrbit(InteractionState.Executing),
                "执行跟随态封闭");
        }

        [Test]
        public void CameraPanZoomCenter_OpenExceptExecuting()
        {
            foreach (InteractionState open in new[]
            {
                InteractionState.FreeCamera, InteractionState.SelectedIdle, InteractionState.OperationActive,
            })
            {
                Assert.IsTrue(InteractionRules.CameraPanAllowed(open), open + " 应允许镜头平移");
                Assert.IsTrue(InteractionRules.CameraZoomAllowed(open), open + " 应允许滚轮缩放");
                Assert.IsTrue(InteractionRules.CameraCenterAllowed(open), open + " 应允许居中请求");
                Assert.IsTrue(InteractionRules.CameraOverviewAllowed(open), open + " 应允许远景切换");
            }

            Assert.IsFalse(InteractionRules.CameraPanAllowed(InteractionState.Executing), "Executing 不应平移");
            Assert.IsFalse(InteractionRules.CameraZoomAllowed(InteractionState.Executing), "Executing 不应缩放");
            Assert.IsFalse(InteractionRules.CameraCenterAllowed(InteractionState.Executing), "Executing 不应居中");
            Assert.IsFalse(InteractionRules.CameraOverviewAllowed(InteractionState.Executing), "Executing 不应切远景");
        }

        [Test]
        public void ResolveCameraCenterTarget_SelectedWinsOverActing()
        {
            Assert.AreEqual(CameraCenterTarget.SelectedUnit,
                InteractionRules.ResolveCameraCenterTarget(hasSelectedUnit: true, hasActingUnit: true));
            Assert.AreEqual(CameraCenterTarget.SelectedUnit,
                InteractionRules.ResolveCameraCenterTarget(true, false));
            Assert.AreEqual(CameraCenterTarget.ActingUnit,
                InteractionRules.ResolveCameraCenterTarget(false, true));
            Assert.AreEqual(CameraCenterTarget.None,
                InteractionRules.ResolveCameraCenterTarget(false, false));
        }

        [Test]
        public void OperationActiveFlag_MatchesState()
        {
            Assert.IsTrue(InteractionRules.IsOperationActive(InteractionState.OperationActive));
            Assert.IsFalse(InteractionRules.IsOperationActive(InteractionState.SelectedIdle));
            Assert.IsFalse(InteractionRules.IsOperationActive(InteractionState.FreeCamera));
        }

        [Test]
        public void AutoOverview_OnlyEnabledForLongRangeWeapons()
        {
            Assert.IsFalse(InteractionRules.ShouldAutoOverview(false, Data.WeaponId.Cannon), "跳跃不强制切远景");
            Assert.IsFalse(InteractionRules.ShouldAutoOverview(true, Data.WeaponId.Cannonball), "标准炮弹保持当前视野");
            Assert.IsFalse(InteractionRules.ShouldAutoOverview(true, Data.WeaponId.WoodenCrate), "近距放置不切远景");

            Assert.IsTrue(InteractionRules.ShouldAutoOverview(true, Data.WeaponId.Cannon));
            Assert.IsTrue(InteractionRules.ShouldAutoOverview(true, Data.WeaponId.Anchor));
            Assert.IsTrue(InteractionRules.ShouldAutoOverview(true, Data.WeaponId.Seagull));
            Assert.IsTrue(InteractionRules.ShouldAutoOverview(true, Data.WeaponId.TidalWave));
            Assert.IsTrue(InteractionRules.ShouldAutoOverview(true, Data.WeaponId.ParachuteBomb));
            Assert.IsTrue(InteractionRules.ShouldAutoOverview(true, Data.WeaponId.VoodooDoll));
        }
    }
}
