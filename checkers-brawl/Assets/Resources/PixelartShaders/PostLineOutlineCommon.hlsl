// 屏后描边线（PostLine）降采样（Pass1）与描边（Pass2）两趟**共用的"画布像素选纹素"判据**。
// Pass1 在代表纹素中心写画布色、Pass2 按邻域在各自代表纹素上读全分辨率深度/法线/编号——
// 两趟必须选中同一个全分辨率纹素，判据只此一份（本头文件，两 shader 同目录相对包含）。
//
// 【画布像素 → 全分辨率纹素】画布像素（整数下标）占 k×k 个源纹素（k = _PixelartSamplingScale）：
//   · _PriorityDownsample 关（默认）：取画布像素中心落进的那枚 = floor((像素 + 0.5) × k)。
//     与 CoreBlit nearest 趟（按画布像素中心点采样源纹理）逐像素同一枚纹素：点采样落在纹素下标
//     floor((像素 + 0.5) × k) 上，而 pixel × k 为整数，floor((pixel + 0.5) × k) = pixel × k + floor(k ÷ 2)
//     （k=2 时即块内偏移 (1,1) 的"角纹素"，画面逐像素一致）。唯一的例外：块里有
//     「不描边的嵌入细节」（鸟的眼睛这类嵌在别的部件里的小点）时，改取离块中心最近的那一枚——
//     小点往往不满一个画布像素，按固定纹素取样会时隐时现；
//   · 开：块内 k×k 枚按物体编号的优先级选一枚——编号读法线纹理 alpha（DepthNormals 通道
//     写 编号/127），优先级查 _OutlineProps[编号].x，大者赢；并列取离块中心最近，再取
//     x 小、再 y 小。贴地/贴墙的接触处，画布像素归属由"块里说了算的那个物体"决定。
//
// 【编号语义】127 = 背景（法线纹理清屏后 alpha = 0 解出来的值；优先级恒 0）、126 留着不用、
//   其余 0..125 与 128..254 = 物体（最多 254 个）。编号表 _OutlineProps（x = 像素块归属优先级，
//   y = 棱线模式，z = 不描边标记）与边缘光色表 _OutlineRim 由 OutlineIdRegistry 每次扫描后
//   SetGlobalVectorArray 下发。「不描边」的物体照常有编号和自己的优先级，只是 z = 1。
//   一个"物体"默认 = 一个渲染器；父节点挂了 OutlineGroup 的，同一根下的直接子级共用编号。
//   alpha 通道是 8 位**有符号**归一化（码点 −127..127）：写端（物体 shader 的 DepthNormals 通道）
//   写 `_OutlineId / 127`，`_OutlineId` = 编号 − 127；读端 × 127 四舍五入再加回 127，往返无损。
//
// 【全局来源】_PixelartRTWidth/_PixelartRTHeight/_PixelartSamplingScale 是 RenderGlobals 的既有
//   全局（rig 与 feature 每帧下发），此处再声明供本头自算——包含方不得重复声明同名字段；
//   _PostLineSourceWidth/Height（源色/深度/法线/编号共用同一张全分辨率尺寸）与
//   _PriorityDownsample 由 feature 每帧 SetGlobalFloat 下发。
#ifndef POSTLINE_OUTLINE_COMMON_INCLUDED
#define POSTLINE_OUTLINE_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
// 编号读法线纹理 alpha 原值（不走 -1..1 解码），依赖这里的 _CameraNormalsTexture 声明。
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

// ---- 全局（两趟共用；feature / rig 每帧下发）----
float _PixelartRTWidth;
float _PixelartRTHeight;
float _PixelartSamplingScale;
float _PostLineSourceWidth;
float _PostLineSourceHeight;
float _PriorityDownsample;

// 编号表的固定码位（与 OutlineIdRegistry 的同名常量一致）。
#define POSTLINE_BACKGROUND_ID 127

// 边缘光方向灯的数组容量（= RenderGlobals.RimLightCapacity，两处一致，勿单边改）。
#define POSTLINE_RIM_CAPACITY 8

float4 _OutlineProps[255];

// ---- 边缘光（只有 PostLineOutline 消费）----
// 逐编号的材质边缘光色与强度（OutlineIdRegistry 下发；A = 0 该物体不出边缘光）。
float4 _OutlineRim[255];
// 方向灯族（PostLineEnvironment 每帧下发）：方向 = 指向灯的世界方向（已归一），颜色为线性。
int    _RimLightCount;
float4 _RimLightDirs[POSTLINE_RIM_CAPACITY];
half4 _RimLightColors[POSTLINE_RIM_CAPACITY];

// 全分辨率纹素下标 → uv（纹素中心口径）。深度/法线/编号/源色的纹素级读取全走它，
// 点采样/线性采样落在纹素中心都取到该纹素原值，过滤模式不影响结果。
float2 PostLineTexelUv(int2 texel)
{
    return (texel + 0.5) / float2(_PostLineSourceWidth, _PostLineSourceHeight);
}

// 画布像素中心的 uv。Pass2 的 _BlitTexture 是**画布色**（低分辨率）：线色 / 棱线色 / 边缘光底色
// 必须按画布纹素中心取。拿全分辨率纹素中心（PostLineTexelUv）去采样会偏离画布纹素中心半个
// 全分辨率纹素（k=2 时 = 1/4 画布格），双线性把邻格颜色混进线色——实拍里单位描边被背景的
// 白色冲淡（线色 #6c160d → #69322a）。
float2 PostLineCanvasUv(int2 pixel)
{
    return (pixel + 0.5) / float2(_PixelartRTWidth, _PixelartRTHeight);
}

// 读一枚全分辨率纹素上的物体编号：alpha 原值 × 127 四舍五入得码点，加回 127 得编号。
// 先钳 0..254 再当数组下标用（浮点余量防越界，_OutlineProps 下标非法即读脏数据）。
int PostLineObjectId(int2 texel)
{
    float alpha = SAMPLE_TEXTURE2D(_CameraNormalsTexture, sampler_CameraNormalsTexture, PostLineTexelUv(texel)).a;
    return clamp((int)round(alpha * 127.0) + POSTLINE_BACKGROUND_ID, 0, 254);
}

// 物体（不是背景）——棱线、接触线、边缘光只认这一类。
bool PostLineIsObject(int id)
{
    return id != POSTLINE_BACKGROUND_ID;
}

// 水下可描边生物（编号表 w = 1）：外轮廓已提前在水面折射层内贴合绘制，屏后描边趟对其让路。
bool PostLineIsUnderwater(int id)
{
    return PostLineIsObject(id) && _OutlineProps[id].w > 0.5;
}

// 「不描边」的物体（材质 _NoOutline 开，登记表在编号表 z 位记 1）：与谁相邻都不出剪影线 /
// 接触线，它所在的正邻对也不出棱线。用在嵌在别的部件里的小点上（鸟的眼睛）：归属开时它靠
// 高优先级在像素块里赢过头，归属关时按 PostLineSelectedTexel 的例外占住所在的块——再描一圈线
// 就糊成黑斑。
bool PostLineNoOutline(int id)
{
    return id != POSTLINE_BACKGROUND_ID && _OutlineProps[id].z > 0.5;
}

// 编号的像素块归属优先级（背景恒 0；其余查表）。
float PostLinePriority(int id)
{
    return id == POSTLINE_BACKGROUND_ID ? 0.0 : _OutlineProps[id].x;
}

// 画布像素的代表全分辨率纹素（规则见头注；两趟共用，保证画布色与描边判据同一枚纹素）。
int2 PostLineSelectedTexel(int2 pixel)
{
    // 档位取整并夹进 1..16：正常口径是 rig 锁整数倍（2、3…），异常下发时最多退化为
    // 16×16 块扫描，不至于把 GPU 卡死。
    int k = (int)clamp(round(_PixelartSamplingScale), 1.0, 16.0);
    int2 blockOrigin = pixel * k;
    float halfK = k * 0.5;

    // 优先级归属关（默认）：取画布像素中心落进的那枚（见头注推导）；块里有
    // 「不描边的嵌入细节」时改取离块中心最近的那一枚细节纹素（还并列取 x 小、再 y 小）。
    // 没有细节的块与头注的直 blit 路径逐像素一致。
    int2 legacy = blockOrigin + int2(k / 2, k / 2);
    if (_PriorityDownsample < 0.5)
    {
        // 默认 2× 档四格到块中心等距，同距按 x、再按 y 取小。
        // 最后候选 (1,1) 就是无细节时的 legacy，故只需读取前三格。
        UNITY_BRANCH
        if (k == 2)
        {
            bool d00 = PostLineNoOutline(PostLineObjectId(blockOrigin));
            bool d01 = PostLineNoOutline(PostLineObjectId(blockOrigin + int2(0, 1)));
            bool d10 = PostLineNoOutline(PostLineObjectId(blockOrigin + int2(1, 0)));
            return d00 ? blockOrigin :
                   d01 ? blockOrigin + int2(0, 1) :
                   d10 ? blockOrigin + int2(1, 0) : legacy;
        }

        int2 bestDetail = int2(0, 0);
        float bestDistSq = 0.0;
        bool found = false;
        for (int j = 0; j < k; j++)
        {
            for (int i = 0; i < k; i++)
            {
                if (!PostLineNoOutline(PostLineObjectId(blockOrigin + int2(i, j))))
                    continue;
                float2 delta = float2(i, j) + 0.5 - halfK;
                float distSq = dot(delta, delta);
                if (!found || distSq < bestDistSq
                    || (distSq == bestDistSq && (i < bestDetail.x || (i == bestDetail.x && j < bestDetail.y))))
                {
                    found = true;
                    bestDistSq = distSq;
                    bestDetail = int2(i, j);
                }
            }
        }
        return found ? blockOrigin + bestDetail : legacy;
    }

    // 优先级归属开：扫块内 k×k 枚（k 是运行时值，不展开），优先级取大；
    // 并列取离块中心最近（纹素中心到块中心的距离平方），还并列取 x 小、再 y 小。
    int2 best = int2(0, 0);
    float bestPriority = -1.0;
    float bestDistSq = 0.0;
    for (int j = 0; j < k; j++)
    {
        for (int i = 0; i < k; i++)
        {
            int id = PostLineObjectId(blockOrigin + int2(i, j));
            float priority = PostLinePriority(id);
            float2 delta = float2(i, j) + 0.5 - halfK;
            float distSq = dot(delta, delta);
            bool better = priority > bestPriority
                || (priority == bestPriority && distSq < bestDistSq)
                || (priority == bestPriority && distSq == bestDistSq
                    && (i < best.x || (i == best.x && j < best.y)));
            if (better)
            {
                bestPriority = priority;
                bestDistSq = distSq;
                best = int2(i, j);
            }
        }
    }
    return blockOrigin + best;
}

#endif // POSTLINE_OUTLINE_COMMON_INCLUDED
