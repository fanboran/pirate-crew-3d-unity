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
        readonly BattleAiTurnPlanner _ai = new BattleAiTurnPlanner();
        readonly List<BattleAiActor> _aiActors = new List<BattleAiActor>(8);
        readonly List<BattleAiTarget> _aiEnemies = new List<BattleAiTarget>(8);
        readonly List<BattleAiFieldOption> _aiFields = new List<BattleAiFieldOption>(8);
        bool _aiRepositioned;
        readonly BattleAiRepeatPressure[] _aiRepeat =
            { new BattleAiRepeatPressure(), new BattleAiRepeatPressure() };
        readonly List<BattleAiRepeatPressure.Pawn> _aiBoard = new List<BattleAiRepeatPressure.Pawn>(8);
        // Hold an already validated move briefly so the camera can establish the actual actor.
        // This is not a new opportunity to plan, change inventory, or consume an action.
        const int PrepareSteps = 10;
        BattleAiPlan? _preparing;
        int _prepareRemaining;
        readonly List<Vector3> _coinTargets = new List<Vector3>(8);
        readonly List<Vector3> _coinAllies = new List<Vector3>(8);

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
            if (!_started || (battle != null && battle.Supplies?.Busy == true))
                return;
            _inactivityFrames = 0;
            EndTeamTurn();
        }

        void OnEnable()
        {
            EventBus.Subscribe(BattleEvents.ThrowBegan, OnThrowBegan);
            EventBus.Subscribe(BattleEvents.ThrowResolved, OnThrowResolved);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe(BattleEvents.ThrowBegan, OnThrowBegan);
            EventBus.Unsubscribe(BattleEvents.ThrowResolved, OnThrowResolved);
            foreach (var history in _aiRepeat) history.Clear();
        }

        void OnThrowBegan(ThrowFeedbackPayload shot)
        {
            if (_currentTeam?.AiControlled == true && _currentTeam.TeamIndex == shot.TeamIndex)
                _aiRepeat[shot.TeamIndex].Started(shot);
        }

        void OnThrowResolved(ThrowFeedbackPayload shot)
        {
            if (_currentTeam?.AiControlled == true && _currentTeam.TeamIndex == shot.TeamIndex)
                _aiRepeat[shot.TeamIndex].Resolved(shot);
        }

        void ReadAiBoard()
        {
            _aiBoard.Clear();
            foreach (var pawn in battle.AllCrews)
                if (pawn != null && pawn.Alive)
                    _aiBoard.Add(new BattleAiRepeatPressure.Pawn(
                        pawn.CrewId, pawn.TeamIndex, pawn.Health, pawn.transform.position));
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
                // A platform, ongoing effect or pickup moved the board. Do not fire a stale plan.
                _preparing = null;
                _inactivityFrames = 0;
                return;
            }

            if (_preparing.HasValue)
            {
                var plan = _preparing.Value;
                var actor = _currentTeam.SelectedCharacter;
                if (!_currentTeam.AiControlled || !autoResolveAiTurns || _currentTeam.IsTurnComplete ||
                    actor == null || !actor.Alive || actor.CrewId != plan.CrewId)
                {
                    _preparing = null;
                    _inactivityFrames = 0;
                    return;
                }
                if (--_prepareRemaining > 0) return;
                _preparing = null;
                _inactivityFrames = 0;
                if (!ExecutePreparedAction(actor, plan))
                {
                    actor.MarkEndGo();
                    EndTeamTurn();
                }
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

        /// <summary>回合未完成：AI 自主选人行动，人类队继续等待输入。</summary>
        void ContinueTurn()
        {
            if (!_currentTeam.AiControlled || !autoResolveAiTurns)
                return;

            if (TryExecuteAiAction())
                return;

            _currentTeam.SelectedCharacter?.MarkEndGo();
            EndTeamTurn();
        }

        bool TryExecuteAiAction()
        {
            CrewBase acting = _currentTeam.SelectedCharacter;
            if (acting != null && acting.CoinThrowsRemaining > 0)
                return TryContinueAiCoins(acting);

            _aiActors.Clear();
            _aiEnemies.Clear();
            var members = _currentTeam.Characters;
            for (int i = 0; i < members.Count; i++)
            {
                CrewBase crew = members[i];
                if (crew == null || !crew.Alive)
                    continue;
                _aiActors.Add(new BattleAiActor(crew.CrewId, crew.transform.position, crew.PhysicsCenter,
                    crew.WorldHalfExtents, crew.Inventory, crew.IsGrounded && crew.CurrentAction.CanThrow,
                    crew.CurrentAction.CanShoot, battle.HasCrown(crew)));
            }

            BattleTeam enemy = battle.GetTeam(1 - _currentTeam.TeamIndex);
            if (enemy == null) return false;
            for (int i = 0; i < enemy.Characters.Count; i++)
            {
                CrewBase crew = enemy.Characters[i];
                if (crew != null && crew.Alive)
                    _aiEnemies.Add(new BattleAiTarget(crew.transform.position, crew.Health, crew.MaxHealth,
                        battle.HasCrown(crew), crew.CrewId));
            }

            CrewBase selected = _currentTeam.SelectedCharacter;
            int? locked = selected != null && (_aiRepositioned || !TurnRules.CanSwitchSelection(selected.CurrentAction))
                ? selected.CrewId : (int?)null;
            // 正式目标只来自现场可见的冠；热座两队均由人控制，不进入此 AI 执行点。
            bool blue = _currentTeam.TeamIndex == CrewCatalog.BlueTeamIndex;
            var objective = new BattleAiObjective(
                huntCrown: blue ? battle.Objective.GuardFirst : battle.Objective.EnemyCrowns > 0,
                protectCrown: blue ? battle.Objective.EnemyCrowns > 0 : battle.Objective.GuardFirst);
            BattleAiPlan? supply = null;
            if (!locked.HasValue && !_aiRepositioned && battle.Supplies != null &&
                battle.Supplies.TryJump(_currentTeam, out var reachable))
                supply = reachable;
            _aiFields.Clear();
            if (!battle.IsFieldWeaponActive)
            {
                for (int i = 0; i < members.Count; i++)
                {
                    CrewBase crew = members[i];
                    if (crew == null || !crew.Alive || (locked.HasValue && crew.CrewId != locked.Value))
                        continue;
                    AddFieldCandidate(crew, WeaponId.Anchor, members);
                    AddFieldCandidate(crew, WeaponId.TidalWave, members);
                    if (battle.TryPlanGull(crew, out Vector3 flight, out float gullScore))
                        _aiFields.Add(new BattleAiFieldOption(crew.CrewId, WeaponId.Seagull, flight, gullScore));
                }
            }
            BattleAiRepeatPressure.Evidence? repeat = null;
            if (!locked.HasValue && !_aiRepositioned)
            {
                ReadAiBoard();
                repeat = _aiRepeat[_currentTeam.TeamIndex].Get(_aiBoard);
            }
            if (!_ai.TryPlan(_aiActors, _aiEnemies, battle.PhysicsWorld, locked, !_aiRepositioned,
                    objective, supply, _aiFields, out var plan, repeat))
                return false;

            for (int i = 0; i < members.Count; i++)
            {
                CrewBase crew = members[i];
                if (crew == null || !crew.Alive || crew.CrewId != plan.CrewId) continue;
                if (!battle.SelectCharacter(crew)) return false;

                _preparing = plan;
                _prepareRemaining = PrepareSteps;
                EventBus.Publish(BattleEvents.AiActionPreparing, crew.CrewId);
                return true;
            }
            return false;
        }

        bool ExecutePreparedAction(CrewBase crew, BattleAiPlan plan)
        {
            // The real field action owns its inventory payment, action marker and broadcast.
            if (plan.Kind == BattleAiActionKind.FieldWeapon)
                return plan.Weapon == WeaponId.Seagull ? battle.TryStartGullDelivery(crew, plan.FieldAim)
                    : battle.TryUseFieldWeapon(crew, plan.Weapon, plan.FieldAim);

            BattleActionKind action;
            if (plan.Kind == BattleAiActionKind.Jump)
            {
                if (!crew.IsGrounded || !crew.CurrentAction.CanThrow) return false;
                Vector3 departure = crew.PhysicsCenter;
                crew.ApplyLaunchVelocity(plan.Velocity);
                crew.MarkThrowSelf();
                if (plan.IsDetour) _ai.RecordExecutedDetour(crew.CrewId, departure);
                _aiRepositioned = true;
                action = BattleActionKind.ThrowSelf;
            }
            else
            {
                if (!crew.CurrentAction.CanShoot || !crew.Inventory.EquipFirst(plan.Weapon))
                    return false;
                Vector3 origin = StandardThrowRules.ThrowOrigin(crew.transform.position);
                if (plan.Weapon == WeaponId.PiecesOfEight)
                {
                    if (!battle.TryThrowCoin(crew, origin, plan.Velocity)) return false;
                }
                else
                {
                    if (!crew.MarkUseWeapon(out WeaponId used)) return false;
                    if (used == WeaponId.Cannonball)
                    {
                        ReadAiBoard();
                        _aiRepeat[crew.TeamIndex].Begin(crew.CrewId, crew.TeamIndex, _aiBoard);
                    }
                    if (battle.SpawnWeaponProjectiles(WeaponCatalog.Get(used), crew, origin, plan.Velocity) == 0)
                        return false;
                }
                action = BattleActionKind.UseWeapon;
            }

            battle.NotifyActionSelected(crew, action);
            EventBus.Publish(BattleEvents.ShotReleased, plan.Velocity.magnitude);
            return true;
        }

        bool TryContinueAiCoins(CrewBase owner)
        {
            if (!owner.IsGrounded) return false;

            _coinTargets.Clear();
            _coinAllies.Clear();
            foreach (CrewBase unit in battle.AllCrews)
            {
                if (unit == null || !unit.Alive || unit == owner) continue;
                (unit.TeamIndex == owner.TeamIndex ? _coinAllies : _coinTargets).Add(unit.transform.position);
            }

            // 等上一枚落定后才重算现场，不继承一发永远有效的坐标。没有安全真解就直接收手。
            Vector3 position = owner.transform.position;
            int trajectories = 24, steps = 1400;
            if (!BattleAiRules.TryPlanThrow(position, owner.CrewId, _coinTargets, _coinAllies, battle.PhysicsWorld,
                    WeaponCatalog.Get(WeaponId.PiecesOfEight), null, ref trajectories, ref steps,
                    out var velocity, out _, out _, out _) ||
                !battle.TryThrowCoin(owner, StandardThrowRules.ThrowOrigin(position), velocity))
                return false;

            battle.NotifyActionSelected(owner, BattleActionKind.UseWeapon);
            EventBus.Publish(BattleEvents.ShotReleased, velocity.magnitude);
            return true;
        }

        void AddFieldCandidate(CrewBase owner, WeaponId id, IReadOnlyList<CrewBase> allies)
        {
            if (!battle.TryPlanFieldWeapon(owner, id, out Vector3 aim, out float score) ||
                !battle.TryPreviewFieldWeapon(owner, id, aim, out var geometry))
                return;
            for (int i = 0; i < allies.Count; i++)
            {
                CrewBase ally = allies[i];
                if (ally == null || !ally.Alive || !battle.HasCrown(ally)) continue;
                bool harmsOwnCrown = id == WeaponId.Anchor
                    ? FieldWeaponRules.IntersectsAnchor(geometry, ally.PhysicsCenter, ally.WorldHalfExtents)
                    : FieldWeaponRules.IntersectsWave(geometry, 0f, geometry.Length,
                        ally.PhysicsCenter, ally.WorldHalfExtents);
                // A kill elsewhere cannot justify sweeping away the objective we must defend.
                if (harmsOwnCrown) return;
            }
            _aiFields.Add(new BattleAiFieldOption(owner.CrewId, id, aim, score));
        }

        /// <summary>§3.2 finishTurn + §3.3 回合交替。</summary>
        void EndTeamTurn()
        {
            if (_currentTeam == null)
                return;

            _preparing = null;
            int endedNumber = _currentTeam.Number;
            if (_currentTeam.AiControlled && battle != null)
            {
                ReadAiBoard();
                _aiRepeat[_currentTeam.TeamIndex].Complete(_aiBoard, battle.PhysicsWorld);
            }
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
            _aiRepositioned = false;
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
