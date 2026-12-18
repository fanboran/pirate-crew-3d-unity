using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    // 与 DemoCapture 相同的两通道离屏合成，但全程保留相机、RT、画布与像素缓存。
    internal sealed class UncutTurnFilm : IDisposable
    {
        internal const int Width = 1280, Height = 720;
        readonly string _run;
        readonly Camera _world, _hudCam;
        readonly Canvas _canvas;
        readonly Camera _oldUiCamera;
        readonly float _oldPlaneDistance;
        readonly RenderMode _oldUiMode;
        readonly int _uiLayer;
        readonly RenderTexture _oldWorld, _worldTarget, _hudTarget;
        readonly Texture2D _worldFrame, _hudFrame;
        readonly Dictionary<GameObject, int> _changedLayers = new Dictionary<GameObject, int>();
        static readonly Rect Area = new Rect(0f, 0f, Width, Height);

        internal UncutTurnFilm(string run, Camera world, Canvas canvas)
        {
            _run = run;
            _world = world;
            _canvas = canvas;
            _oldUiMode = canvas.renderMode;
            _oldUiCamera = canvas.worldCamera;
            _oldPlaneDistance = canvas.planeDistance;
            _oldWorld = world.targetTexture;
            _uiLayer = LayerMask.NameToLayer("UI");
            if (_uiLayer < 0) throw new InvalidOperationException("生产 HUD 缺少 UI 渲染层。");
            _worldTarget = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            _hudTarget = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            _worldFrame = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            _hudFrame = new Texture2D(Width, Height, TextureFormat.RGBA32, false);

            _hudCam = new GameObject("UncutBattleHudCamera").AddComponent<Camera>();
            _hudCam.enabled = false;
            _hudCam.orthographic = true;
            _hudCam.orthographicSize = Height * .5f;
            _hudCam.nearClipPlane = .01f;
            _hudCam.farClipPlane = 100f;
            _hudCam.clearFlags = CameraClearFlags.SolidColor;
            _hudCam.backgroundColor = Color.clear;
            _hudCam.cullingMask = 1 << _uiLayer;
            _hudCam.targetTexture = _hudTarget;
            canvas.worldCamera = _hudCam;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.planeDistance = 10f;
            world.targetTexture = _worldTarget;
            RouteHud();
        }

        void RouteHud()
        {
            foreach (var node in _canvas.GetComponentsInChildren<Transform>(true))
            {
                var go = node.gameObject;
                if (go.layer == _uiLayer) continue;
                _changedLayers.TryAdd(go, go.layer);
                go.layer = _uiLayer;
            }
            Canvas.ForceUpdateCanvases();
        }

        internal void Save(int frame)
        {
            RouteHud();
            var previous = RenderTexture.active;
            try
            {
                _world.Render();
                if (!_worldTarget.IsCreated())
                    throw new InvalidOperationException("主镜头未创建离屏画布，终止取证。");
                RenderTexture.active = _worldTarget;
                _worldFrame.ReadPixels(Area, 0, 0, false);
                _hudCam.Render();
                if (!_hudTarget.IsCreated())
                    throw new InvalidOperationException("HUD 未创建离屏画布，终止取证。");
                RenderTexture.active = _hudTarget;
                _hudFrame.ReadPixels(Area, 0, 0, false);

                var world = _worldFrame.GetRawTextureData<Color32>();
                var hud = _hudFrame.GetRawTextureData<Color32>();
                for (int i = 0; i < world.Length; ++i)
                {
                    Color32 dst = world[i];
                    Color32 src = hud[i];
                    if (src.a != 0) dst = Color32.Lerp(dst, src, src.a / 255f);
                    dst.a = 255;
                    world[i] = dst;
                }
                // 首回合没有黑场转场。设备失效时 ReadPixels 仍可能拿到全灰阵列，
                // 不要把这种空帧写成实机证据，更不能持续向失去的设备提交。
                var first = world[0];
                bool distinct = false;
                for (int i = 1; i < world.Length; i += 127)
                    if (!world[i].Equals(first)) { distinct = true; break; }
                if (!distinct)
                    throw new InvalidOperationException($"第 {frame} 帧整屏同色，终止取证并检查图形设备。");
                File.WriteAllBytes(Path.Combine(_run, $"{frame:00000}.png"), _worldFrame.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; }
        }

        public void Dispose()
        {
            if (_canvas != null)
            {
                _canvas.renderMode = _oldUiMode;
                _canvas.worldCamera = _oldUiCamera;
                _canvas.planeDistance = _oldPlaneDistance;
            }
            foreach (var layer in _changedLayers)
                if (layer.Key != null) layer.Key.layer = layer.Value;
            if (_world != null) _world.targetTexture = _oldWorld;
            if (_hudCam != null)
            {
                _hudCam.targetTexture = null;
                Object.Destroy(_hudCam.gameObject);
            }
            RenderTexture.ReleaseTemporary(_worldTarget);
            RenderTexture.ReleaseTemporary(_hudTarget);
            Object.Destroy(_worldFrame);
            Object.Destroy(_hudFrame);
        }
    }
}
