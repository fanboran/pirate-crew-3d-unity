using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 发布资产收口：把 Blender 管线产出的应用图标装进 Standalone 的各尺寸槽，并把版本号写进 PlayerSettings。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/Release/应用图标与版本（幂等，可重复跑）
    ///   无头: -batchmode -quit -executeMethod CheckersBrawl.EditorTools.ReleaseGate.Apply
    ///
    /// 【图标】只读取、不生成。<see cref="IconAssetPath"/> 由海报单位头像档渲染
    /// （<c>PosterCapture.CaptureRedUnitHeadless</c> + <c>tools/poster/unit_icon.py</c>）；
    /// Blender 图标管线保留为备用。本类把同一张 1024 图赋给
    /// Standalone 全部尺寸槽（Unity 构建时自行缩放）。文件不在就报错，不拿任何别的图顶替。
    ///
    /// 【版本】真源 = <see cref="BuildSystem.BuildVersion.Current"/>（本类只是把它写进
    /// bundleVersion 的一个出口；玩家看到的版本号 = 运行时 Application.version）。
    /// 公司名与产品名不在这里写——那是每次构建都要成立的配置，归 <see cref="BuildSystem.PlayerPreset"/>。
    /// </summary>
    public static class ReleaseGate
    {
        /// <summary>图标 PNG 资产路径。</summary>
        public const string IconAssetPath = "Assets/Art/Textures/AppIcon.png";

        /// <summary>发布版本号（派生自 <see cref="BuildSystem.BuildVersion.Current"/> 单一真源，勿写死数字）。</summary>
        public const string BundleVersion = BuildSystem.BuildVersion.Current;

        [MenuItem("CheckersBrawl/Release/应用图标与版本")]
        public static void Apply()
        {
            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconAssetPath);
            if (icon == null)
            {
                Debug.LogError("[ReleaseGate] 找不到应用图标 " + IconAssetPath
                    + "。它由 Blender 管线渲染（tools/blender/icon/），本菜单不生成图标。");
                return;
            }

            // Standalone 的全部尺寸槽都指向同一张 1024 图（构建期 Unity 按槽缩放）。
            int[] sizes = PlayerSettings.GetIconSizesForTargetGroup(BuildTargetGroup.Standalone);
            var icons = new Texture2D[sizes.Length];
            for (int i = 0; i < icons.Length; i++)
                icons[i] = icon;

            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Standalone, icons);
            PlayerSettings.bundleVersion = BundleVersion;

            Debug.Log("[ReleaseGate] 图标与版本已应用：" + IconAssetPath
                + "，bundleVersion=" + PlayerSettings.bundleVersion
                + "，Standalone 图标槽 " + icons.Length + " 个。");
        }
    }
}
