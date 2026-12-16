using System;
using System.Collections.Generic;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>战场上最多一个密封补给。物理首次碰触决定归属，演出不决定发奖。</summary>
    public sealed class BattleSupply : IDisposable
    {
        const int FirstSeed = 17;
        const int TeamTurnsBetweenDrops = 4;
        const float OpeningStableSeconds = 0.12f;
        const float AwardDelay = 0.35f;

        readonly BattleController _battle;
        readonly int _battleLootSeed;
        readonly IReadOnlyList<WeaponStack> _authoredPool;
        readonly SupplyReceipt _receipt = new SupplyReceipt();
        readonly Vector3[] _excludedFloors = new Vector3[2];

        SupplyBeaconView _view;
        SupplyCrateBody _body;
        CrewBase _recipient;
        Vector3 _initialFloor;
        Vector3 _lastFloor;
        bool _hasLastFloor;
        bool _descending;
        bool _opened;
        bool _disposed;
        float _descentRemaining;
        float _openedRemaining;
        float _stableSeconds;
        int _nextDropTurn = 1;
        int _dropCount;
        int _generation;
        int _lootSeed;

        internal BattleSupply(BattleController battle, IReadOnlyList<WeaponStack> authoredPool, int battleLootSeed)
        {
            _battle = battle;
            _authoredPool = authoredPool;
            _battleLootSeed = battleLootSeed;
        }

        /// <summary>已落地、未被打开且实体仍在场上，双方均可争夺。</summary>
        public bool Armed => !_disposed && !_descending && !_opened && _body != null;

        /// <summary>密封箱当前真实底心；降落中为预定中心。</summary>
        public Vector3 Floor => _body != null ? _body.Floor : _initialFloor;

        /// <summary>密封箱已稳定，可用于鼠标吸附和 AI 跳点。</summary>
        public bool Resting => Armed && _body.IsSettled;

        /// <summary>当前箱体中心，用于交互瞄准模型。</summary>
        public Vector3 Center => _body != null ? _body.Position : Floor;

        /// <summary>已触箱但尚未实际入库的短过程。不依赖界面、相机或动画完成事件。</summary>
        public bool Busy => _receipt.Pending;

        public event Action<CrewBase, IReadOnlyList<WeaponId>> Revealed;
        public event Action<CrewBase, IReadOnlyList<WeaponId>> Received;

        internal void SyncVisualFloor()
        {
            if (_body != null && _view != null)
                _view.FollowFloor(_body.VisualFloor);
        }

        internal void Tick(float seconds)
        {
            if (_disposed || seconds <= 0f) return;

            if (_receipt.Tick(seconds, out var awarded))
            {
                CrewBase recipient = _recipient;
                _recipient = null;
                Received?.Invoke(recipient, awarded);
            }

            if (_opened)
            {
                _openedRemaining -= seconds;
                if (_openedRemaining <= 0f) CloseBody();
            }

            if (_battle.IsMatchOver) return;
            if (_descending)
            {
                _descentRemaining -= seconds;
                if (_descentRemaining <= 0f) PutCrateOnFloor();
                return;
            }

            int turn = (_battle.GetTeam(0)?.TotalTurnsTaken ?? 0) + (_battle.GetTeam(1)?.TotalTurnsTaken ?? 0);
            if (turn < _nextDropTurn || Busy || _opened || _battle.IsAnythingActive())
            {
                _stableSeconds = 0f;
                return;
            }
            _stableSeconds += seconds;
            if (_stableSeconds < OpeningStableSeconds) return;

            // 若四个队伍回合未领，先找新公平点。老箱仍可领，直到找到替代点。
            _nextDropTurn = turn + TeamTurnsBetweenDrops;
            _stableSeconds = 0f;
            int seed = unchecked(FirstSeed + _dropCount * 97 + Math.Max(0, turn - 1) * 11);
            IReadOnlyList<Vector3> excluded = null;
            if (_hasLastFloor)
            {
                _excludedFloors[0] = _lastFloor;
                _excludedFloors[1] = Floor;
                excluded = _excludedFloors;
            }
            if (!SupplyLandingRules.TryFind(_battle, seed, excluded, out Vector3 floor, out _, out _))
                return;
            StartDescent(floor, seed);
        }

        void StartDescent(Vector3 floor, int seed)
        {
            CloseBody();
            _initialFloor = _lastFloor = floor;
            _hasLastFloor = true;
            _lootSeed = SupplyLootRules.DropSeed(_battleLootSeed, _dropCount, seed);
            _dropCount++;
            _descending = true;
            _descentRemaining = SupplyBeaconView.DescentSeconds;
            _view = SupplyBeaconView.Spawn(floor, _battle.LevelNumber);
        }

        void PutCrateOnFloor()
        {
            _descending = false;
            int generation = _generation;
            _body = SupplyCrateBody.Spawn(_battle, _initialFloor,
                crew => Touch(generation, crew), () => OutOfBounds(generation));
            if (_body == null) CloseBody();
        }

        void Touch(int generation, CrewBase crew)
        {
            if (generation != _generation || !Armed || crew == null || !crew.Alive || _battle.IsMatchOver)
                return;
            var items = SupplyLootRules.Draw(_lootSeed, _authoredPool, crew.Inventory);
            if (!_receipt.TryStart(crew.Inventory, items, AwardDelay))
            {
                // 正式图没有全包无限；未配置的特殊模式也不会留下已碰却无法打开的死箱。
                CloseBody();
                return;
            }

            // 首触已成立；箱的后续位移、出界和棋子落水不会撤销这笔战内库存。
            _recipient = crew;
            _opened = true;
            _openedRemaining = SupplyBeaconView.RevealSeconds + 0.08f;
            if (_view != null)
            {
                _view.FollowFloor(Floor);
                _view.Reveal();
            }
            Revealed?.Invoke(crew, _receipt.Items);
        }

        void OutOfBounds(int generation)
        {
            if (generation != _generation) return;
            // 队列先收到碰触再收到出界；让开箱留在实体最后一个实际姿势。
            if (_body != null && _view != null) _view.FollowFloor(_body.Floor);
            CloseBody();
        }

        void CloseBody()
        {
            // 让 Unity 延迟销毁的旧物理体或既有回调无法触发下一箱。
            _generation++;
            var body = _body;
            _body = null;
            if (body != null) body.Dispose();
            if (!_opened && _view != null) _view.Dismiss();
            _view = null;
            _descending = false;
            _opened = false;
        }

        internal void ApplyExplosion(Vector3 origin, float radius, float maxDamage)
        {
            if (_body != null) _body.ApplyExplosion(origin, radius, maxDamage);
        }

        /// <summary>当下重新用真实跳跃轨迹找安全触箱路线；失败交回普通战斗 AI。</summary>
        public bool TryJump(BattleTeam team, out BattleAiPlan plan)
        {
            plan = default;
            if (!Resting || team == null || team != _battle.CurrentTeam || _battle.IsMatchOver)
                return false;
            CrewBase selected = team.SelectedCharacter;
            if (selected != null && !TurnRules.CanSwitchSelection(selected.CurrentAction))
                return false;

            Vector3 floor = Floor;
            float fastest = float.PositiveInfinity;
            int picked = int.MaxValue;
            var crews = team.Characters;
            BattlePhysicsWorld world = _battle.PhysicsWorld;
            for (int i = 0; i < crews.Count; i++)
            {
                CrewBase crew = crews[i];
                if (crew == null || !crew.Alive || !crew.IsGrounded ||
                    crew.Thrown || !crew.CurrentAction.CanThrow || !crew.CurrentAction.CanShoot)
                    continue;
                var actor = new SupplyLandingRules.Actor(crew.CrewId, crew.TeamIndex,
                    crew.PhysicsCenter, crew.WorldHalfExtents);
                if (!SupplyLandingRules.TryPlanJump(world, actor, floor, out var jump)) continue;
                if (jump.Seconds > fastest || (jump.Seconds == fastest && crew.CrewId >= picked)) continue;
                fastest = jump.Seconds;
                picked = crew.CrewId;
                plan = new BattleAiPlan(BattleAiActionKind.Jump, picked, default,
                    jump.Velocity, jump.LandingFloor + Vector3.up * crew.WorldHalfExtents.y);
            }
            return picked != int.MaxValue;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CloseBody();
            Revealed = null;
            Received = null;
        }
    }

    /// <summary>玩法抽样：原作等概率一至三件、有放回。本作只发可用的有限武器。</summary>
    public static class SupplyLootRules
    {
        static readonly WeaponId[] Types =
        {
            WeaponId.Dynamite, WeaponId.Banana, WeaponId.PiecesOfEight, WeaponId.WoodenCrate,
            WeaponId.GunpowderBarrel, WeaponId.Anchor, WeaponId.TidalWave, WeaponId.Mine,
            WeaponId.RumBottle, WeaponId.Boulder, WeaponId.VoodooDoll, WeaponId.CherryBomb, WeaponId.ParachuteBomb, WeaponId.Seagull
        };
        static readonly int[] DefaultWeights = { 16, 12, 6, 8, 7, 5, 4, 7, 7, 7, 5, 6, 6, 4 };

        /// <summary>同一肉鸽种子、章节、节点和场景能复盘；不同次投放各用一份独立随机序列。</summary>
        public static int DropSeed(int battleSeed, int dropIndex, int placementSeed) =>
            unchecked(((battleSeed * 397) ^ dropIndex) * 397 ^ placementSeed ^ 0x486b29);

        public static IReadOnlyList<WeaponId> Draw(int seed, IReadOnlyList<WeaponStack> authored,
            WeaponInventory inventory)
        {
            if (inventory == null) return Array.Empty<WeaponId>();
            var weights = new int[Types.Length];
            int total = 0;
            for (int i = 0; i < Types.Length; i++)
            {
                WeaponId id = Types[i];
                if (!WeaponAvailability.IsPlayable(id) || inventory.CountUses(id) == int.MaxValue) continue;
                int authoredWeight = 0;
                if (authored != null)
                    for (int j = 0; j < authored.Count; j++)
                        if (authored[j].id == id)
                            authoredWeight += Math.Max(0, Math.Min(authored[j].count, 30));
                // 正式图旧权重 10 是基准；没有设置的条目保留缺省稀有度。
                weights[i] = authoredWeight == 0 ? DefaultWeights[i]
                    : Math.Max(1, DefaultWeights[i] * Math.Min(30, authoredWeight) / 10);
                total += weights[i];
            }
            if (total == 0) return Array.Empty<WeaponId>();

            var rng = new System.Random(seed);
            var items = new WeaponId[1 + rng.Next(3)];
            for (int i = 0; i < items.Length; i++)
            {
                int pick = rng.Next(total);
                for (int j = 0; j < Types.Length; j++)
                {
                    pick -= weights[j];
                    if (pick >= 0) continue;
                    items[i] = Types[j];
                    break;
                }
            }
            return Array.AsReadOnly(items);
        }
    }

    /// <summary>一次领取流水，不因物理体销毁或 HUD 未挂而丢失、重复入账。</summary>
    public sealed class SupplyReceipt
    {
        WeaponInventory _inventory;
        IReadOnlyList<WeaponId> _items = Array.Empty<WeaponId>();
        float _remaining;

        public bool Pending => _inventory != null;
        public IReadOnlyList<WeaponId> Items => _items;

        public bool TryStart(WeaponInventory inventory, IReadOnlyList<WeaponId> items, float seconds)
        {
            if (Pending || inventory == null || items == null || items.Count == 0) return false;
            var snapshot = new WeaponId[items.Count];
            for (int i = 0; i < snapshot.Length; i++)
            {
                var id = items[i];
                if (!WeaponAvailability.IsPlayable(id) || inventory.CountUses(id) == int.MaxValue)
                    return false;
                snapshot[i] = id;
            }
            _inventory = inventory;
            _items = Array.AsReadOnly(snapshot);
            _remaining = Math.Max(0f, seconds);
            return true;
        }

        public bool Tick(float seconds, out IReadOnlyList<WeaponId> awarded)
        {
            awarded = Array.Empty<WeaponId>();
            if (!Pending || seconds <= 0f) return false;
            _remaining -= seconds;
            if (_remaining > 0f) return false;

            WeaponInventory inventory = _inventory;
            awarded = _items;
            _inventory = null;
            _items = Array.Empty<WeaponId>();
            for (int i = 0; i < awarded.Count; i++)
                inventory.AddFiniteSupply(awarded[i]);
            return true;
        }
    }
}
