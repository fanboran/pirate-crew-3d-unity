using System.Collections.Generic;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab
{
    /// <summary>构建示例时传入的显式上下文（避免运行期查找）。</summary>
    public readonly struct MotifBuildContext
    {
        public readonly Transform Root;
        public readonly Light Sun;
        public readonly Transform CameraTransform;

        public MotifBuildContext(Transform root, Light sun, Transform cameraTransform)
        {
            Root = root;
            Sun = sun;
            CameraTransform = cameraTransform;
        }
    }

    /// <summary>
    /// 示例公共基类：托管所有动态创建的 Mesh/Material 生命周期，封装常用纯函数建形与标准材质生成。
    /// </summary>
    public abstract class MotifDemoBase : IMotifDemo
    {
        protected readonly List<Object> CreatedAssets = new List<Object>(64);
        protected Transform Root;
        protected Light Sun;
        protected Transform CameraTransform;

        public abstract string Id { get; }
        public abstract MotifAtmosphere Atmosphere { get; }

        public void SetCameraTransform(Transform camTransform)
        {
            CameraTransform = camTransform;
        }

        public virtual void SetSourceModel(GameObject model)
        {
        }

        public virtual void Build(Transform root, Light sun)
        {
            Root = root;
            Sun = sun;
            OnBuild();
        }

        protected abstract void OnBuild();

        public abstract void Step(float simTime, float deltaTime);

        public virtual void TriggerAction()
        {
        }

        public virtual void ResetState()
        {
        }

        public virtual void Cleanup()
        {
            for (int i = 0; i < CreatedAssets.Count; i++)
            {
                Object asset = CreatedAssets[i];
                if (asset != null)
                    Object.Destroy(asset);
            }
            CreatedAssets.Clear();
            Root = null;
        }

        protected static Color Hex(string hex) => PixelartMaterialFactory.Hex(hex);

        protected Material MakeToonMat(
            string name,
            string hex,
            float bandCount = 4f,
            float creaseMode = PixelartMaterialFactory.CreaseModeAuto,
            float priority = PixelartMaterialFactory.OutlinePriorityDefault,
            float smoothness = 0f,
            float metallic = 0f,
            bool noOutline = false)
        {
            Material mat = PixelartMaterialFactory.Create(
                name, Hex(hex), bandCount: bandCount,
                outlinePixels: noOutline ? 0f : PixelartMaterialFactory.DefaultOutlinePixels);
            if (mat != null)
            {
                mat.SetFloat(MaterialProps.CreaseMode, creaseMode);
                mat.SetFloat(MaterialProps.OutlinePriority, priority);
                mat.SetFloat(MaterialProps.Smoothness, smoothness);
                mat.SetFloat(MaterialProps.Metallic, metallic);
                CreatedAssets.Add(mat);
            }
            return mat;
        }

        protected Material MakeMetalMat(string name, string hex, bool noOutline = false)
        {
            Material mat = MotifLabMeshUtil.LoadShaderMaterial(
                RenderGlobals.MetalShaderName, name, CreatedAssets);
            if (mat != null)
            {
                mat.SetColor(MaterialProps.BaseColor, Hex(hex));
                mat.SetFloat(MaterialProps.NoOutline, noOutline ? 1f : 0f);
            }
            return mat;
        }

        protected MeshRenderer AddChamferPlatform(
            string name,
            Vector3 centerXZ,
            float topY,
            float sizeX,
            float sizeZ,
            float height,
            float bevel,
            Material material)
        {
            var buf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(buf, centerXZ, topY, sizeX, sizeZ, height, bevel);
            Mesh mesh = MotifLabMeshUtil.BuildMesh(name + "_Mesh", buf);
            return MotifLabMeshUtil.SpawnMeshObject(
                Root, name, mesh, material, Vector3.zero, Quaternion.identity, CreatedAssets);
        }
    }
}
