// WaterLabSetup 的 模拟驱动与渲染系统挂接 分片。
// 入口与契约见 WaterLabSetup.cs。

using UnityEditor;
using UnityEngine;
using CheckersBrawl.Rendering;
using CheckersBrawl.WaterLab;
using UnityEngine.Rendering.Universal;

namespace CheckersBrawl.EditorTools
{
    public static partial class WaterLabSetup
    {
        static void CreateSimulation(Camera renderCamera)
        {
            var go = new GameObject("WaterLabSimulation");
            var sim = go.AddComponent<WaterLabSimulation>();
            sim.computeShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(ComputePath);
            sim.renderCamera = renderCamera; // 白水视锥剔除的平面来源（取景相机）
            // ReplicaMode 接线：TextAsset 引用随场景序列化，构建后同样有效；
            // 模拟 Awake 里加载校验，缺资产 = 回退程序剖面（判定 = 资产可加载）。
            // 权重场缺失不回退 ReplicaMode，只降级回退代理场（模拟侧显式报错）。
            sim.replicaGroundSnapshot = AssetDatabase.LoadAssetAtPath<TextAsset>(ReplicaGroundPath);
            sim.replicaWaterSnapshot = AssetDatabase.LoadAssetAtPath<TextAsset>(ReplicaWaterPath);
            sim.replicaWeights = AssetDatabase.LoadAssetAtPath<TextAsset>(ReplicaWeightsPath);
            // 纯沙场快照（障碍增量 = ground−sand 阈值化，四统计锁）——
            // 缺此接线则 obstaclesMap 泵禁用（礁石/珊瑚周圈的水阻行为缺失）
            sim.replicaSandSnapshot = AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Art/WaterLabReplica/MenuSand256.bytes");
            if (sim.computeShader == null)
                Debug.LogError($"[WaterLabSetup] 找不到 compute：{ComputePath}（检查文件是否入库/被导入）");
            Debug.Log($"[WaterLabSetup] 模拟驱动：ReplicaMode={(sim.ReplicaMode ? "开" : "关（程序剖面）")}（Awake 后以模拟侧加载为准）");
        }

        /// <summary>
        /// 后处理（原作实际生效仅 DoF + Vignette，无 tonemap/bloom/曝光）。
        /// DoF{focus 37.49（autofocus 每帧 raycast 回写的静止值——机制已移植为
        /// <see cref="WaterLabDofAutofocus"/>，37.49 保留为初始值，菜单静止场景两者等价）、
        /// aperture 1.1、focalLength 106mm、kernel VeryLarge→URP Bokeh 高档}；
        /// Vignette{intensity 0.296 其余默认}。URP postProcessing 开关在相机上启用。
        /// AA=SMAA only（运行时无 MSAA，SMAA 全屏 pass）——管线件。
        /// </summary>
        static void EnsurePostProcess(Camera cam)
        {
            // batchmode 下 URP 相机组件不是立即自动挂——用扩展方法（缺则加）
            var camData = UnityEngine.Rendering.Universal.CameraExtensions
                .GetUniversalAdditionalCameraData(cam);
            camData.renderPostProcessing = true;
            // AA：原作运行时无 MSAA（抓帧定案「资产 4x 未生效」），AA=SMAA 全屏 pass
            // → 相机级 antialiasing = SMAA。URP 的 quality 档原作无对照（抓帧只见
            // pass 存在，阈值参数不可恢复）→ 取 High，登记为自推项（对账如有
            // 边缘锐度差再降档，不动参数先查 pass 结构）。
            camData.antialiasing =
                UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality =
                UnityEngine.Rendering.Universal.AntialiasingQuality.High;

            var volGo = new GameObject("ReplicaPostVolume");
            volGo.layer = 0;
            var vol = volGo.AddComponent<UnityEngine.Rendering.Volume>();
            vol.isGlobal = true;
            vol.priority = 0;
            var profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            profile.name = "ReplicaPost";
            var vig = profile.Add<UnityEngine.Rendering.Universal.Vignette>(true);
            vig.intensity.Override(0.296f);   // 唯一 override 项
            var dof = profile.Add<UnityEngine.Rendering.Universal.DepthOfField>(true);
            dof.mode.Override(UnityEngine.Rendering.Universal.DepthOfFieldMode.Bokeh);
            dof.focusDistance.Override(37.49f);
            dof.aperture.Override(1.1f);
            dof.focalLength.Override(106f);   // VeryLarge 档的焦段口径（F 报告）
            vol.sharedProfile = profile;
            // autofocus 机制（cs-full/CameraRig.cs：每帧 raycast 相机
            // forward 回写 focusDistance、未命中保持上次值、无平滑）。上面 37.49 的
            // Override 即初始值，Play 中被命中距离覆写——菜单静止场景两者数值等价。
            var autofocus = cam.gameObject.AddComponent<WaterLabDofAutofocus>();
            autofocus.volume = vol;
            Debug.Log("[WaterLabSetup] I4 后处理：Vignette 0.296 + DoF(37.49/1.1/106) + SMAA + autofocus 已挂");
        }

        /// <summary>白水出画 Feature 幂等注入现役渲染器资产（Balanced+Performant，
        /// WaterLab 取景跟随质量档）。实例以子资产形式存进 .asset（URP 惯例），
        /// 清单/映射同步由 <see cref="RendererFeatureInstaller"/> 负责；白水材质随注
        /// （已有实例缺材质也补）。【硬闸】默认拒绝写发行渲染器；实验室装配需显式设
        /// <see cref="ReleaseRendererFeatureGate.EnvVar"/>=1。</summary>
        static void EnsureWhitewaterFeature()
        {
            foreach (var path in new[]
            {
                "Assets/Settings/URP/PC_Balanced_Renderer.asset",
                "Assets/Settings/URP/PC_Performant_Renderer.asset",
            })
            {
                if (!ReleaseRendererFeatureGate.AllowWrite(path, nameof(WaterLabRefractionFeature)))
                    continue;

                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null)
                {
                    Debug.LogError($"[WaterLabSetup] 找不到渲染器资产：{path}");
                    continue;
                }

                var existing = RendererFeatureInstaller.FindAll<WaterLabRefractionFeature>(data);
                if (existing.Count > 0)
                {
                    // 材质后到：已有 Feature 但没挂白水材质（如早前轮次注入的）也补上
                    foreach (WaterLabRefractionFeature feature in existing)
                    {
                        if (feature.WhitewaterMaterial == null)
                        {
                            feature.WhitewaterMaterial = LoadOrCreateMaterial("WaterLab_Whitewater", ShaderPathWhitewater);
                            EditorUtility.SetDirty(feature);
                        }
                    }
                    continue;
                }

                RendererFeatureInstaller.Ensure<WaterLabRefractionFeature>(data, "WaterLabRefraction",
                    feature => feature.WhitewaterMaterial =
                        LoadOrCreateMaterial("WaterLab_Whitewater", ShaderPathWhitewater));
                Debug.Log($"[WaterLabSetup] 已挂真折射 Feature：{path}");
            }

            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// L3 工具件（L3 工具轮加法，挂载走 <see cref="RendererFeatureInstaller"/>）：
        /// <see cref="WaterLabColorDumpFeature"/> 幂等注入 <c>PC_Balanced_Renderer.asset</c>
        /// ——WaterLab_URPAsset 的默认 renderer（index 0，出图相机实际渲染所在）。
        /// 【为什么只装 Balanced 不装 Performant/Pixelart】出图链固定走默认 index 0，
        /// 其余 renderer 装了也轮不到、只多泄漏面。
        /// 【主战役隔离】PC_Balanced_Renderer.asset 与主战役管线共文件（先例：
        /// WaterLabRefractionFeature/ReplicaGiFeature 同装此件）；Feature 行为被
        /// 三重闸锁死——env PC3D_WATERLAB_RT0_DUMP=1（主战役不设，惰性零开销）+
        /// _WaterLabSimEnabled 全局（非实验场景恒 0）+ 只认 capture 相机，见
        /// WaterLabColorDump 类头。**卸载条件**：L3 门禁收官归档后删除该子资产并
        /// 同步 m_RendererFeatures/m_RendererFeatureMap（重新本方法幂等重装亦可）。
        /// </summary>
        static void EnsureRt0DumpFeature()
        {
            const string path = "Assets/Settings/URP/PC_Balanced_Renderer.asset";
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (data == null)
            {
                Debug.LogError($"[WaterLabSetup] 找不到渲染器资产：{path}（rt0 dump 件未挂）");
                return;
            }
            if (RendererFeatureInstaller.Has<WaterLabColorDumpFeature>(data))
                return; // 已装：幂等

            // 只在真要写入时过闸：已装的情况下不写，也不该刷拒绝日志。
            if (!ReleaseRendererFeatureGate.AllowWrite(path, nameof(WaterLabColorDumpFeature)))
                return;

            RendererFeatureInstaller.Ensure<WaterLabColorDumpFeature>(data, "WaterLabColorDump");
            AssetDatabase.SaveAssets();
            Debug.Log($"[WaterLabSetup] 已挂 rt0 dump 件（WaterLabColorDumpFeature）：{path}");
        }
    }
}
