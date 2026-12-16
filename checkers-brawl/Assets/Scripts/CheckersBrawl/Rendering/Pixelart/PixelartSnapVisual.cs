using UnityEngine;

namespace CheckersBrawl.Rendering.Pixelart
{
    /// <summary>
    /// **单位视觉的像素吸附**（Sloane 口径的逐物体对齐）：每帧把物体原点在相机视图空间里
    /// 取整到艺术像素格（<see cref="PixelScaleContract.ArtPixelMeters"/>），把差值整体加到
    /// <see cref="visualRoot"/> 上——渲染出来的形状按整像素步进，不会边移动边抖。
    ///
    /// 【为什么平移视觉子节点而不是改 shader 或根节点】
    ///   · 改根节点会动 Rigidbody/碰撞/寻路，游戏状态被表现污染；
    ///   · shader 侧 `_SnapOffset` 是逐 renderer 的，两件式单位 Body/Head 会各自取整而互相错位；
    ///   · 这里整件平移 <see cref="visualRoot"/>（Body/Head 的共同祖先），屏幕偏移 ≤ 半像素，
    ///     物理与逻辑坐标不动，且对任意 shader 都成立。
    ///
    /// 【执行顺序】必须在相机写入者（<see cref="CheckersBrawl.Battle.BattleCameraDriver"/>）之后跑，
    ///   LateUpdate 取的是已吸附的相机位姿；`DefaultExecutionOrder(100)` 保证这一点。
    ///
    /// 【与相机吸附的关系】相机不吸附时，镜头自身的亚像素运动会改变本组件的偏移，单位与地面
    ///   会互相抖——所以本组件默认与 `BattleCameraDriver.enablePixelSnap` 同时使用。
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class PixelartSnapVisual : MonoBehaviour
    {
        [Tooltip("参与吸附的视觉根（Body/Head 的共同祖先）。留空则 OnEnable 时取名为 Visual 的直接子节点。")]
        [SerializeField] Transform visualRoot;

        [Tooltip("视图格网所用的相机。留空则每帧用 Camera.main。")]
        [SerializeField] Camera targetCamera;

        /// <summary>视觉根在父空间里的静止局部位置（吸附量叠加在它上面，不覆盖动画/装配值）。</summary>
        Vector3 _baseLocalPosition;

        bool _hasBase;

        /// <summary>本组件绑定的视觉根（Inspector 接线）。</summary>
        public Transform VisualRoot => visualRoot;

        void OnEnable()
        {
            if (visualRoot == null)
            {
                Transform found = transform.Find("Visual");
                if (found != null)
                    visualRoot = found;
            }

            if (visualRoot == null)
            {
                global::CheckersBrawl.Core.Log.Warn(
                    "[PixelartSnapVisual] 没找到视觉根（Inspector 的 visualRoot 为空，子节点里也没有 \"Visual\"）——"
                    + "本物体不做像素吸附。");
                return;
            }

            _baseLocalPosition = visualRoot.localPosition;
            _hasBase = true;
        }

        void OnDisable()
        {
            // 退出播放/禁用时把视觉根还原，避免残留的半像素偏移被后续逻辑当成静止位姿。
            if (_hasBase && visualRoot != null)
                visualRoot.localPosition = _baseLocalPosition;
            _hasBase = false;
        }

        void LateUpdate()
        {
            if (!_hasBase || visualRoot == null)
                return;

            Camera camera = targetCamera != null ? targetCamera : Camera.main;
            if (camera == null)
                return;

            Transform cameraTransform = camera.transform;
            Vector3 offset = PixelSnapRule.SnapObjectWorldOffset(
                transform.position,
                cameraTransform.position,
                cameraTransform.rotation,
                PixelScaleContract.ArtPixelMeters);

            // 相机 up 含竖直分量，直接加会让物理脚底已贴地的棋子随镜头交替穿板或漂起。
            if (camera.orthographic)
                offset = PixelSnapRule.KeepSupportHeight(offset, cameraTransform.forward);

            // 世界偏移换到视觉根父空间：父节点可能有缩放/旋转，
            // 必须走 InverseTransformVector，不能用局部常量除。
            Transform parent = visualRoot.parent;
            VisualRootOffset = parent != null ? parent.InverseTransformVector(offset) : offset;
            visualRoot.localPosition = _baseLocalPosition + VisualRootOffset;
        }

        /// <summary>本帧叠加在视觉根上的局部偏移（调试/测试读数）。</summary>
        public Vector3 VisualRootOffset { get; private set; }
    }
}
