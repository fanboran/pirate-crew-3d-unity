using System;
using System.Collections.Generic;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 回合驱动器（MonoBehaviour 薄壳，规则在 <see cref="BattleFlowRules"/> / <see cref="TurnRules"/>）。
    ///
    /// 【对应章节】§3.1（主循环 inactivity 计数 + <c>inactivity &gt; 10</c> 两路分支）、
    ///             §3.2（startTurn / continueTurn / finishTurn；回合开始不自动迁镜）、
    ///             §3.3（回合交替）。
    ///
    /// 【推进链】把推进链真正接上：
    /// <c>FixedUpdate</c> 累计 inactivity → 超阈值按 isTurnComplete 分路 → <c>EndTeamTurn</c> → 下一队 <c>BeginTeamTurn</c>。
    ///
    /// 【inactivity 语义】原版任何"有事发生"都会清零计数（角色在动 / 武器在飞 / 当前队未选角色等）。
    /// 本实现：<see cref="BattleController.IsAnythingActive"/> 为 true 即清零；
    /// 人类队尚未选角色时视为等待输入，始终清零（对应 §3.1 "Team.advance（当前队且未选角色）清零"）。
    ///
    /// 【计时口径（审计 代码审计报告 §一.2）】原版的"帧"是 Flash 25fps 帧；工程在
    /// <c>BattleController.ApplyPhysicsConvention</c> 把 <c>fixedDeltaTime</c> 设为 0.04s（25Hz）
    /// 对齐该口径。inactivity 一律在 <c>FixedUpdate</c> 里计数——放渲染帧 Update
    /// 会让回合节奏随刷新率漂移（60fps 下阈值 10 帧 = 0.167s，是原版 0.4s 的 2.4 倍快）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TurnManager : MonoBehaviour
    {
        /// <summary>当前队回合开始（参数：队伍编号 1/2）。</summary>
        public event Action<int> TurnStarted;

        /// <summary>当前队回合结束（参数：队伍编号 1/2）。</summary>
        public event Action<int> TurnEnded;

        [Header("组装引用（场景内直连）")]
        [SerializeField] BattleController battle;

        [Header("推进参数")]
        [Tooltip("inactivity 阈值（§3.1 = 10，严格大于才推进）。")]
        [SerializeField] int inactivityThreshold = BattleFlowRules.InactivityThreshold;

        [Tooltip("兜底：AI 队回合无决策时自动结束，保证回合循环不卡死。")]
        [SerializeField] bool autoResolveAiTurns = true;

        int _inactivityFrames;
        bool _started;
        BattleTeam _currentTeam;

        /// <summary>当前行动队伍。</summary>
        public BattleTeam CurrentTeam => _currentTeam;

        /// <summary>当前 inactivity 帧数。</summary>
        public int InactivityFrames => _inactivityFrames;

        /// <summary>是否已开始。</summary>
        public bool Started => _started;

        /// <summary>由 <see cref="BattleController.Start"/> 调用：从 teamIndex 0 开始第一回合。</summary>
        public void StartBattle()
        {
            if (_started || battle == null)
                return;

            _started = true;
            BeginTeamTurn(battle.GetTeam(0));
        }

        /// <summary>供外部（角色选择 / 拖拽 / 物理事件）清零 inactivity。</summary>
        public void NotifyActivity()
        {
            _inactivityFrames = 0;
        }

        /// <summary>主动结束当前队回合（玩家点 end go / 测试用）。</summary>
        public void RequestEndTurn()
        {
            if (!_started)
                return;
            _inactivityFrames = 0;
            EndTeamTurn();
        }

        void FixedUpdate()
        {
            // 暂停（timeScale=0）时 FixedUpdate 本就停跑，此守卫兜底非 timeScale 型暂停。
            if (BattlePause.IsPaused)
                return;

            if (!_started || _currentTeam == null || battle == null)
                return;

            // 对局已结束：不再推进。
            if (battle.IsMatchOver)
                return;

            // 1) 有任何"活动"（角色在动/瞄准中）→ 清零，不推进。
            if (battle.IsAnythingActive())
            {
                _inactivityFrames = 0;
                return;
            }

            // 2) 人类队尚未选角色：等待输入，不计 inactivity（原版 Team.advance 会持续清零）。
            if (!_currentTeam.AiControlled && _currentTeam.SelectedCharacter == null)
                return;

            // 3) 累计空闲帧并按 §3.1 分两路。
            _inactivityFrames++;
            TurnAdvanceDecision decision = BattleFlowRules.DecideAdvance(
                _inactivityFrames, _currentTeam.IsTurnComplete, inactivityThreshold);

            if (decision == TurnAdvanceDecision.Wait)
                return;

            _inactivityFrames = 0;   // 原版：进入分支即清零
            if (decision == TurnAdvanceDecision.AdvanceTurn)
                EndTeamTurn();
            else
                ContinueTurn();
        }

        /// <summary>§3.2 continueTurn：同一角色继续第 2 个动作（AI 队先尝试智能瞄准抛投，无解才收尾）。</summary>
        void ContinueTurn()
        {
            if (_currentTeam.AiControlled && autoResolveAiTurns)
            {
                CrewBase pick = _currentTeam.SelectedCharacter ?? _currentTeam.FirstAlive();
                if (pick == null)
                {
                    EndTeamTurn();
                    return;
                }

                if (_currentTeam.SelectedCharacter == null)
                    _currentTeam.Select(pick, again: false);

                if (pick.CurrentAction.CanShoot && TryExecuteAiAttack(pick))
                    return;

                pick.MarkEndGo();
                EndTeamTurn();
                return;
            }

            // 人类玩家：角色还有动作（canThrow/canShoot 至少一个为 true），等其继续操作，不强制推进。
        }

        bool TryExecuteAiAttack(CrewBase shooter)
        {
            if (battle == null || shooter == null || !shooter.Alive || shooter.Inventory == null)
                return false;

            // 从背包挑选一把已接通投掷链的可玩武器
            WeaponId chosenWeapon = default;
            bool hasWeapon = false;
            if (shooter.Inventory.TryGetEquipped(out WeaponId eq) && WeaponAvailability.IsPlayable(eq))
            {
                chosenWeapon = eq;
                hasWeapon = true;
            }
            else
            {
                for (int i = 0; i < shooter.Inventory.Count; i++)
                {
                    if (shooter.Inventory.TryGetWeaponAt(i, out WeaponId candidate)
                        && WeaponAvailability.IsPlayable(candidate)
                        && shooter.Inventory.EquipFirst(candidate))
                    {
                        chosenWeapon = candidate;
                        hasWeapon = true;
                        break;
                    }
                }
            }

            if (!hasWeapon)
                return false;

            BattleTeam enemyTeam = battle.GetTeam(1 - _currentTeam.TeamIndex);
            var enemyPos = new List<Vector3>(6);
            if (enemyTeam != null)
            {
                for (int i = 0; i < enemyTeam.Characters.Count; i++)
                {
                    CrewBase c = enemyTeam.Characters[i];
                    if (c != null && c.Alive)
                        enemyPos.Add(c.transform.position);
                }
            }

            var allyPos = new List<Vector3>(6);
            for (int i = 0; i < _currentTeam.Characters.Count; i++)
            {
                CrewBase c = _currentTeam.Characters[i];
                if (c != null && c.Alive && c != shooter)
                    allyPos.Add(c.transform.position);
            }

            WeaponStats stats = WeaponCatalog.Get(chosenWeapon);
            float expSize = stats.ExplosionSize > 0f ? stats.ExplosionSize : StandardBombRules.ExplosionSize;
            float blastRadiusWorld = LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(StandardBombRules.ExplosionSize));

            if (!BattleAiRules.TryPlanThrow(
                shooter.transform.position,
                shooter.CrewId,
                enemyPos,
                allyPos,
                battle.PhysicsWorld,
                blastRadiusWorld,
                StandardThrowRules.MaxLaunchSpeed,
                StandardThrowRules.LaunchGravityY,
                out Vector3 launchVel))
            {
                return false;
            }

            if (!shooter.MarkUseWeapon(out WeaponId used))
                return false;

            int spawned = battle.SpawnWeaponProjectiles(
                WeaponCatalog.Get(used),
                shooter,
                StandardThrowRules.ThrowOrigin(shooter.transform.position),
                launchVel);

            if (spawned <= 0)
                return false;

            battle.NotifyActionSelected(shooter, BattleActionKind.UseWeapon);
            EventBus.Publish(BattleEvents.ShotReleased, launchVel.magnitude);
            return true;
        }

        /// <summary>§3.2 finishTurn + §3.3 回合交替。</summary>
        void EndTeamTurn()
        {
            if (_currentTeam == null)
                return;

            int endedNumber = _currentTeam.Number;
            _currentTeam.FinishTurn();

            TurnEnded?.Invoke(endedNumber);
            EventBus.Publish(BattleEvents.TurnEnded, endedNumber);

            // 对局已结束时不再开下一回合（BattleController 会广播 MatchFinished 频道）。
            if (battle != null && battle.IsMatchOver)
                return;

            int nextTeamIndex = BattleFlowRules.NextTeamNumber(endedNumber) - 1;
            BeginTeamTurn(battle.GetTeam(nextTeamIndex));
        }

        /// <summary>§3.2 startTurn：清 selectedCharacter、totalTurnsTaken++、逐角色重置、广播。
        /// 回合开始**不再自动 pan**（镜头只由玩家输入或「居中」按钮改变）。</summary>
        void BeginTeamTurn(BattleTeam team)
        {
            if (team == null)
                return;

            _currentTeam = team;
            _inactivityFrames = 0;

            team.StartTurn();
            battle.ResetTeamForTurnStart(team);

            TurnStarted?.Invoke(team.Number);
            EventBus.Publish(BattleEvents.TurnStarted, new TurnStartedPayload(
                team.Number, team.TotalTurnsTaken));
        }

        /// <summary>
        /// 「居中」按钮的目标单位（沿用原 §3.2 panToCharacter 的选法）：
        /// 首回合优先指挥官，否则选离当前相机焦点最近的角色，最后兜底首个存活。
        /// 回合开始时不再自动 pan——只有玩家显式点「居中」才消费本选法。
        /// </summary>
        public CrewBase PickCenterTarget()
        {
            BattleTeam team = _currentTeam;
            if (team == null)
                return null;

            CrewBase pick = null;

            if (team.TotalTurnsTaken == 1)
                pick = team.Captain();

            if (pick == null && battle != null)
                pick = team.NearestTo(battle.CameraFocusPoint);

            if (pick == null)
                pick = team.FirstAlive();

            return pick;
        }
    }
}
