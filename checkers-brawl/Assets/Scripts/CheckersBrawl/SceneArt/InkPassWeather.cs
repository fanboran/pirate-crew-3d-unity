using UnityEngine;
using UnityEngine.Rendering;
using CheckersBrawl.Rendering.PostLine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>同一阵风先拨动长云，后拨动亭中的印。场景装饰不进入顶视小地图。</summary>
    [DisallowMultipleComponent]
    public sealed class InkPassWeather : MonoBehaviour
    {
        public Transform waterwheel;
        public Transform millImpact;
        public Transform[] mist;
        public Transform[] seals;
        public Renderer[] details;
        public Transform[] distanceLayer;
        public Renderer[] backCurtain;
        Vector3[] _origins, _seals;
        Vector3 _impactScale;
        float _impactAngle;
        const float ScoopAngle = 360f / 14;
        const float WheelSpeed = 15.8f;
        Quaternion _rotation;
        static readonly Vector3 Right = new Vector3(-.70710678f, 0, .70710678f);
        static readonly Vector3 Back = new Vector3(-.70710678f, 0, -.70710678f);
        Light _sun;
        Color _oldColor;
        float _oldStrength, _oldIntensity;
        LightShadows _oldShadows;
        Quaternion _oldAngle;
        bool _running;

        void Start()
        {
            foreach (var r in details) if (r != null) r.gameObject.layer = 0;
            _origins = new Vector3[mist.Length];
            for (int i = 0; i < mist.Length; i++) _origins[i] = mist[i].localPosition;
            _seals = new Vector3[seals.Length];
            for (int i = 0; i < seals.Length; i++) _seals[i] = seals[i].localPosition;
            _rotation = waterwheel.localRotation;
            _impactScale = millImpact.localScale;
            var strike = millImpact.localPosition - waterwheel.localPosition;
            _impactAngle = Mathf.Atan2(strike.y, Vector3.Dot(strike, Right)) * Mathf.Rad2Deg;
            _running = true;
            ApplySun();
        }

        void OnEnable()
        {
            OutlineIdRegistry.RegisterExtraShader("CheckersBrawl/PixelInkWash");
            OutlineIdRegistry.RegisterExtraShader("CheckersBrawl/PixelInkEscarpment");
            OutlineIdRegistry.Invalidate();
            RenderPipelineManager.beginCameraRendering += FramePanorama;
            if (_running) ApplySun();
        }

        // 纸上的远峰和日轮是天幕，随观者绕场；瀑源在身前时移除它的远景遮挡。
        // 可落地形、塔院、近处地标和碰撞始终在原位。
        void FramePanorama(ScriptableRenderContext _, Camera camera)
        {
            if (camera == null || camera.cameraType != CameraType.Game ||
                (camera.cullingMask & 1) == 0) return;
            var look = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            if (look.sqrMagnitude < .01f) return;
            look.Normalize();
            var angle = Quaternion.FromToRotation(Back, look);
            foreach (var tr in distanceLayer) tr.localRotation = angle;
            bool near = Vector3.Dot(look, Back) < -.08f;
            foreach (var r in backCurtain) r.forceRenderingOff = near;
        }

        void ApplySun()
        {
            _sun = RenderSettings.sun;
            if (_sun == null) return;
            _oldAngle = _sun.transform.rotation;
            _oldColor = _sun.color;
            _oldStrength = _sun.shadowStrength;
            _oldShadows = _sun.shadows;
            _oldIntensity = _sun.intensity;
            _sun.transform.rotation = Quaternion.Euler(44, 132, 0);
            _sun.color = new Color(1, .9843f, .9412f);
            _sun.intensity = 1.06f;
            _sun.shadows = LightShadows.Hard;
            _sun.shadowStrength = .62f;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= FramePanorama;
            if (_sun == null) return;
            _sun.transform.rotation = _oldAngle;
            _sun.color = _oldColor;
            _sun.intensity = _oldIntensity;
            _sun.shadows = _oldShadows;
            _sun.shadowStrength = _oldStrength;
            _sun = null;
        }

        void Update()
        {
            float t = Time.time;
            float angle = 10.5f + WheelSpeed * t;
            waterwheel.localRotation = Quaternion.AngleAxis(angle, Back) * _rotation;
            // 每只水斗扫过水舌时搅出飞白；开口过后退回到连续的细水。
            float gap = Mathf.Abs(Mathf.Repeat(angle - _impactAngle + .5f * ScoopAngle, ScoopAngle)
                - .5f * ScoopAngle);
            millImpact.localScale = _impactScale * Mathf.Lerp(.69f, 1.39f, 1 - Mathf.SmoothStep(0, 1, gap / 7.4f));
            for (int i = 0; i < mist.Length; i++)
            {
                float a = (.17f + i % 3 * .047f) * t + i * 1.12f;
                mist[i].localPosition = _origins[i] + Right * (Mathf.Sin(a) * 1.25f) +
                    Back * (.28f * Mathf.Cos(a * .74f)) + Vector3.up * (.12f * Mathf.Sin(a * 1.7f));
            }
            for (int i = 0; i < seals.Length; i++)
                seals[i].localPosition = _seals[i] + Vector3.up * (.115f * Mathf.Sin(1.8f * t + i));
        }
    }
}
