// CloudSeaLife 的 飞行海鸥装配（对象 / 材质 / 释放） 分片。
// 入口与契约见 CloudSeaLife.cs。

using System.Collections.Generic;
using PirateCrew.Rendering;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.Rendering.PostLine;
using UnityEngine;

namespace PirateCrew.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        // 运行时自建资产（OnDestroy 释放；FBX 子物体不属于本组件，绝不销毁）
        GameObject _gullContainer;
        Mesh _gullBodyMesh;
        Mesh _gullHeadMesh;
        Mesh _gullBeakMesh;
        Mesh _gullWingRightMesh;
        Mesh _gullWingLeftMesh;
        Mesh _gullEyeMesh;
        Material _gullBodyMaterial;
        Material _gullWingMaterial;
        Material _gullBeakMaterial;
        Material _gullEyeMaterial;

        // ------------------------------------------------------------------
        // 飞行海鸥生成
        // ------------------------------------------------------------------

        void CreateGullFlock()
        {
            BuildGullMeshes();

            _gullBodyMaterial = CreateGullMaterial("CloudSeaLife_GullBody", PixelartMaterialFactory.Hex("F2EFE6"));
            _gullWingMaterial = CreateGullMaterial("CloudSeaLife_GullWing", PixelartMaterialFactory.Hex("9FA6AD"));
            _gullBeakMaterial = CreateGullMaterial("CloudSeaLife_GullBeak", PixelartMaterialFactory.Hex("E0A63C"));
            _gullEyeMaterial = CreateGullMaterial("CloudSeaLife_GullEye", PixelartMaterialFactory.Hex("1C1F26"));

            // 工厂口径：shader 缺失宁可整层放弃并报错，绝不静默拿品红顶上。
            if (_gullBodyMaterial == null || _gullWingMaterial == null || _gullBeakMaterial == null
                || _gullEyeMaterial == null)
            {
                Debug.LogError("[CloudSeaLife] 海鸥材质创建失败（像素路径 shader 取不到），飞行海鸥层放弃。", this);
                ReleaseGullAssets();
                return;
            }

            _gullContainer = new GameObject("CloudSeaLife_Gulls");
            _gullContainer.transform.SetParent(transform, false);

            var gulls = new List<FlyingGullState>(gullCount);
            for (int i = 0; i < gullCount; i++)
                gulls.Add(BuildGull(i));

            _gulls = gulls.ToArray();
        }

        FlyingGullState BuildGull(int index)
        {
            var root = new GameObject("CloudSeaLife_Gull_" + index);
            root.transform.SetParent(_gullContainer.transform, false);

            // 单位模型 + 均匀缩放：网格与材质全群共享，个体只差 Transform。
            float size = Range(gullSizeMin, gullSizeMax);
            root.transform.localScale = new Vector3(size, size, size);

            AddMeshChild(root.transform, "Body", _gullBodyMesh, _gullBodyMaterial, Vector3.zero);
            Transform head = AddMeshChild(root.transform, "Head", _gullHeadMesh, _gullBodyMaterial,
                new Vector3(0f, 0.058f, 0.19f));
            AddMeshChild(root.transform, "Beak", _gullBeakMesh, _gullBeakMaterial, new Vector3(0f, 0.054f, 0.255f));

            // 眼睛：头两侧上方各一粒独立小件，挂在头下面随头走。它比真实比例大——按 24 像素/米
            // 算，直径 0.036 米 ≈ 1.7 个全分辨率纹素，再小就盖不住任何一个纹素。材质名带 Eye，
            // 工厂按角色给它更高的像素块归属优先级 + 不描边：块里只要有眼睛的纹素，这个画布
            // 像素就归眼睛（眼睛**稳定占至少一个像素**），周围也不会出一圈接触线糊成黑斑
            // （创始人 2026-11-27 定：眼睛至少占一个像素点）。
            // 两颗眼睛挂在同一个带 OutlineSeparate 的节点下：不并入鸟这个整体，自成一体、
            // 共用一个编号——它要有自己的优先级才赢得过鸟头。
            var eyes = new GameObject("Eyes");
            eyes.transform.SetParent(head, false);
            eyes.AddComponent<OutlineSeparate>();
            Vector3 eyeLocal = new Vector3(0.038f, 0.019f, 0.025f);
            AddMeshChild(eyes.transform, "EyeRight", _gullEyeMesh, _gullEyeMaterial, eyeLocal);
            AddMeshChild(eyes.transform, "EyeLeft", _gullEyeMesh, _gullEyeMaterial,
                new Vector3(-eyeLocal.x, eyeLocal.y, eyeLocal.z));

            // 一只鸟是一个物体：部件共用物体编号，翅膀根 / 喙根不出接触线。
            root.AddComponent<OutlineGroup>();

            // 翼根在肩部；几何从根向外伸（右 +X / 左镜像 -X），拍翅 = 绕局部 Z 滚转。
            Transform wingRight = AddMeshChild(root.transform, "WingRight", _gullWingRightMesh, _gullWingMaterial,
                new Vector3(0.04f, 0.032f, 0.02f));
            Transform wingLeft = AddMeshChild(root.transform, "WingLeft", _gullWingLeftMesh, _gullWingMaterial,
                new Vector3(-0.04f, 0.032f, 0.02f));

            float radius = Range(gullRadiusMin, gullRadiusMax);
            var state = new FlyingGullState
            {
                root = root.transform,
                wingRight = wingRight,
                wingLeft = wingLeft,
                centerX = Range(-1.5f, 1.5f),
                centerZ = Range(-1.5f, 1.5f),
                radiusX = radius,
                radiusZ = radius * Range(0.7f, 1f),
                figure8 = Range(0f, 1f) < gullFigure8Chance,
                phase = Range(0f, Mathf.PI * 2f),
                phaseZ = Range(0f, Mathf.PI * 2f),
                angularSpeed = Range(gullSpeedMin, gullSpeedMax) / Mathf.Max(1f, radius),
                baseY = Range(gullHeightMin, gullHeightMax),
                bobAmplitude = Range(gullBobAmplitudeMin, gullBobAmplitudeMax),
                bobFrequency = Mathf.PI * 2f / Range(3f, 7f),
                bobPhase = Range(0f, Mathf.PI * 2f),
                flapHz = Range(gullFlapHzMin, gullFlapHzMax),
                flapPhase = Range(0f, Mathf.PI * 2f),
                wingAngle = 0f,
                gliding = false,
                glideCountdown = Range(3f, 9f),
                glideRemaining = 0f,
                diving = false,
                diveT = 0f,
            };
            return state;
        }

        static Transform AddMeshChild(Transform parent, string name, Mesh mesh, Material material, Vector3 localPosition)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = localPosition;

            var filter = child.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return child.transform;
        }

        void BuildGullMeshes()
        {
            // 身体：低模椭球（前 +Z 拉长，平面着色硬边，同 MeshBuffers 口径的逐面独立顶点）。
            // 【比例返工（创始人 2026-11-21"翅短身胖"）】真实鸥翼身比 ≈ 5-6:1：
            // 身 0.065×0.052×0.24（瘦长），翼展 0.62/边（总 1.24 ≈ 身长 5 倍）、
            // 根弦收窄、翼尖后掠 0.18 挂出鸥式尖翼；头/喙同步缩一号。
            _gullBodyMesh = BuildEllipsoid(0.065f, 0.052f, 0.24f, 8, 4);
            _gullBodyMesh.name = "CloudSeaLife_GullBody";
            _gullHeadMesh = BuildEllipsoid(0.052f, 0.048f, 0.058f, 7, 3);
            _gullHeadMesh.name = "CloudSeaLife_GullHead";
            _gullBeakMesh = BuildCone(0.018f, 0.12f, 6);
            _gullBeakMesh.name = "CloudSeaLife_GullBeak";
            _gullWingRightMesh = BuildWing(0.62f, 0.12f, 0.028f, 0.18f, mirrored: false);
            _gullWingRightMesh.name = "CloudSeaLife_GullWingRight";
            _gullWingLeftMesh = BuildWing(0.62f, 0.12f, 0.028f, 0.18f, mirrored: true);
            _gullWingLeftMesh.name = "CloudSeaLife_GullWingLeft";
            _gullEyeMesh = BuildEllipsoid(0.018f, 0.018f, 0.018f, 6, 3);
            _gullEyeMesh.name = "CloudSeaLife_GullEye";
        }

        /// <summary>
        /// 海鸥材质：先走工厂配方；工厂失败（shader 取不到）按名再取一次并套同一配方——
        /// 两次都失败返回 null，调用方整层放弃并报错。
        /// </summary>
        static Material CreateGullMaterial(string name, Color albedo)
        {
            Material material = PixelartMaterialFactory.Create(name, albedo);
            if (material != null)
                return material;

            Shader shader = PixelartShaders.Load(global::PirateCrew.Rendering.RenderGlobals.ToonLitShaderName);
            if (shader == null)
                return null;

            material = new Material(shader) { name = name };
            PixelartMaterialFactory.Configure(material, albedo);
            return material;
        }

        void ReleaseGullAssets()
        {
            if (_gullBodyMesh != null) Destroy(_gullBodyMesh);
            if (_gullHeadMesh != null) Destroy(_gullHeadMesh);
            if (_gullBeakMesh != null) Destroy(_gullBeakMesh);
            if (_gullWingRightMesh != null) Destroy(_gullWingRightMesh);
            if (_gullWingLeftMesh != null) Destroy(_gullWingLeftMesh);
            if (_gullEyeMesh != null) Destroy(_gullEyeMesh);
            if (_gullBodyMaterial != null) Destroy(_gullBodyMaterial);
            if (_gullWingMaterial != null) Destroy(_gullWingMaterial);
            if (_gullBeakMaterial != null) Destroy(_gullBeakMaterial);
            if (_gullEyeMaterial != null) Destroy(_gullEyeMaterial);

            _gullBodyMesh = null;
            _gullHeadMesh = null;
            _gullBeakMesh = null;
            _gullWingRightMesh = null;
            _gullWingLeftMesh = null;
            _gullEyeMesh = null;
            _gullBodyMaterial = null;
            _gullWingMaterial = null;
            _gullBeakMaterial = null;
            _gullEyeMaterial = null;
        }
    }
}
