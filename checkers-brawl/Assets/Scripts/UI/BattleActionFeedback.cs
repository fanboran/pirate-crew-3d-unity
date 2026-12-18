using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Data;

namespace CheckersBrawl.UI
{
    /// <summary>只消费已经发生的出手、效果和出界；提示层不根据帧间先后反推因果。</summary>
    public sealed class BattleActionFeedback
    {
        readonly Dictionary<int, Seat> _seats = new();
        int _team = -1;
        int _latestToken;
        readonly HashSet<int> _coinsFlying = new();
        int _coinsSent, _coinsDamage;
        int _preparingId = -1;
        bool _turnIsAi;
        float _resultAt, _handoffUntil;
        string _handoff;
        ThrowFeedbackPayload? _throw, _resolved;
        CrewDiedPayload? _exit;
        int _guardCrew = -1;
        // 结算须留住实际戴冠棋子的身份，不能用同一轮最后一枚出局者反推。
        public string GuardLoss { get; private set; }
        public int Revision { get; private set; }

        // 从结果第一次可读时起计；既不延迟换手，也不在进入 AI 回合后重新计时。
        const float ResultReadSeconds = 1.4f;

        readonly struct Seat
        {
            public readonly int Team;
            public readonly string Label;
            public readonly string ShortLabel;

            public Seat(int team, int seatNumber, int runPieceId)
            {
                Team = team;
                int number = runPieceId > 0 ? runPieceId : seatNumber;
                Label = UiTextRules.CrewUnitLabel(team, number);
                ShortLabel = (team == 0 ? "红#" : "蓝#") + number;
            }
        }

        public void StartBattle()
        {
            _seats.Clear();
            _guardCrew = -1;
            GuardLoss = null;
            _latestToken = 0;
            StartTurn(-1);
        }

        public void AddSeat(int crewId, int team, int seatNumber, int runPieceId, bool guard = false)
        {
            if (crewId < 0 || team < 0 || team > 1 || seatNumber <= 0 || _seats.ContainsKey(crewId)) return;
            _seats.Add(crewId, new Seat(team, seatNumber, runPieceId));
            if (guard && team == 0 && runPieceId > 0) _guardCrew = crewId;
        }

        public void StartTurn(int team, bool ai = false, float now = 0f)
        {
            _handoff = null;
            if (ai && !_turnIsAi && _team >= 0 && team != _team && _resolved.HasValue
                && now < _resultAt + ResultReadSeconds && HasConfirmedResult(_resolved.Value))
            {
                var result = _resolved.Value;
                _handoff = Heading(result) + "\n" + (result.Weapon == WeaponId.PiecesOfEight
                    ? CoinResult() : EffectText(result));
                _handoffUntil = _resultAt + ResultReadSeconds;
            }

            _team = team;
            _turnIsAi = ai;
            _preparingId = -1;
            _throw = _resolved = null;
            _coinsFlying.Clear();
            _coinsSent = _coinsDamage = 0;
            _exit = null;
            Revision++;
        }

        public void PrepareAi(int crewId)
        {
            if (_throw.HasValue || crewId < 0 || crewId == _preparingId
                || (_seats.TryGetValue(crewId, out Seat seat) && seat.Team != _team))
                return;
            _handoff = null;
            _preparingId = crewId;
            Revision++;
        }

        public void BeginThrow(ThrowFeedbackPayload action)
        {
            if (action.TeamIndex != _team || action.Token <= _latestToken || action.End != ThrowEndKind.InFlight)
                return;
            _latestToken = action.Token;
            _handoff = null;
            if (action.Weapon == WeaponId.PiecesOfEight)
            {
                _coinsFlying.Add(action.Token);
                _coinsSent++;
            }
            _throw = action;
            _resolved = null;
            Revision++;
        }

        public void ResolveThrow(ThrowFeedbackPayload result, float now = 0f)
        {
            if (!_throw.HasValue || result.Weapon != _throw.Value.Weapon || result.CrewId != _throw.Value.CrewId
                || result.TeamIndex != _throw.Value.TeamIndex || result.End == ThrowEndKind.InFlight)
                return;
            if (result.Weapon == WeaponId.PiecesOfEight)
            {
                // 并行飞行时回执可以乱序，且最末一枚不代表整组。只累计确实登记过的实扣。
                if (!_coinsFlying.Remove(result.Token)) return;
                _coinsDamage += result.Damage;
            }
            else if (_resolved.HasValue || result.Token != _throw.Value.Token) return;

            _resolved = result;
            _resultAt = now;
            Revision++;
        }

        public void RecordExit(CrewDiedPayload exit)
        {
            if (exit.TeamIndex == 0 && _guardCrew >= 0 && exit.CrewId == _guardCrew && GuardLoss == null)
            {
                if (exit.Cause == CrewExitKind.Health)
                    GuardLoss = _seats[_guardCrew].ShortLabel + " 生命耗尽";
                else if (exit.IsEnvironmental)
                    GuardLoss = ExitTitle(exit.CrewId, exit.TeamIndex, exit.Cause) +
                        (exit.RemainingHealth > 0 ? $" · 余血 {exit.RemainingHealth}" : "");
            }
            if (!exit.IsEnvironmental) return;
            _exit = exit;
            Revision++;
        }

        public bool ShowsHandoff(BattleGuideStage stage, float now)
            => _handoff != null && now < _handoffUntil
                && stage == (_team == 0 ? BattleGuideStage.RedAi : BattleGuideStage.BlueAi);

        public string Text(BattleGuideStage stage, BattleGuideAimWarning warning, int remainingCoins, float now = 0f)
        {
            if (ShowsHandoff(stage, now)) return _handoff;
            string guide = BattleGuideRules.Text(stage, warning);
            if (stage == BattleGuideStage.ContinueCoins)
            {
                if (remainingCoins > 0) guide = $"金币连发 · 待发 {remainingCoins} 枚";
                return _throw?.Weapon == WeaponId.PiecesOfEight ? Heading(_throw.Value) + "\n" + guide : guide;
            }

            if (stage == BattleGuideStage.BananaClick || stage == BattleGuideStage.Parasol
                || stage == BattleGuideStage.ParasolBlowing || stage == BattleGuideStage.GullReady
                || stage == BattleGuideStage.GullWaiting || stage == BattleGuideStage.GullEmpty)
            {
                WeaponId expected = stage == BattleGuideStage.BananaClick ? WeaponId.Banana
                    : stage == BattleGuideStage.Parasol || stage == BattleGuideStage.ParasolBlowing
                        ? WeaponId.ParachuteBomb : WeaponId.Seagull;
                return _throw?.Weapon == expected ? Heading(_throw.Value) + "\n" + guide : guide;
            }

            bool ai = IsAiGuide(stage);
            if (!ai && stage != BattleGuideStage.SettlingJump && stage != BattleGuideStage.SettlingAction
                && stage != BattleGuideStage.PassingTurn)
                return guide; // 新回合选棋、瞄准和补给等阶段始终优先。

            string exit = ExitText();
            if (!_throw.HasValue)
            {
                if (exit != null) return exit + "\n等场上动作落定";
                if (ai && _seats.TryGetValue(_preparingId, out Seat seat)) return seat.Label + " 准备行动";
                return guide;
            }

            string heading = Heading(_throw.Value);
            string result = _resolved.HasValue ? EffectText(_resolved.Value) : null;
            if (_throw.Value.Weapon == WeaponId.PiecesOfEight)
            {
                string coins = remainingCoins > 0 ? $"金币连发 · 待发 {remainingCoins} 枚"
                    : _coinsFlying.Count > 0 ? $"已发 {_coinsSent} 枚 · 飞行中" : CoinResult();
                return heading + "\n" + coins + (exit == null ? "" : "\n" + exit);
            }

            string feedback = heading + "\n" + (result ?? "正在结算");
            return exit == null ? feedback : feedback + "\n" + exit;
        }

        string CoinResult() => _coinsDamage > 0
            ? $"{_coinsSent} 枚合计 -{_coinsDamage} HP" : $"{_coinsSent} 枚 · 无直接伤害";

        static bool IsAiGuide(BattleGuideStage stage) =>
            stage == BattleGuideStage.RedAi || stage == BattleGuideStage.BlueAi;

        static bool HasConfirmedResult(ThrowFeedbackPayload result) =>
            result.Damage > 0 || result.PushOnlyCount > 0
            || result.End == ThrowEndKind.Burst || result.End == ThrowEndKind.Water ||
               result.End == ThrowEndKind.Fall || result.End == ThrowEndKind.Outside
            || result.End == ThrowEndKind.Paint || result.End == ThrowEndKind.NoPaint
            || result.End == ThrowEndKind.FieldComplete;

        string Heading(ThrowFeedbackPayload action)
        {
            return Label(action.CrewId, action.TeamIndex) + " · " + UiTextRules.WeaponName(action.Weapon);
        }

        string EffectText(ThrowFeedbackPayload result)
        {
            if (result.Weapon == WeaponId.RumBottle &&
                (result.End == ThrowEndKind.Paint || result.End == ThrowEndKind.NoPaint))
            {
                string direct = result.Damage > 0 ? $"直击 -{result.Damage} HP · " : "";
                if (result.End == ThrowEndKind.NoPaint) return direct + "未能铺色";
                return direct.Length > 0 ? direct + "已铺色线" : $"色线已铺 · 踩中 -{BoardFieldRules.DyeContactDamage} HP";
            }
            if (result.Damage > 0)
            {
                if (_seats.TryGetValue(result.VictimId, out Seat seat))
                    return $"{seat.Label} -{result.Damage} HP";
                return $"棋子合计 -{result.Damage} HP";
            }

            if (result.PushOnlyCount > 0)
                return $"只推开 {result.PushOnlyCount} 枚棋子";

            return result.End switch
            {
                ThrowEndKind.Burst => "引爆，未伤到棋子",
                ThrowEndKind.FieldComplete => "效果结束，未伤到棋子",
                ThrowEndKind.Water => "道具落水",
                ThrowEndKind.Fall => "道具坠落",
                ThrowEndKind.Outside => "道具飞出场地",
                _ => "已出手" // 不知道通用物件的效果时，不宣布“没命中”。
            };
        }

        // 出局提示可在换手后短暂留屏。只读本场开局已冻结的编号，不能由当前回合、剩余排序或交错 ID 推断。
        public string ExitTitle(int crewId, int team, CrewExitKind cause)
        {
            string action = cause switch
            {
                CrewExitKind.Water => "落水",
                CrewExitKind.Fall => "坠落",
                CrewExitKind.OutOfBounds => "出界",
                _ => null
            };
            if (action == null) return "出局";
            if (!_seats.TryGetValue(crewId, out Seat seat) || seat.Team != team)
                return cause == CrewExitKind.OutOfBounds ? "界外出局" : action + "出局";
            return seat.ShortLabel + " " + action;
        }

        string ExitText()
        {
            if (!_exit.HasValue) return null;
            CrewDiedPayload exit = _exit.Value;
            string what = exit.Cause == CrewExitKind.Water ? " 落水出局" :
                exit.Cause == CrewExitKind.Fall ? " 坠落出局" : " 出界";
            return Label(exit.CrewId, exit.TeamIndex) + what;
        }

        string Label(int crewId, int team)
        {
            if (_seats.TryGetValue(crewId, out Seat seat) && seat.Team == team) return seat.Label;
            return team == 0 ? "红方棋子" : team == 1 ? "蓝方棋子" : "棋子";
        }
    }
}
