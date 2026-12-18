using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Battle
{
    /// <summary>Actual flight line, moving valid-delivery marker and visible courier and parcel.</summary>
    public sealed class GullCourierView : MonoBehaviour
    {
        static readonly Color32 Feather = new Color32(238, 250, 244, 222);
        static readonly Color32 Mint = new Color32(112, 232, 208, 225);
        static readonly Color32 Warm = new Color32(252, 192, 112, 210);
        readonly List<Vector3> _v = new List<Vector3>(160);
        readonly List<Color32> _c = new List<Color32>(160);
        readonly List<int> _t = new List<int>(240);
        Mesh _mesh;
        Material _ink;
        Transform _bird, _left, _right;
        readonly Transform[] _parcels = new Transform[GullDeliveryRules.CargoPerTrip];
        bool _characters;

        internal static GullCourierView Create(Transform parent)
        {
            var root = new GameObject("海鸥投递 · 飞带");
            root.transform.SetParent(parent, true);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.layer = 31;
            var view = root.AddComponent<GullCourierView>();
            view._mesh = new Mesh { name = "CourierGullWorldClues" };
            view._mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = view._mesh;
            var rend = root.AddComponent<MeshRenderer>();
            view._ink = PixelartMaterialFactory.CreateTransparentUnlit("CourierGullSignal", Color.white, true);
            rend.sharedMaterial = view._ink;
            rend.enabled = view._ink != null;
            rend.receiveShadows = false;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            return view;
        }

        void MakeCharacters()
        {
            _characters = true;
            var art = Resources.Load<GullCourierArt>(GullCourierArt.Key);
            if (art == null || art.Body == null || art.Wing == null) return;
            var bird = new GameObject("投递鸥 · 展翼");
            bird.transform.SetParent(transform, true);
            bird.AddComponent<OutlineGroup>();
            _bird = bird.transform;
            _bird.localScale = Vector3.one * 2.7f;
            AddPart(_bird, "FeatherBody", art.Body, art.Ivory, Vector3.zero);
            _right = AddPart(_bird, "LeadingWing", art.Wing, art.Steel, new Vector3(.041f, .035f, .02f));
            _left = AddPart(_bird, "TrailingWing", art.Wing, art.Ivory, new Vector3(-.041f, .035f, .02f));
            _left.localScale = new Vector3(-1f, 1f, 1f);
            var tag = AddPart(_bird, "Ribbon", art.Body, art.Ribbon, new Vector3(0f, -.065f, -.02f));
            tag.localScale = new Vector3(.46f, .4f, .74f);

            if (art.Parcel != null)
            {
                for (int i = 0; i < _parcels.Length; i++)
                {
                    var payload = new GameObject("投递鸥 · 果囊");
                    payload.transform.SetParent(transform, true);
                    payload.AddComponent<OutlineGroup>();
                    _parcels[i] = payload.transform;
                    var model = Instantiate(art.Parcel, _parcels[i], false);
                    var all = model.GetComponentsInChildren<Renderer>();
                    if (all.Length != 0)
                    {
                        Bounds bounds = all[0].bounds;
                        for (int j = 1; j < all.Length; j++) bounds.Encapsulate(all[j].bounds);
                        if (bounds.size.magnitude > .001f) model.transform.localScale *= .80f / bounds.size.magnitude;
                    }
                    payload.SetActive(false);
                }
            }
        }

        static Transform AddPart(Transform parent, string name, Mesh mesh, Material material, Vector3 p)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = p;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        internal void DrawPreview(in GullPass pass, Vector3 owner)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Begin();
            Vector3 side = Vector3.Cross(Vector3.up, pass.Direction);
            Vector3 edge = side * GullDeliveryRules.PulseRadius;
            Line(owner, pass.Start, .055f, Warm);
            Ring(pass.Start, .37f, Warm);
            for (float dist = 0f; dist < pass.Length; dist += Mathf.Max(.83f, pass.Length / 45f))
            {
                var a = pass.At(dist);
                var b = pass.At(dist + Mathf.Max(.46f, pass.Length / 92f));
                Line(a, b, .073f, Feather);
                Line(a + edge, b + edge, .058f, Mint);
                Line(a - edge, b - edge, .058f, Mint);
            }
            // 近处也画方向箭头，避免长航线的终点跑到画面外。
            for (float d = Mathf.Min(2.5f, pass.Length); d <= pass.Length; d += 6f)
            {
                Vector3 tip = pass.At(d);
                Vector3 tail = pass.At(d - 1.15f);
                Line(tail - side * .57f, tip, .086f, Warm);
                Line(tail + side * .57f, tip, .086f, Warm);
            }
            Ring(pass.At(pass.Length), .62f, Warm);
            Put();
        }

        internal void Animate(in GullPass pass, Vector3 position, float time, bool birdVisible,
            bool ready, Vector3 ground, int remaining)
        {
            if (!_characters) MakeCharacters();
            if (_bird != null)
            {
                _bird.gameObject.SetActive(birdVisible);
                _bird.SetPositionAndRotation(position, Quaternion.LookRotation(pass.Direction));
                float flight = Mathf.Sin(time * Mathf.PI * 4.6f) * 27f;
                _left.localRotation = Quaternion.AngleAxis(flight, Vector3.forward);
                _right.localRotation = Quaternion.AngleAxis(-flight, Vector3.forward);
            }
            Begin();
            if (ready)
            {
                Vector3 p = ground + Vector3.up * .045f;
                Ring(p, GullDeliveryRules.PulseRadius, Mint);
                Ring(p, .52f + .08f * Mathf.Sin(time * 9f), Mint);
                Vector3 post = position - Vector3.up * .25f;
                for (int i = 0; i < 9; i += 2)
                    Line(Vector3.Lerp(post, p, i / 9f), Vector3.Lerp(post, p, (i + 1f) / 9f),
                        .032f, Fade(Mint, .67f));
            }
            if (birdVisible)
            {
                Vector3 side = Vector3.Cross(Vector3.up, pass.Direction);
                for (int i = 0; i < GullDeliveryRules.CargoPerTrip; i++)
                {
                    Vector3 mark = position - Vector3.up * .61f + side * ((i - 1.5f) * .39f);
                    Ring(mark, .13f, i < remaining ? Warm : Fade(Feather, .24f));
                }
            }
        }

        internal void MarkExposed(Vector3 foot, bool ally) =>
            Ring(foot + Vector3.up * .07f, .64f, ally ? Warm : Feather);

        internal void ShowParcel(int index, Vector3 cargo, float age, bool falling, Vector3 ground, bool pulse)
        {
            var shape = _parcels[index];
            if (shape != null)
            {
                shape.gameObject.SetActive(falling);
                if (falling) shape.SetPositionAndRotation(cargo, Quaternion.Euler(0f, age * 226f, age * 113f));
            }
            if (falling) Ring(cargo + Vector3.up * .12f, .31f, Warm);
            if (pulse) Ring(ground + Vector3.up * .045f, GullDeliveryRules.PulseRadius, Fade(Feather, .68f));
        }

        internal void Flush() => Put();

        void Begin() { _v.Clear(); _c.Clear(); _t.Clear(); }
        void Put()
        {
            _mesh.Clear();
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t, 0);
        }

        void Ring(Vector3 p, float radius, Color32 color)
        {
            Vector3 a = p + Vector3.right * radius;
            int segments = radius > 1f ? 40 : 12;
            for (int i = 1; i <= segments; i++)
            {
                float t = i * 2f * Mathf.PI / segments;
                Vector3 b = p + new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t)) * radius;
                Line(a, b, radius > 1f ? .075f : .033f, color);
                a = b;
            }
        }

        void Line(Vector3 a, Vector3 b, float size, Color32 color)
        {
            Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized);
            if (side.sqrMagnitude < .01f) side = Vector3.right;
            side = side.normalized * size;
            int i = _v.Count;
            _v.Add(a - side); _v.Add(a + side); _v.Add(b + side); _v.Add(b - side);
            _c.Add(color); _c.Add(color); _c.Add(color); _c.Add(color);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
        }

        static Color32 Fade(Color32 color, float amount)
        { color.a = (byte)Mathf.Clamp(Mathf.RoundToInt(color.a * amount), 0, 255); return color; }
        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_ink != null) Destroy(_ink);
        }
    }
}
