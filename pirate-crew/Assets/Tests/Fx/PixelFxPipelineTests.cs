#if UNITY_EDITOR
using NUnit.Framework;
using PirateCrew.Fx;
using UnityEditor;
using UnityEngine;

namespace PirateCrew.Fx.Tests
{
    /// <summary>
    /// pixelfx 素材管线契约（EditMode）：生成侧产出的「PNG 网格 + Aseprite JSON」在 Unity 侧
    /// 必须可被 <see cref="PixelFxSheet"/> 解析、网格尺寸自洽，且贴图落在像素约定目录后
    /// 导入五项（Point / mip off / Uncompressed / sRGB / alphaIsTransparency off）生效。
    ///
    /// 生成命令：external/pixelfx 下 <c>node tools/render.mjs &lt;effect&gt; --sheet</c>，
    /// 产物拷入 Assets/Art/Textures/Pixel/Fx/Resources/PixelFx/。
    /// </summary>
    [TestFixture]
    public class PixelFxPipelineTests
    {
        static readonly string[] Sheets =
        {
            "PixelFx/ice/frost-nova",
            "PixelFx/impacts/hit-spark",
            "PixelFx/explosions/small-explosion",
        };

        [Test]
        public void Sheets_LoadAndParse_WithConsistentGrid()
        {
            foreach (string path in Sheets)
            {
                var texture = Resources.Load<Texture2D>(path);
                var json = Resources.Load<TextAsset>(path);
                Assert.IsNotNull(texture, path + " 缺 PNG（生成管线产物未拷入像素目录？）");
                Assert.IsNotNull(json, path + " 缺 JSON");

                PixelFxSheet sheet = PixelFxSheet.Parse(json.text);
                Assert.IsNotNull(sheet, path + " JSON 解析失败");
                Assert.Greater(sheet.FrameCount, 0, path + " 帧数为 0");
                Assert.Greater(sheet.Fps, 0f, path + " fps 无效");
                Assert.Greater(sheet.FrameWidth, 0);
                Assert.Greater(sheet.FrameHeight, 0);

                int rows = Mathf.CeilToInt(sheet.FrameCount / (float)sheet.Columns);
                Assert.LessOrEqual(sheet.Columns * sheet.FrameWidth, texture.width,
                    path + " 列数×帧宽超出贴图宽");
                Assert.LessOrEqual(rows * sheet.FrameHeight, texture.height,
                    path + " 行数×帧高超出贴图高");
                Assert.That(sheet.PivotPixels.x, Is.InRange(0f, sheet.FrameWidth));
                Assert.That(sheet.PivotPixels.y, Is.InRange(0f, sheet.FrameHeight));
            }
        }

        [Test]
        public void Sheets_ImportAsPixelManagedTexture()
        {
            foreach (string path in Sheets)
            {
                string assetPath = "Assets/Art/Textures/Pixel/Fx/Resources/" + path + ".png";
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                Assert.IsNotNull(importer, assetPath + " 未导入（先让 Unity 打开一次工程）");

                Assert.AreEqual(FilterMode.Point, importer.filterMode, assetPath + " filterMode 应为 Point");
                Assert.IsFalse(importer.mipmapEnabled, assetPath + " 应关闭 mip");
                Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression,
                    assetPath + " 应不压缩");
                Assert.IsTrue(importer.sRGBTexture, assetPath + " 应启用 sRGB");
                Assert.IsFalse(importer.alphaIsTransparency, assetPath + " alphaIsTransparency 应关闭");
            }
        }

        [Test]
        public void Sheets_BuildSprites_ForEveryFrame()
        {
            var texture = Resources.Load<Texture2D>(Sheets[0]);
            var json = Resources.Load<TextAsset>(Sheets[0]);
            PixelFxSheet sheet = PixelFxSheet.Parse(json.text);

            Sprite[] sprites = sheet.CreateSprites(texture, sheet.FrameHeight);
            Assert.AreEqual(sheet.FrameCount, sprites.Length);
            Assert.IsNotNull(sprites[0]);
            // 切图 ppu = 帧高 → 首帧 sprite 高 ≈ 1 世界单位（轴心与边界可能带来浮点误差）。
            Assert.That(sprites[0].bounds.size.y, Is.EqualTo(1f).Within(0.01f));
        }
    }
}
#endif
