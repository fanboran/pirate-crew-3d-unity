// BeveledPixelSpriteBuilder 的 图集生成与贴图落盘 分片。
// 入口与契约见 BeveledPixelSpriteBuilder.cs。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using CheckersBrawl.EditorTools.Art;
using Tone = CheckersBrawl.UI.Skin.PixelTone;
using Piece = CheckersBrawl.UI.Skin.PixelPiece;
using State = CheckersBrawl.UI.Skin.PixelState;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.EditorTools
{
    public static partial class BeveledPixelSpriteBuilder
    {
        // ==================================================================
        // 十一c、运行时图集资产（PixelSkinAsset）：装配侧唯一的取图入口
        // ==================================================================

        /// <summary>
        /// 生成/刷新 <see cref="AtlasAssetPath"/> 的图集资产（Resources 内）。
        /// 贴图烘焙完才能跑（依赖 Sprite 导入完成）；运行时 <c>PixelSkin</c> 惰性加载它。
        /// 缺图会写成 null 并由判据/运行时双重红灯，绝不静默。
        /// </summary>
        public static void GenerateAtlas()
        {
            EnsureFolder("Assets/Resources/UI");

            var asset = AssetDatabase.LoadAssetAtPath<CheckersBrawl.UI.Skin.PixelSkinAsset>(AtlasAssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CheckersBrawl.UI.Skin.PixelSkinAsset>();
                AssetDatabase.CreateAsset(asset, AtlasAssetPath);
            }

            var windows = new List<Sprite>();
            var toneColors = new List<Color32>();
            foreach (Tone tone in Enum.GetValues(typeof(Tone)))
            {
                // 存件 tone 族窗体皮；toneColors = 取色令牌 tone×3。
                windows.Add(LoadSprite(AssetNameOf(tone, Piece.Window, State.Normal)));
                Ramp r = RampOf(tone);
                toneColors.Add(r.S4);
                toneColors.Add(r.S3);
                toneColors.Add(r.S2);
            }

            // Aseprite dark 控件件（1:1 直切）：BakeAsepriteParts 的直切成品，
            // 平行数组 aseParts/asePartNames/asePartFamilies 收 theme.xml <parts> 全表——
            // 运行时 PixelSkin.Ase(id) 查它；陈列廊按 families 分组、数组序即面板序
            // （家族序 = AseFamilyOrder，同族内按 id 字典序）。
            var aseTable = ParseAseParts();
            List<string> aseIds = new List<string>(aseTable.Keys);
            aseIds.Sort((a, b) =>
            {
                int rank = AseFamilyRank(a).CompareTo(AseFamilyRank(b));
                return rank != 0 ? rank : string.CompareOrdinal(a, b);
            });
            var aseSprites = new List<Sprite>();
            var aseNames = new List<string>();
            var aseFamilies = new List<string>();
            var aseById = new Dictionary<string, Sprite>();
            foreach (string id in aseIds)
            {
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AsePartsFolder + "/" + id + ".png");
                aseSprites.Add(sprite);
                aseNames.Add(id);
                aseFamilies.Add(AseFamilyOf(id));
                aseById[id] = sprite;
            }
            // 全表灌进图集：唯一写口 ApplyBake（烘焙器专用，运行时只读），
            // 具名参数与序列化字段一一对照。
            asset.ApplyBake(
                windows: windows.ToArray(),
                focus: LoadSprite("Pixel_Focus"),
                // 语义取用器的固定族字段也落直切件（id 与 PixelSkin 取用器映射一一对应）
                windowButtons: new[]
                {
                    aseById["window_button_normal"],
                    aseById["window_button_hot"],
                    aseById["window_button_selected"],
                },
                windowIcons: new[]
                {
                    aseById["window_close_icon"],
                    aseById["window_help_icon"],
                    aseById["window_play_icon"],
                    aseById["window_stop_icon"],
                    aseById["window_center_icon"],
                },
                checks: new[] { aseById["check_normal"], aseById["check_selected"] },
                radios: new[] { aseById["radio_normal"], aseById["radio_selected"] },
                widgetFocus: aseById["check_focus"],
                sunken: new[] { aseById["sunken_normal"], aseById["sunken_focused"] },
                sliderEmpty: new[]
                {
                    aseById["slider_empty"], aseById["slider_empty_focused"],
                },
                sliderFull: new[]
                {
                    aseById["slider_full"], aseById["slider_full_focused"],
                },
                sliderThumb: aseById["mini_slider_thumb"],
                scrollbars: new[] { aseById["scrollbar_bg"], aseById["scrollbar_thumb"] },
                tooltip: aseById["tooltip"],
                arrowsDown: new[]
                {
                    aseById["combobox_arrow_down"],
                    aseById["combobox_arrow_down_selected"],
                    aseById["combobox_arrow_down_disabled"],
                },
                aseParts: aseSprites.ToArray(),
                asePartNames: aseNames.ToArray(),
                asePartFamilies: aseFamilies.ToArray(),
                toneColors: toneColors.ToArray(),
                ink: Slot("INK"),
                paperWhite: Slot("UI_TEXT"));   // Aseprite 正文灰 #C0C0C0（text 色原值）

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
        }

        static Sprite LoadSprite(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(SpriteFolder + "/" + name + ".png");
        }

        /// <summary>图集资产判据：数组长度对齐网格约定、无空槽（空槽 = 烘焙漏件或名字对不上）。</summary>
        static void VerifyAtlas(List<string> problems)
        {
            var asset = AssetDatabase.LoadAssetAtPath<CheckersBrawl.UI.Skin.PixelSkinAsset>(AtlasAssetPath);
            if (asset == null)
            {
                problems.Add("图集资产缺失：" + AtlasAssetPath + "（GenerateAtlas 应在烘焙后跑）。");
                return;
            }
            // 只读访问器（IReadOnlyList：判空语义与数组一致，Count 取代 Length）
            if (asset.Windows == null || asset.Windows.Count != 7)
                problems.Add("图集 windows 长度 " + (asset.Windows == null ? 0 : asset.Windows.Count) + "，应为 7（7 tone）。");
            if (asset.ToneColors == null || asset.ToneColors.Count != 7 * 3)
                problems.Add("图集 toneColors 长度 " + (asset.ToneColors == null ? 0 : asset.ToneColors.Count) + "，应为 21。");
            CheckNoNull(problems, asset.Windows, "windows");
            // Aseprite 直切件：三平行数组对齐 + 长度 = theme <parts> 全表 + 无空槽
            // （空槽 = 直切漏件或 part id 对不上）。
            int aseTableCount = ParseAseParts().Count;
            if (asset.AseParts == null || asset.AsePartNames == null || asset.AsePartFamilies == null
                || asset.AseParts.Count != asset.AsePartNames.Count
                || asset.AseParts.Count != asset.AsePartFamilies.Count
                || asset.AseParts.Count != aseTableCount)
            {
                problems.Add("图集 aseParts/asePartNames/asePartFamilies 缺失或长度与 theme.xml 全表（"
                    + aseTableCount + " 件）不对齐——GenerateAtlas 应在直切后跑。");
            }
            CheckNoNull(problems, asset.AseParts, "aseParts");
            if (asset.ToneColors != null)
            {
                for (int i = 0; i < asset.ToneColors.Count; i++)
                {
                    if (asset.ToneColors[i].a != 255)
                    {
                        problems.Add("图集 toneColors[" + i + "] alpha != 255。");
                        break;
                    }
                }
            }
            if (asset.Focus == null) problems.Add("图集缺 focus。");
        }

        static void CheckNoNull(List<string> problems, IReadOnlyList<Sprite> sprites, string what)
        {
            if (sprites == null)
                return;
            for (int i = 0; i < sprites.Count; i++)
            {
                if (sprites[i] == null)
                {
                    problems.Add("图集 " + what + "[" + i + "] 是空槽——烘焙漏件或资产名对不上。");
                    return;
                }
            }
        }

        // ==================================================================
        // 十二、落盘 + Sprite 导入
        // ==================================================================

        static void WriteSprite(string assetPath, Texture2D texture, Vector4 border)
        {
            EnsureFolder(PixelArtTextureRules.UiSpriteFolder);
            try
            {
                byte[] png = texture.EncodeToPNG();
                string abs = Path.Combine(UnityProjectRoot(), assetPath);
                Directory.CreateDirectory(Path.GetDirectoryName(abs));
                File.WriteAllBytes(abs, png);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            PixelArtTextureRules.ApplySprite(AssetImporter.GetAtPath(assetPath) as TextureImporter, border);
        }

        /// <summary>
        /// 生成 → 落盘 → 九宫格导入。落盘失败时退回内存 Sprite（外观一致但不持久化），
        /// 绝不静默返回 null（否则调用方拿到白块，且"看着有 UI、其实没材质"）。
        /// </summary>
        static Sprite Generate(string assetPath, Texture2D texture, Vector4 border)
        {
            try
            {
                WriteSprite(assetPath, texture, border);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                    return sprite;
                Debug.LogWarning("[BeveledPixelSpriteBuilder] 盘上读不到 Sprite：" + assetPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BeveledPixelSpriteBuilder] 生成异常（" + assetPath + "）：" + e.Message
                    + "\n  退回内存 Sprite（外观一致，但不随场景持久化）。");
                if (texture != null)
                    UnityEngine.Object.DestroyImmediate(texture);
            }

            Texture2D fallbackTexture = CreateByName(Path.GetFileNameWithoutExtension(assetPath), out Vector4 b);
            var fallback = Sprite.Create(fallbackTexture,
                new Rect(0f, 0f, fallbackTexture.width, fallbackTexture.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, b);
            fallback.name = Path.GetFileNameWithoutExtension(assetPath);
            return fallback;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
