using System;
using System.Collections.Generic;
using System.IO;
using PirateCrew.Battle;
using PirateCrew.Rendering.Pixelart;
using UnityEngine;
using UnityEngine.Rendering;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字实验室驱动：在**正式 Battle 场景**（默认关卡本体）的 Play 期由编辑器入口
    /// <c>DamageNumberLabCapture</c> 临时挂上，按固定节奏在真实船员头顶弹数字，并把
    /// **相机最终像素化输出**逐帧读回成 PNG（RenderTexture 直读，不依赖 ScreenCapture）。
    /// 跑完自动退出编辑器。
    ///
    /// 【为什么不开一份 Battle 拷贝当实验室】关掉战斗逻辑的拷贝不会建场景美术，也不会跑
    /// 第 1 关的环境色覆写，拍出来不是玩家看到的默认关卡。直接进正式场景，像素档 / shader /
    /// 场景 / 光就都是同一份，不需要再对账。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DamageNumberLabDriver : MonoBehaviour
    {
        const string LogTag = "[DamageNumberLabDriver]";

        const int OutputWidth = 1920;
        const int OutputHeight = 1080;
        const int WarmupFrames = 45;     // 等关卡建完、船员落位、相机停稳
        const int CaptureFrames = 150;   // 5s @ 30fps
        const float FirstDelay = 0.35f;
        const float Interval = 0.5f;    // 数字寿命 1.05s ⇒ 同屏常驻 2–3 条

        /// <summary>出字点离船员脚底的高度（世界单位）。船员高约 2m，数字从头顶之上起跳。</summary>
        const float SpawnHeight = 2.2f;

        /// <summary>场景里一个船员都没有时的兜底出字点：画面这条高度的视线与水平面的交点。</summary>
        const float FallbackViewportY = 0.52f;
        const float FallbackSpawnHeight = 3.0f;

        static readonly (float damage, int maxHealth)[] Hits =
        {
            (12f, 100),
            (20f, 100),
            (60f, 100),
            (99f, 100),
        };

        DamageNumberSpawner _spawner;
        Camera _camera;
        PirateBase[] _order;
        RenderTexture _rt;
        Texture2D _readback;
        string _dir;
        float _timer;
        int _index;
        int _frame;
        bool _done;

        /// <summary>开始录制（Play 期调用）。输出目录为空或设备跑不了像素化路径时直接退出编辑器。</summary>
        public void Begin(string outputDir)
        {
            if (string.IsNullOrEmpty(outputDir))
            {
                Debug.LogError(LogTag + " 没有给输出目录。");
                Finish(2);
                return;
            }

            if (!PixelartCameraRig.DeviceSupportsPath)
            {
                Debug.LogError(LogTag + " 本设备跑不了像素化路径（需要图形设备；不要带 -nographics）。");
                Finish(3);
                return;
            }

            _dir = outputDir;
            Directory.CreateDirectory(_dir);
            _camera = Camera.main;
            if (_camera == null)
            {
                Debug.LogError(LogTag + " 场景里没有主相机。");
                Finish(2);
                return;
            }

            // 正式场景里 BattleHud 已经装了一台生成器（它订阅真实受击事件）；有就用那台，没有才自建。
            DamageNumberSpawner[] existing = FindObjectsByType<DamageNumberSpawner>(FindObjectsSortMode.None);
            _spawner = existing.Length > 0 ? existing[0] : null;
            if (_spawner == null)
            {
                _spawner = new GameObject("DamageNumberSpawner (Lab)").AddComponent<DamageNumberSpawner>();
                _spawner.Initialize(_camera);
            }

            Time.captureFramerate = 30;

            _rt = new RenderTexture(OutputWidth, OutputHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "DamageNumberLabRT",
                antiAliasing = 1,
            };
            _rt.Create();
            _readback = new Texture2D(OutputWidth, OutputHeight, TextureFormat.RGBA32, false);
            _camera.targetTexture = _rt;

            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
            _timer = FirstDelay;
        }

        void OnDestroy()
        {
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            if (_camera != null)
                _camera.targetTexture = null;
            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
            }
            if (_readback != null)
                Destroy(_readback);
        }

        void Update()
        {
            if (_done || _spawner == null)
                return;

            _timer -= Time.deltaTime;
            if (_timer > 0f)
                return;

            _timer = Interval;

            // 船员是 BattleController 开局生成的，第一次出字时才排（那时一定已经落位）。
            if (_order == null)
                _order = OrderOnScreenUnits();

            (float damage, int maxHealth) = Hits[_index % Hits.Length];
            PirateBase target = _order != null && _order.Length > 0 ? _order[_index % _order.Length] : null;
            Vector3 position = target != null
                ? target.transform.position + Vector3.up * SpawnHeight
                : ResolveFallbackAnchor(_camera, FallbackSpawnHeight);

            _spawner.Spawn(target, position, damage, maxHealth, seed: 97 + _index * 31);
            _index++;
        }

        /// <summary>
        /// 画面内的船员，按「最左 → 最右 → 次左 → 次右」排：相邻两次出字落在相距最远的两个人头上。
        /// 两位数的数字比相邻船员的间距还宽，挨着弹会叠成一团；开局蓝队常在画外，画外的不排。
        /// </summary>
        PirateBase[] OrderOnScreenUnits()
        {
            var onScreen = new List<PirateBase>();
            foreach (PirateBase unit in FindObjectsByType<PirateBase>(FindObjectsSortMode.None))
            {
                if (unit == null)
                    continue;

                Vector3 viewport = _camera.WorldToViewportPoint(unit.transform.position);
                if (viewport.z > 0f && viewport.x > 0.12f && viewport.x < 0.88f && viewport.y > 0.25f && viewport.y < 0.85f)
                    onScreen.Add(unit);
            }

            onScreen.Sort((a, b) => ViewportX(a).CompareTo(ViewportX(b)));

            var order = new PirateBase[onScreen.Count];
            int left = 0;
            int right = onScreen.Count - 1;
            for (int i = 0; i < order.Length; i++)
            {
                bool takeLeft = (i & 1) == 0;
                order[i] = onScreen[takeLeft ? left++ : right--];
            }

            return order;
        }

        float ViewportX(PirateBase unit)
        {
            return _camera.WorldToViewportPoint(unit.transform.position).x;
        }

        /// <summary>画面里那条高度的视线与「离地 <paramref name="height"/> 的水平面」的交点。</summary>
        static Vector3 ResolveFallbackAnchor(Camera camera, float height)
        {
            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, FallbackViewportY, 0f));
            Plane plane = new Plane(Vector3.up, height);
            return plane.Raycast(ray, out float distance) ? ray.GetPoint(distance) : camera.transform.position;
        }

        void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || _done)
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
                PixelartCameraRig rig = _camera.GetComponent<PixelartCameraRig>();
                Debug.Log(LogTag + " 录制完成：" + _dir
                    + "\n  弹字 " + _index + " 条，画面内船员 " + (_order != null ? _order.Length : 0) + " 名"
                    + "\n  像素档 " + (rig != null ? rig.PixelScale : 0) + "×，米每艺术像素 "
                    + (rig != null ? rig.UnitSize.ToString("0.000000") : "-"));
                Finish(0);
            }
        }

        void Finish(int exitCode)
        {
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
            EditorApplication.Exit(exitCode);
#endif
        }
    }
}
