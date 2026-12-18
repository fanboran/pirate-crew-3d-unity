using CheckersBrawl.Rendering.Pixelart;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CheckersBrawl.Rendering.PostLine
{
    /// <summary>
    /// **屏后描边线（PostLine）**的四趟后处理链（规格 docs/技术/渲染/调研/PostLine规格.md §2，
    /// 参照 external/ref/unity-isometric-pixel-pipeline 的 PixelRendererFeature——URP17 Render Graph 版
    /// 移植到本仓 **URP14 旧 API**：<c>Execute(ScriptableRenderContext, ref RenderingData)</c> +
    /// <c>CommandBuffer</c> + <c>Blitter.BlitCameraTexture</c> / <c>cmd.SetRenderTarget</c>，
    /// 无任何 Render Graph 类型）。挂在 PostLine 专用渲染器上，只对 Game/SceneView 的
    /// 非 Overlay 相机生效（<see cref="AddRenderPasses"/>）。
    ///
    /// 【四趟形状】（参照库的 Pass0 CopyColor 本链不需要，理由见 <see cref="PostLinePass.Execute"/> 注释）
    /// <list type="number">
    ///   <item>Point 降采：全分辨率色 → 画布（点采样；默认与直接 blit 的逐像素同一枚纹素，
    ///       只让「不描边的嵌入细节」占住它所在的块；可选按物体编号优先级给每个 k×k 块选代表纹素，§2.1）；</item>
    ///   <item>Outline：画布上算屏幕空间描边（剪影 + 棱线；物体感知开关另加接触线，边缘光另有开关）→ RGBA 遮罩，
    ///       深度/法线/编号在「与 Pass1 选中的同一枚代表纹素」上读全分辨率引擎缓冲；</item>
    ///   <item>Composite：<c>lerp(画布色, 遮罩色, 遮罩 alpha)</c>；</item>
    ///   <item>SharpUpscale：fwidth + smoothstep 锐利放大写回相机色目标（§2.4）。</item>
    /// </list>
    ///
    /// 【为什么用 <c>renderPassEvent = AfterRenderingPostProcessing</c>】对齐参照库：像素化的是
    /// URP 后处理（Tonemap/Bloom/Vignette）**之后**的画面（§2.0）。本仓 URP 后处理本就关着
    /// （HDR 关 + Bloom 关），该事件位不影响正确性，只保证排在 FinalBlit 之前不被裁掉。
    ///
    /// 【URP14 无 Render Graph，故无参照库 §2.0 ⚠ 的全局纹理盲区】Outline 与 Composite 两趟
    /// 在同一个 <see cref="PostLinePass.Execute"/> 里顺序录制进同一条命令缓冲，GPU 按序执行，
    /// Composite 读到的必然是 Outline 刚写完的遮罩——参照库靠 <c>AllowPassCulling(false)</c>
    /// 兜的裁剪问题在这里结构性不存在。
    /// </summary>
    public sealed class PostLineRendererFeature : ScriptableRendererFeature
    {
        /// <summary>序列化设置。默认值 = 参照库资产实测（规格 §5.4 的调优值，非代码默认）。</summary>
        [System.Serializable]
        public class Settings
        {
            [Header("低分辨率画布（档位仅无 rig 时生效；有 rig 时档位 = rig.PixelScale，"
                + "画布 = 当前渲染相机的目标尺寸 ÷ 档位）")]
            [Tooltip("一个画布像素占几个屏幕像素。rig 在场时以 rig.PixelScale 为准（同一张画布口径），"
                + "本字段只在 PostLine 渲染器挂在无 rig 的独立相机上时兜底。")]
            [Min(1)] public int canvasPixelScale = PixelartCameraRig.PixelScaleDefault;

            [Header("管线材质（留空 = 运行时按 Resources/PixelartShaders 自建，见 MaterialFor）")]
            public Material outlineMaterial;
            public Material compositeMaterial;
            public Material upscaleMaterial;
            public Material downsampleMaterial;

            [Header("描边——剪影（线色 = 最近邻像素色 × lineDarken）")]
            [Range(0f, 1f)] public float lineDarken = 0.5f;
            [Range(0f, 1f)] public float lineAlpha = 1f;
            [Tooltip("剪影深度跳变阈值（视图空间米）。0.21 = 参照资产实测；阈值域与分辨率无关（§8.1）。")]
            [Range(0f, 1f)] public float zDeltaCutoff = 0.21f;
            [Tooltip("掠射阈值起点。")]
            [Range(0f, 1f)] public float angleZCutoff = 0.3f;
            [Tooltip("掠射面阈值放大倍数。")]
            [Range(0f, 4f)] public float angleZScale = 4f;

            [Header("描边——棱线（线色 = 中心像素色 × (1 + creaseBrighten)）")]
            [Range(0f, 1f)] public float creaseBrighten = 0.5f;
            [Range(0f, 1f)] public float creaseAlpha = 1f;
            [Range(0f, 2f)] public float normalSmoothLow = 0.05f;
            [Range(0f, 2f)] public float normalSmoothHigh = 0.3f;

            [Header("描边——棱线压暗（材质棱线模式 = 1 时，线色 = 中心色 × (1 − creaseDarken)）")]
            [Range(0f, 1f)] public float creaseDarken = 0.5f;

            [Header("降采样——像素块优先级归属（k×k 块由优先级高的物体决定颜色；关闭 = 旧点采样口径，"
                + "只有「不描边的嵌入细节」如鸟的眼睛占住它所在的块）")]
            public bool priorityDownsample = false;

            [Header("描边——物体感知（按物体编号画接触线与轮廓内侧的边缘光，棱线只在同一物体内部找；"
                + "关闭 = 旧口径，只有剪影线与棱线）")]
            public bool objectAware = false;

            [Header("描边——边缘光（画在轮廓线内侧；逐材质 _RimLightColor 的 A = 强度，0 = 关）")]
            public bool rimLight = true;
        }

        public Settings settings = new Settings();

        /// <summary>仅限隔离发行探针观察 PostLine 主线程记录和入队；正常游戏无订阅者。</summary>
        public static event System.Action<Camera, bool> ProbePostLineSubmission;

        PostLinePass m_Pass;

        /// <summary>本 feature 自建的材质（Dispose 时销毁；外部赋值的资产材质不动）。</summary>
        readonly System.Collections.Generic.List<Material> m_OwnedMaterials
            = new System.Collections.Generic.List<Material>();

        /// <summary>
        /// 取材质：外部赋值优先（装配器以后可以造 .mat 挂进来）；否则按名从
        /// <see cref="PixelartShaders"/>（Resources 持有）自建隐藏材质——失败返回 null
        /// （PixelartShaders 已响亮报错），链路逐趟降级（见 Pass.Execute）。
        /// </summary>
        Material MaterialFor(Material assigned, string shaderName)
        {
            if (assigned != null)
                return assigned;

            Shader shader = PixelartShaders.Load(shaderName);
            if (shader == null)
                return null;

            Material material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            m_OwnedMaterials.Add(material);
            return material;
        }

        public override void Create()
        {
            if (settings == null)
                settings = new Settings();

            m_Pass = new PostLinePass(
                settings,
                MaterialFor(settings.downsampleMaterial, RenderGlobals.DownsampleShaderName),
                MaterialFor(settings.outlineMaterial, RenderGlobals.OutlineShaderName),
                MaterialFor(settings.compositeMaterial, RenderGlobals.CompositeShaderName),
                MaterialFor(settings.upscaleMaterial, RenderGlobals.SharpUpscaleShaderName));
        }

        /// <summary>
        /// 入队门控（规格 §2.0）：只对 <c>Game</c> / <c>SceneView</c> 相机；Overlay 相机画在主相机
        /// 之后、写同一目标，不能像素化（否则会把已上屏的画面再降采一次）。
        /// </summary>
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            CameraType cameraType = renderingData.cameraData.cameraType;
            if (cameraType != CameraType.Game && cameraType != CameraType.SceneView)
                return;

            if (renderingData.cameraData.renderType == CameraRenderType.Overlay)
                return;

            OutlineIdRegistry.Tick();
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposing)
                return;

            m_Pass?.CleanupRenderTargets();

            // 只销毁自建的隐藏材质；场景/装配器赋值的资产材质不归本 feature 管。
            foreach (Material material in m_OwnedMaterials)
                CoreUtils.Destroy(material);
            m_OwnedMaterials.Clear();

            m_Pass = null;
        }

        // ==================== 四趟 pass ====================

        sealed class PostLinePass : ScriptableRenderPass
        {
            readonly Settings m_Settings;
            readonly Material m_Downsample;
            readonly Material m_Outline;
            readonly Material m_Composite;
            Material m_StyledComposite;
            bool m_TriedStyledComposite;
            readonly Material m_Upscale;

            // 顶视小地图每半秒与战斗镜头交替，二者目标尺寸不同。分别保留三张低分辨率画布，
            // 不在尺寸 A → B → A 时反复归还/取回 URP 池。非主相机共用一组，最多保留两组。
            readonly CanvasTargets m_StageCanvas = new CanvasTargets();
            readonly CanvasTargets m_AuxiliaryCanvas = new CanvasTargets();
            static readonly ProfilerMarker CanvasConfig = new ProfilerMarker("CheckersBrawl.PostLine.CanvasConfig");

            sealed class CanvasTargets
            {
                internal RTHandle Color, Composite, Outline;

                internal void Release()
                {
                    Color?.Release();
                    Composite?.Release();
                    Outline?.Release();
                    Color = Composite = Outline = null;
                }
            }

            // （全分辨率终点直接写相机色目标；Auto 中间纹理下行为相同。）

            /// <summary>"色目标是后台缓冲"只响一次（逐帧都会命中，不刷屏）。</summary>
            bool m_WarnedBackbuffer;

            /// <summary>上次写进遮罩材质的描边参数（值没变不重复 SetFloat）。</summary>
            readonly float[] m_OutlineValues = new float[10];
            bool m_OutlineValuesPushed;

            public PostLinePass(Settings settings, Material downsample, Material outline, Material composite, Material upscale)
            {
                m_Settings = settings;
                m_Downsample = downsample;
                m_Outline = outline;
                m_Composite = composite;
                m_Upscale = upscale;

                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                profilingSampler = new ProfilingSampler("PostLine PixelChain");

                // 【URP14 没有 requiresIntermediateTexture】那是 URP17 的属性（参照 PRF:89）。
                // URP14 的中间颜色纹理由"渲染器 IntermediateTextureMode = Always 且至少挂一个 feature"
                // 保证（UniversalRenderer.cs:593）——本仓全部渲染器资产均为 Always；
                // Execute 入口另有"相机色目标是后台缓冲"的兜底检查，不靠这一条单点。
                //
                // 【只声明 Depth | Normal，不声明 Color】参照声明 Color|Depth|Normal（PRF:92），
                // 但 URP14 里 Color 输入的语义是"要 _CameraOpaqueTexture"：它会额外入队一次
                // 不透明拷贝（UniversalRenderer.cs:844）。本链读的是**后处理之后**的相机色目标，
                // 从不读不透明纹理——声明它只是白付一次全分辨率拷贝。
                // Depth | Normal 触发 DepthNormals 预渲染，保障 _CameraDepthTexture /
                // _CameraNormalsTexture 两张全分辨率引擎缓冲（Outline 的输入，§2.0/§2.2）。
                ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            }

            /// <summary>画布上三张 RT：尺寸随画布变化自动重建，格式/过滤模式按规格 §2.0 表。</summary>
            static void EnsureCanvasTargets(CanvasTargets targets, in RenderTextureDescriptor cameraDescriptor,
                int canvasWidth, int canvasHeight)
            {
                using var config = CanvasConfig.Auto();
                RenderTextureDescriptor canvasDescriptor = cameraDescriptor;
                canvasDescriptor.width = canvasWidth;
                canvasDescriptor.height = canvasHeight;
                canvasDescriptor.msaaSamples = 1;               // 参照同款：链上 RT 一律无 MSAA
                canvasDescriptor.depthBufferBits = (int)DepthBits.None;
                canvasDescriptor.useMipMap = false;

                // 画布色 / 合成色：格式继承相机目标（本仓 HDR 关 → LDR 8bit）；Bilinear 是给
                // SharpUpscale 的 SAMPLE_TEXTURE2D_LOD 用的（参照 §2.0 同注释）。
                RenderingUtils.ReAllocateIfNeeded(ref targets.Color, canvasDescriptor,
                    FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_PostLineLowResColor");
                RenderingUtils.ReAllocateIfNeeded(ref targets.Composite, canvasDescriptor,
                    FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_PostLineLowResComposite");

                // 遮罩：R8G8B8A8_UNorm + Point 是硬要求——Point 防合成时串色，RGBA 的 A 通道载线强度
                // （参照源码注释口径，规格 §2.0 表）。
                RenderTextureDescriptor outlineDescriptor = canvasDescriptor;
                outlineDescriptor.graphicsFormat = GraphicsFormat.R8G8B8A8_UNorm;
                RenderingUtils.ReAllocateIfNeeded(ref targets.Outline, outlineDescriptor,
                    FilterMode.Point, TextureWrapMode.Clamp, name: "_PostLineLowResOutline");

            }

            /// <summary>
            /// 每帧全局下发（光族 / 尺寸族）+ 描边参数族推给遮罩材质；出参为画布尺寸。
            ///
            /// 【推送归属】rig 在场且**当前相机就是 rig 的屏幕相机**时，光族与尺寸族由 rig 在
            /// <c>Update</c> 里单推（<c>PushLightGlobals</c>），本趟不各推导一份、也不重复写；
            /// rig 缺位（SceneView / 无 rig 镜头 / rig 未就绪）时本趟兜底。
            ///
            /// 【SceneView 尺寸】兜底一律按**当前渲染相机**的 target descriptor ÷ 档位算画布/取样，
            /// 不用 rig 缓存的游戏视口尺寸——两者视口不同，套游戏视口会让取样点整体偏。
            /// 兜底写出的尺寸族在链尾由 <see cref="RestoreRigSizeGlobals"/> 写回 rig 的单推值，
            /// 防止排在后面的游戏相机读到 SceneView 尺寸。
            /// </summary>
            void PushFrameGlobals(CommandBuffer cmd, ref RenderingData renderingData,
                out int canvasWidth, out int canvasHeight, out PixelartCameraRig rigToRestore, out bool rigOwnsCamera)
            {
                Camera camera = renderingData.cameraData.camera;
                PixelartCameraRig rig = RenderGlobals.ActiveRig;
                RenderTextureDescriptor sourceDescriptor = renderingData.cameraData.cameraTargetDescriptor;

                // rig 只对它自己的相机单推；其余相机一律走本链兜底。
                rigOwnsCamera = rig != null && rig.IsReady && rig.RenderWidth > 1
                    && rig.ScreenCamera == camera;
                rigToRestore = null;

                int samplingScale;
                if (rigOwnsCamera)
                {
                    // 游戏相机：画布与档位读 rig 的单推值（与 Update 下发的是同一对数字）。
                    canvasWidth = rig.RenderWidth;
                    canvasHeight = rig.RenderHeight;
                    samplingScale = Mathf.Max(1, rig.PixelScale);
                }
                else
                {
                    // 档位跟随 rig（全场景同一档）；完全没有 rig 才用本 feature 的设置兜底。
                    samplingScale = Mathf.Max(1, rig != null ? rig.PixelScale : m_Settings.canvasPixelScale);

                    // 画布 = **当前渲染相机**的目标尺寸 ÷ 档位（算式单源在 PixelScaleContract）。
                    CanvasMetrics canvas = PixelScaleContract.TargetCanvas(
                        sourceDescriptor.width, sourceDescriptor.height, samplingScale);
                    canvasWidth = canvas.Width;
                    canvasHeight = canvas.Height;

                    // 链尾要把 rig 的单推值写回全局（全局跨相机共享，见方法注释）。
                    if (rig != null && rig.IsReady)
                        rigToRestore = rig;
                }

                // 全分辨率源尺寸：源色/深度/法线/编号四张纹理同一张尺寸（URP14 的 DepthNormal
                // 预通道与相机色目标共用同一描述符），降采样与描边按纹素中心读它们时换 uv 用。
                // 这是本链私有量，不属于 rig/feature 两侧重复推导的那组，任何相机都按自己的目标写。
                cmd.SetGlobalFloat(RenderGlobals.SourceWidthId, sourceDescriptor.width);
                cmd.SetGlobalFloat(RenderGlobals.SourceHeightId, sourceDescriptor.height);

                // 像素块优先级归属开关：一份全局喂两趟（PostLineOutlineCommon.hlsl 的判据），
                // 降采样写出画布色的那枚纹素与描边读邻域的纹素永远一致。
                cmd.SetGlobalFloat(RenderGlobals.PriorityDownsampleId, m_Settings.priorityDownsample ? 1f : 0f);
                cmd.SetGlobalFloat(RenderGlobals.ObjectAwareId, m_Settings.objectAware ? 1f : 0f);
                cmd.SetGlobalFloat(RenderGlobals.RimLightSwitchId, m_Settings.rimLight ? 1f : 0f);

                if (!rigOwnsCamera)
                {
                    // 每艺术像素的世界尺寸是契约常量（1/36 米），不由相机正交高反推——
                    // 无 rig 的兜底相机（SceneView 等）也读同一个常量，下游吸附件的尺度不跳。
                    float unitSize = PixelScaleContract.ArtPixelMeters;

                    // 滚轮缩放只属于游戏相机：兜底相机按基准画面（z = 1）渲染，
                    // 链尾由 RestoreRigSizeGlobals 把游戏相机的 z 写回。
                    cmd.SetGlobalFloat(RenderGlobals.PixelartZoomId, PixelScaleContract.CropZoomMin);

                    // 主光：rig 已就绪时它 Update 里已推过同一组全局（SceneView 也吃那一份），不重复；
                    // 无 rig（或 rig 未就绪）才按同一推导兜底——推导本体只在 PixelartCameraRig.MainLightFor。
                    if (rig == null || !rig.IsReady)
                    {
                        PixelartCameraRig.MainLightFor(
                            rig != null ? rig.sun : null,
                            rig != null ? rig.lightIntensity : 1f,
                            out Vector3 lightDir, out Color lightColor);
                        Color linearColor = lightColor.linear;
                        cmd.SetGlobalVector(RenderGlobals.LightDirId,
                            new Vector4(lightDir.x, lightDir.y, lightDir.z, 0f));
                        cmd.SetGlobalVector(RenderGlobals.LightColorId,
                            new Vector4(linearColor.r, linearColor.g, linearColor.b, linearColor.a));
                    }

                    cmd.SetGlobalFloat(RenderGlobals.UnitSizeId, unitSize);
                    cmd.SetGlobalFloat(RenderGlobals.CanvasWidthId, canvasWidth);
                    cmd.SetGlobalFloat(RenderGlobals.CanvasHeightId, canvasHeight);
                    cmd.SetGlobalFloat(RenderGlobals.SamplingScaleId, samplingScale);
                }

                // 环境光 + 云影：ToonLit 的默认分支直接读这两族全局，缺省时环境 = 0（未受光面全黑）、
                // 云影 = 1（无影）。rig 不推这一族，任何相机路径都由本链每帧兜底
                // （见 PostLineEnvironment 头注）。
                PostLineEnvironment.Push(cmd);

                // 描边参数族：Settings 是普通序列化字段、没有变更通知，值变化时才写。
                // 上采样的亚纹素补偿（RenderGlobals.SnapOffsetUvId）不在本链下发——本仓用硬吸附
                // （BattleCameraDriver 的相机取整 + PixelartSnapVisual 的单位视觉取整），不需要补偿；
                // 全局保持 0，将来切"格内平滑滚动"时由相机侧下发。
                PushOutlineSettings();
            }

            /// <summary>描边参数只在 Settings 的值变化时写进遮罩材质（序列化字段没有变更通知）。</summary>
            void PushOutlineSettings()
            {
                if (m_Outline == null)
                    return;

                int slot = 0;
                PushOutlineSetting(slot++, RenderGlobals.LineDarkenId, m_Settings.lineDarken);
                PushOutlineSetting(slot++, RenderGlobals.LineAlphaId, m_Settings.lineAlpha);
                PushOutlineSetting(slot++, RenderGlobals.ZDeltaCutoffId, m_Settings.zDeltaCutoff);
                PushOutlineSetting(slot++, RenderGlobals.AngleZCutoffId, m_Settings.angleZCutoff);
                PushOutlineSetting(slot++, RenderGlobals.AngleZScaleId, m_Settings.angleZScale);
                PushOutlineSetting(slot++, RenderGlobals.CreaseBrightenId, m_Settings.creaseBrighten);
                PushOutlineSetting(slot++, RenderGlobals.CreaseAlphaId, m_Settings.creaseAlpha);
                PushOutlineSetting(slot++, RenderGlobals.NormalSmoothLowId, m_Settings.normalSmoothLow);
                PushOutlineSetting(slot++, RenderGlobals.NormalSmoothHighId, m_Settings.normalSmoothHigh);
                // 棱线压暗（模式 1 专用）。
                PushOutlineSetting(slot, RenderGlobals.CreaseDarkenId, m_Settings.creaseDarken);

                m_OutlineValuesPushed = true;
            }

            void PushOutlineSetting(int slot, int id, float value)
            {
                if (m_OutlineValuesPushed && m_OutlineValues[slot] == value)
                    return;

                m_OutlineValues[slot] = value;
                m_Outline.SetFloat(id, value);
            }

            /// <summary>
            /// 把 rig 每帧单推的尺寸族写回 shader 全局（兜底相机渲染完后调用）。
            /// 全局跨相机共享：SceneView 的兜底值若留到游戏相机的渲染趟，游戏相机会读到错画布
            /// （本链采样、ToonLit 的抖动索引都读这几个量）。写回的是 rig 的既有单推值，不是新推导。
            /// </summary>
            static void RestoreRigSizeGlobals(CommandBuffer cmd, PixelartCameraRig rig)
            {
                cmd.SetGlobalFloat(RenderGlobals.RTWidthId, rig.RenderWidth);
                cmd.SetGlobalFloat(RenderGlobals.RTHeightId, rig.RenderHeight);
                cmd.SetGlobalFloat(RenderGlobals.UnitSizeId, rig.UnitSize);
                cmd.SetGlobalFloat(RenderGlobals.SamplingScaleId, Mathf.Max(1, rig.PixelScale));
                cmd.SetGlobalFloat(RenderGlobals.PixelartZoomId, PixelartZoom.Current);
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                // 相机色目标（URP14 的 RTHandle 口；旧名 cameraColorTarget 已弃用）。
                RTHandle cameraColor = renderingData.cameraData.renderer.cameraColorTargetHandle;
                if (cameraColor == null)
                    return;

                // 兜底：相机色目标若是后台缓冲（渲染器被改成 IntermediateTextureMode = Auto 且没有
                // 别的条件触发中间纹理），它不能当纹理采样——跳过整条链并响一次，宁可不像素化也不画错图。
                if (cameraColor.nameID == (RenderTargetIdentifier)BuiltinRenderTextureType.CameraTarget)
                {
                    if (!m_WarnedBackbuffer)
                    {
                        m_WarnedBackbuffer = true;
                        global::CheckersBrawl.Core.Log.Warn("[PostLineRendererFeature] 相机 "
                            + renderingData.cameraData.camera.name + " 的色目标是后台缓冲（无中间纹理），"
                            + "本链跳过——请把 PostLine 渲染器的 Intermediate Texture 设为 Always。");
                    }
                    return;
                }

                var observer = ProbePostLineSubmission;
                if (observer != null) observer(renderingData.cameraData.camera, false);
                CommandBuffer cmd = CommandBufferPool.Get();
                using (new ProfilingScope(cmd, profilingSampler))
                {
                    PushFrameGlobals(cmd, ref renderingData,
                        out int canvasWidth, out int canvasHeight, out PixelartCameraRig rigToRestore, out bool rigOwnsCamera);
                    CanvasTargets targets = rigOwnsCamera ? m_StageCanvas : m_AuxiliaryCanvas;
                    EnsureCanvasTargets(targets, renderingData.cameraData.cameraTargetDescriptor, canvasWidth, canvasHeight);

                    // ---- Pass0 CopyColor：**可省**（参照库的 _ColorCopy 快照没有移植）。
                    // 参照在 Render Graph 下先把相机色目标拷一份再消费；URP14 无 Render Graph，
                    // 而本仓渲染器 m_IntermediateTextureMode = Always ⇒ 相机色目标恒是中间纹理
                    // （不会直接写后台缓冲），本命令缓冲内 Pass1/Pass2 先读它、Pass4 最后写它，
                    // GPU 顺序执行无读写冲突——省掉一次全分辨率拷贝。

                    // ---- Pass1 降采（规格 §2.1）。源的选择分两条：
                    //   · 相机有 targetTexture（出图/离屏）：final blit 之后 RT 里就是最终场景，
                    //     直接读 RT。URP14 在本仓的 Always 中间纹理下，feature 里的
                    //     cameraColorTargetHandle 与 final blit 读的附件不是同一张（实拍：
                    //     读回全黑/天空），这是唯一可靠的源。
                    //   · 后台缓冲（游戏内）：不能读 backbuffer，仍走 cameraColor handle。
                    // 走 PostLineDownsample：点采样（sampler_PointClamp）在「代表纹素」中心取色，
                    // 判据与 Pass2 共用（PostLineOutlineCommon.hlsl），两趟选中的是同一枚纹素——
                    // priorityDownsample 关：画布像素中心落在 floor((像素+0.5)×k) 号纹素，与直接
                    // blit 点采样逐像素同一枚；
                    // 开：k×k 块内按 _OutlineProps 优先级选一枚（贴地/贴墙的接触处，块归属谁说了算）。
                    // 降采样材质缺失 → 退回旧直 blit（nearest 趟；即"关"的口径）。
                    if (m_Downsample != null)
                        Blitter.BlitCameraTexture(cmd, cameraColor, targets.Color, m_Downsample, 0);
                    else
                        Blitter.BlitCameraTexture(cmd, cameraColor, targets.Color, 0f, false);

                    // ---- Pass2 Outline（规格 §2.2）：画布上算剪影 + 棱线 → RGBA 遮罩。
                    if (m_Outline != null)
                    {
                        Blitter.BlitCameraTexture(cmd, targets.Color, targets.Outline, m_Outline, 0);
                    }
                    else
                    {
                        // 降级（参照 §2.0）：遮罩材质缺失 → 无线直通，合成仍可拿纯像素化画面。
                        Blitter.BlitCameraTexture(cmd, targets.Color, targets.Outline, 0f, false);
                    }
                    // Pass3 的采样源：全局注入（URP14 等价于参照 SetGlobalTextureAfterPass；
                    // 两趟同缓冲顺序录制，读必然晚于写）。
                    cmd.SetGlobalTexture(RenderGlobals.OutlineTextureId, targets.Outline);

                    // ---- Pass3 Composite（规格 §2.3）。必须在 Pass2 之后同一 Execute 内录制
                    // （§2.0 ⚠ 的 URP14 等价约束——结构性满足）。
                    Material composite = CompositeMaterial();
                    if (composite != null)
                    {
                        Blitter.BlitCameraTexture(cmd, targets.Color, targets.Composite, composite, 0);
                    }
                    else
                    {
                        Blitter.BlitCameraTexture(cmd, targets.Color, targets.Composite, 0f, false);
                    }

                    // ---- Pass4 SharpUpscale（规格 §2.4）：画布合成结果锐利放大写回相机色目标。
                    // 材质缺失时退化为普通 blit（参照同款降级）。
                    if (m_Upscale != null)
                    {
                        Blitter.BlitCameraTexture(cmd, targets.Composite, cameraColor, m_Upscale, 0);
                    }
                    else
                    {
                        Blitter.BlitCameraTexture(cmd, targets.Composite, cameraColor, 0f, false);
                    }

                    // ---- 兜底尺寸族归还：本趟若是 rig 名外的相机（SceneView / 第二镜头），
                    // 链尾把 rig 的单推值写回全局，排在后面的游戏相机不会读到本相机的画布尺寸。
                    if (rigToRestore != null)
                        RestoreRigSizeGlobals(cmd, rigToRestore);
                }

                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
                if (observer != null) observer(renderingData.cameraData.camera, true);
            }

            Material CompositeMaterial()
            {
                if (!OutlineIdRegistry.HasStyles)
                    return m_Composite;
                if (!m_TriedStyledComposite)
                {
                    m_TriedStyledComposite = true;
                    var shader = PixelartShaders.Load("Hidden/CheckersBrawl/PostLineStyledComposite");
                    if (shader != null && shader.isSupported)
                        m_StyledComposite = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
                if (m_StyledComposite == null)
                    return m_Composite;
                m_StyledComposite.SetFloat(RenderGlobals.ZDeltaCutoffId, m_Settings.zDeltaCutoff);
                m_StyledComposite.SetFloat(RenderGlobals.AngleZCutoffId, m_Settings.angleZCutoff);
                m_StyledComposite.SetFloat(RenderGlobals.AngleZScaleId, m_Settings.angleZScale);
                return m_StyledComposite;
            }

            /// <summary>画布 RT 释放（feature Dispose 调；RTHandle 自管生命周期）。</summary>
            public void CleanupRenderTargets()
            {
                if (m_StyledComposite != null) { CoreUtils.Destroy(m_StyledComposite); m_StyledComposite = null; }
                m_StageCanvas.Release();
                m_AuxiliaryCanvas.Release();
            }
        }
    }

    // Wrapper sits outside the renderer feature type so gameplay does not acquire a URP assembly dependency.
    public static class PostLineProbeCamera
    {
        /// <summary>给隔离发行探针复用的一次 URP 相机请求，不运行相机栈。</summary>
        public static System.Action CreateSingleCameraProbeRequest(Camera camera, RenderTexture target)
        {
            if (!Application.isBatchMode || camera == null || target == null) return null;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            return RenderPipeline.SupportsRenderRequest(camera, request)
                ? () => RenderPipeline.SubmitRenderRequest(camera, request)
                : null;
        }
    }

}
