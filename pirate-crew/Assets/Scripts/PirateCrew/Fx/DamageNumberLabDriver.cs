using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字实验室驱动：在专用场景里按固定节奏弹数字，覆盖四档字号与暴击，
    /// 并把**相机最终像素化输出**逐帧读回成 PNG（RenderTexture 直读，不依赖 ScreenCapture）。
    ///
    /// 仅供 <c>Assets/Scenes/Lab/DamageNumberLab.unity</c> 使用；跑完自动退出编辑器。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DamageNumberLabDriver : MonoBehaviour
    {
        [SerializeField] Camera targetCamera;
        [SerializeField] Vector3 spawnAnchor = new Vector3(0f, 1.2f, 0f);
        [SerializeField] float firstDelay = 0.35f;
        [SerializeField] float interval = 0.9f;

        const int OutputWidth = 1920;
        const int OutputHeight = 1080;
        const int WarmupFrames = 12;
        const int CaptureFrames = 150;   // 5s @ 30fps

        static readonly (float damage, int maxHealth)[] Hits =
        {
            (12f, 100),
            (20f, 100),
            (60f, 100),
            (99f, 100),
        };

        DamageNumberSpawner _spawner;
        RenderTexture _rt;
        Texture2D _readback;
        string _dir;
        float _timer;
        int _index;
        int _frame;
        bool _done;
        bool _capture;

        void Awake()
        {
            var go = new GameObject("DamageNumberSpawner (Lab)");
            _spawner = go.AddComponent<DamageNumberSpawner>();
            _spawner.Initialize(targetCamera);

            // 只有显式给了输出目录才录制；手动 Play 时只弹数字，方便肉眼验收。
            _capture = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PC3D_DMG_LAB_DIR"));
            if (!_capture)
                return;

            Time.captureFramerate = 30;

            _rt = new RenderTexture(OutputWidth, OutputHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "DamageNumberLabRT",
                antiAliasing = 1,
            };
            _rt.Create();
            _readback = new Texture2D(OutputWidth, OutputHeight, TextureFormat.RGBA32, false);
            targetCamera.targetTexture = _rt;

            _dir = Environment.GetEnvironmentVariable("PC3D_DMG_LAB_DIR");
            Directory.CreateDirectory(_dir);

            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
            _timer = firstDelay;
        }

        void OnDestroy()
        {
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            if (!_capture)
                return;
            if (_rt != null)
            {
                if (targetCamera != null)
                    targetCamera.targetTexture = null;
                _rt.Release();
                Destroy(_rt);
            }
            if (_readback != null)
                Destroy(_readback);
        }

        void Update()
        {
            if (_done)
                return;

            _timer -= Time.deltaTime;
            if (_timer > 0f)
                return;

            _timer = interval;
            (float damage, int maxHealth) = Hits[_index % Hits.Length];
            float offsetX = ((_index % 3) - 1) * 0.45f;
            Vector3 position = spawnAnchor + new Vector3(offsetX, 0f, 0f);
            _spawner.Spawn(null, position, damage, maxHealth, seed: 97 + _index * 31);
            _index++;
        }

        void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != targetCamera || _done)
                return;

            _frame++;
            if (_frame <= WarmupFrames)
                return;

            int index = _frame - WarmupFrames - 1;
            RenderTexture.active = _rt;
            _readback.ReadPixels(new Rect(0f, 0f, OutputWidth, OutputHeight), 0, 0);
            _readback.Apply(false);
            RenderTexture.active = null;

            File.WriteAllBytes(Path.Combine(_dir, $"f_{index:000}.png"), _readback.EncodeToPNG());

            if (index + 1 >= CaptureFrames)
            {
                _done = true;
                Debug.Log("[DamageNumberLabDriver] 录制完成：" + _dir);
#if UNITY_EDITOR
                EditorApplication.isPlaying = false;
                EditorApplication.Exit(0);
#endif
            }
        }
    }
}
