using CheckersBrawl.SceneArt;
using UnityEngine;

namespace CheckersBrawl.MotifLab
{
    /// <summary>
    /// MotifLab 纯 C# 几何构造与物理/软体形变数学（无 UnityEngine.Object 实例化，无头验证台可直测）。
    /// </summary>
    public static class MotifLabMath
    {
        /// <summary>
        /// 向 <see cref="MeshBuffers"/> 追加一个带上下 45° 宽倒角与八边形切角立柱的平台块。
        /// <paramref name="topY"/> 为顶面世界 Y，<paramref name="height"/> 为总厚，<paramref name="bevel"/> 为切角宽度。
        /// </summary>
        public static void AddChamferedSlab(
            MeshBuffers buf,
            Vector3 centerXZ,
            float topY,
            float sizeX,
            float sizeZ,
            float height,
            float bevel)
        {
            float hx = Mathf.Max(0.2f, sizeX * 0.5f);
            float hz = Mathf.Max(0.2f, sizeZ * 0.5f);
            float b = Mathf.Clamp(bevel, 0.02f, Mathf.Min(hx, hz, height * 0.45f) * 0.9f);
            float botY = topY - height;
            float yTopIn = topY;
            float yTopEdge = topY - b;
            float yBotEdge = botY + b;
            float yBotIn = botY;

            // 八边形顶点偏移（内圈比外圈缩进 b，形成 45° 角切与上下倒角环）。
            Vector2[] outer = ChamferOctagon(hx, hz, b);
            Vector2[] inner = ChamferOctagon(hx - b, hz - b, b * 0.65f);

            // 顶面与底面盖板
            AddOctagonCap(buf, centerXZ, yTopIn, inner, faceUp: true);
            AddOctagonCap(buf, centerXZ, yBotIn, inner, faceUp: false);

            // 上斜坡环 / 垂直侧壁环 / 下斜坡环
            for (int i = 0; i < 8; i++)
            {
                int next = (i + 1) & 7;
                Vector3 ti0 = new Vector3(centerXZ.x + inner[i].x, yTopIn, centerXZ.z + inner[i].y);
                Vector3 ti1 = new Vector3(centerXZ.x + inner[next].x, yTopIn, centerXZ.z + inner[next].y);
                Vector3 te0 = new Vector3(centerXZ.x + outer[i].x, yTopEdge, centerXZ.z + outer[i].y);
                Vector3 te1 = new Vector3(centerXZ.x + outer[next].x, yTopEdge, centerXZ.z + outer[next].y);
                Vector3 be0 = new Vector3(centerXZ.x + outer[i].x, yBotEdge, centerXZ.z + outer[i].y);
                Vector3 be1 = new Vector3(centerXZ.x + outer[next].x, yBotEdge, centerXZ.z + outer[next].y);
                Vector3 bi0 = new Vector3(centerXZ.x + inner[i].x, yBotIn, centerXZ.z + inner[i].y);
                Vector3 bi1 = new Vector3(centerXZ.x + inner[next].x, yBotIn, centerXZ.z + inner[next].y);

                Vector2 mid = (outer[i] + outer[next]) * 0.5f;
                Vector3 outH = new Vector3(mid.x, 0f, mid.y).normalized;
                buf.AddQuad(ti0, ti1, te1, te0, (outH + Vector3.up).normalized);
                buf.AddQuad(te0, te1, be1, be0, outH);
                buf.AddQuad(be0, be1, bi1, bi0, (outH + Vector3.down).normalized);
            }
        }

        static Vector2[] ChamferOctagon(float hx, float hz, float c)
        {
            float cx = Mathf.Max(0.05f, hx - c);
            float cz = Mathf.Max(0.05f, hz - c);
            return new[]
            {
                new Vector2(cx, hz),
                new Vector2(hx, cz),
                new Vector2(hx, -cz),
                new Vector2(cx, -hz),
                new Vector2(-cx, -hz),
                new Vector2(-hx, -cz),
                new Vector2(-hx, cz),
                new Vector2(-cx, hz),
            };
        }

        static void AddOctagonCap(MeshBuffers buf, Vector3 centerXZ, float y, Vector2[] ring, bool faceUp)
        {
            var c = new Vector3(centerXZ.x, y, centerXZ.z);
            for (int i = 0; i < 8; i++)
            {
                int next = (i + 1) & 7;
                var a = new Vector3(centerXZ.x + ring[i].x, y, centerXZ.z + ring[i].y);
                var b = new Vector3(centerXZ.x + ring[next].x, y, centerXZ.z + ring[next].y);
                if (faceUp)
                    buf.AddTriangle(c, a, b);
                else
                    buf.AddTriangle(c, b, a);
            }
        }

        /// <summary>
        /// 向 <see cref="MeshBuffers"/> 追加一根正 N 棱柱（如六棱玄武岩柱），底面 y = baseY、顶面 y = topY。
        /// </summary>
        public static void AddPrism(
            MeshBuffers buf,
            Vector3 baseXZ,
            float baseY,
            float topY,
            float radius,
            int sides,
            float yawDeg = 0f,
            float topTaper = 1f)
        {
            if (sides < 3) sides = 3;
            float rBot = Mathf.Max(0.05f, radius);
            float rTop = Mathf.Max(0.05f, radius * topTaper);
            float yaw = yawDeg * Mathf.Deg2Rad;

            var topPts = new Vector3[sides];
            var botPts = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = yaw + i * (Mathf.PI * 2f / sides);
                float cos = Mathf.Cos(ang);
                float sin = Mathf.Sin(ang);
                topPts[i] = new Vector3(baseXZ.x + cos * rTop, topY, baseXZ.z + sin * rTop);
                botPts[i] = new Vector3(baseXZ.x + cos * rBot, baseY, baseXZ.z + sin * rBot);
            }

            Vector3 topCenter = new Vector3(baseXZ.x, topY, baseXZ.z);
            Vector3 botCenter = new Vector3(baseXZ.x, baseY, baseXZ.z);
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                buf.AddTriangle(topCenter, topPts[next], topPts[i]);
                buf.AddTriangle(botCenter, botPts[i], botPts[next]);

                Vector3 mid = ((topPts[i] + topPts[next]) * 0.5f) - topCenter;
                Vector3 outDir = new Vector3(mid.x, 0f, mid.z).normalized;
                buf.AddQuad(topPts[i], topPts[next], botPts[next], botPts[i], outDir);
            }
        }

        /// <summary>
        /// 追加中空方框（4 根方梁围成外框，用于花窗边框/门框等 360° 立体框架）。
        /// </summary>
        public static void AddHollowFrame(
            MeshBuffers buf,
            Vector3 center,
            float width,
            float height,
            float frameThick,
            float frameDepth,
            float yawDeg)
        {
            float rad = yawDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            var parent = new Matrix4x4(
                new Vector4(cos, 0f, -sin, 0f),
                new Vector4(0f, 1f, 0f, 0f),
                new Vector4(sin, 0f, cos, 0f),
                new Vector4(center.x, center.y, center.z, 1f));
            float hw = width * 0.5f;
            float hh = height * 0.5f;
            float ht = frameThick * 0.5f;

            // 上下横梁 + 左右立柱
            buf.AddBox(parent, new Vector3(0f, hh - ht, 0f), new Vector3(width, frameThick, frameDepth), 0f);
            buf.AddBox(parent, new Vector3(0f, -hh + ht, 0f), new Vector3(width, frameThick, frameDepth), 0f);
            float innerH = Mathf.Max(0.1f, height - frameThick * 2f);
            buf.AddBox(parent, new Vector3(-hw + ht, 0f, 0f), new Vector3(frameThick, innerH, frameDepth), 0f);
            buf.AddBox(parent, new Vector3(hw - ht, 0f, 0f), new Vector3(frameThick, innerH, frameDepth), 0f);
        }

        /// <summary>
        /// 生成高细分圆角立方体凝胶网格的共享顶点与三角索引（便于动态软体顶点形变并重算光滑法线）。
        /// 本地空间底部 y = 0、顶面 y = size.y、XZ 居中。
        /// </summary>
        public static void BuildSubdividedRoundedBox(
            Vector3 size,
            int segX,
            int segY,
            int segZ,
            float roundRadius,
            out Vector3[] baseVertices,
            out Vector3[] baseNormals,
            out int[] triangles)
        {
            segX = Mathf.Max(2, segX);
            segY = Mathf.Max(2, segY);
            segZ = Mathf.Max(2, segZ);

            // 使用焊接共享顶点的球形映射细分盒：6 个面合并共享边点，确保形变时不裂边。
            // 采样网格：先做 6 个独立高密面再按位置量化焊接，保证闭合并可重算光滑法线。
            var rawVerts = new System.Collections.Generic.List<Vector3>();
            var rawTris = new System.Collections.Generic.List<int>();

            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;
            float r = Mathf.Clamp(roundRadius, 0.02f, Mathf.Min(hx, hy, hz) * 0.85f);

            AddSubdivFace(rawVerts, rawTris, Vector3.up, Vector3.right, Vector3.forward, hx, hy, hz, segX, segZ, r);
            AddSubdivFace(rawVerts, rawTris, Vector3.down, Vector3.right, Vector3.back, hx, hy, hz, segX, segZ, r);
            AddSubdivFace(rawVerts, rawTris, Vector3.right, Vector3.back, Vector3.up, hx, hy, hz, segZ, segY, r);
            AddSubdivFace(rawVerts, rawTris, Vector3.left, Vector3.forward, Vector3.up, hx, hy, hz, segZ, segY, r);
            AddSubdivFace(rawVerts, rawTris, Vector3.forward, Vector3.left, Vector3.up, hx, hy, hz, segX, segY, r);
            AddSubdivFace(rawVerts, rawTris, Vector3.back, Vector3.right, Vector3.up, hx, hy, hz, segX, segY, r);

            // 按 1e-4 精度焊接共享顶点，避免软体形变开裂。
            var keyToIndex = new System.Collections.Generic.Dictionary<long, int>();
            var welded = new System.Collections.Generic.List<Vector3>(rawVerts.Count);
            var remap = new int[rawVerts.Count];
            for (int i = 0; i < rawVerts.Count; i++)
            {
                Vector3 p = rawVerts[i];
                long key = QuantKey(p);
                if (!keyToIndex.TryGetValue(key, out int idx))
                {
                    idx = welded.Count;
                    keyToIndex.Add(key, idx);
                    welded.Add(new Vector3(p.x, p.y + hy, p.z)); // 底面贴 y=0
                }
                remap[i] = idx;
            }

            triangles = new int[rawTris.Count];
            for (int i = 0; i < rawTris.Count; i++)
                triangles[i] = remap[rawTris[i]];

            baseVertices = welded.ToArray();
            baseNormals = new Vector3[baseVertices.Length];
            RecomputeSmoothNormals(baseVertices, triangles, baseNormals);
        }

        /// <summary>
        /// 生成底面贴合 y=0 的高细分焊接球体软体网格（立方体球面映射，极区无退化三角）。
        /// </summary>
        public static void BuildSubdividedSphere(
            float radius,
            int segmentsPerFace,
            out Vector3[] baseVertices,
            out Vector3[] baseNormals,
            out int[] triangles)
        {
            float r = Mathf.Max(0.15f, radius);
            int s = Mathf.Max(4, segmentsPerFace);
            BuildSubdividedRoundedBox(
                new Vector3(r * 2f, r * 2f, r * 2f),
                s, s, s, r * 0.999f,
                out baseVertices, out baseNormals, out triangles);
        }

        /// <summary>
        /// 高条状软体弯曲摆动形变：底面 (y=0) 锚定，高处随波浪产生剪切弯曲与轻微弹性伸缩。
        /// </summary>
        public static void DeformGelShearSway(
            Vector3[] baseVertices,
            int[] triangles,
            Vector3[] outVertices,
            Vector3[] outNormals,
            float height,
            float swayAmplitude,
            float phase)
        {
            float safeH = Mathf.Max(0.2f, height);
            for (int i = 0; i < baseVertices.Length; i++)
            {
                Vector3 v = baseVertices[i];
                float hNorm = Mathf.Clamp01(v.y / safeH);
                if (hNorm <= 1e-4f)
                {
                    outVertices[i] = v;
                    continue;
                }
                float bend = hNorm * hNorm;
                float offX = Mathf.Sin(phase - hNorm * 2.1f) * swayAmplitude * bend;
                float offZ = Mathf.Cos(phase * 0.85f - hNorm * 1.7f) * swayAmplitude * 0.65f * bend;
                float stretchY = 1f + Mathf.Sin(phase * 2.0f) * 0.05f * hNorm;
                outVertices[i] = new Vector3(v.x + offX, Mathf.Max(0.01f, v.y * stretchY), v.z + offZ);
            }
            RecomputeSmoothNormals(outVertices, triangles, outNormals);
        }

        /// <summary>
        /// 表面行波涟漪与径向呼吸形变：展示果冻体表面波动与周期鼓胀回弹。
        /// </summary>
        public static void DeformGelWaveDome(
            Vector3[] baseVertices,
            int[] triangles,
            Vector3[] outVertices,
            Vector3[] outNormals,
            float height,
            float waveAmplitude,
            float phase)
        {
            float safeH = Mathf.Max(0.1f, height);
            float breath = Mathf.Sin(phase) * 0.08f;
            float invScale = Mathf.Sqrt(1f / Mathf.Max(0.65f, 1f - breath));

            for (int i = 0; i < baseVertices.Length; i++)
            {
                Vector3 v = baseVertices[i];
                float hNorm = Mathf.Clamp01(v.y / safeH);
                if (hNorm <= 1e-4f)
                {
                    outVertices[i] = v;
                    continue;
                }
                float r = Mathf.Sqrt(v.x * v.x + v.z * v.z);
                float ripple = Mathf.Sin(r * 3.4f - phase * 1.8f) * waveAmplitude * hNorm;
                float midBulge = Mathf.Sin(hNorm * Mathf.PI);
                float xzScale = Mathf.Lerp(1f, invScale, midBulge * 0.7f + hNorm * 0.3f);
                outVertices[i] = new Vector3(v.x * xzScale, Mathf.Max(0.01f, v.y * (1f - breath) + ripple), v.z * xzScale);
            }
            RecomputeSmoothNormals(outVertices, triangles, outNormals);
        }

        static long QuantKey(Vector3 p)
        {
            long ix = Mathf.RoundToInt(p.x * 1000f) + 500000L;
            long iy = Mathf.RoundToInt(p.y * 1000f) + 500000L;
            long iz = Mathf.RoundToInt(p.z * 1000f) + 500000L;
            return (ix << 40) | (iy << 20) | iz;
        }

        static void AddSubdivFace(
            System.Collections.Generic.List<Vector3> verts,
            System.Collections.Generic.List<int> tris,
            Vector3 faceNormal,
            Vector3 uAxis,
            Vector3 vAxis,
            float hx,
            float hy,
            float hz,
            int segU,
            int segV,
            float r)
        {
            int start = verts.Count;
            Vector3 inner = new Vector3(hx - r, hy - r, hz - r);
            Vector3 half = new Vector3(hx, hy, hz);

            for (int iv = 0; iv <= segV; iv++)
            {
                float tv = (iv / (float)segV) * 2f - 1f;
                for (int iu = 0; iu <= segU; iu++)
                {
                    float tu = (iu / (float)segU) * 2f - 1f;
                    Vector3 boxPt = faceNormal * Vector3.Dot(half, new Vector3(Mathf.Abs(faceNormal.x), Mathf.Abs(faceNormal.y), Mathf.Abs(faceNormal.z)))
                        + uAxis * (tu * Vector3.Dot(half, new Vector3(Mathf.Abs(uAxis.x), Mathf.Abs(uAxis.y), Mathf.Abs(uAxis.z))))
                        + vAxis * (tv * Vector3.Dot(half, new Vector3(Mathf.Abs(vAxis.x), Mathf.Abs(vAxis.y), Mathf.Abs(vAxis.z))));

                    // Clamped inner core + spherical round offset
                    Vector3 clamped = new Vector3(
                        Mathf.Clamp(boxPt.x, -inner.x, inner.x),
                        Mathf.Clamp(boxPt.y, -inner.y, inner.y),
                        Mathf.Clamp(boxPt.z, -inner.z, inner.z));
                    Vector3 diff = boxPt - clamped;
                    Vector3 rounded = diff.sqrMagnitude > 1e-8f
                        ? clamped + diff.normalized * r
                        : boxPt;
                    verts.Add(rounded);
                }
            }

            int stride = segU + 1;
            for (int iv = 0; iv < segV; iv++)
            {
                for (int iu = 0; iu < segU; iu++)
                {
                    int a = start + iv * stride + iu;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;
                    // Check winding against faceNormal
                    Vector3 nCheck = Vector3.Cross(verts[c] - verts[a], verts[b] - verts[a]);
                    if (Vector3.Dot(nCheck, faceNormal) >= 0f)
                    {
                        tris.Add(a); tris.Add(c); tris.Add(b);
                        tris.Add(b); tris.Add(c); tris.Add(d);
                    }
                    else
                    {
                        tris.Add(a); tris.Add(b); tris.Add(c);
                        tris.Add(b); tris.Add(d); tris.Add(c);
                    }
                }
            }
        }

        /// <summary>
        /// 软体凝胶体积守恒弹性形变：底面 (y=0) 锚定不动，顶面承受高斯凹陷 + 整体挤压下沉，
        /// 侧面按压缩比以 sqrt(1/(1-squash)) 径向鼓胀，同时叠加沿高度衰减的水平/垂直果冻颤动谐波。
        /// 纯 C# 算法，可直接由无头测试验证体积守恒与边界锚定。
        /// </summary>
        public static void DeformGelVertices(
            Vector3[] baseVertices,
            int[] triangles,
            Vector3[] outVertices,
            Vector3[] outNormals,
            float height,
            float squashAmount,
            float dentDepth,
            float dentRadius,
            Vector2 impactXZ,
            float jigglePhase,
            float jiggleAmplitude)
        {
            float safeH = Mathf.Max(0.1f, height);
            float safeR2 = Mathf.Max(0.05f, dentRadius * dentRadius);
            float squash = Mathf.Clamp(squashAmount, -0.35f, 0.55f);

            for (int i = 0; i < baseVertices.Length; i++)
            {
                Vector3 v = baseVertices[i];
                float hNorm = Mathf.Clamp01(v.y / safeH);

                // 底面严格锚定：y=0 时位移恒为 0
                if (hNorm <= 1e-4f)
                {
                    outVertices[i] = v;
                    continue;
                }

                // 整体竖向压缩 + 局部高斯凹坑（随高度平方衰减，越靠近顶面凹陷越明显）
                float dx = v.x - impactXZ.x;
                float dz = v.z - impactXZ.y;
                float dist2 = dx * dx + dz * dz;
                float dentFactor = Mathf.Exp(-dist2 / safeR2) * (hNorm * hNorm);

                // 体积守恒横向鼓胀：中腰部鼓胀最大 sin(pi * hNorm) * 0.5 + 0.5 * hNorm
                float midBulge = Mathf.Sin(hNorm * Mathf.PI);
                float radialScale = Mathf.Sqrt(1f / Mathf.Max(0.45f, 1f - squash * (0.55f + 0.45f * midBulge)));

                // 弹性果冻高频颤动（垂直伸缩波 + 轻微横向剪切晃动）
                float wobble = Mathf.Sin(jigglePhase - hNorm * 2.4f) * jiggleAmplitude * hNorm;
                float shearX = Mathf.Sin(jigglePhase * 1.3f + hNorm * 1.8f) * jiggleAmplitude * 0.45f * hNorm;
                float shearZ = Mathf.Cos(jigglePhase * 1.1f + hNorm * 1.8f) * jiggleAmplitude * 0.35f * hNorm;

                float newY = Mathf.Max(0.01f, v.y * (1f - squash) - dentDepth * dentFactor + wobble * 0.35f);
                float newX = v.x * radialScale + shearX;
                float newZ = v.z * radialScale + shearZ;

                outVertices[i] = new Vector3(newX, newY, newZ);
            }

            RecomputeSmoothNormals(outVertices, triangles, outNormals);
        }

        /// <summary>纯 C# 逐顶点光滑法线重算。</summary>
        public static void RecomputeSmoothNormals(Vector3[] vertices, int[] triangles, Vector3[] outNormals)
        {
            for (int i = 0; i < outNormals.Length; i++)
                outNormals[i] = Vector3.zero;

            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                int i0 = triangles[i];
                int i1 = triangles[i + 1];
                int i2 = triangles[i + 2];
                Vector3 n = Vector3.Cross(vertices[i1] - vertices[i0], vertices[i2] - vertices[i0]);
                outNormals[i0] += n;
                outNormals[i1] += n;
                outNormals[i2] += n;
            }

            for (int i = 0; i < outNormals.Length; i++)
            {
                float m = outNormals[i].sqrMagnitude;
                outNormals[i] = m > 1e-12f ? outNormals[i] / Mathf.Sqrt(m) : Vector3.up;
            }
        }
    }
}
