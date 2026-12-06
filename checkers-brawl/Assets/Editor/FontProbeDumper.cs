using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// **实机文本倒排**（命令桥用，独立成文件）：把活动场景里每个 TMP 文本的全路径 / 字体 /
    /// 字号 / 位置 / 尺寸 / 文字内容写回结果文件——排查乱码（相邻字形互相叠）时
    /// "是否两个文本对象叠在一起、图集过滤模式、字形入库数"在这里一眼可见。
    /// （独立文件的原因：Bee 编译缓存给同名文件的产物可能滞后，新文件 = 新输入键 = 必然重编。）
    /// </summary>
    public static class FontProbeDumper
    {
        /// <summary>结果文件在仓库根的 <c>export/</c> 下；新检出里这个被忽略的目录还不存在，写之前先建。</summary>
        internal static string ResultPath()
        {
            string path = Path.GetFullPath("../export/unity-command-result.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return path;
        }

        public static void DumpSceneTexts()
        {
            var lines = new System.Collections.Generic.List<string>();
            foreach (var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>())
            {
                lines.Add($"Canvas {canvas.name} order={canvas.sortingOrder} scale={canvas.scaleFactor:F3}");
                foreach (var t in canvas.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    string path = t.name;
                    var p = t.transform.parent;
                    while (p != null && p != canvas.transform) { path = p.name + "/" + path; p = p.parent; }
                    var r = t.rectTransform;
                    int glyphCount = 0;
                    string filter = "n/a";
                    int atlasPointSize = 0;
                    if (t.font != null)
                        atlasPointSize = t.font.faceInfo.pointSize;
                    if (t.font != null && t.font.atlasTextures != null && t.font.atlasTextures.Length > 0 && t.font.atlasTextures[0] != null)
                    {
                        filter = t.font.atlasTextures[0].filterMode.ToString();
                        glyphCount = t.font.glyphTable?.Count ?? 0;
                    }
                    // 【画布空间相位】文字顶点必须落整画布格（1 格 = 1 贴图纹素 = 1 画布像素）。
                    // 局部取整挡不住"rect 被父布局停在半格上"：这里给出 Canvas 局部空间的
                    // 原点与相位（分数部分），非 0 即该文本压在半格上（屏上笔画就会时粗时细）。
                    Vector3 canvasOrigin = canvas.rootCanvas.transform.worldToLocalMatrix
                        .MultiplyPoint3x4(t.transform.localToWorldMatrix.MultiplyPoint3x4(Vector3.zero));
                    Vector3 origin = t.transform.localToWorldMatrix.MultiplyPoint3x4(Vector3.zero);
                    string shader = t.font != null && t.font.material != null ? t.font.material.shader.name : "n/a";
                    lines.Add($"  [{path}] font={t.font?.name} size={t.fontSize:F0} nativePoint={atlasPointSize}"
                        + $" scale={(t.font != null && t.font.faceInfo.pointSize > 0 ? t.fontSize / t.font.faceInfo.pointSize : 0f):F3}"
                        + $" pos=({r.anchoredPosition.x:F1},{r.anchoredPosition.y:F1}) size=({r.sizeDelta.x:F1},{r.sizeDelta.y:F1})"
                        + $" canvasOrigin=({canvasOrigin.x:F3},{canvasOrigin.y:F3}) phase=({canvasOrigin.x % 1f:F3},{canvasOrigin.y % 1f:F3})"
                        + $" worldOrigin=({origin.x:F2},{origin.y:F2})"
                        + $" text=\"{t.text.Substring(0, System.Math.Min(24, t.text.Length))}\""
                        + $" atlasFilter={filter} glyphs={glyphCount} shader={shader}");
                }
            }
            File.AppendAllLines(ResultPath(), lines);
        }

        /// <summary>
        /// **实机选项/状态件倒排**：把 SketchButtonSet.Active / SketchCheck.IsOn / 每枚滑条的值
        /// 以及视频设置服务是否就绪写回结果文件。用于"选项块没高亮""滑条全是 0%"这类
        /// 状态不落地的问题——是控件没换件，还是控制器压根没跑，看数字就知道。
        /// </summary>
        public static void DumpControlStates()
        {
            var lines = new System.Collections.Generic.List<string>();
            var video = CheckersBrawl.Settings.VideoSettingsService.Instance;
            lines.Add($"videoService={(video == null ? "<null>" : "就绪")}"
                + $" defaultQuality={CheckersBrawl.Settings.VideoSettingsStore.DefaultQuality}"
                + $" defaultFullscreen={CheckersBrawl.Settings.VideoSettingsStore.DefaultFullscreen}"
                + $" audioAvailable={CheckersBrawl.Audio.AudioService.IsAvailable}");
            foreach (var set in UnityEngine.Object.FindObjectsByType<CheckersBrawl.UI.Stick.Controls.SketchButtonSet>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                lines.Add($"buttonset [{HierarchyPath(set.transform)}] active={set.Active}"
                    + $" sprite={(set.targetGraphic is UnityEngine.UI.Image im && im.sprite != null ? im.sprite.name : "无")}"
                    + $" interactable={set.interactable} enabled={set.enabled}"
                    + $" activeInHierarchy={set.gameObject.activeInHierarchy}");
            foreach (var check in UnityEngine.Object.FindObjectsByType<CheckersBrawl.UI.Stick.Controls.SketchCheck>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                lines.Add($"check [{HierarchyPath(check.transform)}] isOn={check.IsOn}"
                    + $" icon={(check.Icon != null && check.Icon.sprite != null ? check.Icon.sprite.name : "无")}");
            File.AppendAllLines(ResultPath(), lines);
        }

        static string HierarchyPath(Transform t)
        {
            string p = t.name;
            for (Transform q = t.parent; q != null; q = q.parent)
                p = q.name + "/" + p;
            return p;
        }

        /// <summary>
        /// **实机联动件倒排**（命令桥/截图同拍用）：把场景里每个 Slider 的 direction / 值 /
        /// 填充盒锚点 / 手柄有无 / 图像类型写回结果文件——"充满段长在哪一侧"这类问题肉眼
        /// 看不出根因，落数字才判得了（UGUI 的 fill 位置由 anchorMin/anchorMax 驱动，
        /// reverseValue 只跟 direction 有关）。
        /// </summary>
        public static void DumpSliders()
        {
            var lines = new System.Collections.Generic.List<string>();
            foreach (var s in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Slider>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string path = s.name;
                var p = s.transform.parent;
                while (p != null) { path = p.name + "/" + path; p = p.parent; }
                var fill = s.fillRect as UnityEngine.RectTransform;
                var fillImg = fill != null ? fill.GetComponent<UnityEngine.UI.Image>() : null;
                lines.Add($"slider [{path}] dir={s.direction} value={s.value:F3}"
                    + $" handle={(s.handleRect == null ? "null" : "有")}"
                    + (fill != null
                        ? $" fillAnchor=({fill.anchorMin.x:F2},{fill.anchorMin.y:F2})-({fill.anchorMax.x:F2},{fill.anchorMax.y:F2})"
                          + $" fillSize=({fill.sizeDelta.x:F1},{fill.sizeDelta.y:F1})"
                          + $" fillType={(fillImg != null ? fillImg.type.ToString() : "无Image")}"
                          + $" fillAmount={(fillImg != null ? fillImg.fillAmount.ToString("F2") : "-")}"
                          + $" fillSprite={(fillImg != null && fillImg.sprite != null ? fillImg.sprite.name : "无")}"
                        : " fillRect=null"));
            }
            File.AppendAllLines(ResultPath(), lines);
        }
    }
}

namespace CheckersBrawl.EditorTools
{
    /// <summary>把像素字体资产当前的**运行时图集**导成 PNG（乱码诊断：图集里的字形本身
    /// 若已互相叠/损坏 → 是 TextCore 运行时栅格化的问题；图集干净 → 问题在 UV/材质侧）。</summary>
    public static class FontAtlasDumper
    {
        public static void Dump()
        {
            DumpOne("Fonts/FusionPixel12");
            DumpOne("Fonts/ZhengGeDianHei16");
        }

        static void DumpOne(string resourcePath)
        {
            var font = Resources.Load<TMP_FontAsset>(resourcePath);
            if (font == null || font.atlasTextures == null || font.atlasTextures.Length == 0)
            {
                File.AppendAllText(FontProbeDumper.ResultPath(),
                    "atlas dump: " + resourcePath + " font/atlas missing\n");
                return;
            }
            for (int i = 0; i < font.atlasTextures.Length; i++)
            {
                Texture2D atlas = font.atlasTextures[i];
                // 图集可能不可读（运行时纹理）——经 RenderTexture 中转 ReadPixels 拿回 CPU 侧像素
                var rt = new RenderTexture(atlas.width, atlas.height, 0);
                Graphics.Blit(atlas, rt);
                RenderTexture.active = rt;
                var readable = new Texture2D(atlas.width, atlas.height, TextureFormat.RGBA32, false);
                readable.ReadPixels(new Rect(0, 0, atlas.width, atlas.height), 0, 0);
                readable.Apply();
                RenderTexture.active = null;
                // 图集是 Alpha8：字形覆盖度在 alpha 通道——把 alpha 抄进 RGB 才看得见
                var px = readable.GetPixels32();
                for (int k = 0; k < px.Length; k++)
                    px[k] = new Color32(px[k].a, px[k].a, px[k].a, 255);
                readable.SetPixels32(px);
                readable.Apply();
                var png = readable.EncodeToPNG();
                string dir = Path.GetFullPath("../export/ui-pixel-4a");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "atlas-" + font.name + "-" + i + ".png");
                File.WriteAllBytes(path, png);
                File.AppendAllText(FontProbeDumper.ResultPath(),
                    $"atlas {font.name}[{i}] {atlas.width}x{atlas.height} filter={atlas.filterMode}"
                    + $" pointSize={font.faceInfo.pointSize} -> {path}\n");
                UnityEngine.Object.DestroyImmediate(readable);
            }
        }
    }
}

namespace CheckersBrawl.EditorTools
{
    /// <summary>**编辑模式渲染探针**：不进 Play、不抢编辑器焦点——在编辑模式建一个
    /// ScreenSpaceCamera 画布 + 像素字体 TMP 行，用相机渲到 RenderTexture 落 PNG。
    /// 用于验证"图集 padding=4 重烘后，TMP 渲染是否还有乱码"（并行会话占用 Play 时的替代验证路）。</summary>
    public static class FontRenderProbe
    {
        public static void Run()
        {
            var lines = new System.Collections.Generic.List<string>();
            var font = Resources.Load<TMP_FontAsset>("Fonts/FusionPixel12-px");
            lines.Add("font=" + (font != null ? font.name : "MISSING"));
            if (font != null && font.atlasTextures != null && font.atlasTextures[0] != null)
                lines.Add($"atlas filter={font.atlasTextures[0].filterMode} size={font.atlasTextures[0].width}x{font.atlasTextures[0].height}");

            var go = new GameObject("FontRenderProbe", typeof(Camera), typeof(Canvas));
            var camera = go.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(20, 30, 40, 255);
            camera.cullingMask = 1 << 23;
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 10;
            go.layer = 23;

            var textGo = new GameObject("ProbeText");
            textGo.layer = 23;
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = 72;
            text.color = Color.white;
            text.enableWordWrapping = false;
            text.text = "Beveled Pixel 组件展示 12px = 3× 屏幕像素，确定 / 菜单 / 退出";
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(40, -40);
            rt.sizeDelta = new Vector2(2400, 120);

            const int W = 1920, H = 300;
            var render = new RenderTexture(W, H, 0);
            camera.targetTexture = render;
            camera.aspect = (float)W / H;
            camera.Render();
            RenderTexture.active = render;
            var read = new Texture2D(W, H, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            read.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;
            string path = Path.GetFullPath("../export/ui-pixel-4a/font-render-probe.png");
            File.WriteAllBytes(path, read.EncodeToPNG());
            lines.Add("render -> " + path);

            UnityEngine.Object.DestroyImmediate(textGo);
            UnityEngine.Object.DestroyImmediate(go);
            File.AppendAllLines(FontProbeDumper.ResultPath(), lines);
        }
    }
}
