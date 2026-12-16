using System.Collections.Generic;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>单队最近连续定局的保底炮。预测、未命中、易位和其他动作都不是重复有效结算。</summary>
    public sealed class BattleAiRepeatPressure
    {
        const float PoseToleranceSquared = .25f * .25f;
        const float ImpactToleranceSquared = .85f * .85f;
        const int MaxChip = 5;
        const int MinimumSamples = 2;

        public readonly struct Pawn
        {
            public readonly int Id, Team, Health;
            public readonly Vector3 Pivot;

            public Pawn(int id, int team, int health, Vector3 pivot)
            {
                Id = id;
                Team = team;
                Health = health;
                Pivot = pivot;
            }
        }

        public readonly struct Evidence
        {
            public readonly int Shooter, Victim, Damage;
            public readonly Vector3 Impact;

            internal Evidence(int shooter, int victim, int damage, Vector3 impact)
            {
                Shooter = shooter;
                Victim = victim;
                Damage = damage;
                Impact = impact;
            }

            internal bool Matches(in BattleAiActor actor, in BattleAiTarget target, WeaponId weapon,
                Vector3 predictedImpact, float predictedDamage, BattlePhysicsWorld world)
            {
                // 小伤仍可能刚好补刀，或者使狭台上的目标出局。只给足够安全的旧爆点和新爆点让位。
                return actor.CrewId == Shooter && target.CrewId == Victim && weapon == WeaponId.Cannonball &&
                    target.Health > Mathf.Max(Damage + 3f, predictedDamage + 2f) &&
                    (predictedImpact - Impact).sqrMagnitude <= ImpactToleranceSquared &&
                    !BattleAiTacticalTerrain.ChipCouldChangeFooting(world, target.Pivot, Impact) &&
                    !BattleAiTacticalTerrain.ChipCouldChangeFooting(world, target.Pivot, predictedImpact);
            }
        }

        readonly List<Pawn> _before = new List<Pawn>(8);
        readonly List<Pawn> _lastBoard = new List<Pawn>(8);
        int _shooter = -1, _team, _token, _samples;
        ThrowFeedbackPayload? _result;
        Evidence _last;

        public void Begin(int shooter, int team, IReadOnlyList<Pawn> board)
        {
            _shooter = shooter;
            _team = team;
            _token = 0;
            _result = null;
            Copy(board, _before);
        }

        public void Started(ThrowFeedbackPayload shot)
        {
            if (_shooter == shot.CrewId && _team == shot.TeamIndex && shot.Weapon == WeaponId.Cannonball)
                _token = _token == 0 ? shot.Token : -1;
        }

        public void Resolved(ThrowFeedbackPayload shot)
        {
            if (_shooter == shot.CrewId && _team == shot.TeamIndex && shot.Weapon == WeaponId.Cannonball &&
                _token > 0 && shot.Token == _token)
                _result = shot;
        }

        public void Complete(IReadOnlyList<Pawn> board, BattlePhysicsWorld world)
        {
            var result = _result;
            bool linked = _shooter != -1 && _token > 0;
            _shooter = -1;
            _token = 0;
            _result = null;
            if (!linked || !result.HasValue || result.Value.End != ThrowEndKind.Burst ||
                result.Value.Damage <= 0 || result.Value.Damage > MaxChip || result.Value.PushOnlyCount != 0 ||
                !result.Value.Impact.HasValue)
            {
                _samples = 0;
                return;
            }

            var shot = result.Value;
            int target = IndexOf(board, shot.VictimId);
            if (target < 0 || board[target].Team == shot.TeamIndex ||
                !SameBoard(_before, board, shot.VictimId, shot.Damage) ||
                BattleAiTacticalTerrain.ChipCouldChangeFooting(world, board[target].Pivot, shot.Impact.Value))
            {
                _samples = 0;
                return;
            }

            bool same = _samples > 0 && _last.Shooter == shot.CrewId && _last.Victim == shot.VictimId &&
                (shot.Impact.Value - _last.Impact).sqrMagnitude <= ImpactToleranceSquared &&
                SameBoard(_lastBoard, _before);
            _samples = same ? Mathf.Min(_samples + 1, MinimumSamples) : 1;
            _last = new Evidence(shot.CrewId, shot.VictimId, same ? Mathf.Max(_last.Damage, shot.Damage) : shot.Damage,
                shot.Impact.Value);
            Copy(board, _lastBoard);
        }

        public Evidence? Get(IReadOnlyList<Pawn> board) =>
            _samples >= MinimumSamples && SameBoard(_lastBoard, board) ? _last : (Evidence?)null;

        public void Clear()
        {
            _shooter = -1;
            _token = _samples = 0;
            _result = null;
            _before.Clear();
            _lastBoard.Clear();
        }

        static bool SameBoard(IReadOnlyList<Pawn> a, IReadOnlyList<Pawn> b, int victim = -1, int loss = 0)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                var first = a[i];
                int index = IndexOf(b, first.Id);
                if (index < 0) return false;
                var next = b[index];
                if (first.Team != next.Team || first.Health - next.Health != (first.Id == victim ? loss : 0) ||
                    (first.Pivot - next.Pivot).sqrMagnitude > PoseToleranceSquared)
                    return false;
            }
            return true;
        }

        static int IndexOf(IReadOnlyList<Pawn> board, int id)
        {
            for (int i = 0; i < board.Count; i++)
                if (board[i].Id == id) return i;
            return -1;
        }

        static void Copy(IReadOnlyList<Pawn> source, List<Pawn> output)
        {
            output.Clear();
            for (int i = 0; i < source.Count; i++) output.Add(source[i]);
        }
    }
}
