using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace CheckersBrawl.GeoProbe
{
    /// <summary>
    /// **几何标定场**控制器（挂标定场根上，播放期抓帧）。
    ///
    /// 【标定什么】一排几何基元（真实 Crew 预制体 + 球/立方体/圆柱/六棱柱/正八面体，
    /// 色相互异）随转台整体旋转，每 10° 抓一张画布成图。角色探针只看单方位的静态帧，
    /// 这里看**全相位动态**：剪影对称性、逐物体描边是否闭环（悬空物体叠在别的物体前面
    /// 的那段圈）、带界抖动点阵、1px 级特征随相位的闪动——转一圈全部现形。
    ///
    /// 【机位口径】与角色探针同源：俯仰 30°、可见 15m、每艺术像素 1/36 m、2×
    /// （常量与 <see cref="CheckersBrawl.CrewProbe.CrewProbeController"/> 对齐，别单边改）。
    /// </summary>
    public sealed class GeometryProbeController : MonoBehaviour
    {
        public const string SceneName = "GeometryProbeRoot";
        public const float PitchDegrees = 30f;
        public const float BaseAzimuthDegrees = 45f;
        public const float CameraDistance = 30f;
        /// <summary>战斗实际可见高度（15 m）：整排形体按同一像素画面标定。</summary>
        public const float BattleVisibleMeters = CheckersBrawl.Rendering.Pixelart.PixelScaleContract.ReferenceVisibleMeters;
        public const int BattlePixelScale = CheckersBrawl.Rendering.Pixelart.PixelScaleContract.PixelScaleDefault;
        /// <summary>转台步进角（度）。36 帧 = 一圈。</summary>
        public const int AzimuthStep = 10;
        /// <summary>自转时的上下浮动幅度（米）。0.06m ≈ 1.4 艺术像素（P=24），轻微浮动。</summary>
        public const float BobAmplitude = 0.06f;

        [Header("接线（烘焙器写入）")]
        public CheckersBrawl.Rendering.Pixelart.PixelartCameraRig rig;
        public Transform[] spinners;   // 各自原地自转 + 上下浮动的形体（位置固定不公转）

        Vector3[] _basePositions;

        /// <summary>场景资产按「rig 禁用」保存；播放期由此启用（角色探针同款约定）。</summary>
        void Start()
        {
            if (rig != null && !rig.enabled)
                rig.enabled = true;
        }

        /// <summary>桥调用入口：转台 0°→350° 每 10° 抓一张，落 export/geo-probe/。</summary>
        public static void CaptureTurntableInScene()
        {
            var controller = FindFirstObjectByType<GeometryProbeController>();
            if (controller == null || controller.rig == null || !controller.rig.IsReady
                || controller.spinners == null || controller.spinners.Length == 0)
            {
                CheckersBrawl.Core.Log.Warn("[GeoProbe] 场景里没有 GeometryProbeController（或 rig 未就绪/转台未接线），无法抓帧。");
                return;
            }
            controller.StartCoroutine(controller.CaptureTurntableRoutine());
        }

        IEnumerator CaptureTurntableRoutine()
        {
            string repo = Directory.GetParent(Application.dataPath).Parent.FullName;
            string dir = Path.Combine(repo, "export", "geo-probe",
                "turntable-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss-fff"));
            Directory.CreateDirectory(dir);

            _basePositions = new Vector3[spinners.Length];
            for (int i = 0; i < spinners.Length; i++)
                _basePositions[i] = spinners[i].localPosition;

            yield return null;
            int frames = 0;
            for (int az = 0; az < 360; az += AzimuthStep)
            {
                float rad = az * Mathf.Deg2Rad;
                for (int i = 0; i < spinners.Length; i++)
                {
                    // 原地自转（各自绕自己的 Y 轴，位置不动）+ 上下轻微浮动
                    spinners[i].localRotation = Quaternion.Euler(0f, az, 0f);
                    Vector3 p = _basePositions[i];
                    p.y += BobAmplitude * Mathf.Sin(rad);
                    spinners[i].localPosition = p;
                }
                yield return null;                          // 让渲染走完一帧再等帧尾读回
                yield return new WaitForEndOfFrame();
                SaveResult(Path.Combine(dir, "az" + az.ToString("000") + ".png"));
                frames++;
                yield return null;
            }
            for (int i = 0; i < spinners.Length; i++)
            {
                spinners[i].localRotation = Quaternion.identity;
                spinners[i].localPosition = _basePositions[i];
            }
            File.WriteAllText(Path.Combine(dir, "meta.txt"),
                "pitch=" + PitchDegrees + "\nvisibleMeters=" + BattleVisibleMeters
                + "\npixelScale=" + Mathf.Max(1, CheckersBrawl.Core.PixelScaleState.Unit) + "\nartPixelMeters="
                + CheckersBrawl.Rendering.Pixelart.PixelScaleContract.ArtPixelMeters
                + "\nframes=" + frames + "\nstep=" + AzimuthStep
                + "\nmode=in-place spin + bob " + BobAmplitude + "m\n");
            CheckersBrawl.Core.Log.Info("[GeoProbe] 自转抓帧完成：" + dir + "（" + frames + " 帧）");
        }

        // ---- 成图读回（PostLine 没有低分辨率结果缓冲：直接抓上屏画面，完整分辨率）----

        void SaveResult(string path)
        {
            Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(path, screen.EncodeToPNG());
            Destroy(screen);
        }
    }
}
