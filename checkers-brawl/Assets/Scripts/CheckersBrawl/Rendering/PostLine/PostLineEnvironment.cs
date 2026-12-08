using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Rendering.PostLine
{
    /// <summary>
    /// PostLine 线的**环境 / 云影全局下发**（参照库 DayNightCycleManager + CloudShadowManager 的
    /// 本仓等价物）。
    ///
    /// 【为什么必须有这一层】<c>PostLineToonLit</c> 的默认分支读两个**实名全局**：
    /// <c>_GlobalAmbientColor</c>（环境加数）与 <c>_CloudNoise</c> 为首的 11 个云影量。
    /// 它们没有任何材质属性可以兜底——缺省时环境 = 0（未受光面纯黑）、云影 = 1（无影），
    /// 画面会"能跑但完全不是参照观感"，且不报任何错。参照库把这两组量交给两个场景组件
    /// 每帧 SetGlobal*；本仓固定光照不搬昼夜系统，改为在本链每帧推常量 + 场景环境色。
    ///
    /// 【为什么是这个名字】物体 shader 的三段环境全 0 时回退 <c>_GlobalAmbientColor</c>；
    /// 它是参照库的实名全局，本仓由本类每帧兜底。数值源是关卡环境光档位色
    /// （<c>RenderSettings.ambientLight × ambientIntensity</c>）。
    ///
    /// 【数值出处】云影常数逐项照抄参照库 <c>CloudShadowManager</c> 的 Inspector 默认值；
    /// <c>_CloudSpeed</c> 用规格 §8.6 的固定光照标定值（0.0119 ≈ 84 s 平移一个噪声周期）。
    ///
    /// 【扩展着色族】物体 shader 还吃三段环境（<c>_PixelartAmbientSky/Equator/Ground</c>，
    /// 朝上的面吃天色；数值源是关卡环境光档位色，按参照库配比拆三段）与掠射亮环
    /// （<c>_RingThreshold/_RingStrength</c>，幅度随光滑度）；
    /// 屏后描边趟吃边缘光三盏方向灯（<c>_RimLightDirs/_RimLightColors/_RimLightCount</c>，
    /// 方向按相机算——相机可以转，灯跟着相机；出光判据按参照库 RimLight.hlsl）。
    /// 三段环境 / 掠射环 / 灯的方向与颜色没有参照库出处，是本仓自定常数。
    /// <see cref="PushAmbient"/> 的 <c>_GlobalAmbientColor</c> 保留不动：shader 在三段全 0
    /// （没人下发）时才回退它，两条下发并存不冲突。
    /// </summary>
    public static class PostLineEnvironment
    {
        /// <summary>云噪声图在 Resources 下的路径（sRGB + Bilinear + Repeat 是硬要求，见 shader 头注）。</summary>
        const string CloudNoiseResourcePath = "PixelartNoise/CloudNoise";

        /// <summary>蓝噪声抖动阈值图（Point + Repeat + sRGB 关 + 不压缩，见纹理导入设置）。</summary>
        const string BlueNoiseResourcePath = "PixelartNoise/BlueNoise64";

        // ---- 云影参数（参照 CloudShadowManager 默认值；世界空间语义，与像素比无关）----
        // 白雲台上的云影不能照搬默认 0.3 影底：整片云顶会被压到
        // 色带 1/4 档、白面读成灰面（实拍：两整块云台同时发灰）。影底取 0.55、
        // 对比度 1.6——仍能看出云影在跑，但白顶保持白。
        const float CloudScale = 50f;          // 噪声世界尺度（米 / 平铺）
        const float CloudWorldY = 20f;         // 云层平面高度（米）
        const float CloudSpeed = 0.0119f;      // 规格 §8.6：固定光照自定标（≈84 s / 周期）
        const float CloudContrast = 1.6f;
        const float CloudThreshold = 0.25f;
        const float CloudShadowMin = 0.55f;
        const float CloudDivergeAngle = 10f;
        const float CloudPower = 1f;

        static readonly Vector2 CloudDirection = new Vector2(1f, 0f);

        /// <summary>投影方向（指向云层；参照 DayNightCycleManager 的 cloudShadowDirection 默认值）。</summary>
        static readonly Vector3 CloudLightDirection = new Vector3(0.2f, -1f, 0.2f).normalized;

        // ---- ToonLit / 描边趟的扩展着色族（三段环境 / 掠射亮环 / 边缘光；本仓自定常数）----

        /// <summary>掠射亮环起点：1 - N·V 超过它才进最外圈亮环（幅度随光滑度，哑光面无环）。</summary>
        const float RingThreshold = 0.7f;

        /// <summary>掠射亮环幅度。</summary>
        const float RingStrength = 1.0f;

        /// <summary>边缘光方向灯盏数（shader 循环上限取 min(本值, RenderGlobals.RimLightCapacity)）。</summary>
        const int RimLightCount = 3;

        /// <summary>
        /// 三段环境光开关（默认关）。关：朝上 / 水平 / 朝下的面吃同一个关卡档位色（各朝向同色，
        /// 关卡的「暗面亮度」旋钮直接决定全部暗面）；开：档位色按参照库三段的相对配比拆成
        /// 天 / 中 / 地三色——中间色 = 档位色本身；朝上的面 = 档位色 × 天色配比（更亮更冷）；
        /// 朝下的面 = 档位色 × 地色配比（更暗）。档位色恰好等于参照库中间色时，三段与参照库逐值相同。
        /// 配比作用在档位色的 sRGB 分量上（比在线性域乘更温和：暖色档位不会被强行拉成蓝的）。
        /// </summary>
        static readonly bool TriAmbientSplit = false;

        static readonly Vector3 TriSkyRatio = new Vector3(0.55f / 0.45f, 0.65f / 0.46f, 0.85f / 0.55f);
        static readonly Vector3 TriGroundRatio = new Vector3(0.22f / 0.45f, 0.20f / 0.46f, 0.18f / 0.55f);

        /// <summary>
        /// 边缘光灯颜色：三盏**只调亮度、不调色相**（前暖白 / 后中性白 / 顶暖白，下发前转 .linear）。
        /// 彩色灯会把物体染出紫/橙边（红底 + 蓝灯 = 紫线），边缘光只该读作"一道亮边"。
        /// </summary>
        static readonly Color[] RimLightColors =
        {
            new Color(1f, 0.96f, 0.90f, 1f),
            new Color(0.86f, 0.86f, 0.86f, 1f),
            new Color(0.95f, 0.93f, 0.86f, 1f),
        };

        /// <summary>方向数组（相机系混合系数在 PushRingAndRimLights 里按相机现算，长度 = 容量）。</summary>
        static readonly Vector4[] s_RimLightDirs = new Vector4[RenderGlobals.RimLightCapacity];
        static readonly Vector4[] s_RimLightColorVectors = new Vector4[RenderGlobals.RimLightCapacity];

        static Texture2D s_CloudNoise;
        static Texture2D s_BlueNoise;
        static bool s_BlueNoiseLoadTried;
        static bool s_LoadTried;
        static bool s_WarnedMissing;

        /// <summary>纯常量全局是否已下发（云影十项 / 掠射环两项 / 边缘光灯色）。</summary>
        static bool s_ConstantGlobalsPushed;

        /// <summary>上次解析相机所依据的 rig（rig 不变就复用相机引用）。</summary>
        static Pixelart.PixelartCameraRig s_CameraRig;
        static Camera s_Camera;

        /// <summary>每帧下发（由 <see cref="PostLineRendererFeature"/> 在录制命令缓冲时调用）。</summary>
        public static void Push(CommandBuffer cmd)
        {
            PushConstantGlobals();
            PushAmbient(cmd);
            PushTriAmbient(cmd);
            PushRingAndRimLights(cmd);
        }

        /// <summary>
        /// 纯常量全局只在首次下发：云影十项（CloudSeaWeather 需要每帧重推时走
        /// <see cref="PushCloudShadowGlobals"/>）、掠射环两项、边缘光灯色数组。
        /// </summary>
        static void PushConstantGlobals()
        {
            if (s_ConstantGlobalsPushed)
                return;
            s_ConstantGlobalsPushed = true;

            for (int i = 0; i < RimLightCount; i++)
            {
                Color linear = RimLightColors[i].linear;
                s_RimLightColorVectors[i] = new Vector4(linear.r, linear.g, linear.b, 1f);
            }
            Shader.SetGlobalVectorArray(RenderGlobals.RimLightColorsId, s_RimLightColorVectors);
            Shader.SetGlobalFloat(RenderGlobals.RingThresholdId, RingThreshold);
            Shader.SetGlobalFloat(RenderGlobals.RingStrengthId, RingStrength);

            EnsureCloudNoise();
            if (s_CloudNoise != null)
                Shader.SetGlobalTexture(RenderGlobals.CloudNoiseId, s_CloudNoise);

            EnsureBlueNoise();
            if (s_BlueNoise != null)
                Shader.SetGlobalTexture(RenderGlobals.BlueNoiseId, s_BlueNoise);
            Shader.SetGlobalFloat(RenderGlobals.DitherNoiseId, s_BlueNoise != null ? 1f : 0f);

            Shader.SetGlobalFloat(RenderGlobals.CloudScaleId, CloudScale);
            Shader.SetGlobalFloat(RenderGlobals.CloudWorldYId, CloudWorldY);
            Shader.SetGlobalFloat(RenderGlobals.CloudSpeedId, CloudSpeed);
            Shader.SetGlobalFloat(RenderGlobals.CloudContrastId, CloudContrast);
            Shader.SetGlobalFloat(RenderGlobals.CloudThresholdId, CloudThreshold);
            Shader.SetGlobalFloat(RenderGlobals.CloudShadowMinId, CloudShadowMin);
            Shader.SetGlobalFloat(RenderGlobals.CloudDivergeAngleId, CloudDivergeAngle);
            Shader.SetGlobalFloat(RenderGlobals.CloudPowerId, CloudPower);
            Shader.SetGlobalVector(RenderGlobals.CloudDirectionId,
                new Vector4(CloudDirection.x, CloudDirection.y, 0f, 0f));
            Shader.SetGlobalVector(RenderGlobals.CloudLightDirectionId,
                new Vector4(CloudLightDirection.x, CloudLightDirection.y, CloudLightDirection.z, 0f));
        }

        /// <summary>
        /// 环境光：口径与 <see cref="Pixelart.PixelartCameraRig"/> 一致——用
        /// <c>RenderSettings.ambientLight</c>（AmbientDirector 的档位色就写在这里；
        /// 三色梯度是装配期占位、运行时以档位色为准）乘 <c>ambientIntensity</c>。
        /// 显式 .linear：全局颜色的隐式转换口径不明确，本路径不赌它。
        /// </summary>
        static void PushAmbient(CommandBuffer cmd)
        {
            Color ambient = RenderSettings.ambientLight * RenderSettings.ambientIntensity;
            Color linear = ambient.linear;
            cmd.SetGlobalVector(RenderGlobals.GlobalAmbientColorId,
                new Vector4(linear.r, linear.g, linear.b, 1f));
        }

        /// <summary>
        /// 三段环境色 = **关卡环境光档位色**（<c>RenderSettings.ambientLight × ambientIntensity</c>——
        /// AmbientDirector 的「暗面亮度旋钮」，**随地图变**；与 <see cref="PushAmbient"/>、
        /// <see cref="Pixelart.PixelartCameraRig"/> 同一个数值源）。<see cref="TriAmbientSplit"/> 关时
        /// 三段同色（= 档位色）；开时按参照库三段的相对配比拆成天 / 中 / 地三色。
        ///
        /// 【不读场景烘焙的三色】<c>ambientSkyColor</c> 那一组是装配期占位（深暖棕），不是美术定值；
        /// 读它等于把暗面亮度旋钮旁路掉——第 1 关实测：单位暗面从暗红掉到近黑。
        /// 这是 AmbientDirector 与 PixelartCameraRig 早就立下的口径（"环境色 = ambientLight × 强度，
        /// 不读烘焙三色"），三段环境光只是在它之上按朝向拆开，不换数值源。
        /// 显式 .linear：SetGlobal 不做 sRGB 转换，数值本身必须已经是线性语义。
        /// 档位色为 0（没人接管环境光的场景）时三段全 0，shader 回退 <c>_GlobalAmbientColor</c>。
        /// </summary>
        static void PushTriAmbient(CommandBuffer cmd)
        {
            Color ambient = RenderSettings.ambientLight * RenderSettings.ambientIntensity;
            Color sky = ambient;
            Color ground = ambient;
            if (TriAmbientSplit)
            {
                sky = new Color(ambient.r * TriSkyRatio.x, ambient.g * TriSkyRatio.y, ambient.b * TriSkyRatio.z, 1f);
                ground = new Color(ambient.r * TriGroundRatio.x, ambient.g * TriGroundRatio.y,
                    ambient.b * TriGroundRatio.z, 1f);
            }

            Color linearSky = sky.linear;
            Color linearEquator = ambient.linear;
            Color linearGround = ground.linear;
            cmd.SetGlobalVector(RenderGlobals.AmbientSkyId,
                new Vector4(linearSky.r, linearSky.g, linearSky.b, 1f));
            cmd.SetGlobalVector(RenderGlobals.AmbientEquatorId,
                new Vector4(linearEquator.r, linearEquator.g, linearEquator.b, 1f));
            cmd.SetGlobalVector(RenderGlobals.AmbientGroundId,
                new Vector4(linearGround.r, linearGround.g, linearGround.b, 1f));
        }

        /// <summary>
        /// 掠射亮环常数 + 边缘光三盏方向灯（消费端是屏后描边趟：轮廓线内侧、灯从那一侧照来的像素
        /// 出光，按参照 RimLight.hlsl）。方向按相机算（相机跟着可以转，灯要跟着相机）：
        /// 前(金) = right；后(蓝) = -0.824·right + 0.528·forward + 0.203·up；
        /// 顶(白) = 0.94·up + 0.34·forward。颜色经 .linear 下发；没用的槽位留 0。
        /// rig 缺位（相机拿不到）时下发数量 0——shader 循环 0 次，灯族整体关闭。
        /// </summary>
        static void PushRingAndRimLights(CommandBuffer cmd)
        {
            Camera cam = ActiveCamera();
            if (cam == null)
            {
                cmd.SetGlobalFloat(RenderGlobals.RimLightCountId, 0);
                return;
            }

            Vector3 right = cam.transform.right;
            Vector3 forward = cam.transform.forward;
            Vector3 up = Vector3.up;
            Vector3 frontDir = right;
            Vector3 backDir = (-0.824f * right + 0.528f * forward + 0.203f * up).normalized;
            Vector3 topDir = (0.94f * up + 0.34f * forward).normalized;

            for (int i = 0; i < s_RimLightDirs.Length; i++)
                s_RimLightDirs[i] = Vector4.zero;
            s_RimLightDirs[0] = new Vector4(frontDir.x, frontDir.y, frontDir.z, 0f);
            s_RimLightDirs[1] = new Vector4(backDir.x, backDir.y, backDir.z, 0f);
            s_RimLightDirs[2] = new Vector4(topDir.x, topDir.y, topDir.z, 0f);

            cmd.SetGlobalVectorArray(RenderGlobals.RimLightDirsId, s_RimLightDirs);
            cmd.SetGlobalFloat(RenderGlobals.RimLightCountId, RimLightCount);
        }

        /// <summary>当前 rig 的相机；rig 不变就复用上次的 GetComponent 结果。</summary>
        static Camera ActiveCamera()
        {
            Pixelart.PixelartCameraRig rig = RenderGlobals.ActiveRig;
            if (rig == null)
            {
                s_CameraRig = null;
                s_Camera = null;
                return null;
            }

            if (rig != s_CameraRig || s_Camera == null)
            {
                s_CameraRig = rig;
                s_Camera = rig.GetComponent<Camera>();
            }
            return s_Camera;
        }

        /// <summary>
        /// **CPU 侧立即下发同一组云影常量**（不经 CommandBuffer）。<see cref="Push"/> 只在首次
        /// 下发常量，而水面 ocean shader 也读这套全局（参照库同式云影）——
        /// 由 <see cref="SceneArt.CloudSea.CloudSeaWeather"/> 每帧补推，保证水面与
        /// 地面云影同一张噪声图、同一组阈值/尺度。
        /// 数值与 <see cref="PushConstantGlobals"/> 共用上面的常量，不另立一套。
        /// </summary>
        public static void PushCloudShadowGlobals()
        {
            EnsureCloudNoise();
            if (s_CloudNoise != null)
                Shader.SetGlobalTexture(RenderGlobals.CloudNoiseId, s_CloudNoise);

            Shader.SetGlobalFloat(RenderGlobals.CloudScaleId, CloudScale);
            Shader.SetGlobalFloat(RenderGlobals.CloudWorldYId, CloudWorldY);
            Shader.SetGlobalFloat(RenderGlobals.CloudSpeedId, CloudSpeed);
            Shader.SetGlobalFloat(RenderGlobals.CloudContrastId, CloudContrast);
            Shader.SetGlobalFloat(RenderGlobals.CloudThresholdId, CloudThreshold);
            Shader.SetGlobalFloat(RenderGlobals.CloudShadowMinId, CloudShadowMin);
            Shader.SetGlobalFloat(RenderGlobals.CloudDivergeAngleId, CloudDivergeAngle);
            Shader.SetGlobalFloat(RenderGlobals.CloudPowerId, CloudPower);
            Shader.SetGlobalVector(RenderGlobals.CloudDirectionId,
                new Vector4(CloudDirection.x, CloudDirection.y, 0f, 0f));
            Shader.SetGlobalVector(RenderGlobals.CloudLightDirectionId,
                new Vector4(CloudLightDirection.x, CloudLightDirection.y, CloudLightDirection.z, 0f));
        }

        static void EnsureCloudNoise()
        {
            if (s_LoadTried)
                return;
            s_LoadTried = true;
            s_CloudNoise = Resources.Load<Texture2D>(CloudNoiseResourcePath);
            if (s_CloudNoise == null && !s_WarnedMissing)
            {
                s_WarnedMissing = true;
                global::CheckersBrawl.Core.Log.Warn(
                    "[PostLineEnvironment] 缺 Resources/" + CloudNoiseResourcePath
                    + ".png——云影全局不完整，shader 会按 _CloudScale<=0 护栏退化为无影。");
            }
        }

        static void EnsureBlueNoise()
        {
            if (s_BlueNoiseLoadTried)
                return;
            s_BlueNoiseLoadTried = true;
            s_BlueNoise = Resources.Load<Texture2D>(BlueNoiseResourcePath);
            if (s_BlueNoise == null)
            {
                global::CheckersBrawl.Core.Log.Warn(
                    "[PostLineEnvironment] 缺 Resources/" + BlueNoiseResourcePath
                    + ".png——抖动回退 4×4 Bayer。");
            }
        }
    }
}
