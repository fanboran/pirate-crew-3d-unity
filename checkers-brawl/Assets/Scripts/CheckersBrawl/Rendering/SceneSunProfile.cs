using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Rendering
{
    /// <summary>
    /// 场景主方向光的**单一真源**：颜色 / 强度 / 姿态 / 阴影模式 / 强度 / 偏置都从这里取，
    /// 工厂、预制体烘焙、运行时场景件与调试面板只经本类写灯光字段。
    ///
    /// 【为什么收口】同一盏主光的阴影状态此前有四类写者、各写各的字面量：工厂
    /// （<c>BattleSceneLighting.CreateDirectionalLight</c>）写 None、预制体烘 None/0.65、
    /// 场景件运行时改 Hard/1、调试面板再改 Hard/None。谁最后写谁生效，且没有契约测试；
    /// 默认值现在只有这一份，「按场景覆盖」只走 <see cref="SceneArt.SceneSunShadow"/> 的
    /// 显式目标值。
    ///
    /// 【值从哪来】白光 / 1.1 / Euler(58,140,0) 与像素化装配契约
    /// <see cref="PixelartSceneContract"/> 同值（战斗关与像素试点是同一份光）。默认阴影
    /// None + 强度 0.65 + Unity 默认偏置 0.05/0.4，是 160 m 大平面压自遮挡的口径；需要
    /// 投影的关卡由 SceneSunShadow 显式开，并按自己的受影口径填强度/模式。
    ///
    /// 【纯 C#】常量与解析顺序都是纯托管；只有真正写 <see cref="Light"/> 的方法碰 Unity
    /// 对象，故字段值可在无头验证台上断言。
    /// </summary>
    public static class SceneSunProfile
    {
        /// <summary>主光色（sRGB hex，纯中性白；暖色会把受光面推成米黄）。</summary>
        public const string SunColorHex = PixelartSceneContract.SunColorHex;

        /// <summary>主光强度。</summary>
        public const float SunIntensity = 1.1f;

        /// <summary>主光欧拉角（度；仰角 58°、方位 140°）。</summary>
        public static readonly Vector3 SunEuler = PixelartSceneContract.SunEulerDegrees;

        /// <summary>
        /// 主光四元数 = <c>Quaternion.Euler(58,140,0)</c> 的逐分量字面量。
        /// 【为什么不用 Quaternion.Euler 初始化】它是原生 ECall，静态构造在无头验证台上会抛
        /// SecurityException；主光契约必须能在纯 C# 域读。
        /// </summary>
        public static readonly Quaternion SunRotation =
            new Quaternion(0.16581465f, 0.8218737f, -0.455572f, 0.29913756f);

        /// <summary>默认阴影模式：工厂建光时不投影（需要投影的关卡由 SceneSunShadow 显式开）。</summary>
        public const LightShadows ShadowMode = LightShadows.None;

        /// <summary>默认阴影强度（0.65；投影场景按自己的受影口径覆盖）。</summary>
        public const float ShadowStrength = 0.65f;

        /// <summary>阴影深度偏置（Unity 默认 0.05；大平面自遮挡由 normalBias 承担）。</summary>
        public const float ShadowBias = 0.05f;

        /// <summary>阴影法线偏置（Unity 默认 0.4；160 m 大平面靠它压自遮挡）。</summary>
        public const float ShadowNormalBias = 0.4f;

        /// <summary>主光色（纯 C# 解析；失败品红）。</summary>
        public static Color SunColor { get { return ColorHex.Parse(SunColorHex); } }

        /// <summary>把整套默认值写到一盏平行光上（工厂 / 预制体重建的唯一入口）。</summary>
        public static void Apply(Light light)
        {
            ApplyBase(light);
            ApplyShadows(light, ShadowMode, ShadowStrength, ShadowBias, ShadowNormalBias);
        }

        /// <summary>只写颜色/强度/姿态（昼夜档位这类有意覆盖默认值的写者用）。</summary>
        public static void ApplyBase(Light light)
        {
            ApplyLight(light, SunColor, SunIntensity, SunEuler);
        }

        /// <summary>按给定量写颜色/强度/姿态（欧拉角入口；<c>Quaternion.Euler</c> 只在 Unity 域调用）。</summary>
        public static void ApplyLight(Light light, Color color, float intensity, Vector3 euler)
        {
            if (light == null)
                return;
            light.color = color;
            light.intensity = intensity;
            light.transform.rotation = Quaternion.Euler(euler);
        }

        /// <summary>按给定量写颜色/强度/姿态（四元数入口，供已有四元数的调用方避免再转一次）。</summary>
        public static void ApplyLight(Light light, Color color, float intensity, Quaternion rotation)
        {
            if (light == null)
                return;
            light.color = color;
            light.intensity = intensity;
            light.transform.rotation = rotation;
        }

        /// <summary>只写阴影模式与强度（保留当前偏置；场景件每帧守卫用）。</summary>
        public static void ApplyShadows(Light light, LightShadows mode, float strength)
        {
            if (light == null)
                return;
            light.shadows = mode;
            light.shadowStrength = strength;
        }

        /// <summary>写阴影四件（模式/强度/深度偏置/法线偏置；默认值与调试面板用）。</summary>
        public static void ApplyShadows(Light light, LightShadows mode, float strength, float bias, float normalBias)
        {
            if (light == null)
                return;
            light.shadows = mode;
            light.shadowStrength = strength;
            light.shadowBias = bias;
            light.shadowNormalBias = normalBias;
        }

        /// <summary>
        /// 主光解析（唯一顺序）：调用方给的首选（通常是 rig 接线字段）→ 当前像素化 rig 的 sun →
        /// 场景环境里登记的 <see cref="RenderSettings.sun"/>。不用任何 Find 系列全场景搜索。
        /// </summary>
        public static Light ResolveSun(Light preferred)
        {
            if (preferred != null)
                return preferred;

            PixelartCameraRig rig = RenderGlobals.ActiveRig;
            if (rig != null && rig.sun != null)
                return rig.sun;

            return RenderSettings.sun;
        }

        /// <summary>
        /// 登记场景太阳（<see cref="RenderSettings.sun"/>，主光解析链的第一环）。
        /// 幂等；只接受非空灯，避免把已有登记清掉。
        /// </summary>
        public static void RegisterSun(Light sun)
        {
            if (sun != null)
                RenderSettings.sun = sun;
        }
    }
}
