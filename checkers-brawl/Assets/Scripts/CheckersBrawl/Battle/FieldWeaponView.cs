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
        Transform _anchor, _doll;
        static readonly Color32 DollThread = new Color32(197, 166, 242, 223);
        static readonly Color32 DollDanger = new Color32(255, 112, 125, 238);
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
            var definitions = Resources.Load<FieldWeaponArt>(FieldWeaponArt.ResourceKey);
            GameObject prefab = Resources.Load<GameObject>("GameplayProps/OrbitalDerelict");
            bool orbital = prefab != null;
            if (!orbital && definitions != null) prefab = definitions.CloudAnchor;
            if (prefab == null) return;
            var host = new GameObject("落锚 · 原生云锚");
            host.transform.SetParent(transform, true);
            host.AddComponent<OutlineGroup>();
            _anchor = host.transform;
            var model = Instantiate(prefab, _anchor, false);
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            if (orbital && definitions != null)
                foreach (var renderer in renderers) definitions.SetOrbitalMaterial(renderer);

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            float across = Mathf.Max(bounds.size.x, bounds.size.z);
            if (across > .01f)
                model.transform.localScale *= FieldWeaponRules.AnchorHullRadius * 2f / across;
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            _anchorBottomOffset = bounds.min.y;
        }

        // 返还与画面同源的友伤枚数，HUD 不另算一套范围。
        internal int Preview(in FieldWeaponPlan plan, IReadOnlyList<CrewBase> crews, int ownTeam)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            BeginMesh();
            bool anchor = plan.Weapon == WeaponId.Anchor;
            if (anchor) AnchorMarker(plan, 1f, -1f);
            else WaveMarker(plan, .8f);
            int friendlies = 0;
            foreach (var unit in crews)
            {
                if (unit == null || !unit.Alive) continue;
                bool exposed = anchor
                    ? FieldWeaponRules.IntersectsAnchor(plan, unit.PhysicsCenter, unit.WorldHalfExtents)
                    : FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length, unit.PhysicsCenter, unit.WorldHalfExtents);
                if (!exposed) continue;
                Vector3 foot = unit.PhysicsCenter - Vector3.up * (unit.WorldHalfExtents.y - .08f);
                bool friendly = unit.TeamIndex == ownTeam;
                if (friendly) friendlies++;
                Color32 color = friendly ? DollDanger : anchor ? AnchorAmber : WaveIvory;
                MarkDiamond(foot, .76f, color);
            }
            PutMesh();
            return friendlies;
        }

        internal void ShowAction(in FieldWeaponPlan plan, float age)
        {
            if (!_started) return;
            BeginMesh();
            if (plan.Weapon == WeaponId.Anchor)
            {
                float bottom = FieldWeaponRules.AnchorBottomAt(plan, age);
                float impactAge = age - (FieldWeaponRules.AnchorMarkSeconds + FieldWeaponRules.AnchorFallSeconds);
                if (_anchor != null)
                {
                    _anchor.position = new Vector3(plan.Origin.x, bottom - _anchorBottomOffset, plan.Origin.z);
                    if (impactAge > .43f)
                        _anchor.gameObject.SetActive(false);
                }
                AnchorMarker(plan, 1f, impactAge);
            }
            else if (age < FieldWeaponRules.WaveTraceSeconds)
                WaveMarker(plan, 1f);
            else
                WaveFront(plan, FieldWeaponRules.WaveFrontAt(plan, age), age);
            PutMesh();
        }

        void AnchorMarker(in FieldWeaponPlan plan, float opacity, float impactAge)
        {
            Vector3 center = plan.Origin + Vector3.up * .048f;
            const int sides = 64;
            float radius = plan.HalfWidth;
            Color32 color = Fade(AnchorAmber, opacity);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float b = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 d1 = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                Quad(center + d0 * radius, center + d1 * radius, center + d1 * (radius - .14f),
                    center + d0 * (radius - .14f), color, color);
                float hull = FieldWeaponRules.AnchorHullRadius;
                if ((i & 1) == 0)
                    Stroke(center + d0 * hull, center + d1 * hull, .055f, color);
                if (impactAge < 0f) continue;
                // 触地一刻整圈同时亮起，随后由内向外消退。
                float t = Mathf.Clamp01(impactAge / FieldWeaponRules.AnchorRecoverSeconds);
                float inner = Mathf.Lerp(hull, radius, t);
                Quad(center + d0 * radius, center + d1 * radius, center + d1 * inner, center + d0 * inner,
                    Fade(color, .64f * (1f - t)), Fade(color, .05f));
            }
            Stroke(center + Vector3.left * .28f, center + Vector3.right * .28f, .045f, color);
            Stroke(center + Vector3.forward * .28f, center + Vector3.back * .28f, .045f, color);
        }

        void WaveMarker(in FieldWeaponPlan p, float alpha)
        {
            Vector3 y = Vector3.up * (p.Crest - p.Floor);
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
                for (float step = 0f; step < stop; step += Mathf.Max(1.04f, stop / 23f))
                    Stroke(side + p.Direction * step,
                        side + p.Direction * Mathf.Min(stop, step + .52f), .045f, light);
            }

            // 水平标尺穿过可见区，不能只有画外地图边缘能读出高度。
            float gap = Mathf.Max(3f, p.Length / 18f);
            for (float d = gap * .5f; d < p.Length; d += gap)
            {
                Vector3 c = start + p.Direction * d;
                Stroke(c - p.Side * p.HalfWidth, c + p.Side * p.HalfWidth, .045f, Fade(light, .78f));
            }

            // Three chevrons convey travel direction over the actual low-volume plane.
            float centerStop = p.StopAt(0f);
            for (int mark = -1; mark <= 1; mark++)
            {
                Vector3 c = start + p.Side * (p.HalfWidth * mark * .56f);
                Vector3 tip = c + p.Direction * Mathf.Min(2.5f, p.Length * .10f);
                Stroke(c - p.Side * .63f, tip, .11f, light);
                Stroke(c + p.Side * .63f, tip, .11f, light);
            }
            for (float d = 1f; d + .55f < centerStop; d += Mathf.Max(1.9f, centerStop / 13f))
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
                if (front > Mathf.Max(stopA, stopB) + FieldWeaponRules.WaveTail(p) || (stopA <= 0f && stopB <= 0f)) continue;
                Vector3 a = p.Origin + p.Side * p.LaneSide(lane - 1)
                    + p.Direction * Mathf.Min(front, stopA);
                Vector3 b = p.Origin + p.Side * p.LaneSide(lane)
                    + p.Direction * Mathf.Min(front, stopB);
                float h = p.Crest - p.Floor;
                // 浪冠始终在判定的水位线上；仅浪花起伏。
                Vector3 at = a + Vector3.up * h;
                Vector3 bt = b + Vector3.up * h;
                Vector3 aMid = a + Vector3.up * h * .47f;
                Vector3 bMid = b + Vector3.up * h * .47f;
                Quad(a, b, bMid, aMid, WaveDeep, WaveGlass);
                Quad(aMid, bMid, bt, at, WaveGlass, WaveIvory);
                Quad(at, bt, bt - p.Direction * .82f - Vector3.up * .14f,
                    at - p.Direction * .82f - Vector3.up * .14f, WaveIvory, Fade(WaveGlass, .3f));
                if (lane % 2 == 1)
                {
                    Vector3 dr = p.Direction * (.24f + .08f * (lane % 3));
                    Vector3 splash = (at + bt) * .5f + Vector3.up * (.21f + .1f * Mathf.Sin(lane * 2.08f + age * 13f));
                    Tri(splash, splash + dr, splash + p.Side * .11f + Vector3.up * .12f,
                        WaveIvory, Fade(WaveIvory, .11f), WaveIvory);
                }
            }
        }

        internal void ShowDoll(CrewBase owner, CrewBase target, in DollMovePlan plan, bool showPath, float age)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            BeginMesh();
            if (owner == null || target == null || !target.Alive) { PutMesh(); return; }
            Vector3 head = target.PhysicsCenter + Vector3.up * (target.WorldHalfExtents.y + .27f);
            Vector3 pivot = owner.PhysicsCenter + Vector3.up * (owner.WorldHalfExtents.y + .22f);
            bool danger = showPath && plan.Destination.Kind == BallisticHitKind.Water;
            Color32 color = danger ? DollDanger : DollThread;
            // The targeted piece identified before aiming, distinct from ordinary selection.
            float r = .27f + .045f * Mathf.Sin(age * 14f);
            MarkDiamond(head, r, color);
            if (age > 0f)
            {
                if (_doll == null)
                {
                    GameObject prefab = Resources.Load<FieldWeaponArt>(FieldWeaponArt.ResourceKey)?.VotiveDoll;
                    if (prefab != null)
                    {
                        var root = new GameObject("影偶 · 结绳");
                        root.transform.SetParent(transform, true);
                        root.AddComponent<OutlineGroup>();
                        _doll = root.transform;
                        var model = Instantiate(prefab, _doll, false);
                        model.transform.localScale *= .72f;
                    }
                }
                if (_doll != null)
                {
                    _doll.position = pivot + Vector3.up * .25f;
                    _doll.localRotation = Quaternion.Euler(0f, age * 105f, 0f);
                }
            }

            Vector3 bow = (pivot + head) * .5f + Vector3.up * .8f;
            for (int i = 0; i < 13; i += 2)
            {
                float a = i / 13f, b = (i + 1) / 13f;
                Stroke(Curve(pivot, bow, head, a), Curve(pivot, bow, head, b), .027f, Fade(DollThread, .68f));
            }

            if (showPath && plan.SampleCount > 0)
            {
                Vector3 from = plan.Origin;
                for (int i = 0; i < plan.SampleCount; i++)
                {
                    Vector3 to = plan.Samples[i];
                    if ((i & 1) == 0) Stroke(from, to, .036f, Fade(color, .86f));
                    from = to;
                }
                Vector3 p = plan.Destination.SurfacePoint + Vector3.up * .055f;
                MarkDiamond(p, .53f, color);
                if (danger)
                {
                    Stroke(p + new Vector3(-.26f, 0, -.26f), p + new Vector3(.26f, 0, .26f), .035f, color);
                    Stroke(p + new Vector3(.26f, 0, -.26f), p + new Vector3(-.26f, 0, .26f), .035f, color);
                }
            }
            PutMesh();
        }

        void MarkDiamond(Vector3 p, float r, Color32 color)
        {
            Vector3 a = p + Vector3.right * r, b = p + Vector3.forward * r;
            Vector3 c = p + Vector3.left * r, d = p + Vector3.back * r;
            Stroke(a, b, .036f, color); Stroke(b, c, .036f, color);
            Stroke(c, d, .036f, color); Stroke(d, a, .036f, color);
        }

        static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, float t) =>
            Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t);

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
