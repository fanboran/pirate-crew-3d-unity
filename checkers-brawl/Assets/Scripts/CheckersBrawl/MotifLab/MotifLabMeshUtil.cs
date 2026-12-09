using System.Collections.Generic;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using CheckersBrawl.SceneArt;
using CheckersBrawl.Visual;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab
{
    /// <summary>
    /// MotifLab 通用网格构建与标准单位代理生成器（复用工程现有工厂，零资产漂移）。
    /// </summary>
    public static class MotifLabMeshUtil
    {
        /// <summary>把纯 C# <see cref="MeshBuffers"/> 转换为 Unity <see cref="Mesh"/>。</summary>
        public static Mesh BuildMesh(string name, MeshBuffers buffers)
        {
            var mesh = new Mesh { name = name };
            if (buffers.VertexCount > 65535)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = buffers.ToVertices();
            mesh.normals = buffers.ToNormals();
            mesh.triangles = buffers.ToTriangles();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>创建标准 1×1 Quad 网格（XY 平面，中心在原点，带完整 UV）。</summary>
        public static Mesh BuildQuadMesh(string name, float width = 1f, float height = 1f)
        {
            float hw = width * 0.5f;
            float hh = height * 0.5f;
            var mesh = new Mesh { name = name };
            mesh.vertices = new[]
            {
                new Vector3(-hw, -hh, 0f),
                new Vector3( hw, -hh, 0f),
                new Vector3( hw,  hh, 0f),
                new Vector3(-hw,  hh, 0f),
            };
            mesh.normals = new[]
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>创建水平面网格（XZ 平面，顶面法线朝上，位置 y=0）。</summary>
        public static Mesh BuildHorizontalPlaneMesh(string name, float sizeX, float sizeZ)
        {
            float hx = sizeX * 0.5f;
            float hz = sizeZ * 0.5f;
            var mesh = new Mesh { name = name };
            mesh.vertices = new[]
            {
                new Vector3(-hx, 0f, -hz),
                new Vector3( hx, 0f, -hz),
                new Vector3( hx, 0f,  hz),
                new Vector3(-hx, 0f,  hz),
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>把 <see cref="MeshData"/> 转换为 Unity <see cref="Mesh"/>。</summary>
        public static Mesh ToUnityMesh(string name, MeshData data)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = data.Vertices;
            mesh.normals = data.Normals;
            mesh.uv = data.Uvs;
            mesh.triangles = data.Triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>在物体上装配并返回一个子渲染物体（自动追踪需释放资源）。</summary>
        public static MeshRenderer SpawnMeshObject(
            Transform parent,
            string name,
            Mesh mesh,
            Material material,
            Vector3 localPos,
            Quaternion localRot,
            List<Object> createdAssets,
            bool castShadows = true,
            bool receiveShadows = true)
        {
            createdAssets.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = receiveShadows;
            return renderer;
        }

        /// <summary>
        /// 在脚底世界坐标生成标准 2.0321m 红/蓝两件式单位代理（复用 <see cref="CrewMeshLibrary"/> 与
        /// <see cref="CrewVisualCatalog"/> 与 <see cref="OutlineGroup"/>，绝不修改角色模型）。
        /// </summary>
        public static GameObject SpawnCrewProxy(
            Transform parent,
            string name,
            bool isRedTeam,
            Vector3 footLocalPos,
            float yawDeg,
            List<Object> createdAssets)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = footLocalPos;
            root.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            root.AddComponent<OutlineGroup>();

            Mesh bodyMesh = ToUnityMesh(name + "_Body",
                CrewMeshFactory.Frustum(
                    CrewMeshLibrary.BodyTopRadius,
                    CrewMeshLibrary.BodyBottomRadius,
                    CrewMeshLibrary.BodyHeight,
                    CrewMeshLibrary.BodySides));

            Mesh headMesh = ToUnityMesh(name + "_Head",
                CrewMeshFactory.LowPolySphere(
                    CrewMeshLibrary.HeadSphereRadius,
                    CrewMeshLibrary.HeadSegments,
                    CrewMeshLibrary.HeadRings));

            Color bodyColor = isRedTeam ? CrewVisualCatalog.TeamRed : CrewVisualCatalog.TeamBlue;
            Material bodyMat = PixelartMaterialFactory.Create(
                name + "_BodyMat", bodyColor,
                bandCount: PixelartMaterialFactory.DefaultBandCount,
                outlinePixels: PixelartMaterialFactory.DefaultOutlinePixels);
            Material headMat = PixelartMaterialFactory.Create(
                name + "_HeadMat", CrewVisualCatalog.Wood,
                bandCount: PixelartMaterialFactory.DefaultBandCount,
                outlinePixels: PixelartMaterialFactory.DefaultOutlinePixels);

            if (bodyMat != null)
            {
                bodyMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePrioritySmall);
                bodyMat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeAuto);
                createdAssets.Add(bodyMat);
            }
            if (headMat != null)
            {
                headMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePrioritySmall);
                headMat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeAuto);
                createdAssets.Add(headMat);
            }

            SpawnMeshObject(root.transform, "Body", bodyMesh, bodyMat,
                new Vector3(0f, CrewMeshLibrary.BodyHeight * 0.5f, 0f), Quaternion.identity, createdAssets);
            SpawnMeshObject(root.transform, "Head", headMesh, headMat,
                new Vector3(0f, CrewMeshLibrary.HeadSphereCenterY, 0f), Quaternion.identity, createdAssets);
            return root;
        }

        /// <summary>从 Resources/PixelartShaders 加载实验 shader 并新建材质（由列表托管销毁）。</summary>
        public static Material LoadShaderMaterial(string shaderName, string matName, List<Object> createdAssets)
        {
            Shader shader = PixelartShaders.Load(shaderName);
            if (shader == null)
                return null;
            OutlineIdRegistry.RegisterExtraShader(shaderName);
            var mat = new Material(shader) { name = matName };
            createdAssets.Add(mat);
            return mat;
        }

        /// <summary>像素级动态公告牌粒子数据。</summary>
        public struct BillboardParticle
        {
            public Vector3 Origin;
            public Vector3 Velocity;
            public float Period;
            public float Phase;
            public float DriftAmp;
            public float WidthPixels;
            public float HeightPixels;
            public Color32 Color;
        }

        /// <summary>创建共享动态粒子网状渲染器（供雪花、落叶、雨丝、风沙复用）。</summary>
        public static Mesh CreateParticleMesh(
            Transform parent,
            string name,
            List<Object> createdAssets)
        {
            var mesh = new Mesh { name = name + "_Mesh" };
            mesh.MarkDynamic();
            Material mat = LoadShaderMaterial(RenderGlobals.TransparentShaderName, name + "_Mat", createdAssets);
            if (mat != null)
            {
                mat.SetFloat("_ZTest", 4f);
                // Render particles after Transparent+1 water planes so petals/snow/rain stay visible over water.
                mat.renderQueue = 3002;
            }
            SpawnMeshObject(parent, name, mesh, mat, Vector3.zero, Quaternion.identity,
                createdAssets, castShadows: false, receiveShadows: false);
            return mesh;
        }

        /// <summary>按当前相机方向刷新艺术像素吸附公告牌粒子顶点缓冲。</summary>
        public static void UpdateBillboardParticles(
            Mesh mesh,
            List<BillboardParticle> particles,
            List<Vector3> verts,
            List<Color32> colors,
            List<int> tris,
            Transform cameraTransform,
            float simTime,
            float tiltStretchDeg = 0f)
        {
            if (mesh == null)
                return;

            verts.Clear();
            colors.Clear();
            tris.Clear();

            Vector3 right = cameraTransform != null ? cameraTransform.right : Vector3.right;
            Vector3 up = cameraTransform != null ? cameraTransform.up : Vector3.up;
            if (Mathf.Abs(tiltStretchDeg) > 0.1f)
            {
                float rad = tiltStretchDeg * Mathf.Deg2Rad;
                Vector3 r2 = right * Mathf.Cos(rad) + up * Mathf.Sin(rad);
                Vector3 u2 = -right * Mathf.Sin(rad) + up * Mathf.Cos(rad);
                right = r2;
                up = u2;
            }
            float px = PixelScaleContract.ArtPixelMeters;

            for (int i = 0; i < particles.Count; i++)
            {
                BillboardParticle p = particles[i];
                float age = Mathf.Repeat(simTime + p.Phase, p.Period);
                float u = age / p.Period;
                Vector3 pos = p.Origin + p.Velocity * age;
                if (p.DriftAmp > 1e-4f)
                {
                    pos.x += Mathf.Sin(age * 2.4f + p.Phase) * p.DriftAmp;
                    pos.z += Mathf.Cos(age * 2.0f + p.Phase) * p.DriftAmp;
                }

                float fade = Mathf.Clamp01(Mathf.Sin(u * Mathf.PI) * 1.35f);
                Color32 col = p.Color;
                col.a = (byte)Mathf.Clamp(Mathf.RoundToInt(p.Color.a * fade), 0, 255);

                Vector3 hr = right * (p.WidthPixels * px * 0.5f);
                Vector3 hu = up * (p.HeightPixels * px * 0.5f);
                int s = verts.Count;
                verts.Add(pos - hr - hu);
                verts.Add(pos + hr - hu);
                verts.Add(pos + hr + hu);
                verts.Add(pos - hr + hu);
                for (int c = 0; c < 4; c++)
                    colors.Add(col);
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
                tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(36f, 24f, 36f));
        }
    }
}
