using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        readonly List<CherrySplitView> _cherrySplits = new List<CherrySplitView>(2);
        public bool IsCherrySplitActive => _cherrySplits.Count > 0;

        internal bool StartCherrySplit(CrewBase owner, Vector3 contact, Vector3 approach)
        {
            if (!CherrySplitRules.TryInitialPosition(PhysicsWorld, contact, out Vector3 root)) return false;
            var split = CherrySplitView.Create(this, owner, root, approach);
            _cherrySplits.Add(split);
            return true;
        }

        void StepCherrySplits(float dt)
        {
            for (int i = _cherrySplits.Count - 1; i >= 0; i--)
            {
                CherrySplitView p = _cherrySplits[i];
                if (p != null && !p.Step(dt)) continue;
                if (p != null) Destroy(p.gameObject);
                _cherrySplits.RemoveAt(i);
            }
        }

        void ClearCherrySplits()
        {
            foreach (var p in _cherrySplits)
                if (p != null) Destroy(p.gameObject);
            _cherrySplits.Clear();
        }
    }

    /// <summary>Two visibly independent pieces, driven wholly by the board step rather than colliders on prop art.</summary>
    public sealed class CherrySplitView : MonoBehaviour
    {
        readonly CherrySplitRules.Traveler[] _fruit = new CherrySplitRules.Traveler[2];
        readonly Transform[] _models = new Transform[2];
        readonly bool[] _resolved = new bool[2];
        readonly Vector3[] _last = new Vector3[2];
        readonly float[] _finish = new float[2];
        readonly Color32[] _colors = {
            new Color32(255, 113, 127, 230), new Color32(138, 252, 206, 232) };
        readonly List<Vector3> _vertices = new List<Vector3>(100);
        readonly List<Color32> _tints = new List<Color32>(100);
        readonly List<int> _indices = new List<int>(140);
        BattleController _battle;
        CrewBase _owner;
        Mesh _mesh;
        Material _surface;

        internal static CherrySplitView Create(BattleController battle, CrewBase owner, Vector3 root, Vector3 incoming)
        {
            var node = new GameObject("樱桃甜果 · 分枝");
            node.layer = 31;
            node.transform.SetParent(battle.transform, true);
            node.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var split = node.AddComponent<CherrySplitView>();
            split._battle = battle;
            split._owner = owner;
            CherrySplitRules.Split(incoming, out var coral, out var mint);
            // The first slab sweeps still start at the mother, so offset art cannot tunnel into a nearby pawn.
            split._fruit[0] = new CherrySplitRules.Traveler(root, coral);
            split._fruit[1] = new CherrySplitRules.Traveler(root, mint);
            split._last[0] = split._last[1] = root;

            var filter = node.AddComponent<MeshFilter>();
            var renderer = node.AddComponent<MeshRenderer>();
            split._mesh = new Mesh { name = "CherryRollRipples" };
            split._mesh.MarkDynamic();
            filter.sharedMesh = split._mesh;
            split._surface = PixelartMaterialFactory.CreateTransparentUnlit("CherryRollRipples", Color.white, true);
            renderer.sharedMaterial = split._surface;
            renderer.enabled = split._surface != null;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var art = Resources.Load<CherrySplitArt>(CherrySplitArt.ResourceKey);
            for (int i = 0; i < 2; i++) split._models[i] = split.MakeFruit(art, root, i);
            return split;
        }

        Transform MakeFruit(CherrySplitArt art, Vector3 root, int i)
        {
            if (art?.Fruit == null) return null;
            var pivot = new GameObject(i == 0 ? "珊瑚甜果" : "青露甜果");
            pivot.transform.SetParent(transform, true);
            pivot.layer = _owner == null ? 0 : _owner.gameObject.layer;
            pivot.AddComponent<OutlineGroup>();
            var model = Instantiate(art.Fruit, pivot.transform, false);
            var rs = model.GetComponentsInChildren<MeshRenderer>(true);
            if (rs.Length == 0) { Destroy(pivot); return null; }
            Bounds bounds = rs[0].bounds;
            for (int a = 1; a < rs.Length; a++) bounds.Encapsulate(rs[a].bounds);
            float span = bounds.size.magnitude;
            if (span > .001f) model.transform.localScale *= 2f * CherrySplitRules.Radius * .97f / span;
            bounds = rs[0].bounds;
            for (int a = 1; a < rs.Length; a++) { bounds.Encapsulate(rs[a].bounds); }
            model.transform.localPosition -= bounds.center - pivot.transform.position;
            foreach (var r in rs)
            {
                var materials = r.sharedMaterials;
                for (int slot = 0; slot < materials.Length; slot++)
                {
                    string name = materials[slot] != null ? materials[slot].name : string.Empty;
                    if (i == 1 && (name.Contains("Fruit") || name.Contains("Coral") || name.Contains("Plum")))
                        materials[slot] = name.Contains("Plum") ? art.DarkMint : art.Mint;
                }
                r.sharedMaterials = materials;
                r.gameObject.layer = pivot.layer;
            }
            pivot.transform.position = root;
            return pivot.transform;
        }

        internal bool Step(float dt)
        {
            bool active = false;
            _vertices.Clear(); _indices.Clear(); _tints.Clear();
            int ownerId = _owner != null ? _owner.CrewId : int.MinValue;
            for (int i = 0; i < 2; i++)
            {
                if (!_resolved[i])
                {
                    var outcome = CherrySplitRules.Advance(_battle.PhysicsWorld, ref _fruit[i], dt,
                        ownerId, out var contact);
                    if (outcome == CherrySplitRules.Result.Crew)
                        ApplyPieceContact(i, contact.ObstacleId);
                    if (outcome != CherrySplitRules.Result.Moving)
                    {
                        _resolved[i] = true;
                        _finish[i] = outcome == CherrySplitRules.Result.Water ? .12f : .21f;
                        if (_models[i] != null) _models[i].gameObject.SetActive(false);
                    }
                }
                else _finish[i] -= dt;

                Vector3 p = _fruit[i].Position;
                if (!_resolved[i])
                {
                    active = true;
                    if (_models[i] != null)
                    {
                        _models[i].position = p;
                        Vector3 axis = Vector3.Cross(Vector3.up, _fruit[i].Mode.Heading);
                        _models[i].rotation = Quaternion.AngleAxis(125f * _fruit[i].Distance, axis);
                    }
                    Stroke(_last[i] - Vector3.up * .12f, p - Vector3.up * .12f, .075f, _colors[i]);
                    Ring(p + Vector3.up * .035f, .24f, _colors[i]);
                    _last[i] = p;
                }
                else if (_finish[i] > 0f)
                {
                    active = true;
                    float phase = 1f - _finish[i] / .21f;
                    Ring(p + Vector3.up * .06f, .24f + phase * .54f, Fade(_colors[i], 1f - phase));
                }
            }
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_tints);
            _mesh.SetTriangles(_indices, 0);
            return !active;
        }

        void ApplyPieceContact(int index, int id)
        {
            foreach (var unit in _battle.AllCrews)
            {
                if (unit == null || !unit.Alive || unit.CrewId != id) continue;
                var side = _fruit[index].Mode;
                unit.ApplyImpulseDelta(side.Heading * side.Push + Vector3.up * (side.Coral ? .9f : .46f));
                unit.SubtractHealth(side.Damage);
                if (_owner != null) _owner.AddEvilness(.5f);
                return;
            }
        }

        void Ring(Vector3 p, float radius, Color32 color)
        {
            Vector3 a = p + Vector3.right * radius;
            for (int i = 1; i <= 10; i++)
            {
                float t = i * Mathf.PI * .2f;
                Vector3 b = p + new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t)) * radius;
                Stroke(a, b, .021f, color);
                a = b;
            }
        }

        void Stroke(Vector3 a, Vector3 b, float width, Color32 color)
        {
            Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized) * width;
            int i = _vertices.Count;
            _vertices.Add(a - side); _vertices.Add(a + side); _vertices.Add(b + side); _vertices.Add(b - side);
            _tints.Add(color); _tints.Add(color); _tints.Add(Fade(color, .48f)); _tints.Add(Fade(color, .48f));
            _indices.Add(i); _indices.Add(i + 1); _indices.Add(i + 2);
            _indices.Add(i); _indices.Add(i + 2); _indices.Add(i + 3);
        }

        static Color32 Fade(Color32 color, float opacity)
        { color.a = (byte)Mathf.Clamp(Mathf.RoundToInt(color.a * opacity), 0, 255); return color; }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_surface != null) Destroy(_surface);
        }
    }
}
