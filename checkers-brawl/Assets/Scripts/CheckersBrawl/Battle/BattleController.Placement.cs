using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        const int MaxPlacedProps = 48;
        readonly Dictionary<int, PlacedProp> _placed = new();
        readonly List<PersistentObjectEntry> _placementBlastScratch = new();
        readonly Queue<(int id, CrewBase caster)> _relayBursts = new();
        readonly HashSet<int> _queuedRelayIds = new();
        bool _drainingRelayBursts;

        readonly struct PlacedProp
        {
            public readonly GameObject Body;
            public readonly CrewBase Owner;
            public PlacedProp(GameObject body, CrewBase owner)
            {
                Body = body;
                Owner = owner;
            }
        }

        public int PlacedEnergyPulses { get; private set; }

        internal bool TryPlacementSite(WeaponId item, CrewBase owner, Vector3 selectedFloor, out Vector3 center)
        {
            center = default;
            if (owner == null || !owner.Alive || !owner.IsGrounded || _placed.Count >= MaxPlacedProps)
                return false;
            Vector3 half = PlaceModuleRules.HalfExtents(item);
            Vector3 feet = owner.PhysicsCenter - Vector3.up * owner.WorldHalfExtents.y;
            SyncPhysicsObstacles(force: true);
            if (!PlaceModuleRules.TrySite(_physicsWorld, item, feet, selectedFloor, out center)) return false;
            if (Physics.CheckBox(center, half - Vector3.one * .027f, Quaternion.identity,
                    BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore))
                return false;
            if (Supplies?.Armed == true
                && PlaceModuleRules.Overlaps(center, half, Supplies.Center,
                    SupplyCrateBody.HalfExtentsForLevel(LevelNumber), .09f))
                return false;
            return true;
        }

        /// <summary>首个有效落位消耗一组库存；后续由同一次仍开放的操作授权。</summary>
        internal bool TryDeployPlacement(WeaponId item, CrewBase owner, Vector3 selectedFloor, bool spendKit)
        {
            if (owner == null || CurrentTeam == null || CurrentTeam.TeamIndex != owner.TeamIndex
                || CurrentTeam.SelectedCharacter != owner || IsMatchOver || !PlaceModuleRules.Supports(item)
                || (spendKit && (!owner.CurrentAction.CanShoot
                    || !owner.Inventory.TryGetEquipped(out var equipped) || equipped != item))
                || !TryPlacementSite(item, owner, selectedFloor, out var center))
                return false;

            Vector3 half = PlaceModuleRules.HalfExtents(item);
            var body = new GameObject(item == WeaponId.WoodenCrate ? "PlacedBarricadeCrate" : "PlacedPrismRelay");
            body.transform.SetParent(transform, false);
            body.transform.position = center;
            if (!PlacementPropArt.Attach(item, body.transform, half))
            {
                body.SetActive(false);
                Destroy(body);
                Debug.LogError("[BattlePlacement] 缺失放置物正式资源：" + item);
                return false;
            }

            var box = body.AddComponent<BoxCollider>();
            box.size = 2f * half;
            if (spendKit && !owner.MarkUseWeapon(out _))
            {
                body.SetActive(false);
                Destroy(body);
                return false;
            }
            int id = PersistentObjects.Register(new PersistentObjectEntry(0, item, center, half, owner.TeamIndex));
            _placed.Add(id, new PlacedProp(body, owner));
            body.AddComponent<PlacedPropSupport>().Bind(this, id, center, half);
            SyncPhysicsObstacles(force: true);
            return true;
        }

        internal bool IsPlacedPropStillSupported(Vector3 center, Vector3 half)
        {
            var terrain = _physicsWorld.TerrainCollision;
            if (terrain == null) return false;
            Vector3 feet = center - Vector3.up * half.y;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    var from = feet + new Vector3(x * half.x * .82f, .055f, z * half.z * .82f);
                    if (!terrain.Raycast(from, Vector3.down, .30f, out var support)
                        || support.Kind != BallisticHitKind.Floor)
                        return false;
                }
            return true;
        }

        internal void RemovePlacedProp(int id)
        {
            if (!_placed.TryGetValue(id, out var prop)) return;
            _placed.Remove(id);
            PersistentObjects.Remove(id);
            if (prop.Body != null)
            {
                prop.Body.SetActive(false);
                Destroy(prop.Body);
            }
            SyncPhysicsObstacles(force: true);
        }

        void PulsePlacedProps(Vector3 at, float radius, CrewBase caster)
        {
            if (_placed.Count == 0) return;
            // 真实 AABB 接触触发幻彩共鸣；先撤出队列中的世界几何，防止重入时重复命中同一个道具。
            PersistentObjects.CollectBlastAffected(at, radius, _placementBlastScratch);
            for (int i = 0; i < _placementBlastScratch.Count; i++)
            {
                var entry = _placementBlastScratch[i];
                if (!_placed.ContainsKey(entry.Id)) continue;
                if (entry.Weapon == WeaponId.WoodenCrate
                    && (entry.Position - at).sqrMagnitude > .36f * radius * radius)
                    continue;
                if (_queuedRelayIds.Add(entry.Id)) _relayBursts.Enqueue((entry.Id, caster));
            }
            if (_drainingRelayBursts) return;
            _drainingRelayBursts = true;
            try
            {
                while (_relayBursts.Count > 0)
                {
                    var (id, source) = _relayBursts.Dequeue();
                    _queuedRelayIds.Remove(id);
                    if (!_placed.TryGetValue(id, out var prop) || !PersistentObjects.TryGet(id, out var entry)) continue;
                    RemovePlacedProp(id);
                    if (entry.Weapon != WeaponId.GunpowderBarrel) continue;

                    PlacedEnergyPulses++;
                    EventBus.Publish(BattleEvents.ProjectileDetonated,
                        new ProjectileDetonatedPayload(entry.Weapon, entry.Position));
                    var stats = WeaponCatalog.Get(entry.Weapon);
                    ResolveExplosion(entry.Position, stats.ExplosionSize, stats.ExplosionMaxDamage,
                        source != null ? source : prop.Owner);
                }
            }
            finally
            {
                _drainingRelayBursts = false;
                _relayBursts.Clear();
                _queuedRelayIds.Clear();
            }
        }
    }
}
