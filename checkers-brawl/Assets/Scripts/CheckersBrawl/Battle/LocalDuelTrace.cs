using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>只订阅本次主动开启的对局。日志损坏、锁定或磁盘写满不影响游戏。</summary>
    public sealed class LocalDuelTrace : MonoBehaviour
    {
        sealed class Travel
        {
            public Vector3 From;
            public Vector3 Last;
            public bool Moving;
            public float Highest;
            public int StableFrames;
        }

        static bool _consumed;
        static LocalDuelTrace _current;
        public static bool MenuProbeBattlePassed { get; private set; }
        readonly Dictionary<int, Travel> _travel = new Dictionary<int, Travel>();
        BattleController _battle;
        StreamWriter _writer;
        float _start;
        bool _hooked;
        bool _hasResult;
        bool _redUsedItem;
        bool _blueActed;
        Vector3? _crate;
        int _turn;
        int _seq;

        internal static void TryAttach(BattleController battle)
        {
            if (_consumed || !LocalDuel.TryGet(out string key, out int level)) return;
            _consumed = true;
            if (battle == null || battle.LevelNumber != level || battle.IsPlayerRunBattle ||
                battle.GetTeam(0).AiControlled || !battle.GetTeam(1).AiControlled) return;
            var trace = battle.gameObject.AddComponent<LocalDuelTrace>();
            trace._battle = battle;
            trace._start = Time.fixedTime;
            try
            {
                string dir = LocalDuel.Folder(key);
                Directory.CreateDirectory(dir);
                var stream = new FileStream(Path.Combine(dir, "battle.tsv"), FileMode.CreateNew,
                    FileAccess.Write, FileShare.Read);
                trace._writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
                trace._writer.WriteLine("seq\tseconds\tturn\tevent\tteam\tunit\thp\tx\ty\tz\tdetail");
                _current = trace;
                trace.Row("begin", null, $"id={key} level={level} version={Application.version} build={Application.buildGUID} " +
                    $"utc={DateTime.UtcNow:O} red={(LocalDuel.IsProbe ? "probe" : "human")} blue=cpu");
                trace.Connect();
                if (LocalDuel.IsProbe) trace.StartCoroutine(trace.Probe());
            }
            catch (Exception e)
            {
                trace.Close("write-error");
                Debug.LogWarning("[LocalDuel] 无法记录本局：" + e.GetType().Name);
                if (LocalDuel.IsProbe) Application.Quit(41);
            }
        }

        static string F(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => F(v.x) + "," + F(v.y) + "," + F(v.z);
        static Vector3 Feet(CrewBase c) => c.PhysicsCenter - Vector3.up * c.WorldHalfExtents.y;

        static string Inventory(CrewBase unit)
        {
            var seen = new HashSet<WeaponId>();
            var result = new StringBuilder();
            var stock = unit.Inventory;
            for (int i = 0; i < stock.Count; i++)
            {
                if (!stock.TryGetWeaponAt(i, out var id) || !seen.Add(id)) continue;
                if (result.Length > 0) result.Append(',');
                int count = stock.CountUses(id);
                result.Append(id).Append(':').Append(count == int.MaxValue ? "inf" : count.ToString());
            }
            return result.ToString();
        }

        void Row(string evt, CrewBase c = null, string detail = "")
        {
            if (_writer == null) return;
            string actor = "-\t-\t-\t-\t-\t-";
            if (c != null)
            {
                Vector3 p = Feet(c);
                actor = $"{c.TeamIndex}\t{c.CrewId}\t{c.Health}\t{F(p.x)}\t{F(p.y)}\t{F(p.z)}";
            }
            string data = detail.Replace('\t',' ').Replace('\n',' ').Replace('\r',' ');
            try
            {
                _writer.WriteLine($"{++_seq}\t{F(Time.fixedTime - _start)}\t{_turn}\t{evt}\t{actor}\t{data}");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LocalDuel] 已停止记录：" + e.GetType().Name);
                Close(null);
            }
        }

        void Connect()
        {
            if (_writer == null) return;
            _hooked = true;
            EventBus.Subscribe(BattleEvents.TurnStarted, Turn);
            EventBus.Subscribe(BattleEvents.ActionSelected, ActionTaken);
            EventBus.Subscribe(BattleEvents.CrewDamaged, Hit);
            EventBus.Subscribe(BattleEvents.CrewDied, Out);
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, Impact);
            EventBus.Subscribe(BattleEvents.DyeBottleImpact, Dye);
            EventBus.Subscribe(BattleEvents.MatchFinished, Finish);
            if (_battle.Supplies != null)
            {
                _battle.Supplies.Revealed += OpenCrate;
                _battle.Supplies.Received += Receive;
            }
            foreach (var c in _battle.AllCrews)
            {
                if (c == null) continue;
                var foot = Feet(c);
                _travel[c.CrewId] = new Travel { From = foot, Last = foot, Highest = foot.y };
                Row("spawn", c, "items=" + Inventory(c));
            }
        }

        CrewBase ById(int id)
        {
            foreach (CrewBase c in _battle.AllCrews)
                if (c != null && c.CrewId == id) return c;
            return null;
        }

        static string Landing(Vector3 start, Vector3 end, float top)
        {
            string band = end.y < start.y - .35f ? "lower" : end.y > start.y + .35f ? "higher" : "same-height";
            return $"from={V(start)} move={V(end - start)} peak={F(top)} band={band}";
        }

        void FixedUpdate()
        {
            if (_writer == null || _battle == null) return;
            foreach (var c in _battle.AllCrews)
            {
                if (c == null || !c.Alive || !_travel.TryGetValue(c.CrewId, out var leg)) continue;
                var foot = Feet(c);
                if (!c.IsGrounded || (leg.Last - foot).sqrMagnitude > .0001f)
                {
                    if (!leg.Moving)
                    {
                        leg.Moving = true;
                        leg.From = leg.Last;
                        leg.Highest = leg.Last.y;
                        Row("depart", c, $"from={V(leg.From)} velocity={V(c.CurrentVelocity)}");
                    }
                    leg.Highest = Mathf.Max(leg.Highest, foot.y);
                    leg.StableFrames = 0;
                }
                else if (leg.Moving && ++leg.StableFrames >= 2)
                {
                    leg.Moving = false;
                    string surface = Physics.Raycast(foot + Vector3.up * .3f, Vector3.down, out var hit, .7f,
                        _battle.GroundLayerMask, QueryTriggerInteraction.Ignore) ? hit.collider.name : "unresolved";
                    Row("land", c, Landing(leg.From, foot, leg.Highest) + " surface=" + surface);
                }
                leg.Last = foot;
            }
            var supply = _battle.Supplies;
            if (supply == null || !supply.Armed)
            {
                if (_crate.HasValue) Row("crate-gone", null, "last=" + V(_crate.Value));
                _crate = null;
            }
            else if (!_crate.HasValue || (supply.Floor - _crate.Value).sqrMagnitude >= 1f)
            {
                Row(_crate.HasValue ? "crate-moved" : "crate", null, "floor=" + V(supply.Floor));
                _crate = supply.Floor;
            }
        }

        void Turn(TurnStartedPayload p)
        {
            ++_turn;
            Row("turn", null, $"side={_battle.CurrentTeam?.TeamIndex} count={p.TotalTurnsTaken}");
            foreach (var c in _battle.AllCrews)
                if (c != null && c.Alive) Row("position", c, "items=" + Inventory(c));
        }

        internal static void Paid(CrewBase c, WeaponId id)
        {
            if (_current == null || _current._writer == null || _current.ById(c.CrewId) != c) return;
            _current.Row("spend", c, $"item={id} remaining={c.Inventory.CountUses(id)}");
        }
        // 只记录游戏已经承认的状态变化，不采集输入，也不从未投放猜测玩家意图。
        internal static void Gull(CrewBase owner, string phase, Vector3 point)
        {
            if (_current == null || _current._writer == null || owner == null ||
                _current.ById(owner.CrewId) != owner) return;
            _current.Row("gull", owner, $"stage={phase} at={V(point)}");
        }

        void ActionTaken(ActionSelectedPayload p)
        {
            var unit = ById(p.CrewId);
            if (p.TeamIndex == 0 && p.Kind == BattleActionKind.UseWeapon) _redUsedItem = true;
            if (p.TeamIndex == 1 && (p.Kind == BattleActionKind.UseWeapon || p.Kind == BattleActionKind.ThrowSelf)) _blueActed = true;
            Row("action", unit, p.Kind + (unit == null ? "" : " velocity=" + V(unit.CurrentVelocity)));
        }
        void Hit(CrewDamagedPayload p) => Row("hit", ById(p.CrewId), "damage=" + F(p.Damage) + " remaining=" + p.Health);
        void Impact(ProjectileDetonatedPayload p) => Row("impact", null, $"item={p.Weapon} at={V(p.Position)}");
        void Dye(DyeBottleImpactPayload p)
        {
            string paint = p.PaintPoint is Vector3 point ? V(point) : "-";
            Row("dye", p.CrewId >= 0 ? ById(p.CrewId) : null,
                $"contact={p.ContactKind} at={V(p.Position)} direct={p.Damage} paint={paint}");
        }
        void Out(CrewDiedPayload p)
        {
            var unit = ById(p.CrewId);
            string cause = unit == null ? "unknown" : unit.WentOutOfBounds ? "boundary" :
                unit.EnteredWater ? "water" : unit.Drowned ? "fall" : "health";
            string movement = "";
            if (unit != null && _travel.TryGetValue(p.CrewId, out var leg))
                movement = " " + Landing(leg.Moving ? leg.From : leg.Last, Feet(unit), leg.Highest);
            Row("out", unit, "reason=" + cause + movement);
        }
        void OpenCrate(CrewBase unit, IReadOnlyList<WeaponId> items) =>
            Row("open", unit, "items=" + string.Join(",", items));
        void Receive(CrewBase unit, IReadOnlyList<WeaponId> items) =>
            Row("receive", unit, "items=" + string.Join(",", items) + " inventory=" + Inventory(unit));
        void Finish(MatchFinishedPayload p)
        {
            _hasResult = true;
            Row("result", null, $"outcome={(MatchOutcome)p.Outcome} score={p.Score} blueAI={p.Team1IsAi}");
            Close(null);
        }

        void Close(string reason)
        {
            if (_hooked)
            {
                _hooked = false;
                EventBus.Unsubscribe(BattleEvents.TurnStarted, Turn);
                EventBus.Unsubscribe(BattleEvents.ActionSelected, ActionTaken);
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, Hit);
                EventBus.Unsubscribe(BattleEvents.CrewDied, Out);
                EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, Impact);
                EventBus.Unsubscribe(BattleEvents.DyeBottleImpact, Dye);
                EventBus.Unsubscribe(BattleEvents.MatchFinished, Finish);
                if (_battle != null && _battle.Supplies != null)
                {
                    _battle.Supplies.Revealed -= OpenCrate;
                    _battle.Supplies.Received -= Receive;
                }
            }
            if (reason != null && _writer != null) Row("aborted", null, reason);
            var old = _writer;
            _writer = null;
            if (_current == this) _current = null;
            try { old?.Dispose(); } catch (IOException) { }
        }
        void OnDestroy() => Close("left-scene");
        void OnApplicationQuit() => Close("quit");

        // 无头发布包探针走和玩家相同的选棋/发令 API；不修改队伍归属、物理结果、生命或判胜。
        // 三个独立条件（无头 + 专用键前缀 + 显式参数）在 LocalDuel.IsProbe；正常试玩永远不会调用。
        IEnumerator Probe()
        {
            var input = FindObjectOfType<BattleInteractionController>();
            if (LocalDuelSnowOrbit.Requested(_battle))
            {
                bool renderEvidenceValid = false;
                string folder = LocalDuel.TryGet(out var key, out _) ? LocalDuel.Folder(key) : "";
                yield return LocalDuelSnowOrbit.Run(_battle, input, folder, ready => renderEvidenceValid = ready);
                if (!renderEvidenceValid)
                {
                    Application.Quit(45);
                    yield break;
                }
            }
            float deadline = Time.realtimeSinceStartup + 110f;
            float scale = Time.timeScale;
            Time.timeScale = 4f;
            yield return new WaitForSeconds(.8f);
            while (!_hasResult && Time.realtimeSinceStartup < deadline)
            {
                var side = _battle.CurrentTeam;
                if (side == null || side.AiControlled || side.IsTurnComplete || _battle.IsAnythingActive()
                    || input == null || _battle.IsMatchOver || input.State == InteractionState.Executing)
                {
                    yield return null;
                    continue;
                }

                var actor = side.FirstAlive();
                if (actor == null || input.SelectedCharacter != actor && !input.SelectUnit(actor))
                {
                    yield return null;
                    continue;
                }
                if (!_redUsedItem)
                {
                    var target = _battle.GetTeam(1).FirstAlive();
                    if (target == null || !BattleApi.SelectWeapon((int)WeaponId.Cannonball)) break;
                    input.ReviewPointAimWorldTarget = target.transform.position;
                    yield return null;
                    yield return null;
                    BattleApi.ConfirmOperation();
                    input.ReviewPointAimWorldTarget = null;
                }
                else BattleApi.EndGo();
                yield return null;
            }
            Time.timeScale = scale;
            yield return new WaitForSecondsRealtime(1.25f);
            bool passed = _hasResult && _blueActed && _redUsedItem;
            Debug.Log($"[LocalDuel] probe success={passed} result={_hasResult} humanAction={_redUsedItem} cpu={_blueActed}");
            if (!passed || SceneLoader.Instance == null)
            {
                Application.Quit(42);
                yield break;
            }
            // 返回的发起者随战场卸载。使用跨场存续对象等候真实完成，不靠固定延时判成功。
            if (LocalDuel.IsMenuProbe)
            {
                MenuProbeBattlePassed = true;
                yield break; // 由跨场景的现役菜单探针点结算返回，不直接发布 GoBack。
            }
            SceneLoader.Instance.StartCoroutine(ProbeReturn(SceneLoader.Instance));
        }

        static IEnumerator ProbeReturn(SceneLoader loader)
        {
            EventBus.Publish(SceneEvents.GoBack);
            float deadline = Time.realtimeSinceStartup + 14f;
            while (loader.IsLoading && Time.realtimeSinceStartup < deadline) yield return null;
            yield return null;
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool ok = scene == SceneNames.MainMenu && loader.StackDepth == 0 && !loader.IsLoading;
            Debug.Log($"[LocalDuel] back={scene} history={loader.StackDepth} success={ok}");
            Application.Quit(ok ? 0 : 43);
        }
    }
}
