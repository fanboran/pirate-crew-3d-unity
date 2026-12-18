using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace CheckersBrawl.Rendering.PostLine
{
    /// <summary>
    /// **描边物体编号登记**：给场景里参与 PostLine 描边的物体发编号，经法线纹理的 alpha 通道
    /// 带进屏后两趟，并维护两张编号表：<c>_OutlineProps</c>（逐编号的像素块归属优先级 / 棱线模式 /
    /// 不描边标记）与 <c>_OutlineRim</c>（逐编号的材质边缘光色与强度）。读取端是
    /// PostLineOutlineCommon.hlsl（两趟共用判据）。
    ///
    /// 【编号语义】127 = 背景（没有物体写到该像素——法线纹理清屏后 alpha = 0，解出来就是它）；
    /// 126 留着不用；其余 0..125、128..254 = 物体（最多 254 个同时在用）。编号跟着**物体**走：
    /// 已登记的沿用旧号，消失的还回空闲栈，可稳定回收复用。
    ///
    /// 【什么算一个物体】默认一个渲染器一个物体；节点上挂了 <see cref="OutlineGroup"/> 的，
    /// 它下面整棵子树共用一个编号（鸟 = 身体 / 头 / 喙 / 双翅是一个物体，部件之间不出接触线）；
    /// 子树里挂了 <see cref="OutlineSeparate"/> 的节点及其后代另成一体。不描边的物体（材质
    /// <c>_NoOutline</c> 开）照常领号，只是在编号表里记一个「不描边」标记——它要有自己的优先级
    /// （鸟的眼睛靠高优先级在像素块里赢过头），所以不能大家挤一个号。
    ///
    /// 【怎么塞进 8 位】alpha 通道是 8 位**有符号**归一化（码点 −127..127，共 255 个），全用上：
    /// 下发给 shader 的 <c>_OutlineId</c> 是码点 = 编号 − 127，shader 只做 <c>/ 127</c>。
    /// 只用非负一半时第一关的渲染器就超了（125 个号不够发），这是扩容的由来。
    /// 编号用满时后来的物体领不到号（画成一个"背景"，无棱线无接触线），日志里大声报。
    ///
    /// 【下发方式】编号经 <see cref="MaterialPropertyBlock"/> 逐渲染器下发——先 Get 再 Set，
    /// 不冲掉场景侧已放进 block 的其他属性；编号没变的不重发。代价：带 property block 的
    /// 渲染器不进 SRP batcher——编号本来就是逐渲染器数据，接受这一开销。
    /// <c>_OutlineProps</c> / <c>_OutlineRim</c> 是全局向量数组，每次扫描后
    /// <see cref="Shader.SetGlobalVectorArray"/>。
    ///
    /// 【节流】由 <see cref="PostLineRendererFeature"/> 每帧调一次 <see cref="Tick"/>；内部按
    /// <see cref="Time.frameCount"/> 每 15 帧扫一次（同帧多相机重复调用直接跳过）。不打每帧日志。
    /// </summary>
    public static class OutlineIdRegistry
    {
        public static readonly int IdProp = RenderGlobals.OutlineIdId;
        public static readonly int PropsId = RenderGlobals.OutlinePropsId;
        public static readonly int RimId = RenderGlobals.OutlineRimId;

        // 材质显式声明本通道才发状态。普通材质不写表、不启 shader 变体。
        static readonly int StyleSpec = Shader.PropertyToID("_OutlineStyle");
        static readonly int StylePrimary = Shader.PropertyToID("_OutlineStyleA");
        static readonly int StyleSecondary = Shader.PropertyToID("_OutlineStyleB");
        static readonly int StyleOverlay = Shader.PropertyToID("_OutlineOverlay");
        static readonly int StyleHatchColor = Shader.PropertyToID("_OutlineHatchColor");
        static readonly int StyleLut = Shader.PropertyToID("_PostLineStyles");
        const int StyleWidth = 256; // index = existing object ID, 255 never allocated
        const int StyleRows = 6;
        static Bounds[] s_StyleBounds;
        public static bool HasStyles { get; private set; }

        /// <summary>「背景」的固定编号（清屏后解出来的值；不占空闲栈）。</summary>
        public const int BackgroundId = 127;

        /// <summary>编号表长度（下标 0..254；126 留着不用）。</summary>
        public const int Capacity = 255;

        /// <summary>扫描节流间隔（帧；第一次调用立即扫描，之后每隔这么多帧扫一次）。</summary>
        const int ScanInterval = 15;

        /// <summary>
        /// 参与编号的 shader 名（都带写编号的 DepthNormals 通道）：物体 shader + 云海海床 + 晶体。
        /// 云海水下生物**不在名单里**——它的 shader 刻意不带 DepthNormals 通道（海草这类薄片
        /// 进了描边趟，摆动时两侧的深线会把草吃掉），编号无处可写，登记只会白付一份属性块。
        /// 晶体（PixelCrystal）/ 金属（PixelMetal）在名单里：它们写深度/法线，编号占住表面，
        /// 身后的金币就不会被描边趟选中。画不画线由材质 `_NoOutline` 定，与登记无关。
        /// 名字契约的单一字面量在 <see cref="RenderGlobals"/> 与对应 shader 的 Shader "…" 行，
        /// 改名两边同步。
        /// </summary>
        static readonly string[] ParticipatingShaders =
        {
            RenderGlobals.ToonLitShaderName,
            RenderGlobals.CrystalShaderName,
            RenderGlobals.MetalShaderName,
            RenderGlobals.ExplosionShaderName,
            Pixelart.CloudSeaPath.SeabedShaderName,
            Pixelart.CloudSeaPath.UnderwaterOutlinedShaderName,
        };

        /// <summary>实验场动态登记的额外不透明参与着色器（如 MotifLab 专用 shader）。</summary>
        static readonly HashSet<string> s_ExtraParticipatingShaders = new HashSet<string>();

        /// <summary>登记额外参与描边编号的 shader 名（供实验场使用，不修改生产表）。</summary>
        public static void RegisterExtraShader(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName))
                return;
            if (s_ExtraParticipatingShaders.Add(shaderName))
                s_Participation.Clear();
        }

        /// <summary>使节流缓存失效，下一帧立即全量重扫发号（切换实验场景内容后使用）。</summary>
        public static void Invalidate()
        {
            s_LastScanFrame = -1;
            s_Sent.Clear();
        }

        // 逐材质参数名在 RenderGlobals.MaterialProps（写端 = PostLineToonLit 的 Properties 块；
        // 云海海床没有这些属性，HasProperty 落空走默认值：优先级 128、棱线模式 2、照常描边；
        // 边缘光色没有 = 不出边缘光）。

        /// <summary>归组键（渲染器或其 OutlineGroup 的 InstanceID）→ 编号（某次扫描缺席即回收）。</summary>
        static readonly Dictionary<int, int> s_Ids = new Dictionary<int, int>();

        /// <summary>渲染器 InstanceID → 上次下发的编号（编号没变不重复 SetPropertyBlock）。</summary>
        static readonly Dictionary<int, int> s_Sent = new Dictionary<int, int>();

        /// <summary>空闲编号栈（首次扫描前压入全部可用编号；出栈顺序 = 0..125、128..254，发号稳定）。</summary>
        static readonly Stack<int> s_Free = new Stack<int>();

        /// <summary>单次扫描内见过的归组键（缺席者回收编号）。</summary>
        static readonly HashSet<int> s_Seen = new HashSet<int>();

        /// <summary>回收暂存（遍历 s_Ids 时不能边遍历边删）。</summary>
        static readonly List<int> s_Recycle = new List<int>();

        /// <summary>编号表 x = 像素块归属优先级、y = 棱线模式（0 关 / 1 压暗 / 2 提亮）、
        /// z = 不描边标记、w = 水下生物柔和轮廓标记（1 = HSV 色相偏移 + 背景亮度夹逼，仅外轮廓）。</summary>
        static readonly Vector4[] s_Props = new Vector4[Capacity];

        /// <summary>边缘光色表（同上；材质色按线性存——屏后加法混色在线性域）。</summary>
        static readonly Vector4[] s_Rim = new Vector4[Capacity];

        // 按需分配。普通关卡从启动至结束都未进入实验场时不占这套缓冲。
        static Texture2D s_StyleTexture;
        static Color[] s_StylePixels;

        /// <summary>复用的属性块（先 GetPropertyBlock 再 SetFloat，保留别人的属性）。</summary>
        static readonly MaterialPropertyBlock s_Block = new MaterialPropertyBlock();

        /// <summary>扫描复用的材质列表（Renderer.GetSharedMaterials 的 List 重载不新建数组）。</summary>
        static readonly List<Material> s_Materials = new List<Material>(4);

        /// <summary>shader → 是否在参与名单里（同 shader 只比一次名字）。</summary>
        static readonly Dictionary<Shader, bool> s_Participation = new Dictionary<Shader, bool>();

        /// <summary>空闲栈是否已初始化（全部可用编号压栈一次）。</summary>
        static bool s_StackReady;

        /// <summary>上次扫描的帧号（-1 = 还没扫过；第一次 Tick 立即扫描）。</summary>
        static int s_LastScanFrame = -1;

        /// <summary>首次扫描日志只打一次。</summary>
        static bool s_Logged;

        /// <summary>编号用满的告警只打一次（用满后的每次扫描都会再超，不刷屏）。</summary>
        static bool s_WarnedOverflow;

        /// <summary>每帧入口（渲染特性调用）：按帧号节流，到点扫描并下发编号表。</summary>
        public static void Tick()
        {
            int frame = Time.frameCount;
            if (frame == s_LastScanFrame)
                return;                                     // 同帧重复调用（多相机）只扫一次
            if (s_LastScanFrame >= 0 && frame - s_LastScanFrame < ScanInterval)
                return;

            s_LastScanFrame = frame;
            Scan();
        }

        static readonly ProfilerMarker MeasureCost = new ProfilerMarker("CheckersBrawl.PostLine.RegistryScan");

        static void Scan()
        {
            using var cost = MeasureCost.Auto();
            if (!s_StackReady)
            {
                s_StackReady = true;
                // 倒序压栈 → 出栈得到 0, 1, 2… 125, 128… 254（背景 127、留空的 126 不进栈）。
                for (int id = Capacity - 1; id >= 0; id--)
                {
                    if (id != BackgroundId && id != 126)
                        s_Free.Push(id);
                }
            }

            s_Seen.Clear();
            for (int i = 0; i < Capacity; i++)
            {
                s_Props[i] = Vector4.zero;
                s_Rim[i] = Vector4.zero;
            }

            HasStyles = false;
            if (s_StylePixels != null)
                System.Array.Clear(s_StylePixels, 0, s_StylePixels.Length);
            int overflow = 0;
            string overflowSample = "";

            Renderer[] renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;

                renderer.GetSharedMaterials(s_Materials);

                // 主材质 = sharedMaterials 里第一个参与名单上的（一个渲染器只占一个编号；归组的
                // 物体以组里**第一个被扫到**的部件为准）。
                Material primary = null;
                for (int i = 0; i < s_Materials.Count; i++)
                {
                    Material material = s_Materials[i];
                    if (material != null && material.shader != null && Participates(material.shader))
                    {
                        primary = material;
                        break;
                    }
                }
                if (primary == null)
                    continue;

                int key = GroupKey(renderer);
                s_Seen.Add(key);

                // 发号：已登记的（同组部件沿用组的号）用旧号，新面孔从空闲栈取
                //（栈空 = 编号用满，跳过它并记账，下次扫描再试）。
                int id;
                if (!s_Ids.TryGetValue(key, out id))
                {
                    if (s_Free.Count > 0)
                    {
                        id = s_Free.Pop();
                        s_Ids.Add(key, id);
                    }
                    else
                    {
                        overflow++;                        // 编号用满
                        if (overflowSample.Length < 200)
                            overflowSample += (overflowSample.Length == 0 ? "" : "、") + renderer.name;
                        continue;
                    }
                }

                bool noOutline = primary.HasProperty(RenderGlobals.MaterialProps.NoOutline)
                    && primary.GetFloat(RenderGlobals.MaterialProps.NoOutline) > 0.5f;

                string shaderName = primary.shader != null ? primary.shader.name : string.Empty;
                bool isUnderwaterOutlined = shaderName == Pixelart.CloudSeaPath.UnderwaterOutlinedShaderName;
                bool isExplosion = shaderName == RenderGlobals.ExplosionShaderName;

                float priority = primary.HasProperty(RenderGlobals.MaterialProps.OutlinePriority)
                    ? primary.GetFloat(RenderGlobals.MaterialProps.OutlinePriority)
                    : 128f;
                float creaseMode = 0f;
                if (!noOutline && !isUnderwaterOutlined && !isExplosion
                    && primary.HasProperty(RenderGlobals.MaterialProps.CreaseMode))
                {
                    creaseMode = primary.GetFloat(RenderGlobals.MaterialProps.CreaseMode);
                    if (creaseMode > 2.5f)
                        creaseMode = Pixelart.PixelartMaterialFactory.CreaseModeFor(
                            primary.GetColor(RenderGlobals.MaterialProps.BaseColor));
                }
                s_Props[id] = new Vector4(priority, creaseMode, noOutline ? 1f : 0f, isUnderwaterOutlined ? 1f : 0f);

                // 边缘光色表：材质色是 sRGB 语义（shader 里 Unity 会转线性），全局数组不自动转，这里显式转。
                if (!noOutline && primary.HasProperty(RenderGlobals.MaterialProps.RimLightColor))
                    s_Rim[id] = primary.GetColor(RenderGlobals.MaterialProps.RimLightColor).linear;

                if (!noOutline && !isUnderwaterOutlined && primary.HasProperty(StyleSpec))
                {
                    Vector4 spec = primary.GetVector(StyleSpec);
                    Vector4 overlay = primary.HasProperty(StyleOverlay)?primary.GetVector(StyleOverlay):Vector4.zero;
                    if ((spec.x > 0.5f && spec.y > 0f) || overlay.x > 0f)
                    {
                        // A point LUT for the opt-in stage, in the same per-object ID domain as the base pass.
                        s_StylePixels ??= new Color[StyleWidth * StyleRows];
                        s_StyleBounds ??= new Bounds[StyleWidth];
                        var bound = renderer.bounds;
                        int centerColumn = StyleWidth * 5 + id;
                        if (s_StylePixels[centerColumn].a > 0f)
                        {
                            var merged = s_StyleBounds[id];
                            merged.Encapsulate(bound);
                            bound = merged;
                        }
                        s_StyleBounds[id] = bound;
                        var center = bound.center;
                        s_StylePixels[centerColumn] = new Color(center.x, center.y, center.z, 1f);
                        s_StylePixels[id] = new Color(spec.x, spec.y, spec.z, spec.w);
                        s_StylePixels[StyleWidth + id] = primary.GetColor(StylePrimary).linear;
                        s_StylePixels[StyleWidth * 2 + id] = primary.GetColor(StyleSecondary).linear;
                        s_StylePixels[StyleWidth * 3 + id] = new Color(bound.min.y,bound.max.y,overlay.x,overlay.y);
                        s_StylePixels[StyleWidth * 4 + id] = primary.HasProperty(StyleHatchColor)
                            ? primary.GetColor(StyleHatchColor).linear : Color.clear;
                        HasStyles = true;
                    }
                }

                // 下发编号：沿用渲染器已有 property block，编号没变不重发。
                // 下发的是码点（编号 − 127），shader 的 DepthNormals 通道做 / 127 写进 alpha。
                int rendererId = renderer.GetInstanceID();
                if (!s_Sent.TryGetValue(rendererId, out int sent) || sent != id)
                {
                    renderer.GetPropertyBlock(s_Block);
                    s_Block.SetFloat(IdProp, id - BackgroundId);
                    renderer.SetPropertyBlock(s_Block);
                    s_Sent[rendererId] = id;
                }
            }

            // 这次没扫到的物体：编号还栈、注销登记。
            foreach (KeyValuePair<int, int> entry in s_Ids)
            {
                if (s_Seen.Contains(entry.Key))
                    continue;
                s_Recycle.Add(entry.Key);
                s_Free.Push(entry.Value);
            }
            for (int i = 0; i < s_Recycle.Count; i++)
                s_Ids.Remove(s_Recycle[i]);
            s_Recycle.Clear();

            Shader.SetGlobalVectorArray(PropsId, s_Props);
            Shader.SetGlobalVectorArray(RimId, s_Rim);
            if (HasStyles)
            {
                if (s_StyleTexture == null)
                {
                    s_StyleTexture = new Texture2D(StyleWidth, StyleRows, TextureFormat.RGBAFloat, false, true)
                    {
                        name = "PostLine Style Lookup",
                        hideFlags = HideFlags.HideAndDontSave,
                        filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Clamp
                    };
                }
                s_StyleTexture.SetPixelData(s_StylePixels, 0);
                s_StyleTexture.Apply(false, false);
                Shader.SetGlobalTexture(StyleLut, s_StyleTexture);
            }

            if (!s_Logged)
            {
                s_Logged = true;
                int noOutlineObjects = 0;
                foreach (KeyValuePair<int, int> entry in s_Ids)
                {
                    if (s_Props[entry.Value].z > 0.5f)
                        noOutlineObjects++;
                }
                Debug.Log("[OutlineIdRegistry] 首次扫描：发号 " + s_Ids.Count + " 个物体（其中不描边 "
                    + noOutlineObjects + " 个，领不到号 " + overflow + "）。");
            }

            if (overflow > 0 && !s_WarnedOverflow)
            {
                s_WarnedOverflow = true;
                global::CheckersBrawl.Core.Log.Warn("[OutlineIdRegistry] 物体编号用满（上限 "
                    + (Capacity - 2) + " 个）：本次有 " + overflow + " 个渲染器领不到号——它们不出棱线"
                    + "和接触线、像素块归属恒让位。例如：" + overflowSample);
            }
        }

        /// <summary>该 shader 是否在参与名单里（按 shader 对象缓存判定结果）。</summary>
        static bool Participates(Shader shader)
        {
            if (s_Participation.TryGetValue(shader, out bool participates))
                return participates;

            string shaderName = shader.name;
            participates = s_ExtraParticipatingShaders.Contains(shaderName);
            for (int i = 0; i < ParticipatingShaders.Length && !participates; i++)
            {
                if (ParticipatingShaders[i] == shaderName)
                {
                    participates = true;
                    break;
                }
            }

            s_Participation.Add(shader, participates);
            return participates;
        }

        /// <summary>
        /// 归组的键：从渲染器往上找，先碰到 <see cref="OutlineSeparate"/> 就用它（这个节点之下
        /// 自成一体），先碰到 <see cref="OutlineGroup"/> 就用它（整棵子树一个物体）；都没有则
        /// 渲染器自成一体。登记表（s_Ids / s_Seen）按键存取，编号下发（s_Sent / 属性块）仍逐渲染器。
        /// </summary>
        static int GroupKey(Renderer renderer)
        {
            for (Transform node = renderer.transform; node != null; node = node.parent)
            {
                if (node.TryGetComponent(out OutlineSeparate separate))
                    return separate.GetInstanceID();
                if (node.TryGetComponent(out OutlineGroup group))
                    return group.GetInstanceID();
            }
            return renderer.GetInstanceID();
        }
    }
}
