using System;
using UnityEditor;
using UnityEngine;

namespace PirateCrew.EditorTools.Art
{
    /// <summary>
    /// pixelfx 精灵表的**逐资产例外**：网格图（如 2592×2304）高于 Unity 默认 2048 上限，
    /// 需要显式抬到 4096；其余五项（Point / mip off / Uncompressed / sRGB /
    /// alphaIsTransparency off）仍由 <see cref="PixelArtTextureRules"/> 统一管理。
    ///
    /// 【为什么不用手改 .meta】<c>maxTextureSize</c> 只有在配套的 <c>maxTextureSizeSet</c>
    /// 为 1 时才生效，而 Unity 重导会把这个标志重置回 0——手改会被吞掉。必须走 importer API。
    /// 只对 pixelfx 资源目录生效，不改变「目录唯一规则」：本类是规则允许的逐资产例外。
    /// </summary>
    public sealed class PixelFxSheetPostprocessor : AssetPostprocessor
    {
        /// <summary>pixelfx 精灵表的 Resources 根（相对工程）。</summary>
        public const string SheetRoot = "Assets/Art/Textures/Pixel/Fx/Resources/PixelFx";

        /// <summary>精灵表允许的最大边长（2592×2304 需要 4096）。</summary>
        public const int MaxSheetSize = 4096;

        void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.StartsWith(SheetRoot + "/", StringComparison.Ordinal))
                return;

            var importer = (TextureImporter)assetImporter;
            importer.maxTextureSize = MaxSheetSize;
            // 网格图宽高通常非 2 的幂（2592×2304）；默认 ToNearest 会把 2592 拉回 2048，
            // 帧矩形立刻越界。像素资产不需要 POT，显式关掉。
            importer.npotScale = TextureImporterNPOTScale.None;
        }

        /// <summary>
        /// 强制重导本目录全部精灵表（改了本类或换了生成参数后跑一次）。
        /// Unity 按内容哈希判定重导，单纯 touch 文件不会触发。
        /// </summary>
        [MenuItem("PirateCrew/Art/重导 PixelFx 精灵表")]
        public static void ReimportSheets()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { SheetRoot });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            Debug.Log("[PixelFxSheetPostprocessor] 已强制重导 " + guids.Length + " 张精灵表。");
        }
    }
}
