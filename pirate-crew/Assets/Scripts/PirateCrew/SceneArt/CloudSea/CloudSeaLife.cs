using System.Collections.Generic;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.Rendering;
using PirateCrew.Rendering.PostLine;
using UnityEngine;

namespace PirateCrew.SceneArt.CloudSea
{
    /// <summary>
    /// 云端漫步场景的**活物层**：水下生物（鱼群 / 大鱼 / 水母 / 蟹 / 海星……）+ 海鸥群（飞行 + 停栖）。
    ///
    /// 【三方契约】水下生物 / 停栖鸥对象由 FBX 带入（烘焙侧按 <see cref="CloudSeaPath"/> 的
    /// <c>Cloud_Creature_&lt;物种&gt;_&lt;序号&gt;</c> / <c>Cloud_GullPerch_*</c> 命名），本组件 Start 时
    /// **只在自己的子树里按前缀找**（不用任何 Find 系列全场景搜索），再按物种名
    /// （<see cref="CloudSeaCreatureSpecies"/>）分派控制器；飞行海鸥则全部由本组件在运行时纯代码
    /// 生成（低模网格 + 像素路径材质），不进 FBX、不进资产。
    ///
    /// 【骨架在这里接上】每只生物对象下挂着 Blender 侧登记的关节空物体（<c>J&lt;关节号&gt;_…</c>），
    /// 网格的三套 UV 带「关节号 + 权重」。Start 时把它们读成 <see cref="CloudSeaRig"/>，按物种建一个
    /// 运动学控制器 <see cref="CloudSeaBrain"/>（纯 C#：两骨 IK / FABRIK / Verlet 链 / 弹簧 / 踩地步态，
    /// 验证台可测）。Update 里控制器解出每个关节的矩阵，写进一个全局 <see cref="ComputeBuffer"/>，
    /// 水下 shader 自己蒙皮（CloudSeaAnim.hlsl 的 CloudSeaSkin）——不走 SkinnedMeshRenderer，
    /// 不用 MaterialPropertyBlock（水下材质按颜色共享，SRP Batcher 也不许）。
    ///
    /// 【谁管整只的位移】鱼群 / 单体游泳者 / 水母的**水平路径**在这里（解析的圆 / 8 字 + 漂移），
    /// 控制器只管肢体；蟹 / 海星 / 章鱼 / 海马 / 海葵对象不动，整只的位移在骨架里做（脚要踩在
    /// 世界里的锚点上）。水母的升沉由控制器推出来（发放—松弛），这里只把结果套到对象上。
    ///
    /// 【坐标系】组件挂在 CloudWalk 预制体根（世界 (20,0,15)，本地原点 = 竞技场中心，
    /// 根无旋转缩放 ⇒ 本地 Y == 世界 Y）。水面 y=-0.4（<see cref="waterY"/>），云台顶 2.5..7.5；
    /// 掠水俯冲高度（<see cref="diveY"/>）也是**本地 Y**。生物建模面朝本地 +X。
    ///
    /// 【贴床定深】海床是起伏沙丘（脊顶与洼地差近 1 米）。烘焙器把海床网格烘成一张高度格
    /// 写进本组件（<see cref="CloudSeaBedGrid"/>）：游泳的生物每帧查「脚下沙丘多高」——下沿 =
    /// 沙丘最高处 + 净空 + 物种自身的下伸，上沿 = 水面 − 余量 − 物种自身的上伸；踩地的生物
    /// （蟹腿、海星腕、章鱼腕）落点时查沙面高度。不穿海面 / 海床是几何保证，不是调参凑的。
    /// 没烘格时（单独预览 prefab）游泳的退回固定深度带 <see cref="bedYMin"/>，踩地的当成平地。
    ///
    /// 【运动形状】路径全是解析参数（圆 / 8 字 + 正弦浮动），没有碰撞体、没有刚体；朝向由解析
    /// 速度推出，并以有限角速度追随（掉头是转过去，不是瞬间跳）。大鱼转弯时朝圈内侧侧倾、
    /// 升降时俯仰。俯冲只改路径参数（在巡航高度与掠水高度之间走一个平滑钟形插值），水平轨迹照走不误。
    ///
    /// 【性能口径】Start 一次性建齐（查子物体 / 读骨架 / 建网格 / 建材质 / 抽随机参数），Update 是
    /// **唯一入口**（海鸥不是 MonoBehaviour，与 AmbientDirector 同一手法定期驱动）：每帧只有
    /// 三角函数、控制器的浮点运算、一次关节缓冲上传和 Transform 写回，**零堆分配**；随机走
    /// <see cref="System.Random"/>（<see cref="randomSeed"/> 播种，同 seed 同布局，不用全局的 UnityEngine.Random）。
    ///
    /// 【静态批合红线】被本组件驱动的 FBX 对象（生物 / 停栖鸥）**不可 isStatic**——静态批合的
    /// 物体不响应 Transform（烘焙侧保证，同 <c>FloatingIslandDrift</c> 的口径）。
    ///
    /// 【开关生效时机】开关（水下生物 / 海鸥 / 停栖）只在 Start 读一次：运行中改值不建也不删，
    /// 要换布局改参数后重开场景。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class CloudSeaLife : MonoBehaviour
    {
        // ------------------------------------------------------------------
        // 参数（Inspector 可调；Start 时读定）
        // ------------------------------------------------------------------

        [Header("远景云团漂移（动态云彩；绕各自中心自转 + 微升沉）")]
        [Tooltip("远景云团总开关（按对象名前缀 Cloud_Far_ 识别）")]
        [SerializeField] bool farCloudDrift = true;
        [Tooltip("自转角速度（度/秒，正反随机）")]
        [SerializeField] float farCloudSpinDegPerSec = 1.2f;
        [Tooltip("升沉幅度（米）")]
        [SerializeField] float farCloudBobMeters = 0.15f;

        [Header("通用")]
        [Tooltip("随机播种（System.Random）：同 seed 同一批相位/半径/高度，改数即换一套布局")]
        [SerializeField] int randomSeed = 0;
        [Header("水下生物（FBX: Cloud_Creature_<物种>_<序号>；骨架 + 运动学控制器）")]
        [Tooltip("水下生物总开关：关 = 不读骨架、不驱动，它们停在 FBX 的静止姿态")]
        [SerializeField] bool creaturesEnabled = true;
        [Tooltip("水面高度（本地 Y）：生物的上伸不越过它减去余量")]
        [SerializeField] float waterY = -0.4f;
        [Tooltip("上沿离水面的余量（米）")]
        [SerializeField] float surfaceClearance = 0.08f;
        [Tooltip("贴底净空（米）：游泳者的下沿离脚下沙丘的距离，另加物种自身的下伸")]
        [SerializeField] float bedClearance = 0.12f;
        [Tooltip("固定深度带下沿（本地 Y）：只在没有海床高度格时生效（固定深度带兜底）")]
        [SerializeField] float bedYMin = -2.4f;
        [Tooltip("鱼群 8 字路径占比（0..1，其余走圆）")]
        [SerializeField, Range(0f, 1f)] float schoolFigure8Chance = 0.45f;
        [Tooltip("巡游圈半径倍率下/上限（乘物种基准半径；鱼群与游泳者共用）")]
        [SerializeField] float swimRadiusScaleMin = 0.9f;
        [SerializeField] float swimRadiusScaleMax = 1.2f;
        [Tooltip("巡游速度倍率下/上限（乘物种基准速度）")]
        [SerializeField] float swimSpeedScaleMin = 0.85f;
        [SerializeField] float swimSpeedScaleMax = 1.2f;
        [Tooltip("侧倾角（度）= 物种系数 × 线速度 × 角速度 × 本值：剑鱼 / 魔鬼鱼转弯时内侧翼下压")]
        [SerializeField] float bankScale = 40f;
        [Tooltip("朝向追随的角速度上限（度/秒）：所有会转身的生物共用")]
        [SerializeField] float turnRateDegPerSec = 240f;

        [Tooltip("飞行海鸥总开关")]
        [SerializeField] bool gullsEnabled = true;
        [Tooltip("停栖海鸥摆动总开关")]
        [SerializeField] bool perchSwayEnabled = true;
        [Tooltip("海鸥掠水俯冲总开关")]
        [SerializeField] bool diveEnabled = true;

        [Header("海床高度格（烘焙器写入，勿手改）")]
        [SerializeField, HideInInspector] int bedGridCells = 40;
        [SerializeField, HideInInspector] float bedGridHalfSize = 20f;
        [SerializeField, HideInInspector] float[] bedHeights = new float[0];
        [SerializeField, HideInInspector] float[] bedGround = new float[0];

        [Header("飞行海鸥（运行时生成）")]
        [Tooltip("海鸥只数（原口径 14-18，可放宽到 12-20）")]
        [SerializeField, Range(4, 32)] int gullCount = 16;
        [Tooltip("绕群岛轨道半径下/上限（m，中心 = 本地原点附近）")]
        [SerializeField] float gullRadiusMin = 8f;
        [SerializeField] float gullRadiusMax = 18f;
        [Tooltip("飞行高度带下/上限（本地 Y；云台顶最高 7.5，低于它的轨道沿云台外缘走）")]
        [SerializeField] float gullHeightMin = 6f;
        [SerializeField] float gullHeightMax = 14f;
        [Tooltip("巡航线速度下/上限（m/s）")]
        [SerializeField] float gullSpeedMin = 2f;
        [SerializeField] float gullSpeedMax = 5f;
        [Tooltip("李萨如（8 字形）轨道占比")]
        [SerializeField, Range(0f, 1f)] float gullFigure8Chance = 0.3f;
        [Tooltip("体型缩放下/上限（相对单位模型，均匀缩放）")]
        [SerializeField] float gullSizeMin = 0.85f;
        [SerializeField] float gullSizeMax = 1.25f;
        [Tooltip("上下浮动幅度下/上限（m）")]
        [SerializeField] float gullBobAmplitudeMin = 0.2f;
        [SerializeField] float gullBobAmplitudeMax = 0.5f;

        [Header("海鸥拍翅 / 滑翔")]
        [Tooltip("拍翅频率下/上限（Hz）")]
        [SerializeField] float gullFlapHzMin = 2f;
        [SerializeField] float gullFlapHzMax = 4f;
        [Tooltip("拍翅摆角幅度（度，绕翼根的滚转角）")]
        [SerializeField] float gullFlapAmplitudeDegrees = 38f;
        [Tooltip("滑翔时双翼上抬角（度，停拍姿态）")]
        [SerializeField] float gullGlideAngleDegrees = 12f;

        [Header("掠水俯冲")]
        [Tooltip("触发间隔下/上限（s，全局调度：到点随机挑一只不在俯冲的）")]
        [SerializeField] float diveIntervalMin = 8f;
        [SerializeField] float diveIntervalMax = 15f;
        [Tooltip("掠水高度（本地 Y；≈ -0.1 即贴着 -0.4 的水面上方 0.3m）")]
        [SerializeField] float diveY = -0.1f;
        [Tooltip("俯冲全程时长（s，前半下扎后半拉起）")]
        [SerializeField] float diveDuration = 2.4f;

        [Header("停栖海鸥（FBX: Cloud_GullPerch_*）")]
        [Tooltip("摆动幅度下/上限（度；pitch 全幅，yaw/roll 按比例打折）")]
        [SerializeField] float perchAmplitudeMin = 1f;
        [SerializeField] float perchAmplitudeMax = 3f;
        [Tooltip("摆动周期下/上限（s；yaw/roll 各自微失谐避免机械同步）")]
        [SerializeField] float perchPeriodMin = 3f;
        [SerializeField] float perchPeriodMax = 7f;

        // ------------------------------------------------------------------
        // 运行时状态（Start 建齐，Update 只读）
        // ------------------------------------------------------------------

        System.Random _rng;

        CreatureState[] _creatures;
        ComputeBuffer _jointBuffer;         // 全局蒙皮缓冲（_CloudSeaJoints）：每个关节三行
        Vector4[] _jointRows;               // 与缓冲等长的暂存，各控制器往里写、每帧整块上传
        CloudSeaBed _bedSampler;            // 海床高度采样（控制器找落点用）；没有高度格时为 null
        PerchGullState[] _perches;
        FlyingGullState[] _gulls;
        float _diveCountdown;

        // ------------------------------------------------------------------
        // 建局
        // ------------------------------------------------------------------

        void OnEnable()
        {
            CloudSeaSkin.BindRest();
        }

        void OnDisable()
        {
            ReleaseJointBuffer();
        }

        void Start()
        {
            _rng = new System.Random(randomSeed);

            GatherFbxCreatures();
            GatherFarClouds();
            CreateJointBuffer();

            if (gullsEnabled)
                CreateGullFlock();

            // 首次俯冲错开：不从 0 开始，避免开局立刻有一只离群。
            _diveCountdown = Range(diveIntervalMin, diveIntervalMax);
        }

        // ------------------------------------------------------------------
        // 每帧驱动（零堆分配：只 for 循环 + 三角函数 + 控制器浮点运算 + 关节缓冲上传 + Transform 写回）
        // ------------------------------------------------------------------

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            TickFarClouds(dt);

            if (_creatures != null && _creatures.Length > 0)
            {
                float time = Time.time;
                for (int i = 0; i < _creatures.Length; i++)
                    TickCreature(_creatures[i], dt, time);

                // 各控制器已经把关节矩阵写进 _jointRows：整块上传，绑成全局给水下 shader 蒙皮。
                if (_jointBuffer != null)
                {
                    _jointBuffer.SetData(_jointRows);
                    Shader.SetGlobalBuffer(CloudSeaSkin.JointsId, _jointBuffer);
                }
                DumpCreaturePoses(time, dt);
            }

            if (_perches != null)
            {
                for (int i = 0; i < _perches.Length; i++)
                    TickPerch(_perches[i], dt);
            }

            if (_gulls != null && _gulls.Length > 0)
            {
                TickDiveScheduler(dt);
                for (int i = 0; i < _gulls.Length; i++)
                    TickGull(_gulls[i], dt);
            }
        }

        // ------------------------------------------------------------------
        // 确定性随机（模块口径：同 seed 同布局，不用全局 UnityEngine.Random）
        // ------------------------------------------------------------------

        float Range(float min, float max)
        {
            if (max < min)
                (min, max) = (max, min);
            return min + (max - min) * (float)_rng.NextDouble();
        }

        // ------------------------------------------------------------------
        // 释放
        // ------------------------------------------------------------------

        void OnDestroy()
        {
            // FBX 子物体（鱼群/停栖鸥）属于预制体，只动过 Transform，不销毁。
            if (_gullContainer != null)
                Destroy(_gullContainer);

            ReleaseGullAssets();

            _creatures = null;
            ReleaseJointBuffer();
            _perches = null;
            _gulls = null;
        }

        // ------------------------------------------------------------------
        // 个体状态（Start 一次性建，Update 只读字段——不是 MonoBehaviour）
        // ------------------------------------------------------------------

        sealed class CreatureState
        {
            public Transform transform;
            public CloudSeaRig Rig;
            public CloudSeaBrain Brain;
            public CloudSeaCreatureKind Kind;

            // 水平路径（父空间）：鱼群走圆 / 8 字，游泳者走圆，水母慢漂
            public float centerX;
            public float centerZ;
            public float baseY;
            public float radiusX;      // 鱼群路径的两个半轴
            public float radiusZ;
            public float radius;       // 游泳者的巡游圈半径
            public bool figure8;
            public float phaseZ;
            public float angularSpeed; // 路径角速度（弧度 / 秒）
            public float bobAmplitude;
            public float bobFrequency;
            public float bobPhase;
            public float yaw;          // 度；以有限角速度追随速度方向
            public float pitch;        // 弧度（游泳者）
            public float bank;         // 侧倾系数（已乘 Inspector 的 bankScale）：侧倾角 = 它 × 半径 × 角速度²
            public float drift;        // 水母水平漂移半径
            public float spin;         // 水母自转角速度（度 / 秒，正反随机）
            public float tiltPhase;
            public float time;
            public float u;
            public float bottomExtent; // 下沿到对象原点的距离（贴床净空用它）
            public float probeRadius;  // 查沙丘高度时前后左右偏移点的半径
            public float ceiling;      // 巡游带上沿换算到对象原点
        }

        sealed class PerchGullState
        {
            public Transform transform;
            public Quaternion baseRotation;
            public float amplitude;
            public float frequency;
            public float yawRatio;
            public float rollRatio;
            public float yawDetune;
            public float rollDetune;
            public float phasePitch;
            public float phaseYaw;
            public float phaseRoll;
            public float time;
        }


        sealed class FlyingGullState
        {
            public Transform root;
            public Transform wingRight;
            public Transform wingLeft;
            public float centerX;
            public float centerZ;
            public float radiusX;
            public float radiusZ;
            public bool figure8;
            public float phase;
            public float phaseZ;
            public float angularSpeed;
            public float baseY;
            public float bobAmplitude;
            public float bobFrequency;
            public float bobPhase;
            public float flapHz;
            public float flapPhase;
            public float wingAngle;
            public bool gliding;
            public float glideCountdown;
            public float glideRemaining;
            public bool diving;
            public float diveT;
            public float time;
        }

    }
}
