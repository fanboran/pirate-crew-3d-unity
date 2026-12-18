using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>两条色线以真实平台为地基；跨短回合保存，不占回合推进锁。</summary>
    public sealed class BoardDyeTrail : MonoBehaviour
    {
        const int Boundaries = 3;
        const float RevealPerSecond = 61f;
        readonly HashSet<int> _markedThisTurn = new();
        readonly Arm[] _arms = { new(), new() };
        readonly List<Vector3> _verts = new(60);
        readonly List<int> _indices = new(165);
        BattleController _battle;
        Vector3 _center, _axis;
        int _remaining = Boundaries, _tick;
        float _age;
        public int VisiblePointCount => _arms[0].Visible + _arms[1].Visible;

        sealed class Arm
        {
            public readonly List<Vector3> Points = new(BoardFieldRules.DyeStepsPerArm + 1);
            public Mesh Mesh;
            public Material Paint;
            public int Visible = -1;
        }

        internal static bool TrySpawn(BattleController battle, Vector3 center, Vector3 axis, int struckId, out Vector3 floor)
        {
            floor = default;
            if (battle == null || !BoardFieldRules.TryFloorNear(battle.PhysicsWorld, center, .24f, out floor))
                return false;
            var root = new GameObject("PairedDyeLines");
            root.transform.SetParent(battle.transform, false);
            var paint = root.AddComponent<BoardDyeTrail>();
            paint._battle = battle;
            paint._center = floor;
            paint._axis = axis;
            // Bottle contact already charges this pawn the same hit it would take from the stain.
            if (struckId >= 0) paint._markedThisTurn.Add(struckId);
            for (int i = 0; i < paint._arms.Length; i++)
            {
                Arm arm = paint._arms[i];
                var child = new GameObject(i == 0 ? "DyeLeft" : "DyeRight");
                child.transform.SetParent(root.transform, false);
                arm.Mesh = new Mesh { name = child.name };
                arm.Mesh.MarkDynamic();
                child.AddComponent<MeshFilter>().sharedMesh = arm.Mesh;
                arm.Paint = PixelartMaterialFactory.Create(child.name, i == 0
                    ? new Color(.77f, .43f, 1f) : new Color(.24f, .89f, .94f));
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = arm.Paint;
                renderer.receiveShadows = false;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.enabled = arm.Paint != null;
                BoardFieldRules.TraceDyeArm(battle.PhysicsWorld, floor, axis * (i == 0 ? 1f : -1f), arm.Points);
                paint.RefreshMesh(arm, i == 0 ? 1 : 0);
            }
            return true;
        }

        void OnEnable() => EventBus.Subscribe(BattleEvents.TurnEnded, TurnFinished);
        void OnDisable() => EventBus.Unsubscribe(BattleEvents.TurnEnded, TurnFinished);

        void TurnFinished(int team)
        {
            _markedThisTurn.Clear();
            if (--_remaining <= 0)
            {
                enabled = false;
                Destroy(gameObject);
            }
        }

        void FixedUpdate()
        {
            if (_battle == null || _battle.IsMatchOver) { enabled = false; Destroy(gameObject); return; }
            _age += Time.fixedDeltaTime;
            if (++_tick % 5 == 0)
            {
                if (!BoardFieldRules.TryFloorNear(_battle.PhysicsWorld, _center, .24f, out _))
                {
                    enabled = false;
                    Destroy(gameObject);
                    return;
                }
                foreach (var arm in _arms)
                    for (int i = 1; i < arm.Points.Count; i++)
                    {
                        if (BoardFieldRules.TryFloorNear(_battle.PhysicsWorld, arm.Points[i], .20f, out _)) continue;
                        arm.Points.RemoveRange(i, arm.Points.Count - i);
                        // 动态地板断开后颜色不跨越缺口再生。
                        arm.Visible = -1;
                        break;
                    }
            }

            int desired = 1 + Mathf.FloorToInt(_age * RevealPerSecond);
            for (int i = 0; i < _arms.Length; i++)
            {
                var arm = _arms[i];
                int visible = Mathf.Min(desired, arm.Points.Count);
                RefreshMesh(arm, i == 1 && visible == 1 ? 0 : visible);
            }

            foreach (var pawn in _battle.AllCrews)
            {
                if (pawn == null || !pawn.Alive || !pawn.IsGrounded || _markedThisTurn.Contains(pawn.CrewId))
                    continue;
                Vector3 feet = pawn.PhysicsCenter - Vector3.up * pawn.WorldHalfExtents.y;
                foreach (var arm in _arms)
                {
                    if (!BoardFieldRules.FeetOnDye(feet, arm.Points, arm.Visible)) continue;
                    _markedThisTurn.Add(pawn.CrewId);
                    pawn.SubtractHealth(BoardFieldRules.DyeContactDamage);
                    break;
                }
            }
        }

        void RefreshMesh(Arm arm, int count)
        {
            if (arm.Visible == count) return;
            arm.Visible = count;
            arm.Mesh.Clear();
            if (count == 0) return;
            _verts.Clear();
            _indices.Clear();
            Vector3 side = Vector3.Cross(Vector3.up, _axis) * BoardFieldRules.DyeHalfWidth;
            if (count == 1)
            {
                Vector3 center = arm.Points[0];
                _verts.Add(transform.InverseTransformPoint(Edge(center, side)));
                _verts.Add(transform.InverseTransformPoint(Edge(center, _axis * BoardFieldRules.DyeHalfWidth)));
                _verts.Add(transform.InverseTransformPoint(Edge(center, -side)));
                _verts.Add(transform.InverseTransformPoint(Edge(center, -_axis * BoardFieldRules.DyeHalfWidth)));
                AddPatch(0, 1, 2, 3);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = arm.Points[i];
                    _verts.Add(transform.InverseTransformPoint(Edge(p, side)));
                    _verts.Add(transform.InverseTransformPoint(Edge(p, -side)));
                    int v = i * 2;
                    if (i > 0) AddPatch(v - 2, v - 1, v + 1, v);
                }
            }
            arm.Mesh.SetVertices(_verts);
            arm.Mesh.SetTriangles(_indices, 0);
            arm.Mesh.RecalculateNormals();
            arm.Mesh.RecalculateBounds();
        }

        Vector3 Edge(Vector3 center, Vector3 offset)
        {
            // 沿窄平台边缘缩小色线截面，不让宽色纸悬在地面外。
            if (!BoardFieldRules.TryFloorNear(_battle.PhysicsWorld, center + offset, .19f, out var edge))
                edge = center;
            return edge + Vector3.up * .035f;
        }

        void AddPatch(int a, int b, int c, int d)
        {
            Vector3 normal = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
            if (normal.y >= 0f)
            {
                _indices.Add(a); _indices.Add(b); _indices.Add(c);
                _indices.Add(a); _indices.Add(c); _indices.Add(d);
            }
            else
            {
                _indices.Add(a); _indices.Add(c); _indices.Add(b);
                _indices.Add(a); _indices.Add(d); _indices.Add(c);
            }
        }

        void OnDestroy()
        {
            foreach (var arm in _arms)
            {
                if (arm.Mesh != null) Destroy(arm.Mesh);
                if (arm.Paint != null) Destroy(arm.Paint);
            }
        }
    }
}
