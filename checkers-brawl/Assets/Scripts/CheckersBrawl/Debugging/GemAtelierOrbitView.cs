using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Debugging
{
    /// <summary>
    /// 全屏 shader 展示场的视角驱动器：宝石切工出图场（<c>GemAtelierShowcase</c>）的相机只负责拍
    /// 一块全屏 quad，真正的视角由材质 <c>_ViewYaw / _ViewPitch / _ViewTarget / _Zoom</c> 决定。
    /// 本组件挂在同一台相机上，读 <see cref="DebugOrbitCamera"/> 的轨道状态写进
    /// <see cref="MaterialPropertyBlock"/>——右键旋转、WASD 平移、滚轮缩放都能改变画面，
    /// 而相机本身不动（相机若跟着转，quad 会转成侧面而整片消失）。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DebugOrbitCamera))]
    public sealed class GemAtelierOrbitView : MonoBehaviour
    {
        [SerializeField] DebugOrbitCamera orbit;

        [Tooltip("铺满屏幕的宝石 quad。")]
        [SerializeField] Renderer target;

        [Tooltip("滚轮基准 1× 时的 shader _Zoom（与 GemAtelierShowcase.CreateMaterial 同源）。")]
        [SerializeField] float zoomAtOne = 0.95f;

        MaterialPropertyBlock _block;
        float _zoomBase = 1f;

        /// <summary>装配器写入引用并立即应用一次（编辑态也生效）。</summary>
        public void Configure(DebugOrbitCamera orbitCamera, Renderer quad, float zoomAtOneValue)
        {
            orbit = orbitCamera;
            target = quad;
            zoomAtOne = zoomAtOneValue;
            Apply();
        }

        void OnEnable()
        {
            if (orbit == null)
                orbit = GetComponent<DebugOrbitCamera>();
            _block = new MaterialPropertyBlock();
            PixelartZoom.Reset();   // 每场从基准 1× 起，不继承上一场的滚轮档
            _zoomBase = 1f;
            Apply();
        }

        void LateUpdate()
        {
            if (!Application.isPlaying)
                return;

            PixelartZoom.Update(Time.deltaTime);
            Apply();
        }

        void Apply()
        {
            if (orbit == null || target == null)
                return;

            if (_block == null)
                _block = new MaterialPropertyBlock();

            Vector3 focus = orbit.FocusPoint;
            target.GetPropertyBlock(_block);
            _block.SetFloat("_ViewYaw", orbit.YawDegrees * Mathf.Deg2Rad);
            _block.SetFloat("_ViewPitch", orbit.PitchDegrees * Mathf.Deg2Rad);
            _block.SetVector("_ViewTarget", new Vector4(focus.x, focus.y, focus.z, 0f));
            _block.SetFloat("_Zoom", zoomAtOne * (PixelartZoom.Current / _zoomBase));
            target.SetPropertyBlock(_block);
        }
    }
}
