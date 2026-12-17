using System;
using Unity.Profiling;
using UnityEngine;
using CheckersBrawl.Core;
using CheckersBrawl.Battle;
using CheckersBrawl.Rendering;

namespace CheckersBrawl.SceneArt
{
    /// <summary>极夜星仪。只驱动独立的陈设节点，所有地形与交战掩体保持在烘焙姿态。</summary>
    [DisallowMultipleComponent]
    public sealed class PolarOrreryMotion : MonoBehaviour
    {
        public enum Element { Mist, Ice, Pennon, Beacon, Distant, PenguinLook }

        [Serializable]
        public struct Body
        {
            public Transform node;
            public Element element;
            public Vector3 origin;
            public Quaternion rotation;
        }

        [SerializeField] Body[] bodies = Array.Empty<Body>();
        [SerializeField] Renderer sky;
        [SerializeField] ParticleSystem snow;
        [SerializeField] Transform battleOpening;
        static readonly int SkyTurn = Shader.PropertyToID("_AuroraYawOffset");
        MaterialPropertyBlock _block;

        public void Bind(Body[] targets, Renderer backdrop, ParticleSystem snowfall, Transform opening)
        {
            bodies = targets;
            sky = backdrop;
            snow = snowfall;
            battleOpening = opening;
        }

        void Awake()
        {
            // 无图形设备时 URP 仍可进入一次渲染提交，Unity 2022 的雪粒子公告板会在
            // 无设备的 DrawSharedGeometryJobs 崩溃。只停无画面的雪，不停棋盘、天气或镜头。
            if (snow == null || !Application.isBatchMode ||
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (snow.TryGetComponent<ParticleSystemRenderer>(out var flakes)) flakes.enabled = false;
            snow.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void Start()
        {
            // 默认战斗场景的预置相机中心属于 40×30 的首关；高处居中的
            // 选手先入画，但不锁镜头、不重设玩家的缩放，也不影响审阅场景。
            if (battleOpening == null || FindFirstObjectByType<BattleController>() == null) return;
            // 档案站的最高屋脊在特定方位会跨近裁剪，冰岸则仍靠外朝闭合面正确绘制。
            // 退的是正交相机的深度，不是画面缩放或棋盘范围。
            var driver = FindFirstObjectByType<BattleCameraDriver>();
            if (driver != null) driver.SetRuntimeProjectionDepth(36f);
            EventBus.Publish(BattleEvents.CameraFocusRequested,battleOpening);
        }

        void LateUpdate()
        {
            var rig = RenderGlobals.ActiveRig;
            Sample(Time.timeSinceLevelLoad, rig != null ? rig.transform.eulerAngles.y : 0f);
        }

        // 取绝对时刻而不累加位置，截图、暂停恢复与逐帧播放遵循同一条轨迹。
        static readonly ProfilerMarker MeasureCost = new ProfilerMarker("CheckersBrawl.Polar.Motion");

        public void Sample(float seconds, float cameraYaw)
        {
            using var cost = MeasureCost.Auto();
            if (sky != null)
            {
                if (_block == null) _block = new MaterialPropertyBlock();
                _block.SetFloat(SkyTurn, Mathf.Repeat(cameraYaw / 360f, 1f));
                sky.SetPropertyBlock(_block);
            }
            float t = seconds;
            Vector3 far = Quaternion.Euler(0,cameraYaw,0) * Vector3.forward;
            for (int i=0; i<bodies.Length; i++)
            {
                Body b = bodies[i];
                if (b.node == null) continue;
                Vector3 p = b.origin;
                Quaternion q = b.rotation;
                switch (b.element)
                {
                    case Element.Distant:
                        // 地平线在棋盘外。只画相机对岸；切换时位于正侧方、取景框以外。
                        bool enabled = Vector3.Dot(b.origin,far) > 0f;
                        if (b.node.gameObject.activeSelf != enabled) b.node.gameObject.SetActive(enabled);
                        continue;
                    case Element.Mist:
                        p.x += Mathf.Sin(t * .12f + i*1.3f) * 1.2f;
                        p.y += Mathf.Cos(t * .36f + i) * .12f;
                        break;
                    case Element.Ice:
                        p.y += .12f * Mathf.Sin(t * .84f + i);
                        break;
                    case Element.Pennon:
                        q = Quaternion.Euler(0, Mathf.Sin(3.5f*t+i)*9f, Mathf.Sin(2.4f*t)*4f)*q;
                        break;
                    case Element.Beacon:
                        p.y += .12f*Mathf.Sin(1.4f*t);
                        q = Quaternion.Euler(0, t*29f, 0)*q;
                        break;
                    case Element.PenguinLook:
                        q = Quaternion.Euler(Mathf.Sin(.7f*t + i*.8f)*7.5f,
                            Mathf.Sin(.43f*t+i*1.4f)*16,0)*q;
                        break;
                }
                b.node.SetLocalPositionAndRotation(p,q);
            }
            if (!Application.isPlaying && snow != null)
                snow.Simulate(14f+t, true, true, false);
        }
    }
}
