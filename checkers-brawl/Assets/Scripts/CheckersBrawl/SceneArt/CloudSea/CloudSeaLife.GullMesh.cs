// CloudSeaLife 的 海鸥低模网格生成 分片。
// 入口与契约见 CloudSeaLife.cs。

using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        // ------------------------------------------------------------------
        // 低模网格（运行时一次性构建，平面着色：逐面独立顶点，硬边低模风）
        // ------------------------------------------------------------------

        static void PushTri(List<Vector3> vertices, List<Vector3> normals, List<int> triangles,
            Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-16f)
                return;   // 退化面直接丢（零面积面对渲染无意义）
            normal.Normalize();

            int baseIndex = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            normals.Add(normal);
            normals.Add(normal);
            normals.Add(normal);
            triangles.Add(baseIndex);
            triangles.Add(baseIndex + 1);
            triangles.Add(baseIndex + 2);
        }

        /// <summary>
        /// 低模椭球（经纬分环，平面着色）。绕序已按外法线校验：四边面 (p00,p10,p11,p01)、
        /// 底盖三角 (p00,p10,p11)、顶盖三角 (p00,p10,p01)。
        /// </summary>
        static Mesh BuildEllipsoid(float radiusX, float radiusY, float radiusZ, int segments, int rings)
        {
            segments = Mathf.Max(3, segments);
            rings = Mathf.Max(2, rings);

            var vertices = new List<Vector3>(segments * rings * 6);
            var normals = new List<Vector3>(vertices.Capacity);
            var triangles = new List<int>(vertices.Capacity);

            Vector3 Point(float theta, float phi)
            {
                float ct = Mathf.Cos(theta);
                float cp = Mathf.Cos(phi);
                float sp = Mathf.Sin(phi);
                return new Vector3(radiusX * ct * cp, radiusY * Mathf.Sin(theta), radiusZ * ct * sp);
            }

            for (int i = 0; i < rings; i++)
            {
                float theta0 = -Mathf.PI * 0.5f + Mathf.PI * i / rings;
                float theta1 = -Mathf.PI * 0.5f + Mathf.PI * (i + 1) / rings;

                for (int j = 0; j < segments; j++)
                {
                    float phi0 = Mathf.PI * 2f * j / segments;
                    float phi1 = Mathf.PI * 2f * (j + 1) / segments;

                    Vector3 p00 = Point(theta0, phi0);
                    Vector3 p01 = Point(theta0, phi1);
                    Vector3 p10 = Point(theta1, phi0);
                    Vector3 p11 = Point(theta1, phi1);

                    if (i == 0)
                    {
                        // 底盖（theta0 = -90°，p00/p01 均为极点）：三角。
                        PushTri(vertices, normals, triangles, p00, p10, p11);
                    }
                    else if (i == rings - 1)
                    {
                        // 顶盖（theta1 = +90°，p10/p11 均为极点）：三角。
                        PushTri(vertices, normals, triangles, p00, p10, p01);
                    }
                    else
                    {
                        PushTri(vertices, normals, triangles, p00, p10, p11);
                        PushTri(vertices, normals, triangles, p00, p11, p01);
                    }
                }
            }

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        /// <summary>低模圆锥（喙）：轴沿 +Z、底面在 z=0、尖在 z=length。底面不封（藏在头椭球里）。</summary>
        static Mesh BuildCone(float radius, float length, int segments)
        {
            segments = Mathf.Max(3, segments);

            var vertices = new List<Vector3>(segments * 3);
            var normals = new List<Vector3>(vertices.Capacity);
            var triangles = new List<int>(vertices.Capacity);

            Vector3 apex = new Vector3(0f, 0f, length);
            for (int i = 0; i < segments; i++)
            {
                float phi0 = Mathf.PI * 2f * i / segments;
                float phi1 = Mathf.PI * 2f * (i + 1) / segments;
                Vector3 r0 = new Vector3(Mathf.Cos(phi0) * radius, Mathf.Sin(phi0) * radius, 0f);
                Vector3 r1 = new Vector3(Mathf.Cos(phi1) * radius, Mathf.Sin(phi1) * radius, 0f);
                // 侧面三角 (r0, r1, apex)，绕序推出外法线。
                PushTri(vertices, normals, triangles, r0, r1, apex);
            }

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        /// <summary>
        /// 三角翼：翼根弦沿 Z（前缘在 +Z 侧）、翼尖向外 <paramref name="span"/> 并后掠/微抬。
        /// 零厚度面片**正反各写一份**（背面剔除会吃掉单面；等距俯视下翼的底面随时可见）。
        /// <paramref name="mirrored"/> = 左翼（X 取镜像、绕序翻转保持法线正确）。
        /// </summary>
        static Mesh BuildWing(float span, float rootChord, float tipLift, float sweepBack, bool mirrored)
        {
            Vector3 rootFront = new Vector3(0f, 0f, rootChord * 0.45f);
            Vector3 rootBack = new Vector3(0f, 0f, -rootChord * 0.55f);
            Vector3 tip = new Vector3(span, tipLift, -sweepBack);

            var vertices = new List<Vector3>(6);
            var normals = new List<Vector3>(6);
            var triangles = new List<int>(6);

            Vector3 S(Vector3 p)
            {
                return mirrored ? new Vector3(-p.x, p.y, p.z) : p;
            }

            // 上表面（法线朝上）+ 下表面（镜像绕序、法线朝下）。
            PushTri(vertices, normals, triangles, S(rootFront), S(tip), S(rootBack));
            PushTri(vertices, normals, triangles, S(rootFront), S(rootBack), S(tip));

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }
    }
}
