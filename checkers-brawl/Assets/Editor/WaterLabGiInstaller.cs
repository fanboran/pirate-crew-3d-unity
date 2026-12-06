using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using CheckersBrawl.Rendering;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// WaterLab GI 复刻（I3a）装配辅助：把 <see cref="ReplicaGiFeature"/>（随
    /// WaterLabGi.compute 引用）幂等注入现役 URP 渲染器资产。特征挂载/列表/map 同步
    /// 统一走 <see cref="RendererFeatureInstaller"/>；本文件只留 GI 件特有的 compute 回填。
    /// </summary>
    internal static class WaterLabGiInstaller
    {
        const string ComputePath = "Assets/Art/Shaders/WaterLab/WaterLabGi.compute";
        const string Menu = "CheckersBrawl/WaterLab/装配 GI Feature（I3a）";

        /// <summary>渲染器资产与 EnsureWhitewaterFeature 同单（WaterLab 取景跟随质量档）。</summary>
        static readonly string[] RendererPaths =
        {
            "Assets/Settings/URP/PC_Balanced_Renderer.asset",
            "Assets/Settings/URP/PC_Performant_Renderer.asset",
        };

        [MenuItem(Menu, false, 40)]
        public static void Install()
        {
            var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(ComputePath);
            if (compute == null)
            {
                Debug.LogError($"[WaterLabGi] 找不到 compute：{ComputePath}（先让 Unity 导入新资产）");
                return;
            }

            foreach (var path in RendererPaths)
            {
                // 发行渲染器硬闸：默认拒绝；实验室出图需显式设
                // PC3D_ALLOW_RELEASE_RENDERER_FEATURES=1（见 ReleaseRendererFeatureGate）。
                if (!ReleaseRendererFeatureGate.AllowWrite(path, nameof(ReplicaGiFeature)))
                    continue;

                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null)
                {
                    Debug.LogError($"[WaterLabGi] 找不到渲染器资产：{path}");
                    continue;
                }

                var existing = RendererFeatureInstaller.FindAll<ReplicaGiFeature>(data);
                if (existing.Count > 0)
                {
                    // compute 后到：已有 Feature 但没挂引用（如早前轮次注入）也补上
                    foreach (ReplicaGiFeature feature in existing)
                    {
                        if (feature.GiCompute == null)
                        {
                            feature.GiCompute = compute;
                            EditorUtility.SetDirty(feature);
                        }
                    }
                    continue;
                }

                RendererFeatureInstaller.Ensure<ReplicaGiFeature>(data, "ReplicaGi",
                    feature => feature.GiCompute = compute);
                Debug.Log($"[WaterLabGi] 已挂 ReplicaGiFeature：{path}");
            }

            AssetDatabase.SaveAssets();
        }
    }
}
