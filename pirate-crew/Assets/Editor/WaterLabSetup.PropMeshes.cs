// WaterLabSetup 的 程序化低模道具网格 分片。
// 入口与契约见 WaterLabSetup.cs。
// 本文件只含搬运成员，逻辑未改。

using System.Collections.Generic;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    public static partial class WaterLabSetup
    {
        /// <summary>低模岩石：正二十面体（20 面）顶点径向抖动 + **平面着色**。
        /// 平面法线显式按「面心朝外」定向并同步翻转绕序 → 不依赖灵感来源的顶点序，
        /// 背面剔除与法线都不会翻（低模岩石的棱面观感也由此而来）。</summary>
        static Mesh BuildRockMesh(int seed, float roughness)
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new[]
            {
                new Vector3(-1,  t,  0), new Vector3( 1,  t,  0), new Vector3(-1, -t,  0), new Vector3( 1, -t,  0),
                new Vector3( 0, -1,  t), new Vector3( 0,  1,  t), new Vector3( 0, -1, -t), new Vector3( 0,  1, -t),
                new Vector3( t,  0, -1), new Vector3( t,  0,  1), new Vector3(-t,  0, -1), new Vector3(-t,  0,  1),
            };
            var tri = new[]
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            var rnd = new System.Random(seed);
            var dir = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                dir[i] = v[i].normalized;
                dir[i] *= 1f + (float)(rnd.NextDouble() * 2.0 - 1.0) * roughness;
            }

            var verts = new Vector3[tri.Length];
            var norms = new Vector3[tri.Length];
            var tris = new int[tri.Length];
            for (int f = 0; f < tri.Length; f += 3)
            {
                Vector3 a = dir[tri[f]], b = dir[tri[f + 1]], c = dir[tri[f + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                Vector3 center = (a + b + c) / 3f;
                if (Vector3.Dot(n, center) < 0f) { (b, c) = (c, b); n = -n; } // 面心朝外
                verts[f] = a; verts[f + 1] = b; verts[f + 2] = c;
                n.Normalize();
                norms[f] = n; norms[f + 1] = n; norms[f + 2] = n;
                tris[f] = f; tris[f + 1] = f + 1; tris[f + 2] = f + 2;
            }

            var mesh = new Mesh { name = "WaterLabRock" };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>海草/滩草簇：一丛若干片锥形草叶（三棱柱两段，低模平面着色）。
        /// 单丛一个 mesh，避免每片草叶一个 GameObject 的 draw call 爆炸。</summary>
        static Mesh BuildBladeCluster(int seed, int minBlades, int maxBlades,
            float minHeight, float maxHeight, float minWidth, float maxWidth, float spread)
        {
            var rnd = new System.Random(seed);
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            int blades = rnd.Next(minBlades, maxBlades + 1);
            for (int b = 0; b < blades; b++)
            {
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float rad = Mathf.Lerp(0.02f, spread, (float)rnd.NextDouble());
                float bx = Mathf.Cos(ang) * rad;
                float bz = Mathf.Sin(ang) * rad;
                float h = Mathf.Lerp(minHeight, maxHeight, (float)rnd.NextDouble());
                float w = Mathf.Lerp(minWidth, maxWidth, (float)rnd.NextDouble());
                float lean = 0.12f + 0.30f * (float)rnd.NextDouble();
                Vector3 p0 = new Vector3(bx, 0f, bz);
                Vector3 p1 = p0 + new Vector3(Mathf.Cos(ang) * lean * 0.45f, h * 0.55f, Mathf.Sin(ang) * lean * 0.45f);
                Vector3 p2 = p0 + new Vector3(Mathf.Cos(ang) * lean, h, Mathf.Sin(ang) * lean);
                AddTaperedPrism(verts, norms, tris, p0, p1, p2, w, w * 0.55f, w * 0.10f, 3);
            }
            return FinishMesh("WaterLabBladeCluster", verts, norms, tris);
        }

        /// <summary>珊瑚丛：若干向上/向外分叉的四棱锥枝，两段收尖。</summary>
        static Mesh BuildCoralMesh(int seed)
        {
            var rnd = new System.Random(seed);
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            int branches = rnd.Next(5, 9);
            for (int b = 0; b < branches; b++)
            {
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float len = Mathf.Lerp(0.40f, 0.95f, (float)rnd.NextDouble());
                float outward = Mathf.Lerp(0.12f, 0.45f, (float)rnd.NextDouble());
                Vector3 p0 = new Vector3(Mathf.Cos(ang) * 0.05f, -0.02f, Mathf.Sin(ang) * 0.05f);
                Vector3 p1 = p0 + new Vector3(Mathf.Cos(ang) * outward * 0.55f, len * 0.58f, Mathf.Sin(ang) * outward * 0.55f);
                Vector3 p2 = p1 + new Vector3(Mathf.Cos(ang) * outward * 0.45f + ((float)rnd.NextDouble() - 0.5f) * 0.10f,
                                             len * 0.42f,
                                             Mathf.Sin(ang) * outward * 0.45f + ((float)rnd.NextDouble() - 0.5f) * 0.10f);
                AddTaperedPrism(verts, norms, tris, p0, p1, p2, 0.085f, 0.055f, 0.018f, 4);
            }
            return FinishMesh("WaterLabCoral", verts, norms, tris);
        }

        /// <summary>海星：五角星薄片（顶面扇形 10 三角），平贴沙面。</summary>
        static Mesh BuildStarfishMesh(int seed)
        {
            var rnd = new System.Random(seed);
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            float outer = Mathf.Lerp(0.16f, 0.22f, (float)rnd.NextDouble());
            float inner = outer * 0.42f;
            Vector3 center = new Vector3(0f, 0.025f, 0f);
            var rim = new Vector3[10];
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI / 5f;
                float r = (i % 2 == 0) ? outer : inner;
                rim[i] = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            }
            for (int i = 0; i < 10; i++)
                AddTriangle(verts, norms, tris, center, rim[i], rim[(i + 1) % 10], center - Vector3.up);
            return FinishMesh("WaterLabStarfish", verts, norms, tris);
        }

        /// <summary>把两段锥形棱柱（p0→p1→p2，半径 r0/r1/r2）写进共享缓冲。
        /// 面法线按「背离轴心」定向，背面剔除在任意视角都至少留一面。</summary>
        static void AddTaperedPrism(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            Vector3 p0, Vector3 p1, Vector3 p2, float r0, float r1, float r2, int sides)
        {
            Vector3[] ring0 = Ring(p0, p1, r0, sides);
            Vector3[] ring1 = Ring(p1, p2, r1, sides);
            Vector3[] ring2 = Ring(p2, p2 + (p2 - p1), r2, sides);
            AddRingBand(verts, norms, tris, ring0, ring1);
            AddRingBand(verts, norms, tris, ring1, ring2);
        }

        static Vector3[] Ring(Vector3 a, Vector3 b, float radius, int sides)
        {
            Vector3 axis = b - a;
            if (axis.sqrMagnitude < 1e-8f) axis = Vector3.up;
            axis.Normalize();
            Vector3 right = Vector3.Cross(axis, Vector3.forward);
            if (right.sqrMagnitude < 1e-5f) right = Vector3.Cross(axis, Vector3.right);
            right.Normalize();
            Vector3 fwd = Vector3.Cross(right, axis).normalized;
            var ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = i * Mathf.PI * 2f / sides;
                ring[i] = a + (right * Mathf.Cos(ang) + fwd * Mathf.Sin(ang)) * radius;
            }
            return ring;
        }

        static void AddRingBand(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            Vector3[] lo, Vector3[] hi)
        {
            int sides = lo.Length;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = lo[i], b = lo[(i + 1) % sides];
                Vector3 c = hi[(i + 1) % sides], d = hi[i];
                Vector3 mid = (a + b + c + d) * 0.25f;
                AddTriangle(verts, norms, tris, a, b, c, mid);
                AddTriangle(verts, norms, tris, a, c, d, mid);
            }
        }

        static void AddTriangle(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Vector3 outwardFrom)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-10f) return;
            n.Normalize();
            if (Vector3.Dot(n, (a + b + c) / 3f - outwardFrom) < 0f)
            {
                (b, c) = (c, b);
                n = -n;
            }
            int i0 = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
            tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
        }

        static Mesh FinishMesh(string name, List<Vector3> verts, List<Vector3> norms, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
