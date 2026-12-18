using System;
using System.Collections;
using System.IO;
using System.Linq;
using CheckersBrawl.Core;
using CheckersBrawl.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CheckersBrawl.Tests
{
    internal static class DemoCapture
    {
        // 只有主动请求实机画面时才出图；普通 -nographics 门禁不改 GameView、不引入等待。
        internal static string EvidenceDir => Environment.GetEnvironmentVariable("CB_DEMO_SHOTS");
        internal static IEnumerator Observe(string name) => Record(name, 1, null);

        /// <summary>固定帧步的复现动作；不开取证时只执行原生动作和断言。</summary>
        internal static IEnumerator Sequence(string name, int count, Action<int> step)
        {
            int previous = Time.captureFramerate;
            try
            {
                Time.captureFramerate = 24;
                if (string.IsNullOrEmpty(EvidenceDir))
                {
                    for (int i = 0; i < count; i++)
                    {
                        step(i);
                        yield return null;
                    }
                }
                else yield return Record(name, count, step);
            }
            finally { Time.captureFramerate = previous; }
        }

        static IEnumerator Record(string name, int count, Action<int> step)
        {
            if (string.IsNullOrEmpty(EvidenceDir)) yield break;
            Directory.CreateDirectory(EvidenceDir);
            string sequence = Path.Combine(EvidenceDir, name);
            if (count > 1) Directory.CreateDirectory(sequence);
            // 低显存机器可显式以 720p 取单帧；渲染仍走真实两层，也不在失败时假装降档成功。
            string width = Environment.GetEnvironmentVariable("CB_DEMO_SHOT_WIDTH");
            // 验证高倍率真实点击时不能把小窗口画布换成大画布。原始 4:3 微型档按同帧屏幕留样。
            bool host = count == 1 && (width == "native" ||
                (width == "1280" && PixelScaleService.AppliedUnit == 4 && Screen.width < 1280));
            int w = host ? Screen.width : count == 1 && width != "1280" ? 1920 : 1280;
            int h = host ? Screen.height : w * 9 / 16;
            var world = SceneManager.GetActiveScene().name == SceneNames.Battle ? Camera.main : null;
            var previousWorld = world != null ? world.targetTexture : null;
            var overlay = new GameObject("EvidenceCamera").AddComponent<Camera>();
            var target = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var uiLayer = world != null
                ? RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32)
                : target;
            var pixels = world != null ? new Texture2D(w, h, TextureFormat.RGBA32, false) : null;
            var roots = UnityEngine.Object.FindObjectsOfType<Canvas>()
                .Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
                .Select(c => new { Canvas = c, Camera = c.worldCamera, Plane = c.planeDistance }).ToArray();
            var layers = roots.SelectMany(c => c.Canvas.GetComponentsInChildren<Transform>(true))
                .Select(t => new { Object = t.gameObject, Layer = t.gameObject.layer }).ToArray();
            var changed = new System.Collections.Generic.Dictionary<GameObject, int>();
            var previous = RenderTexture.active;
            var frame = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                if (world != null) world.targetTexture = target;
                int layer = LayerMask.NameToLayer("UI");
                overlay.enabled = false;
                overlay.orthographic = true;
                overlay.orthographicSize = h * .5f;
                overlay.nearClipPlane = .01f;
                overlay.farClipPlane = 100;
                overlay.clearFlags = CameraClearFlags.SolidColor;
                overlay.backgroundColor = world == null ? Color.black : Color.clear;
                overlay.cullingMask = 1 << layer;
                overlay.targetTexture = uiLayer;
                foreach (var element in layers) element.Object.layer = layer;
                foreach (var root in roots)
                {
                    root.Canvas.worldCamera = overlay;
                    root.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    root.Canvas.planeDistance = 10f;
                }
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < 5; i++) yield return null;
                yield return new WaitForSecondsRealtime(.30f);
                for (int index = 0; index < count; index++)
                {
                    if (step != null)
                    {
                        step(index);
                        yield return null;
                        foreach (var root in roots)
                        foreach (var node in root.Canvas.GetComponentsInChildren<Transform>(true))
                        {
                            if (node.gameObject.layer == layer) continue;
                            changed.TryAdd(node.gameObject, node.gameObject.layer);
                            node.gameObject.layer = layer;
                        }
                    }
                    Canvas.ForceUpdateCanvases();
                    // 这两台相机是独立的渲染通道，不能用 Depth 清屏充当 URP 相机栈。
                    var region = new Rect(0, 0, w, h);
                    if (world != null)
                    {
                        world.Render();
                        RenderTexture.active = target;
                        frame.ReadPixels(region, 0, 0, false);
                    }
                    overlay.Render();
                    RenderTexture.active = uiLayer;
                    if (world == null) frame.ReadPixels(region, 0, 0, false);
                    else
                    {
                        pixels.ReadPixels(region, 0, 0, false);
                        var fg = pixels.GetPixels32();
                        var bg = frame.GetPixels32();
                        for (int i = 0; i < fg.Length; i++)
                        {
                            int alpha = fg[i].a;
                            if (alpha == 255) bg[i] = fg[i];
                            else if (alpha != 0) bg[i] = Color32.Lerp(bg[i], fg[i], alpha / 255f);
                        }
                        frame.SetPixels32(bg);
                    }
                    string path = count > 1 ? Path.Combine(sequence, $"{index:000}.png") : sequence + ".png";
                    File.WriteAllBytes(path, frame.EncodeToPNG());
                }
                Debug.Log($"[DEMO-SHOT] {name} {w}x{h}, live canvas={roots.Length}, world={world != null}");
            }
            finally
            {
                foreach (var root in roots)
                {
                    if (root.Canvas == null) continue;
                    root.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    root.Canvas.worldCamera = root.Camera;
                    root.Canvas.planeDistance = root.Plane;
                }
                foreach (var pair in changed)
                    if (pair.Key != null) pair.Key.layer = pair.Value;
                foreach (var element in layers)
                    if (element.Object != null) element.Object.layer = element.Layer;
                overlay.targetTexture = null;
                if (world != null) world.targetTexture = previousWorld;
                RenderTexture.active = previous;
                if (uiLayer != target) RenderTexture.ReleaseTemporary(uiLayer);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(frame);
                UnityEngine.Object.Destroy(overlay.gameObject);
            }
            yield return null;
        }
    }
}
