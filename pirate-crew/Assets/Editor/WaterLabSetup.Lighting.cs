// WaterLabSetup 的 光照与取景相机装配 分片。
// 入口与契约见 WaterLabSetup.cs。
// 本文件只含搬运成员，逻辑未改。

using UnityEngine;

namespace PirateCrew.EditorTools
{
    public static partial class WaterLabSetup
    {
        static void CreateLighting()
        {
            // 【I8 固定时刻移植（2026-10-27，menu-state.json 三帧全同）】主菜单
            // DayCycler.timelapse=0（静止）、t=1/3 Morning（elevation z=330°）：
            // Sun 色 (1,0.940429,0.872353)×1.0、Soft（level0 组件参数 strength=1.0/
            // bias=0.1/normalBias=1.0）、世界旋转 q(0.023437,−0.748097,0.536788,−0.389435)
            //（forward=(0.6078,−0.7849,−0.1204)）；**MoonLight 在该时刻 enabled=false（黑）**
            // ——环境光走 RenderSettings.ambientSkyColor (0.698039,0.564706,0.569923)
            //（environmentGradient@t=1/3 过 hueVariation −0.109）；fog=false。
            var sun = new GameObject("Sun");
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            // 【阴影行为口径】level0 SunLight 组件是 Soft/0.1/1.0（真值保留在下三行），
            // 但 L2-close 抓帧定案：原作 shadow pass 的 raster bias 使沙面深度差（中位
            // −0.0003）远小于比较阈（≥0.005 即全 lit）——抓帧时刻原作沙面**无有效阴影**
            //（worst20 亮脊在原作全 lit）。URP 同参数会出真阴影（亮脊变黑，整帧差分沙区
            // ×0.73 的主嫌）。PC3D_WATERLAB_SUNSHADOW=0 关闭做 A/B 归因；帧真值口径=关。
            light.shadows = System.Environment.GetEnvironmentVariable("PC3D_WATERLAB_SUNSHADOW") == "0"
                ? LightShadows.None : LightShadows.Soft;
            light.intensity = 1.0f;
            light.shadowStrength = 1.0f;
            // shadowBias/normalBias = level0 SunLight 组件真值（阴影贴图采样偏置）。
            // 【raster depthBias 登记项（B 流，勿与上面两个混淆）】R 抓帧水 draw
            // （external/sandcastle-ref/rt/dumps/rd-frames/exports/draws/1900_water/
            // draw.json）raster state：depthBias=−1、slopeScaledDepthBias=−2.5。
            // 那是原作 Lit_Water draw 的光栅化深度偏移（水像素自身的深度量化抑制），
            // 不是阴影 bias：水面 shadowCastingMode=Off（见 CreateWaterSurface，
            // Lit_Water 无 ShadowCaster）、不采样阴影贴图，Unity 也无逐材质光栅
            // depthBias 入口——登记为 L2 管线对账项，若对账现深度伪影再在渲染层
            // 移植（原作 slopeBias 只影响无阴影链路的深度写入精度）。
            light.shadowBias = 0.1f;
            light.shadowNormalBias = 1.0f;
            light.color = new Color(1.0f, 0.940429f, 0.872353f);   // t=1/3 sunGradient
            sun.transform.rotation = new Quaternion(0.023437f, -0.748097f, 0.536788f, -0.389435f);
            sun.transform.position = new Vector3(-6.078317f, 7.848856f, 1.203975f);

            // MoonLight：菜单时刻关闭（enabled=false, 色黑）——保留 GameObject 但禁用，
            // 昼夜循环移植后由 t 驱动启停。
            var sky = new GameObject("SkyLight");
            var skyLight = sky.AddComponent<Light>();
            skyLight.type = LightType.Directional;
            skyLight.shadows = LightShadows.None;
            skyLight.enabled = false;   // menu-state t=1/3：moon.enabled=false
            skyLight.color = new Color(0.0627f, 0.1333f, 0.2196f); // 昼夜循环其它时刻的序列化色

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            // cb0[40] 抓帧实读 (0.4452, 0.2876, 0.2789)（R2 Gi kernel cbuffer，GI-audit §②）：
            // Flat 模式下 ambientSkyColor=ambientLight，Gi compute _AmbientSky 与各 GI 消费端
            // 全链同源此值。旧值 (0.698,0.565,0.570) 是 level0 序列化待机态（同 σ 案被第一手推翻）。
            RenderSettings.ambientLight = new Color(0.4452f, 0.2876f, 0.2789f);
            RenderSettings.sun = light; // WaterLabSimulation.PublishSunDir 解析源
            // 太阳方向一次性预发布（L3-sand 分解②的保底）：sim 侧 PublishSunDir 每 tick
            // 幂等下发同值；sim 未 tick 的帧（装配后首帧/冻结帧）shader 不再走
            // fallback 太阳（y=0.669，等价 ×0.853 支族）。口径 = 指向太阳 = −forward。
            Shader.SetGlobalVector(Shader.PropertyToID("_WaterLabSunDir"), -sun.transform.forward);
        }

        static Camera CreateCamera()
        {
            var go = new GameObject("LabCamera");
            // 出图链（BattleHudScreenshot）按 Camera.main 取景；本场景只有这一台相机，
            // 打 tag 同时消掉 ShotUICam 建立后 FindObjectOfType 回退误命中的风险。
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.orthographic = false;
            // 【I8 相机移植（menu-state.json 三帧全同，矩阵级）】主菜单 LabCamera：
            // FOV 20、near 8.736618、far 46.223755、pos (7.570009,20.671303,−21.924673)、
            // rot q(0.37687,−0.16043,0.066452,0.909844)、bg (0.801526,0.506065,0.560869)。
            // 原作 projectionMatrix [3.190096,5.671281,…] 与 FOV20/aspect1.778 解析一致
            //（竖 FOV 2·atan(1/5.671281)≈20°），Unity 重算投影即可，不改 near/far 以外的项。
            cam.fieldOfView = 20f;
            cam.nearClipPlane = 8.736618f;
            cam.farClipPlane = 46.223755f;
            cam.backgroundColor = new Color(0.801526f, 0.506065f, 0.560869f);
            // 原作位姿为基准；创始人取景裁决（2026-10-27）：**相机位置**沿视线向水面方向
            // 前移（原作菜单即拖动平移相机，不改俯仰）。差分对账用基准值时把前移量归零。
            // 朝水体质心平移（快照 waterAmount 加权重心 (0.12, 9.51)——前移视线版本实测
            // 水占比反降（落点在沙洲），改水平朝心平移；差分对账归零即回基准）。
            // 【L3 基线钩子】PC3D_WATERLAB_PAN 覆写前移量（L3 工具轮加法，只加不改：
            // 不设 env 行为不变）——L3 差分基线用 0 = 原作 cb0[6] 纯位姿
            // (7.570009,20.671303,−21.924673)（L2-run §2 槽位表）。
            float panTowardWaterMeters = ResolvePanTowardWater();
            Quaternion baseRot = new Quaternion(0.37687f, -0.16043f, 0.066452f, 0.909844f);
            Vector3 basePos = new Vector3(7.570009f, 20.671303f, -21.924673f);
            Vector2 toWater = new Vector2(0.12f - basePos.x, 9.51f - basePos.z).normalized;
            go.transform.position = basePos + new Vector3(toWater.x, 0f, toWater.y) * panTowardWaterMeters;
            go.transform.rotation = baseRot;
            return cam;
        }

        /// <summary>相机前移量解析：env <c>PC3D_WATERLAB_PAN</c>（米，≥0）覆写，
        /// 默认 6（创始人取景值，行为与旧 const 一致）。</summary>
        static float ResolvePanTowardWater()
        {
            string raw = System.Environment.GetEnvironmentVariable("PC3D_WATERLAB_PAN");
            if (float.TryParse(raw, out float v) && v >= 0f)
            {
                Debug.Log($"[WaterLabSetup] PC3D_WATERLAB_PAN={v}（覆写默认 6；0=原作 cb0[6] 基准位姿）");
                return v;
            }
            return 6f;
        }
    }
}
