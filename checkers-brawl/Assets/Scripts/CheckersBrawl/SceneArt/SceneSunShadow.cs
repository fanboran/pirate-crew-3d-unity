using CheckersBrawl.Rendering;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 场景主光阴影开关（挂在需要投影的场景件根上）：启用时把主光切到序列化的目标模式与强度，
    /// 停用时原样还回去；开着的时候每帧回钉模式与强度——别的写者把它改回 None 也会在下一帧自愈，
    /// 不再静默丢影。
    ///
    /// 【为什么是运行时组件、不是写进灯光资产】主光由战斗装配链生成
    /// （<c>BattleSceneLighting.CreateDirectionalLight</c>：<see cref="SceneSunProfile"/> 默认白光、
    /// 无阴影），重跑装配第 ① 步会原样重建。开关跟着场景件走，只在挂了它的关卡生效，别的关卡
    /// 的光照口径不动。
    ///
    /// 【云海为什么强度必须是 1】海面 / 海床 / 水下物按阴影衰减 step 硬切成「阳光 / 岛影」两档；
    /// 衰减不到 0 就会被整片误判成阳光。目标值在 CloudWalk / CrystalIsland 预制体上序列化为
    /// Hard / 1；别的场景要投影时按自己的受影口径填。
    ///
    /// 【灯从哪来】统一走 <see cref="SceneSunProfile.ResolveSun"/>（rig 的 sun →
    /// <see cref="RenderSettings.sun"/>），不用任何 Find 系列全场景搜索。装配顺序不保证本组件
    /// 启用时灯已就位——拿不到就下一帧再试，超时告警一次。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SceneSunShadow : MonoBehaviour
    {
        [Tooltip("目标阴影模式（云海/水晶岛用 Hard；None = 不投影）")]
        [SerializeField] LightShadows targetShadows = LightShadows.Hard;

        [Tooltip("目标阴影强度（云海岛影两档硬切，保持 1）")]
        [SerializeField, Range(0f, 1f)] float shadowStrength = 1f;

        [Tooltip("拿不到主光时最多重试几秒（之后放弃并告警一次）")]
        [SerializeField, Range(0f, 60f)] float resolveTimeoutSeconds = 10f;

        Light _light;
        LightShadows _savedShadows;
        float _savedStrength;
        bool _applied;
        float _resolveElapsed;
        bool _resolveWarned;

        /// <summary>已把主光切到目标阴影状态（灯还没就位时为 false）。</summary>
        public bool Applied => _applied;

        void OnEnable()
        {
            _applied = false;
            _resolveElapsed = 0f;
            Apply();
        }

        void OnDisable()
        {
            Restore();
        }

        void Update()
        {
            if (_applied)
            {
                if (_light == null)
                    return;

                // 全量守卫：模式与强度都是本组件的目标值。模式被外部改回 None 时岛影会整片
                // 消失（海面按阴影衰减硬切），必须当场改回并留下一条告警，别静默丢。
                if (_light.shadows != targetShadows)
                {
                    Debug.LogWarning("[SceneSunShadow] 外部把主光阴影模式改成 " + _light.shadows
                        + "，已按场景配置改回 " + targetShadows + "。", this);
                    SceneSunProfile.ApplyShadows(_light, targetShadows, shadowStrength);
                }
                else if (!Mathf.Approximately(_light.shadowStrength, shadowStrength))
                {
                    SceneSunProfile.ApplyShadows(_light, targetShadows, shadowStrength);
                }
                return;
            }

            _resolveElapsed += Time.unscaledDeltaTime;
            if (_resolveElapsed > resolveTimeoutSeconds)
            {
                if (!_resolveWarned)
                {
                    _resolveWarned = true;
                    Debug.LogWarning("[SceneSunShadow] " + resolveTimeoutSeconds
                        + " 秒内没拿到主光（rig 的 sun / RenderSettings.sun 都为空）——本关不会有投影。",
                        this);
                }
                enabled = false;
                return;
            }

            Apply();
        }

        void Apply()
        {
            Light light = SceneSunProfile.ResolveSun(null);
            if (light == null)
                return;

            _light = light;
            _savedShadows = light.shadows;
            _savedStrength = light.shadowStrength;
            SceneSunProfile.ApplyShadows(light, targetShadows, shadowStrength);
            _applied = true;
        }

        void Restore()
        {
            if (!_applied)
                return;
            _applied = false;

            if (_light != null)
                SceneSunProfile.ApplyShadows(_light, _savedShadows, _savedStrength);
            _light = null;
        }
    }
}
