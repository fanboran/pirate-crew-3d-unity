using System;
using System.Collections.Generic;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Battle
{
    /// <summary>World-space, depth-tested clues for the exact volume used by the field actions.</summary>
    public sealed class FieldWeaponView : MonoBehaviour
    {
        const int OverlayLayer = 31;
        static readonly Color32 AnchorAmber = new Color32(255, 185, 92, 235);
        static readonly Color32 WaveIvory = new Color32(203, 250, 245, 238);
        static readonly Color32 WaveGlass = new Color32(63, 194, 200, 136);
        static readonly Color32 WaveDeep = new Color32(31, 111, 149, 35);

        readonly List<Vector3> _v = new List<Vector3>(420);
        readonly List<Color32> _c = new List<Color32>(420);
        readonly List<int> _t = new List<int>(600);
        Mesh _mesh;
        Material _material;
        Transform _anchor;
        float _anchorBottomOffset;
        bool _started;

        internal static FieldWeaponView Create(Transform parent)
        {
            var host = new GameObject("场地武器 · 范围与先兆");
            host.layer = OverlayLayer;
            host.transform.SetParent(parent, true);
            host.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var view = host.AddComponent<FieldWeaponView>();
            view.Prepare();
            return view;
        }

        internal static FieldWeaponView Begin(Transform parent, FieldWeaponPlan plan)
        {
            var view = Create(parent);
            view._started = true;
            if (plan.Weapon == WeaponId.Anchor) view.MakeAnchor(plan);
            view.ShowAction(plan, 0f);
            return view;
        }

        void Prepare()
        {
            var filter = gameObject.AddComponent<MeshFilter>();
            var renderer = gameObject.AddComponent<MeshRenderer>();
            _mesh = new Mesh { name = "FieldWeaponWorldClues" };
            _mesh.MarkDynamic();
            filter.sharedMesh = _mesh;
            _material = PixelartMaterialFactory.CreateTransparentUnlit("FieldWeaponContacts", Color.white, true);
            renderer.sharedMaterial = _material;
            renderer.enabled = _material != null;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
        }

        void MakeAnchor(in FieldWeaponPlan plan)
        {
            GameObject prefab = Resources.Load<FieldWeaponArt>(FieldWeaponArt.ResourceKey)?.CloudAnchor;
            if (prefab == null) return;
            var host = new GameObject("落锚 · 原生云锚");
            host.transform.SetParent(transform, true);
            host.AddComponent<OutlineGroup>();
            _anchor = host.transform;
            var model = Instantiate(prefab, _anchor, false);
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            float across = Mathf.Max(bounds.size.x, bounds.size.z);
            if (across > .01f)
                model.transform.localScale *= plan.HalfWidth * 1.80f / across;
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            _anchorBottomOffset = bounds.min.y;
        }

        internal void Preview(in FieldWeaponPlan plan)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            BeginMesh();
            if (plan.Weapon == WeaponId.Anchor)
                AnchorMarker(plan, .65f, false);
            else
                WaveMarker(plan, .80f);
            PutMesh();
        }

        internal void ShowAction(in FieldWeaponPlan plan, float age)
        {
            if (!_started) return;
            BeginMesh();
            if (plan.Weapon == WeaponId.Anchor)
            {
                float bottom = FieldWeaponRules.AnchorBottomAt(plan, age);
                if (_anchor != null)
                {
                    _anchor.position = new Vector3(plan.Origin.x, bottom - _anchorBottomOffset, plan.Origin.z);
                    float impactAge = age - (FieldWeaponRules.AnchorMarkSeconds + FieldWeaponRules.AnchorFallSeconds);
                    if (impactAge > .18f)
                        _anchor.gameObject.SetActive(false);
                }
                AnchorMarker(plan, 1f, bottom - plan.Floor < .06f);
            }
            else if (age < FieldWeaponRules.WaveTraceSeconds)
                WaveMarker(plan, 1f);
            else
                WaveFront(plan, FieldWeaponRules.WaveFrontAt(plan, age), age);
            PutMesh();
        }

        void AnchorMarker(in FieldWeaponPlan plan, float opacity, bool struck)
        {
            Vector3 center = plan.Origin + Vector3.up * .048f;
            const int sides = 16;
            float radius = plan.HalfWidth;
            Color32 color = Fade(AnchorAmber, opacity);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float b = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 d1 = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                Quad(center + d0 * radius, center + d1 * radius, center + d1 * (radius - .07f),
                    center + d0 * (radius - .07f), color, color);
                if (struck && (i & 1) == 0)
                    Tri(center + d0 * (radius - .18f), center + d1 * radius,
                        center + d0 * (radius + .45f), color, Fade(color, .08f), Fade(color, .01f));
            }
            Stroke(center + Vector3.left * .28f, center + Vector3.right * .28f, .045f, color);
            Stroke(center + Vector3.forward * .28f, center + Vector3.back * .28f, .045f, color);
        }

        void WaveMarker(in FieldWeaponPlan p, float alpha)
        {
            Vector3 y = Vector3.up * (p.Crest - p.Floor + .025f);
            Vector3 start = p.Origin + y;
            Color32 light = Fade(WaveIvory, alpha * .71f);
            Color32 dark = Fade(WaveGlass, alpha * .40f);
            for (int lane = 1; lane < p.LaneCount; lane++)
            {
                Vector3 a = start + p.Side * p.LaneSide(lane - 1);
                Vector3 b = start + p.Side * p.LaneSide(lane);
                float aa = p.LaneStop(lane - 1), bb = p.LaneStop(lane);
                if (aa <= 0f && bb <= 0f) continue;
                Quad(a, b, b + p.Direction * bb, a + p.Direction * aa, dark, Fade(dark, .32f));
                Stroke(a + p.Direction * aa, b + p.Direction * bb, .04f, light);
            }

            for (int edge = 0; edge <= p.LaneCount - 1; edge += p.LaneCount - 1)
            {
                Vector3 side = start + p.Side * p.LaneSide(edge);
                float stop = p.LaneStop(edge);
                for (float step = 0f; step < stop; step += 1.04f)
                    Stroke(side + p.Direction * step,
                        side + p.Direction * Mathf.Min(stop, step + .52f), .045f, light);
            }

            // Three chevrons convey travel direction over the actual low-volume plane.
            float centerStop = p.StopAt(0f);
            for (float d = 1f; d + .55f < centerStop; d += 1.9f)
            {
                Vector3 c = start + p.Direction * d;
                Vector3 tip = c + p.Direction * .45f;
                Stroke(c - p.Side * .24f, tip, .042f, light);
                Stroke(c + p.Side * .24f, tip, .042f, light);
            }
        }

        void WaveFront(in FieldWeaponPlan p, float front, float age)
        {
            for (int lane = 1; lane < p.LaneCount; lane++)
            {
                float stopA = p.LaneStop(lane - 1), stopB = p.LaneStop(lane);
                if (front > Mathf.Max(stopA, stopB) + 1.45f || (stopA <= 0f && stopB <= 0f)) continue;
                Vector3 a = p.Origin + p.Side * p.LaneSide(lane - 1)
                    + p.Direction * Mathf.Min(front, stopA);
                Vector3 b = p.Origin + p.Side * p.LaneSide(lane)
                    + p.Direction * Mathf.Min(front, stopB);
                float h = p.Crest - p.Floor;
                float ra = .88f + Mathf.Sin(lane * 2.08f + age * 13f) * .105f;
                float rb = .88f + Mathf.Sin((lane + 1) * 2.08f + age * 13f) * .105f;
                Vector3 at = a + Vector3.up * h * ra + p.Direction * .31f;
                Vector3 bt = b + Vector3.up * h * rb + p.Direction * .31f;
                Vector3 aMid = a + Vector3.up * h * .47f;
                Vector3 bMid = b + Vector3.up * h * .47f;
                Quad(a, b, bMid, aMid, WaveDeep, WaveGlass);
                Quad(aMid, bMid, bt, at, WaveGlass, WaveIvory);
                Quad(at, bt, bt - p.Direction * .82f - Vector3.up * .14f,
                    at - p.Direction * .82f - Vector3.up * .14f, WaveIvory, Fade(WaveGlass, .3f));
                if (lane % 2 == 1)
                {
                    Vector3 dr = p.Direction * (.24f + .08f * (lane % 3));
                    Vector3 splash = (at + bt) * .5f + Vector3.up * (.21f + .07f * (lane % 3));
                    Tri(splash, splash + dr, splash + p.Side * .11f + Vector3.up * .12f,
                        WaveIvory, Fade(WaveIvory, .11f), WaveIvory);
                }
            }
        }

        void BeginMesh()
        {
            _v.Clear(); _t.Clear(); _c.Clear();
        }

        void PutMesh()
        {
            if (_mesh == null) return;
            _mesh.Clear();
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t, 0);
        }

        void Stroke(Vector3 a, Vector3 b, float half, Color32 color)
        {
            Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized) * half;
            Quad(a - side, a + side, b + side, b - side, color, color);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 near, Color32 far)
        {
            Tri(a, b, c, near, near, far);
            Tri(a, c, d, near, far, far);
        }

        void Tri(Vector3 a, Vector3 b, Vector3 c, Color32 ca, Color32 cb, Color32 cc)
        {
            int i = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c);
            _c.Add(ca); _c.Add(cb); _c.Add(cc);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
        }

        static Color32 Fade(Color32 c, float opacity)
        {
            c.a = (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * opacity), 0, 255);
            return c;
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}
