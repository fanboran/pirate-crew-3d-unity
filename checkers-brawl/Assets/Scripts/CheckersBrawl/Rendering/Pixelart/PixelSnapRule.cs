using UnityEngine;

namespace CheckersBrawl.Rendering.Pixelart
{
    /// <summary>
    /// **视图空间像素网格吸附**的纯函数（口径参照 SloanePixelartRenderPipeline 的 alignment：
    /// `SloanePixelartBeforeRenderRendererFeature` 的视图矩阵取整 + `SloanePixelartObject` /
    /// `CommonPass.hlsl` 的物体原点取整）。
    ///
    /// 【格网是什么】视图空间的方格，格距 = <see cref="PixelScaleContract.ArtPixelMeters"/>
    /// （1/36 米 = 一个艺术像素在视图平面上的长度）。**不是世界 XZ 网格**：取整发生在
    /// 相机的 right/up 轴上，所以任何方位角/俯角都成立。
    ///
    /// 【两步各做什么】
    ///   1. <see cref="SnapCameraPosition"/>：相机位置投影到自身 right/up 上取整——整幅画面
    ///      锁定在艺术像素格上，静止内容不会因镜头亚像素运动而游动（硬吸附，无 UV 补偿）；
    ///   2. <see cref="SnapObjectWorldOffset"/>：物体原点换到同一视图格网取整，返回整体平移量——
    ///      单位/物件移动时也是整像素步进，形状不抖（多部件物体必须共用这一份偏移，否则部件互相错位）。
    ///
    /// 【为什么不用 UV 补偿】补偿（`_PixelartSnapOffsetUv`）会让像素格内的内容做亚像素滚动，
    /// 属于"平滑移动"路线；本仓选的是 Sloane 的硬吸附路线：镜头慢速平移也按整像素跳。
    /// 上采样 shader 的补偿接口仍在（未下发即 0），将来要换手感时再接。
    ///
    /// 纯数学，不碰 GameObject / Camera；无头验证台与 EditMode 都可直接断言。
    /// </summary>
    public static class PixelSnapRule
    {
        /// <summary>
        /// 相机硬吸附：把 <paramref name="position"/> 沿相机 right/up 移到格网上
        /// （投影分量取整到 <paramref name="unitSize"/> 的整数倍）；视线方向分量不动。
        /// </summary>
        public static Vector3 SnapCameraPosition(Vector3 position, Quaternion rotation, float unitSize)
        {
            if (unitSize <= 0f)
                return position;

            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            float x = Vector3.Dot(position, right);
            float y = Vector3.Dot(position, up);
            return position
                + right * (Mathf.Round(x / unitSize) * unitSize - x)
                + up * (Mathf.Round(y / unitSize) * unitSize - y);
        }

        /// <summary>
        /// 物体原点吸附：返回把 <paramref name="worldPosition"/> 挪到视图格网上所需的**世界空间平移量**
        /// （≤ 半格，沿相机的 right/up）。调用方把它整体加到该物体的视觉节点上，物体的所有部件
        /// 共用同一份偏移。相机须使用吸附后的位姿（<see cref="SnapCameraPosition"/> 的输出），
        /// 这样物体原点才会落在与相机同一相位的格网上。
        /// </summary>
        public static Vector3 SnapObjectWorldOffset(
            Vector3 worldPosition, Vector3 cameraPosition, Quaternion cameraRotation, float unitSize)
        {
            if (unitSize <= 0f)
                return Vector3.zero;

            Vector3 right = cameraRotation * Vector3.right;
            Vector3 up = cameraRotation * Vector3.up;
            Vector3 relative = worldPosition - cameraPosition;
            float x = Vector3.Dot(relative, right);
            float y = Vector3.Dot(relative, up);
            return right * (Mathf.Round(x / unitSize) * unitSize - x)
                + up * (Mathf.Round(y / unitSize) * unitSize - y);
        }

        /// <summary>正交视角下沿视线搬回支撑平面，不改最终格点。接近水平时优先保证不下沉。</summary>
        public static Vector3 KeepSupportHeight(Vector3 offset, Vector3 view)
        {
            // 近水平时求交会产生巨大的深度偏移，限制在常规战斗相机的俯角范围。
            if (Mathf.Abs(view.y) >= .25f)
                offset -= view * (offset.y / view.y);
            offset.y = 0f;
            return offset;
        }
    }
}
