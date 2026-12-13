using UnityEngine;
// 类型别名：俯角常量与像素化出图口径同源（见 BasePitchDegrees 的注释），
// 全限定写太长、直接 using 整个命名空间又怕与既有类型重名，故用同类别名。
using PixelartPilotScene = CheckersBrawl.Rendering.Pixelart.PixelartPilotScene;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 一帧取景意图（纯数据）。各表现系统（震屏/落水下压/Scope/推近/旁观）把各自的量写进
    /// <see cref="BattleCameraDriver"/> 的状态，由 Driver 每帧组装成 <see cref="CameraFrame"/>
    /// 并**唯一**地落到主相机上——「除 Driver 外无人写主相机」这条守卫的数据载体。
    /// </summary>
    public struct CameraFrame
    {
        /// <summary>最终相机位置（焦点 + 机位偏移 + 震屏/下压，再按像素吸附取整到 1/36 米）。</summary>
        public Vector3 Position;

        /// <summary>最终朝向（看向焦点 + 震屏滚转——朝向随焦点逐帧重算，
        /// 见 <see cref="CameraFraming.ComputeRotationLooking"/>）。</summary>
        public Quaternion Rotation;

        /// <summary>最终正交半高（手动档 × 特效当量比率）。</summary>
        public float OrthoSize;
    }

    /// <summary>
    /// 战斗相机取景数学的纯 C# 汇总层：基准机位常量 + 机位偏移/朝向/OrthoSize 合成的纯函数。
    /// 不引用 MonoBehaviour、不实例化 GameObject，可在无头验证台（external/harness-*）直接断言；
    /// 胶水层是 <see cref="BattleCameraDriver"/>（唯一写入者）与 <see cref="BattleInputReader"/>（唯一输入采样，经交互控制器转手）。
    ///
    /// 【机位口径 — 等距像素卡通（创始人裁决）】
    ///   正交投影、**俯角锁 30°**（与出图口径 <see cref="PixelartPilotScene.PitchDegrees"/> 同一常量，
    ///   "宣传图里的观感"才等于"玩的时候的观感"）、**方位可自由旋转**（右键拖拽只改偏移的方位角）、
    ///   **相机本身没有任何缩放路径**（滚轮不改变相机；画面可见高度由渲染 rig 的
    ///   画布 × 1/36 米决定——默认 2× 档下 960×540 画布 = 15 米）。运行时滚轮与出图的"放大"都是画面层裁切
    ///   （<see cref="CheckersBrawl.Rendering.Pixelart.PixelScaleContract"/>），不是相机缩放。
    ///
    /// 【环绕重瞄】
    ///   右键环绕 = **画面绕焦点转动**，即 <see cref="ComputeRotationLooking"/>
    ///   （LookRotation(focus − position)）；若朝向恒烘焙机位，环绕在视觉上就是平移拖拽。
    ///   已知取舍：只有方位 45° 及其对称位给出对称菱形，别的方位地面阶梯长短不一，不做 snap。
    /// </summary>
    public static class CameraFraming
    {
        // ------------------------------------------------------------------
        // 基准机位常量（档位一律走常量不走 SerializeField：场景由装配脚本烘焙，
        // 序列化字段的旧值会盖掉新档位口径）。
        // ------------------------------------------------------------------

        /// <summary>
        /// 游戏内俯角（度）：**固定 30°**，方位角不进本常量（方位由 yaw 承担、可自由旋转）。
        /// 取值直接引用像素化出图口径 <see cref="PixelartPilotScene.PitchDegrees"/>，**不是各写一份的镜像**。
        /// sin 30° = 0.5 ⇒ 地面轴在屏幕上是横移 2 像素 / 下降 1 像素的规则像素阶梯；
        /// 真等距 35.264° 的 sin = 0.5773 与像素网格无整数比，阶梯长短不一，故不采用。
        /// </summary>
        public const float BasePitchDegrees = PixelartPilotScene.PitchDegrees;

        /// <summary>
        /// 机位距离（米）：正交下**不表达视野**（视野由 OrthoSize 决定），只决定机位高度与
        /// 裁剪范围。取 3D 空间契约的距离 30。
        /// </summary>
        public const float BaseDistance = 30f;

        /// <summary>
        /// 战斗默认中间态视野的逻辑正交半高（11.25 m，对应可见高度 22.5 m）。
        /// 相对像素管线基准 15 m（1080p、2× 画布 960×540、每艺术像素 1/36 m）为
        /// <see cref="DefaultOrthoScaleMultiplier"/>（1.5×）倍率；运行期由
        /// <c>BattleCameraDriver</c> 通过 <c>PixelartCameraRig.SetOrthoScaleMultiplier</c> 下发。
        /// </summary>
        public const float CloseUpOrthoSize = 11.25f;

        /// <summary>
        /// 战斗默认中间态视野倍率（相对 <c>PixelScaleContract.ReferenceVisibleMeters</c> = 15 m）：
        /// 1.5× ⇒ 1080p 2× 画布下默认可见 22.5 m（正交半高 11.25 m），位于 15 m 近景与远景俯瞰之间。
        /// </summary>
        public const float DefaultOrthoScaleMultiplier = 1.5f;

        /// <summary>战斗默认中间态可见高度（米）：15 × 1.5 = 22.5 m。</summary>
        public const float DefaultVisibleMeters = CloseUpOrthoSize * 2f;

        /// <summary>远景俯瞰倍率下界（相对基准 15 m）：2.4× = 36 m，相对默认中间态 1.5× 至少拉开 1.6×。</summary>
        public const float OverviewScaleMin = 2.4f;

        /// <summary>远景俯瞰倍率上界（相对基准 15 m）：3.4× = 51 m。</summary>
        public const float OverviewScaleMax = 3.4f;

        /// <summary>无战场跨度数据时的远景俯瞰回退倍率（2.6× = 39 m）。</summary>
        public const float OverviewScaleFallback = 2.6f;

        /// <summary>全场档 OrthoSize：纵向 2×17=34 m 覆盖样板关 30 m 全场（装配脚本的基准取景）。</summary>
        public const int FullFieldOrthoSize = 17;

        /// <summary>全景档 OrthoSize 的上限（大跨度时封顶）。</summary>
        public const int PanoramaMaxOrthoSize = 60;

        /// <summary>默认地图可玩跨度（米）= 100；未调 <see cref="PanoramaOrthoSizeForSpan"/> 对应档时的缺省。</summary>
        public const float DefaultWorldSpan = 100f;

        /// <summary>
        /// 单位视觉总高（米）= <c>CrewVisualPrefabBuilder</c> 两件式常量推导值
        /// **2.0321**（约 2.03 米；身体 1.3215 + 头心 1.7321 + 头半径 0.3，见其 <c>HeadSphereCenterY</c>）。
        /// 镜像原因：运行时不引用 Editor 程序集。单位按标定人偶体格定档，
        /// 预制体以 Visual ×2 抵消根压缩，本镜像须与烘焙产物一致。
        /// </summary>
        public const float UnitVisualHeight = 2.0321f;

        /// <summary>lookAt 抬高比例（用户裁决区间 0.6–0.7 取中值 0.65）：镜头看向单位胸/头部而非脚底。</summary>
        public const float LookAtHeightRatio = 0.65f;

        /// <summary>lookAt 抬高（米）= UnitVisualHeight × LookAtHeightRatio ≈ 1.2025，作用在相机焦点上
        ///（随 UnitVisualHeight 待重新标定）。</summary>
        public static float LookAtHeight => UnitVisualHeight * LookAtHeightRatio;

        /// <summary>
        /// 烘焙 FOV 当量分母（正交下不参与投影）：推近等"FOV 特效"按
        /// fov/baseFov 的**当量比率**映射到 OrthoSize（手感量级连续）。与原虚机 Lens 的 60 同源。
        /// </summary>
        public const float BaseFov = 60f;

        /// <summary>
        /// 正交近裁剪（原虚机 Lens 的实机值 0.1）。
        ///
        /// 【"物体被视平面切成一半"的标准口径 —— 整件消失，不切（创始人裁决）】
        /// 正交相机的近裁剪面**平行于屏幕**：物体跨在平面上就会被齐平切掉一半。本工程不靠"把近平面
        /// 推远"绕开（那会让相机平面之后的物体也渲染出来），而是保留小正数近裁剪 + 由
        /// <c>CheckersBrawl.SceneArt.NearClipHider</c> 在**逐物体**层面兜底：包围球与近平面相交 → 整件隐藏，
        /// 相交解除 → 立刻恢复。比基准机位更靠外的浮件烘焙时各挂一枚守卫。
        /// 平面之后的其余物体由近裁剪整件剔除（不显示半个，也不越界渲染）。
        /// </summary>
        public const float OrthoNearClip = 0.1f;

        /// <summary>正交远裁剪（200）。</summary>
        public const float OrthoFarClip = 200f;

        /// <summary>
        /// 战斗相机远裁剪面的**下界**：覆盖正交相机在给定取景档下**可见的地面范围**。
        ///
        /// 【推导】正交相机每个像素共享同一视线方向（俯角 <see cref="BasePitchDegrees"/>），
        /// 故屏幕上任意一点对应的地面片元，其视线深度只随**屏幕纵向偏移** b 变化：
        /// <c>depth(b) = BaseDistance + b·cot(俯角)</c>
        /// （相机在焦点斜上方、焦点地面深度 = BaseDistance，沿视线轴的投影关系即此式）。
        /// 取屏顶 b = orthoSize（OrthoSize 即正交半高）即得本函数。
        /// θ = 30° ⇒ cot θ = √3：基准档（CloseUpOrthoSize 11.25，可见 22.5 m）≈ 49、全景上限（60）≈ 134。
        ///
        /// 【为什么需要它】远裁剪该多大是 orthoSize 的函数，不是可以随手写死的大数；
        /// 场景里的海面、地形与陈设都落在这个可见地面范围内。
        /// </summary>
        public static float MinFarClipForOrthoSize(float orthoSize)
        {
            float tanPitch = Mathf.Tan(BasePitchDegrees * Mathf.Deg2Rad);
            return BaseDistance + orthoSize / tanPitch;
        }

        // ------------------------------------------------------------------
        // 档位 / 特效当量纯函数
        // ------------------------------------------------------------------

        /// <summary>
        /// 【恒定（禁多镜头距离）】全景档与近景档同为
        /// <see cref="CloseUpOrthoSize"/>——参数保留维持调用方兼容，
        /// 返回值不随 span 变化。
        /// </summary>
        public static int PanoramaOrthoSizeForSpan(float spanUnits)
        {
            return Mathf.RoundToInt(CloseUpOrthoSize);
        }

        /// <summary>
        /// 根据战场世界宽高计算「远景俯瞰」相对基准 15 m 的视野倍率，
        /// 钳在 [<see cref="OverviewScaleMin"/>, <see cref="OverviewScaleMax"/>]，
        /// 保证始终比默认中间态（<see cref="DefaultOrthoScaleMultiplier"/>）明显拉开。
        /// </summary>
        public static float ComputeOverviewScale(float worldWidth, float worldDepth)
        {
            if (worldWidth <= 0f || worldDepth <= 0f)
                return OverviewScaleFallback;
            float needHeight = Mathf.Max(worldWidth / 24f, worldDepth / 14f);
            return Mathf.Clamp(needHeight, OverviewScaleMin, OverviewScaleMax);
        }

        /// <summary>
        /// 俯角（度）→ **相机相对焦点的单位方向**：水平分量在 +X/+Z 上等分
        /// （即方位 45°——只有它给出对称菱形构图）、竖直分量 sinθ。θ=30° 时 = (0.6124, 0.5, 0.6124)，
        /// 与出图口径 <see cref="PixelartPilotScene.CameraDirection"/> 逐分量相同
        /// （装配器/出图脚本/运行期三方同一份公式）。
        /// yaw 是相对该基准方位的偏移（右键环绕），0 方位 = 烘焙机位朝向。
        /// </summary>
        public static Vector3 OffsetDirectionForPitch(float pitchDegrees)
        {
            float p = pitchDegrees * Mathf.Deg2Rad;
            float horiz = Mathf.Cos(p) * 0.70710678f; // 水平分量在 X/Z 等分（方位 45°）
            return new Vector3(horiz, Mathf.Sin(p), horiz);
        }

        /// <summary>由机位偏移方向反推俯角（度）：<c>offset = (0, d·sinP, d·cosP)</c>。</summary>
        public static float PitchOf(Vector3 offsetDirection)
        {
            return Mathf.Atan2(offsetDirection.y,
                new Vector2(offsetDirection.x, offsetDirection.z).magnitude) * Mathf.Rad2Deg;
        }

        /// <summary>聚焦点 = 单位位置 + lookAt 抬高（镜头看向胸/头，而非脚底）。</summary>
        public static Vector3 FocusTargetPoint(Vector3 unitPosition)
        {
            return unitPosition + Vector3.up * LookAtHeight;
        }

        // ------------------------------------------------------------------
        // 机位合成（Driver 每帧调用的三件：偏移、位置、朝向）
        // ------------------------------------------------------------------

        /// <summary>
        /// 方位 yaw（度）+ 俯角 → 机位偏移向量（相对焦点）。
        /// 与原 Transposer 写法逐位等价：<c>AngleAxis(yaw, up) * (dir * distance)</c>。
        /// 【纯托管】绕 Y 的旋转用显式公式写（与 Unity <c>Quaternion.AngleAxis(yaw, up)</c> 同一约定，
        /// 数值经实机探针校验）——<c>Quaternion.AngleAxis</c> 是原生 icall，无头验证台跑不了。
        /// </summary>
        public static Vector3 ComputeFocusOffset(float yawDegrees, float pitchDegrees, float distance)
        {
            Vector3 dir = OffsetDirectionForPitch(pitchDegrees) * distance;
            float rad = yawDegrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector3(dir.x * c + dir.z * s, dir.y, -dir.x * s + dir.z * c);
        }

        /// <summary>
        /// 键盘平移的地面方向（世界 XZ，单位向量组合）：<paramref name="vertical"/> 前（画面纵深）、
        /// <paramref name="horizontal"/> 右（画面右方）。前向 = 相机朝向的地面投影（yaw 反推），
        /// 右向 = <c>cross(up, forward)</c>——与 <see cref="QuaternionFromForwardUp"/> 构造的相机
        /// right 同一式，方位角任意。
        /// </summary>
        public static Vector3 PanDirection(float horizontal, float vertical, float yawDegrees)
        {
            Vector3 toCamera = ComputeFocusOffset(yawDegrees, 0f, 1f);
            Vector3 forward = new Vector3(-toCamera.x, 0f, -toCamera.z).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return forward * vertical + right * horizontal;
        }

        /// <summary>键盘平移一帧的世界位移（米）= <see cref="PanDirection"/> × 速度 × dt。</summary>
        public static Vector3 PanDelta(Vector2 pan, float yawDegrees, float speedMetersPerSecond, float deltaTime)
        {
            if (deltaTime <= 0f || speedMetersPerSecond <= 0f)
                return Vector3.zero;
            return PanDirection(pan.x, pan.y, yawDegrees) * (speedMetersPerSecond * deltaTime);
        }

        /// <summary>
        /// 中键拖动一帧的世界位移（米）：屏幕像素差 × 每像素世界米。
        /// 方向取反 = “抓着地图拖”——鼠标往右拖，焦点往左移，地面内容跟着手走。
        /// </summary>
        public static Vector3 PanDragDelta(Vector2 screenDeltaPixels, float yawDegrees, float worldPerPixel)
        {
            if (worldPerPixel <= 0f)
                return Vector3.zero;
            return PanDirection(-screenDeltaPixels.x, -screenDeltaPixels.y, yawDegrees) * worldPerPixel;
        }

        /// <summary>焦点 + 机位偏移 = 相机位置（震屏/下压由调用方按 <see cref="PlaneOffsetToWorld"/> 叠加）。</summary>
        public static Vector3 ComputePosition(
            Vector3 focusPoint, float yawDegrees, float pitchDegrees, float distance)
        {
            return focusPoint + ComputeFocusOffset(yawDegrees, pitchDegrees, distance);
        }

        /// <summary>
        /// 相机朝向 = **看向焦点**（<c>LookRotation(focus − position)</c> 的纯托管等价）+ 绕视线轴的震屏滚转。
        /// 【为什么这样】"右键旋转"要求环绕时**画面绕焦点转动**；若朝向恒烘焙机位，
        /// 环绕在视觉上就退化成平移拖拽。
        /// 已知取舍：只有方位 45° 及其对称位给出对称菱形，别的方位下地面阶梯长短不一，不做 snap。
        /// 【纯托管】同 <see cref="ComputeRotation"/>；forward 须与世界 up 不平行（30° 俯角恒满足）。
        /// </summary>
        public static Quaternion ComputeRotationLooking(Vector3 forwardToFocus, float rollDegrees)
        {
            Quaternion look = QuaternionFromForwardUp(forwardToFocus, Vector3.up);
            if (Mathf.Approximately(rollDegrees, 0f))
                return look;
            return Multiply(look, FromAxisAngleZ(rollDegrees));
        }

        /// <summary>朝向恒烘焙机位的语义（保留给既有测试锚定）；主链用 <see cref="ComputeRotationLooking"/>。</summary>
        public static Quaternion ComputeRotation(float rollDegrees)
        {
            Vector3 forward = -OffsetDirectionForPitch(BasePitchDegrees);
            Quaternion look = QuaternionFromForwardUp(forward, Vector3.up);
            if (Mathf.Approximately(rollDegrees, 0f))
                return look;
            // 原链路语义：look * AngleAxis(roll, Vector3.forward) —— 绕相机**本地** Z（视线轴）滚转。
            return Multiply(look, FromAxisAngleZ(rollDegrees));
        }

        /// <summary>用四元数旋转向量（纯托管；<c>q * v</c> 的等价式，供无头测试断言朝向语义）。</summary>
        public static Vector3 Rotate(Quaternion q, Vector3 v)
        {
            Vector3 u = new Vector3(q.x, q.y, q.z);
            return 2f * Vector3.Dot(u, v) * u
                + (q.w * q.w - Vector3.Dot(u, u)) * v
                + 2f * q.w * Vector3.Cross(u, v);
        }

        /// <summary>
        /// 由"单位前向 + 期望世界 up"构造旋转（Unity <c>LookRotation</c> 的纯托管等价：
        /// right = normalize(cross(up, forward))、up' = cross(forward, right)，再从正交基取四元数）。
        /// </summary>
        public static Quaternion QuaternionFromForwardUp(Vector3 forward, Vector3 upward)
        {
            Vector3 f = forward.normalized;
            Vector3 r = Vector3.Cross(upward, f).normalized;
            Vector3 u = Vector3.Cross(f, r);
            return QuaternionFromBasis(r, u, f);
        }

        /// <summary>正交基（三个列向量）→ 四元数，Shepperd 分支法（数值稳定）；纯托管。</summary>
        static Quaternion QuaternionFromBasis(Vector3 columnX, Vector3 columnY, Vector3 columnZ)
        {
            float m00 = columnX.x, m01 = columnY.x, m02 = columnZ.x;
            float m10 = columnX.y, m11 = columnY.y, m12 = columnZ.y;
            float m20 = columnX.z, m21 = columnY.z, m22 = columnZ.z;

            float x, y, z, w;
            float trace = m00 + m11 + m22;
            if (trace > 0f)
            {
                float s = Mathf.Sqrt(trace + 1f) * 2f;
                w = 0.25f * s;
                x = (m21 - m12) / s;
                y = (m02 - m20) / s;
                z = (m10 - m01) / s;
            }
            else if (m00 > m11 && m00 > m22)
            {
                float s = Mathf.Sqrt(1f + m00 - m11 - m22) * 2f;
                w = (m21 - m12) / s;
                x = 0.25f * s;
                y = (m01 + m10) / s;
                z = (m02 + m20) / s;
            }
            else if (m11 > m22)
            {
                float s = Mathf.Sqrt(1f + m11 - m00 - m22) * 2f;
                w = (m02 - m20) / s;
                x = (m01 + m10) / s;
                y = 0.25f * s;
                z = (m12 + m21) / s;
            }
            else
            {
                float s = Mathf.Sqrt(1f + m22 - m00 - m11) * 2f;
                w = (m10 - m01) / s;
                x = (m02 + m20) / s;
                y = (m12 + m21) / s;
                z = 0.25f * s;
            }

            // 手工归一化（不赌 Quaternion.normalized 属性在无头环境的实现路径）。
            float length = Mathf.Sqrt(x * x + y * y + z * z + w * w);
            return new Quaternion(x / length, y / length, z / length, w / length);
        }

        /// <summary>四元数 Hamilton 积（Unity <c>operator *</c> 的纯托管等价）。</summary>
        static Quaternion Multiply(Quaternion a, Quaternion b)
        {
            return new Quaternion(
                a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
                a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
                a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
                a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        }

        /// <summary>绕 Z 轴的四元数（滚转专用；轴为单位轴，纯托管）。</summary>
        static Quaternion FromAxisAngleZ(float angleDegrees)
        {
            float half = angleDegrees * Mathf.Deg2Rad * 0.5f;
            return new Quaternion(0f, 0f, Mathf.Sin(half), Mathf.Cos(half));
        }

        /// <summary>
        /// OrthoSize 合成：恒定返回 <c>manualOrthoSize</c> 的下界兜底——聚焦推近参数不改变画面距离
        /// （禁多镜头距离；参数保留维持调用方兼容）。
        /// </summary>
        public static float ComposeOrthoSize(
            float manualOrthoSize,
            bool pushInActive, float pushInElapsed, float pushInDuration, float pushInDegrees)
        {
            return Mathf.Max(1f, manualOrthoSize);
        }

        /// <summary>
        /// 相机局部平面位移（x=右, y=上）映射到世界。
        /// 基向量取自当前相机朝向。
        /// </summary>
        public static Vector3 PlaneOffsetToWorld(Vector2 offset2D, Quaternion rotation)
        {
            if (offset2D == Vector2.zero)
                return Vector3.zero;
            return (rotation * Vector3.right) * offset2D.x + (rotation * Vector3.up) * offset2D.y;
        }
    }
}
