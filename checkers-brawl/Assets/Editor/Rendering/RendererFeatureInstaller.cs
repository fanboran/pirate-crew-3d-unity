using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 渲染器特征（<see cref="ScriptableRendererFeature"/>）的**唯一装配原语**：
    /// 往 <see cref="UniversalRendererData"/> 里查 / 补 / 挂 / 卸特征，并同步
    /// <c>m_RendererFeatures</c> 与 <c>m_RendererFeatureMap</c> 两个序列化字段。
    ///
    /// 【为什么统一走 SerializedObject】特征列表与 map 是一对：list 存对象引用，
    /// map 存对应子资产的 localId（URP 用它在重排/重导入后认回子资产）。只 add 列表
    /// 不补 map、或删列表不删 map，都会让资产在 Inspector 里重排一次后出现「孤儿/错位」。
    /// 本类把两件事绑在一起做，调用方只管「我要这个特征存在 / 不存在」。
    ///
    /// 【幂等】<see cref="Ensure{T}"/> 已有同类实例直接返回，不重复添加；
    /// <see cref="Add"/> 已在列表里则不动列表，只补 map；<see cref="RemoveAll(UniversalRendererData, Type)"/>
    /// 连游离子资产（不在列表里的同类子资产）一并清掉。
    ///
    /// 【调用方职责】参数钉值、材质/compute 回填、日志、SaveAssets/Refresh 都留在各安装脚本
    /// 原处——本类只做装配动作，不猜任何业务配置。
    /// </summary>
    public static class RendererFeatureInstaller
    {
        /// <summary>返回渲染器资产特征列表里的第一个 <typeparamref name="T"/> 实例；没有返回 null。</summary>
        public static T Find<T>(UniversalRendererData data) where T : ScriptableRendererFeature
        {
            if (data == null || data.rendererFeatures == null)
                return null;

            for (int i = 0; i < data.rendererFeatures.Count; i++)
            {
                if (data.rendererFeatures[i] is T match)
                    return match;
            }

            return null;
        }

        /// <summary>返回渲染器资产特征列表里的全部 <typeparamref name="T"/> 实例（可为空列表）。</summary>
        public static List<T> FindAll<T>(UniversalRendererData data)
            where T : ScriptableRendererFeature
        {
            var matches = new List<T>();
            if (data == null || data.rendererFeatures == null)
                return matches;

            for (int i = 0; i < data.rendererFeatures.Count; i++)
            {
                if (data.rendererFeatures[i] is T match)
                    matches.Add(match);
            }

            return matches;
        }

        /// <summary>渲染器资产上是否已有 <typeparamref name="T"/> 类型特征。</summary>
        public static bool Has<T>(UniversalRendererData data) where T : ScriptableRendererFeature
        {
            return Find<T>(data) != null;
        }

        /// <summary>
        /// 确保渲染器资产里存在一个 <typeparamref name="T"/> 特征：已有实例原样返回（不重复添加、
        /// 不改其配置）；没有则新建，按 <paramref name="displayName"/> 命名、执行
        /// <paramref name="configure"/> 后挂进资产。返回现存的或新建的实例。
        /// </summary>
        public static T Ensure<T>(UniversalRendererData data, string displayName = null,
            Action<T> configure = null) where T : ScriptableRendererFeature
        {
            T existing = Find<T>(data);
            if (existing != null)
                return existing;

            var feature = ScriptableObject.CreateInstance<T>();
            if (!string.IsNullOrEmpty(displayName))
                feature.name = displayName;

            configure?.Invoke(feature);
            Add(data, feature);
            return feature;
        }

        /// <summary>
        /// 把已建好的特征实例挂进渲染器资产：作为子资产保存（引用才能随资产持久化）、
        /// 追加进 <c>m_RendererFeatures</c>、按 localId 重建 <c>m_RendererFeatureMap</c>。
        /// 已在列表里的实例不重复入列（幂等），只补 map。
        /// </summary>
        public static void Add(UniversalRendererData data, ScriptableRendererFeature feature)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (feature == null)
                throw new ArgumentNullException(nameof(feature));

            string rendererPath = AssetDatabase.GetAssetPath(data);
            if (string.IsNullOrEmpty(rendererPath))
                throw new InvalidOperationException("渲染器资产未落盘，无法挂载特征：" + data.name);

            // 子资产登记后才有 localId（map 语义 = localId）。先落盘再重导入：保证此前的
            // 内存改动（同类特征移除、ResourceReloader 回填）不会在导入时被磁盘旧内容盖回去。
            if (!AssetDatabase.Contains(feature))
            {
                AssetDatabase.AddObjectToAsset(feature, data);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(rendererPath);
            }

            var so = new SerializedObject(data);
            SerializedProperty list = so.FindProperty("m_RendererFeatures");
            if (list == null)
                throw new InvalidOperationException("渲染器资产上找不到序列化字段 m_RendererFeatures：" + rendererPath);

            bool alreadyListed = false;
            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == feature)
                {
                    alreadyListed = true;
                    break;
                }
            }

            if (!alreadyListed)
            {
                int index = list.arraySize;
                list.InsertArrayElementAtIndex(index);
                list.GetArrayElementAtIndex(index).objectReferenceValue = feature;
            }

            RebuildFeatureMap(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
        }

        /// <summary>
        /// 移除渲染器资产里所有 <paramref name="featureType"/> 类型的特征（列表内的 + 游离子资产），
        /// 返回移除数。列表内先出列再卸子资产，避免留下悬空引用。
        /// </summary>
        public static int RemoveAll(UniversalRendererData data, Type featureType)
        {
            if (data == null)
                return 0;
            if (featureType == null)
                throw new ArgumentNullException(nameof(featureType));

            return RemoveWhere(data, feature => featureType.IsInstanceOfType(feature));
        }

        /// <summary>移除渲染器资产里的**全部**特征（不限类型，PostLine 重建语义），返回移除数。</summary>
        public static int RemoveAll(UniversalRendererData data)
        {
            if (data == null)
                return 0;

            return RemoveWhere(data, _ => true);
        }

        static int RemoveWhere(UniversalRendererData data, Func<ScriptableRendererFeature, bool> match)
        {
            string rendererPath = AssetDatabase.GetAssetPath(data);
            var features = data.rendererFeatures;
            int removed = 0;

            if (features != null)
            {
                for (int i = features.Count - 1; i >= 0; i--)
                {
                    ScriptableRendererFeature feature = features[i];
                    if (feature == null || !match(feature))
                        continue;

                    features.RemoveAt(i);
                    DestroySubAsset(feature);
                    removed++;
                }
            }

            // 清理不在列表里的孤儿子资产（LoadAllAssetsAtPath 会把主资产与所有子资产都给回来）。
            if (!string.IsNullOrEmpty(rendererPath))
            {
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(rendererPath))
                {
                    if (!(asset is ScriptableRendererFeature feature) || !match(feature))
                        continue;
                    if (features != null && features.Contains(feature))
                        continue; // 上一段已经处理过（防御性判断）

                    DestroySubAsset(feature);
                    removed++;
                }
            }

            var so = new SerializedObject(data);
            if (so.FindProperty("m_RendererFeatures") != null)
            {
                RebuildFeatureMap(so);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorUtility.SetDirty(data);
            return removed;
        }

        static void DestroySubAsset(ScriptableRendererFeature feature)
        {
            AssetDatabase.RemoveObjectFromAsset(feature);
            Object.DestroyImmediate(feature, true);
        }

        /// <summary>
        /// 按 <c>m_RendererFeatures</c> 的当前顺序重建 map（与 URP 自己的 UpdateMap 同口径：
        /// 下标一一对齐，空位记 0；localId 取不到也记 0）。
        /// </summary>
        static void RebuildFeatureMap(SerializedObject so)
        {
            SerializedProperty list = so.FindProperty("m_RendererFeatures");
            SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
            if (list == null || map == null)
                return;

            map.arraySize = list.arraySize;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty entry = map.GetArrayElementAtIndex(i);
                entry.longValue = 0;

                if (list.GetArrayElementAtIndex(i).objectReferenceValue is ScriptableRendererFeature feature
                    && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId))
                    entry.longValue = localId;
            }
        }
    }

    /// <summary>
    /// 发行渲染器写入闸：实验/调试特性落进 <c>PC_Balanced_Renderer</c> /
    /// <c>PC_Performant_Renderer</c> 前必须过这里。
    ///
    /// 【为什么默认拒绝】这两张渲染器随发行包走，挂在它们身上的 Feature 会整体进包；
    /// 此前 WaterLab 的 GI / 折射 / rt0 dump 就因此混进发行资产。装配脚本重跑时
    /// 默认拒绝写入，只打提示，不改资产；确认要做实验室装配（出图、复刻验证）时，
    /// 显式设环境变量 <see cref="EnvVar"/>=1 再重跑。
    /// </summary>
    public static class ReleaseRendererFeatureGate
    {
        /// <summary>实验室装配的显式开关（值必须为 "1"）。用途：允许把实验特性写进发行渲染器。</summary>
        public const string EnvVar = "PC3D_ALLOW_RELEASE_RENDERER_FEATURES";

        /// <summary>
        /// 写前询问：开关打开则打印目标资产路径并放行；否则打印拒绝原因与开启方法。
        /// 调用方必须在任何 <c>Ensure</c> / <c>Add</c> / 字段回填之前调用。
        /// </summary>
        public static bool AllowWrite(string assetPath, string featureName)
        {
            if (Environment.GetEnvironmentVariable(EnvVar) == "1")
            {
                Debug.Log("[渲染特性闸] 放行 " + featureName + " 写入发行渲染器：" + assetPath
                    + "（" + EnvVar + "=1）");
                return true;
            }

            Debug.LogError("[渲染特性闸] 拒绝把 " + featureName + " 写入发行渲染器：" + assetPath
                + "。该资产随发行包走，实验/调试特性默认不入包；确认要做实验室装配时，"
                + "设环境变量 " + EnvVar + "=1 后重跑。");
            return false;
        }
    }
}
