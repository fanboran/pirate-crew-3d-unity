using System;
using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Core;
using Event = CheckersBrawl.Events.Event;   // 消解与 UnityEngine.Event 的二义性（CS0104）
using CheckersBrawl.Audio.Synth;
using CheckersBrawl.Battle;
using UnityEngine;

namespace CheckersBrawl.Audio
{
    /// <summary>
    /// 音频服务（模块内静态服务，**刻意不放在 Core/**：Core 不引用高层程序集）。
    ///
    /// 【架构定位】模块级单例 MonoBehaviour，由**组合根统一装配**：本类用
    /// <see cref="GameBootstrapAttribute"/> 声明一个接线入口（<see cref="Install"/>），
    /// 由唯一入口 <c>Core/GameEntryPoint</c> 在进入播放前调用它创建对象并
    /// <c>DontDestroyOnLoad</c>——因此不需要修改任何场景或 Bootstrapper。
    /// （本类不自挂引擎回调：启动期只有 GameEntryPoint 一处，见 Core/GameEntryPoint 的注释。）
    ///
    /// 【触发方式（两条并存）】
    ///   ① **EventBus 订阅**（只订阅现有频道，不新增、不改他人文件；订阅表见
    ///      <see cref="SubscribedChannels"/>，可被测试断言）：
    ///      BattleEvents.BattleStarted / TurnStarted / TurnEnded / SelectionChanged /
    ///      OperationChanged / ShotReleased / ProjectileDetonated / CrewDamaged / CrewDied /
    ///      MatchFinished / SceneEvents.SceneLoadStarted。
    ///   ② **公开静态 API**（给没有事件的场合手动接线）：
    ///      <see cref="PlaySfx"/>（3D）、<see cref="PlaySfx2D"/>、<see cref="PlayUi"/>、
    ///      <see cref="PlayAmbient"/>、<see cref="StartAmbientBed"/>、<see cref="PlayMusic"/> 等。
    ///
    /// 【素材来源】程序化合成 + 隔壁 Game-2 自产 WAV 搬运（见 <see cref="Game2AudioAssets"/>）：
    /// 每个 id 解析成一组「变奏」剪辑，播放时随机取一个；同一段素材反复出现的问题
    /// 再由 <see cref="AudioVariation"/>（±8% 音高 / ±10% 音量）进一步打散。
    ///
    /// 【环境底床】海浪 + 海风 + 垫底三层循环，各层音量与鸟鸣频率可调
    /// （<see cref="AmbientBedRules"/> / <see cref="AmbientBedMix"/>），
    /// 并按镜头离场景中心的水平距离做轻微衰减。
    ///
    /// 【音量总线】Master × (Sfx | Ambient | Music)，见 <see cref="VolumeMixer"/>；
    /// 持久化走 <see cref="AudioSettingsStore"/>（复用 Core/SaveManager 的键值 API）。
    /// 总线之上再叠主限幅 <see cref="AudioLimiter"/> 与爆炸触发的环境/音乐闪避
    /// <see cref="AudioDucker"/>，统一经 <see cref="AudioBusRules.Gain"/> 组合。
    ///
    /// 【播放闸门】同音效 50 ms 去抖 + 每分类并发上限，见 <see cref="PlaybackGate"/>。
    ///
    /// 【剪辑来源优先级】Resources 约定路径（主变奏 + 变奏）→ **运行时合成回退**（<c>AudioClip.Create</c>）。
    /// 纯外部素材（如底床垫底）没有合成实现，缺失时静默。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioService : MonoBehaviour
    {
        /// <summary>音效资产在 Resources 下的约定目录（若团队选择资产播放）。
        /// 字符串唯一来源见 <see cref="SfxCatalog.AssetLoadPrefix"/>，本名保留供既有调用方使用。</summary>
        public const string ResourcesPrefix = SfxCatalog.AssetLoadPrefix;

        /// <summary>一次性播放的 AudioSource 池大小（提案/待定）。</summary>
        public const int VoicePoolSize = 24;

        /// <summary>循环源（海浪/风声/音乐）数量。</summary>
        public const int LoopSourceCount = 4;

        /// <summary>投掷 whoosh 的满力参考初速（m/s）：<c>BattleEvents.ShotReleased</c> 的载荷按
        /// 满力 = <see cref="StandardThrowRules.MaxLaunchSpeed"/> 归一，映射到音高/音量。</summary>
        public const float WhooshFullLaunchSpeed = StandardThrowRules.MaxLaunchSpeed;

        // ---- 事件入口的调用侧音量缩放（乘在配方 DefaultVolume 之上，提案/待定）----
        // 待并入 SfxRecipe 配平：配平后改配方 DefaultVolume 并删除本组常量——
        // 不直接改配方表，避免影响同 id 其它触发路径的整体响度漂移。
        /// <summary>crew_damaged 受击音（FleshHit）的调用侧缩放。</summary>
        const float FleshHitVolumeScale = 0.85f;

        /// <summary>crew_died 阵亡音（CrewDown）的调用侧缩放。</summary>
        const float CrewDownVolumeScale = 0.90f;

        /// <summary>环境底床按镜头距离重算衰减的节流间隔（秒）。</summary>
        public const float AmbientUpdateIntervalSeconds = 0.25f;

        /// <summary>
        /// AudioListener 未命中时的重扫间隔（秒，提案/待定）：保留"场景后补监听器"兜底
        /// （最迟一个间隔后恢复发声），同时把最坏情况（场景始终没有监听器）的全场扫描
        /// 限到每秒一次。
        /// </summary>
        const double ListenerProbeRetrySeconds = 1.0d;

        /// <summary>
        /// 本服务订阅的**全部** EventBus 频道（订阅/退订共用同一份，杜绝两处漂移）。
        ///
        /// 【为什么要能对外读】音频是「发了事件没人播」最难发现的静默故障：
        /// 频道接错、订阅表漏项在运行时都不报错。把它暴露成可枚举的静态数据后，
        /// 测试能直接断言「每条搬运映射的目标频道确实有人订阅」。
        /// </summary>
        static readonly Event[] Channels =
        {
            BattleEvents.BattleStarted,
            BattleEvents.TurnStarted,
            BattleEvents.TurnEnded,
            BattleEvents.SelectionChanged,
            BattleEvents.OperationChanged,
            BattleEvents.ShotReleased,
            BattleEvents.ProjectileDetonated,
            BattleEvents.CrewDamaged,
            BattleEvents.CrewDied,
            BattleEvents.MatchFinished,
            SceneEvents.SceneLoadStarted,
        };

        /// <summary>订阅表副本（诊断/测试用；避免外部改动内部数组）。</summary>
        public static Event[] SubscribedChannels()
        {
            return (Event[])Channels.Clone();
        }

        /// <summary>订阅频道数量。</summary>
        public static int SubscribedChannelCount => Channels.Length;

        static AudioService _instance;

        /// <summary>全局访问入口；未启动时为 null（所有静态 API 都做了 null 容错）。</summary>
        public static AudioService Instance => _instance;

        /// <summary>服务是否可用（已创建且找到 AudioListener）。</summary>
        public static bool IsAvailable => _instance != null;

        readonly VolumeMixer _mixer = new VolumeMixer();
        readonly PlaybackGate _gate = new PlaybackGate();
        readonly AudioLimiter _limiter = new AudioLimiter();
        readonly AudioDucker _ducker = new AudioDucker();

        /// <summary>按 id 缓存的剪辑组：搬运素材的多个变奏都放这里，播放时随机取一个。</summary>
        readonly Dictionary<SfxId, AudioClip[]> _clips = new Dictionary<SfxId, AudioClip[]>();

        /// <summary>运行时合成的剪辑（<c>AudioClip.Create</c> 产物，非资产）：OnDestroy 时显式销毁；
        /// Resources 来的剪辑归 Unity 资产系统所有，不在此列。</summary>
        readonly List<AudioClip> _synthClips = new List<AudioClip>();

        /// <summary>正在循环播放的源（环境底床 3 层 + 音乐之外的循环音）；值含层权重。</summary>
        readonly Dictionary<SfxId, LoopVoice> _loopSources = new Dictionary<SfxId, LoopVoice>();

        /// <summary>频道 → 已缓存的委托实例（订阅与退订必须用同一个实例才能退干净）。
        /// Event 未覆写 Equals，字典按引用相等取键——「每个频道字段一个委托」的语义由此成立。</summary>
        readonly Dictionary<Event, Action<object>> _handlers = new Dictionary<Event, Action<object>>();

        readonly AmbientBedMix _bedMix = new AmbientBedMix();

        AudioSource[] _voicePool;
        AudioSource[] _loopPool;
        AudioSource _musicSource;
        int _voiceCursor;

        /// <summary>当前音乐的基础参数（总线增益/闪避/限幅变化时按它重算音量）。</summary>
        bool _musicPlaying;
        AudioCategory _musicCategory;
        float _musicDefaultVolume;

        /// <summary>上次写入循环/音乐源的动态增益缓存（闪避或限幅释放后据此刷新）。</summary>
        float _lastDuckGain = 1f;
        float _lastLimiterGain = 1f;

        /// <summary>落水危险提示的上升沿锁存（持续停在落水落点上不重复响）。</summary>
        bool _dangerWarningLatched;

        /// <summary>循环源池耗尽的告警是否已发过（全忙拒绝起播只告警一次，不刷屏）。</summary>
        bool _loopExhaustedWarned;

        bool _listenerCheckDone;
        bool _listenerPresent;
        bool _listenerWarned;
        /// <summary>监听器未命中时的下次允许重扫时刻（unscaled 秒）：避免爆炸多目标同帧
        /// 结算时每次播放都 <c>FindObjectOfType</c> 全场扫描。</summary>
        double _nextListenerProbeTime;

        bool _bedActive;
        /// <summary>底床各层是否尚未成功起播（监听器未就绪/总线静音/资产缺失时首播被拒）：
        /// Update 的节流点会重试，成功后进 <see cref="_loopSources"/> 正常管理。</summary>
        readonly bool[] _bedLayerPending = new bool[AmbientBedRules.LayerCount];
        Coroutine _birdRoutine;
        float _ambientDistanceGain = 1f;
        float _nextAmbientUpdateTime;
        Vector3 _ambientCenter = Vector3.zero;

        readonly System.Random _ambientRng = new System.Random(20260913);

        /// <summary>变奏（音高/音量抖动）用的随机源；与鸟鸣分开，避免互相干扰随机序列。</summary>
        readonly System.Random _variationRng = new System.Random(20260914);

        /// <summary>循环源 + 其层权重（权重只对底床层有意义，其余为 1）。</summary>
        struct LoopVoice
        {
            public AudioSource Source;
            public float Weight;
        }

        /// <summary>组合根驱动的接线入口（<c>Core/GameEntryPoint</c> 在进入播放前调用一次）。</summary>
        [GameBootstrap(GameBootstrapPhase.Initialize, order: 10)]
        internal static void Install()
        {
            if (_instance != null)
                return;

            var go = new GameObject("[AudioService]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<AudioService>();
        }

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                global::CheckersBrawl.Core.Log.Warn("[AudioService] 已存在实例，销毁重复对象: " + name);
                Destroy(gameObject);
                return;
            }

            _instance = this;

            AudioSettingsStore.ApplyDefaults(_mixer);
            AudioSettingsStore.TryLoadInto(_mixer);

            BuildSources();
            SubscribeEvents();

            global::CheckersBrawl.Core.Log.Info("[AudioService] 已启动：音效 " + SfxCatalog.Count + " 条配方，"
                      + "播放池 " + VoicePoolSize + " 路。");
        }

        void OnDestroy()
        {
            UnsubscribeEvents();
            StopBirdRoutine();
            StopAllLoops();
            StopMusicInternal();
            StopVoicePool();
            DestroySynthClips();

            if (_instance == this)
                _instance = null;
        }

        /// <summary>销毁运行时合成的剪辑（<c>AudioClip.Create</c> 产物不是资产，不销毁就是泄漏）。</summary>
        void DestroySynthClips()
        {
            for (int i = 0; i < _synthClips.Count; i++)
            {
                if (_synthClips[i] != null)
                    Destroy(_synthClips[i]);
            }
            _synthClips.Clear();
        }

        /// <summary>
        /// 环境底床的镜头距离衰减按 <see cref="AmbientUpdateIntervalSeconds"/> 节流重算，
        /// 不做逐帧计算（音量变化是慢变量，逐帧算纯属浪费）；
        /// 首播失败的底床层也在此节流点重试起播（见 <see cref="RetryPendingBedLayers"/>）。
        /// </summary>
        void Update()
        {
            double now = Now;
            UpdateDangerWarning();

            // 闪避/限幅是时间驱动包络：即便没有环境底床也要在 Update 里推进释放，
            // 增益有变化才重写循环/音乐音量（避免逐帧无谓地碰 AudioSource.volume）。
            float duckGain = _ducker.GainFor(AudioCategory.Ambient, now);
            float limiterGain = _limiter.AdvanceTo(now);
            if (duckGain != _lastDuckGain || limiterGain != _lastLimiterGain)
            {
                _lastDuckGain = duckGain;
                _lastLimiterGain = limiterGain;
                ApplyLoopVolumes();
                ApplyMusicVolume();
            }

            if (!_bedActive)
                return;

            if (Time.unscaledTime < _nextAmbientUpdateTime)
                return;

            _nextAmbientUpdateTime = Time.unscaledTime + AmbientUpdateIntervalSeconds;
            RetryPendingBedLayers();
            RefreshAmbientDistance();
        }

        /// <summary>
        /// 落水危险提示：操作中（瞄准/跳向）的预计落点为水面时响一次警笛，按上升沿触发。
        /// 数据来源是 BattleApi 的公开只读瞄准视图，不需要战斗侧新增事件或改动。
        /// </summary>
        void UpdateDangerWarning()
        {
            bool waterDanger = BattleApi.Selection.IsOperationActive && BattleApi.Aim.ImpactIsWater;
            if (AudioEventMapper.ShouldTriggerDangerWarning(_dangerWarningLatched, waterDanger))
                PlaySfx2D(SfxId.DangerWarning);

            _dangerWarningLatched = waterDanger;
        }

        void BuildSources()
        {
            _voicePool = new AudioSource[VoicePoolSize];
            for (int i = 0; i < _voicePool.Length; i++)
                _voicePool[i] = CreateSource("Voice" + i, loop: false, spatial: true);

            _loopPool = new AudioSource[LoopSourceCount];
            for (int i = 0; i < _loopPool.Length; i++)
                _loopPool[i] = CreateSource("Loop" + i, loop: true, spatial: false);

            _musicSource = CreateSource("Music", loop: false, spatial: false);
        }

        AudioSource CreateSource(string childName, bool loop, bool spatial)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = spatial ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0f;
            source.volume = 1f;
            return source;
        }

        // ==================================================================
        // EventBus 订阅（只订阅现有频道，不新增、不改他人文件）
        //
        // 【为什么用动态订阅】这里的订阅是**按频道表循环注册**的：处理器从
        // <see cref="Channels"/> 取频道再查表拿到委托，编译期固定不了每个频道的具体载荷类型，
        // 所以走 EventBus 的低层逃生口 SubscribeDynamic（语义与限制见该方法注释：
        // 不受频道泛型参数的类型锁定保护、也不会收到类型不匹配告警）。这是全工程唯一允许用它的地方。
        // ==================================================================

        void SubscribeEvents()
        {
            for (int i = 0; i < Channels.Length; i++)
                EventBus.SubscribeDynamic(Channels[i], HandlerFor(Channels[i]));
        }

        void UnsubscribeEvents()
        {
            for (int i = 0; i < Channels.Length; i++)
                EventBus.UnsubscribeDynamic(Channels[i], HandlerFor(Channels[i]));

            _handlers.Clear();
        }

        /// <summary>
        /// 取某频道的委托实例；同一频道永远返回同一个实例，
        /// 这样 <see cref="EventBus.UnsubscribeDynamic"/> 能按引用把监听者摘干净
        /// （每次现场 new 一个 lambda 闭包是摘不掉的——闭包实例不相等）。
        /// </summary>
        Action<object> HandlerFor(Event channel)
        {
            if (_handlers.TryGetValue(channel, out Action<object> cached))
                return cached;

            Action<object> handler;
            switch (channel)
            {
                case var c when ReferenceEquals(c, BattleEvents.BattleStarted):
                    handler = OnBattleStarted;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.TurnStarted):
                    handler = OnTurnStarted;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.TurnEnded):
                    handler = OnTurnEnded;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.SelectionChanged):
                    handler = OnSelectionChanged;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.OperationChanged):
                    handler = OnOperationChanged;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.ShotReleased):
                    handler = OnShotReleased;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.ProjectileDetonated):
                    handler = OnProjectileDetonated;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.CrewDamaged):
                    handler = OnCrewDamaged;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.CrewDied):
                    handler = OnCrewDied;
                    break;
                case var c when ReferenceEquals(c, BattleEvents.MatchFinished):
                    handler = OnMatchFinished;
                    break;
                case var c when ReferenceEquals(c, SceneEvents.SceneLoadStarted):
                    handler = OnSceneLoadStarted;
                    break;
                default:
                    global::CheckersBrawl.Core.Log.Error("[AudioService] 订阅表里有未接线的频道: " + channel.GetType().FullName);
                    return null;
            }

            _handlers[channel] = handler;
            return handler;
        }

        // 【下面是动态处理器（Action<object>）】它们的载荷是 object 而不是具体 Payload —— 不是漏改：
        // 订阅表是 Event[] Channels，处理器按频道查表取得，编译期无法为每条固定载荷类型，
        // 所以走 EventBus 的逃生口 SubscribeDynamic（见 SubscribeEvents 的说明）。
        // 处理器内部仍按真实类型收窄（payload is XxxPayload），语义与泛型订阅一致。

        void OnBattleStarted(object payload)
        {
            _gate.Reset();
            _limiter.Reset();
            _ducker.Reset();
            _lastDuckGain = 1f;
            _lastLimiterGain = 1f;
            _dangerWarningLatched = false;
            StopMusic();
            StartAmbientBedInternal();
        }

        void OnTurnStarted(object payload)
        {
            PlaySfx2D(SfxId.TurnStart);
        }

        void OnTurnEnded(object payload)
        {
            PlaySfx2D(SfxId.TurnEnd);
        }

        void OnSelectionChanged(object payload)
        {
            if (payload is SelectionChangedPayload selection
                && AudioEventMapper.TrySfxForSelectionChanged(selection, out SfxId id))
            {
                PlaySfx2D(id);
            }
        }

        void OnOperationChanged(object payload)
        {
            if (payload is OperationChangedPayload operation
                && AudioEventMapper.TrySfxForOperationChanged(operation, out SfxId id))
            {
                PlaySfx2D(id);
            }
        }

        void OnShotReleased(object payload)
        {
            float launchSpeed = payload is float value ? value : 0f;
            float pitch = SpatialAudioRules.PitchForLaunchSpeed(launchSpeed, WhooshFullLaunchSpeed);
            float volume = SpatialAudioRules.VolumeForLaunchSpeed(launchSpeed, WhooshFullLaunchSpeed);
            PlayInternal(SfxId.ThrowWhoosh, Vector3.zero, volume, pitch);
        }

        void OnProjectileDetonated(object payload)
        {
            if (!(payload is ProjectileDetonatedPayload detonated))
                return;

            SfxId id = AudioEventMapper.SfxForDetonation(detonated.Weapon);
            PlaySfx(id, detonated.Position);
        }

        void OnCrewDamaged(object payload)
        {
            // 载荷只有 CrewId/队伍/伤害，没有世界坐标 → 走 PlaySfx2D 强制 2D
            // （FleshHit 配方本身是 3D，靠 force2D 压掉空间化，声源不会被钉在世界原点）。
            PlaySfx2D(SfxId.FleshHit, FleshHitVolumeScale);
        }

        void OnCrewDied(object payload)
        {
            // 同上：无坐标 → 2D（CrewDown 配方本身就是 TwoD）。
            PlaySfx2D(SfxId.CrewDown, CrewDownVolumeScale);
        }

        void OnMatchFinished(object payload)
        {
            StopBirdRoutine();
            StopAmbientBedInternal();
        }

        void OnSceneLoadStarted(object payload)
        {
            // 离开战斗场景时清干净，避免海浪/音乐泄漏到菜单
            StopBirdRoutine();
            StopAmbientBedInternal();
            StopMusic();
            _gate.Reset();
            _limiter.Reset();
            _ducker.Reset();
            _lastDuckGain = 1f;
            _lastLimiterGain = 1f;
            _dangerWarningLatched = false;

            // 新场景的监听器配置可能变化（没带 AudioListener / 后补）：复位判定与告警，
            // 让下一个探测窗重新扫场，不把上一场景的结论跨场景带过去。
            _listenerPresent = false;
            _listenerWarned = false;
        }

        // ==================================================================
        // 公开静态 API
        // ==================================================================

        /// <summary>3D 空间音播放（爆炸/命中/弹跳等）。服务不可用时返回 false。</summary>
        public static bool PlaySfx(SfxId id, Vector3 position, float volumeScale = 1f)
        {
            AudioService service = _instance;
            return service != null && service.PlayInternal(id, position, volumeScale, 1f);
        }

        /// <summary>
        /// 2D 非空间音播放（反馈/UI/结果）。**无条件强制 2D**：不设声源位置与 3D 衰减——
        /// 即使配方是 3D（如 FleshHit）也压成 2D，不会把声源钉到世界原点。
        /// 载荷没有世界坐标的战斗事件（受击/阵亡）走这里。
        /// </summary>
        public static bool PlaySfx2D(SfxId id, float volumeScale = 1f, float pitch = 1f)
        {
            AudioService service = _instance;
            return service != null && service.PlayInternal(id, Vector3.zero, volumeScale, pitch, force2D: true);
        }

        /// <summary>UI 音便捷入口（UI 层接线用；语义上等价于 2D 播放）。</summary>
        public static bool PlayUi(SfxId id, float volumeScale = 1f)
        {
            return PlaySfx2D(id, volumeScale);
        }

        /// <summary>播放/更新循环环境音（海浪/风声）。重复调用同一 id 不会叠加。</summary>
        public static bool PlayAmbient(SfxId id)
        {
            AudioService service = _instance;
            return service != null && service.StartLoop(id, 1f);
        }

        /// <summary>
        /// 起播环境底床（海浪 + 海风 + 垫底三层循环 + 鸟鸣点缀）。
        /// <c>BattleEvents.BattleStarted</c> 发布时会自动调用；菜单等无战斗场景可手动调。
        /// </summary>
        public static bool StartAmbientBed()
        {
            AudioService service = _instance;
            return service != null && service.StartAmbientBedInternal();
        }

        /// <summary>
        /// 底床混音参数（每层音量 + 鸟鸣间隔）；服务未启动时为 null。
        /// 直接改它即可调参，下一次 <c>Update</c> 节流点会生效。
        /// </summary>
        public static AmbientBedMix AmbientMix => _instance?._bedMix;

        /// <summary>设置鸟鸣点缀的触发间隔（秒）。</summary>
        public static void SetBirdInterval(double minSeconds, double maxSeconds)
        {
            _instance?._bedMix.SetBirdInterval(minSeconds, maxSeconds);
        }

        /// <summary>播放结果/背景音乐（单路，新音乐替换旧音乐）。</summary>
        public static bool PlayMusic(SfxId id)
        {
            AudioService service = _instance;
            return service != null && service.StartMusic(id);
        }

        /// <summary>停止音乐。</summary>
        public static void StopMusic()
        {
            _instance?.StopMusicInternal();
        }

        /// <summary>设置某分类音量（0–1）。已在循环播放的环境底床音量会立刻跟随。</summary>
        public static void SetVolume(AudioCategory category, float volume)
        {
            if (_instance == null)
                return;
            _instance._mixer.SetVolume(category, volume);
            _instance.ApplyLoopVolumes();
            _instance.ApplyMusicVolume();
        }

        /// <summary>读取某分类音量（服务不可用时返回默认值）。</summary>
        public static float GetVolume(AudioCategory category)
        {
            return _instance != null ? _instance._mixer.GetVolume(category) : AudioSettingsStore.DefaultVolume;
        }

        /// <summary>设置/取消某分类静音。</summary>
        public static void SetMuted(AudioCategory category, bool muted)
        {
            if (_instance == null)
                return;
            _instance._mixer.SetMuted(category, muted);
            _instance.ApplyLoopVolumes();
            _instance.ApplyMusicVolume();
        }

        /// <summary>单独保存当前音量。</summary>
        public static bool SaveVolumes()
        {
            return _instance != null && AudioSettingsStore.TrySaveFrom(_instance._mixer);
        }

        /// <summary>将当前音量合入设置面板的一次提交。</summary>
        public static void WriteVolumesTo(SaveData data)
        {
            if (_instance != null)
                AudioSettingsStore.WriteTo(data, _instance._mixer);
        }

        /// <summary>停止一次性播放池（Awake 未完成时为 no-op）。</summary>
        void StopVoicePool()
        {
            if (_voicePool == null)
                return;
            for (int i = 0; i < _voicePool.Length; i++)
            {
                if (_voicePool[i] != null)
                    _voicePool[i].Stop();
            }
        }

        // ==================================================================
        // 内部播放实现
        // ==================================================================

        /// <summary>去抖/并发占位用的单调时钟：不受 timeScale 影响，暂停时仍正确。</summary>
        double Now => Time.unscaledTimeAsDouble;

        /// <summary>
        /// 播放的内部公共路径。<paramref name="force2D"/> 为 true 时忽略配方的空间化，
        /// 强制按 2D 播（见 <see cref="ApplySpatial"/>）——2D 入口（PlaySfx2D/PlayUi）都用它。
        /// </summary>
        bool PlayInternal(SfxId id, Vector3 position, float volumeScale, float pitch, bool force2D = false)
        {
            if (!EnsureListener())
                return false;

            SfxRecipe recipe = SfxCatalog.Get(id);
            double now = Now;

            float gain = AudioBusRules.Gain(_mixer, recipe.Category, _ducker, now)
                         * recipe.DefaultVolume
                         * (volumeScale < 0f ? 0f : volumeScale);
            if (gain <= 0f)
                return false;

            // 整型 key 直存闸门字典，替代 id.ToString()（受击/爆炸高频路径避免装箱+字符串分配）。
            if (!_gate.TryAcquire((int)id, recipe.Category, now, recipe.DurationSeconds))
                return false;

            AudioClip clip = ResolveClip(id);
            if (clip == null)
                return false;

            // 高优先级冲击（爆炸）触发环境/音乐闪避；放在闸门与剪辑解析之后，
            // 被去抖/缺资产的请求不会误压背景。
            if (AudioDuckRules.TriggersDuck(id))
            {
                _ducker.Trigger(now);
                RefreshDynamicsVolumes(now);
            }

            AudioSource source = NextVoiceSource();
            ApplySpatial(source, recipe, position, force2D);

            // 变奏（第一优先级目标：消解重复感）：一次性音效每次播放抖 ±8% 音高 / ±10% 音量。
            // 循环音与音乐不抖（会在循环点跳变 / 让乐句走音），由 AudioVariation.AppliesTo 判定。
            bool vary = AudioVariation.Enabled && AudioVariation.AppliesTo(recipe.Category, recipe.Loop);
            AudioVariation.Apply(
                vary,
                (float)_variationRng.NextDouble(),
                (float)_variationRng.NextDouble(),
                pitch,
                gain,
                out float finalPitch,
                out float finalVolume);

            // 限幅在变奏之后：抖动后的最终音量也不得越过主总线上限。
            finalVolume = _limiter.Process(finalVolume, now);
            RefreshDynamicsVolumes(now);

            source.pitch = finalPitch;
            source.clip = clip;
            source.volume = finalVolume;
            source.Play();
            return true;
        }

        /// <summary>
        /// 统一的分类总线增益 = 混音器分类增益（含 Master 与静音）× 闪避增益。
        /// 所有播放入口（一次性音效/循环/音乐）都从这里取，避免各自为政。
        /// </summary>
        float BusGain(AudioCategory category, double nowSeconds)
        {
            return AudioBusRules.Gain(_mixer, category, _ducker, nowSeconds);
        }

        /// <summary>把当前动态增益写回循环层与音乐层，并同步缓存供 Update 比较。</summary>
        void RefreshDynamicsVolumes(double nowSeconds)
        {
            _lastDuckGain = _ducker.GainFor(AudioCategory.Ambient, nowSeconds);
            _lastLimiterGain = _limiter.CurrentGain;
            ApplyLoopVolumes();
            ApplyMusicVolume();
        }

        /// <summary>
        /// 按配方给声源上空间化；<paramref name="force2D"/>（2D 入口/载荷无世界坐标的事件）
        /// 优先于配方：只置 spatialBlend = 0，不设 position 与 3D 衰减距离——
        /// 否则 3D 配方从 2D 入口播放时会把声源钉在世界原点。
        /// </summary>
        void ApplySpatial(AudioSource source, SfxRecipe recipe, Vector3 position, bool force2D)
        {
            if (force2D)
            {
                source.spatialBlend = 0f;
                return;
            }

            source.spatialBlend = SpatialAudioRules.SpatialBlend(recipe.Spatial);
            if (recipe.Spatial == SpatialMode.ThreeD)
            {
                source.transform.position = position;
                source.minDistance = recipe.MinDistance;
                source.maxDistance = recipe.MaxDistance;
            }
        }

        bool StartLoop(SfxId id, float weight)
        {
            if (!EnsureListener())
                return false;

            SfxRecipe recipe = SfxCatalog.Get(id);
            if (!recipe.Loop)
                return false;

            if (_loopSources.TryGetValue(id, out LoopVoice existing)
                && existing.Source != null && existing.Source.isPlaying)
            {
                // 已在播：只更新层权重（调参时能立刻生效），不重启循环
                _loopSources[id] = new LoopVoice { Source = existing.Source, Weight = weight < 0f ? 0f : weight };
                existing.Source.volume = LoopGain(recipe, weight);
                return true;
            }

            float gain = LoopGain(recipe, weight);
            if (gain <= 0f)
                return false;

            AudioClip clip = ResolveClip(id);
            if (clip == null)
                return false;

            AudioSource source = NextLoopSource();
            if (source == null)
                return false;

            source.spatialBlend = 0f;
            source.pitch = 1f;
            source.clip = clip;
            source.loop = true;
            source.volume = gain;
            source.Play();

            _loopSources[id] = new LoopVoice { Source = source, Weight = weight < 0f ? 0f : weight };
            return true;
        }

        /// <summary>
        /// 循环源音量 = 配方默认音量 × 总线增益 × 层权重 × 镜头距离衰减。
        /// 距离衰减只作用于环境底床层（<see cref="AmbientBedRules.IsBedLayer"/>），
        /// 手动播的其它循环音不受影响。
        /// </summary>
        float LoopGain(SfxRecipe recipe, float weight)
        {
            float distanceGain = AmbientBedRules.IsBedLayer(recipe.Id) ? _ambientDistanceGain : 1f;
            float busGain = BusGain(recipe.Category, Now) * _limiter.CurrentGain;
            return AmbientBedRules.LayerVolume(
                recipe.DefaultVolume, busGain, weight, distanceGain);
        }

        /// <summary>按当前层权重/总线音量/镜头距离重算全部循环源音量（调参或镜头移动后调用）。</summary>
        void ApplyLoopVolumes()
        {
            if (_loopSources.Count == 0)
                return;

            foreach (var pair in _loopSources)
            {
                LoopVoice voice = pair.Value;
                if (voice.Source == null)
                    continue;
                voice.Source.volume = LoopGain(SfxCatalog.Get(pair.Key), voice.Weight);
            }
        }

        void StopLoop(SfxId id)
        {
            if (_loopSources.TryGetValue(id, out LoopVoice voice))
            {
                if (voice.Source != null)
                {
                    voice.Source.Stop();
                    voice.Source.clip = null;
                }
                _loopSources.Remove(id);
            }
        }

        void StopAllLoops()
        {
            if (_loopSources.Count == 0)
                return;

            var keys = new List<SfxId>(_loopSources.Keys);
            for (int i = 0; i < keys.Count; i++)
                StopLoop(keys[i]);
        }

        bool StartMusic(SfxId id)
        {
            if (!EnsureListener())
                return false;

            SfxRecipe recipe = SfxCatalog.Get(id);
            float gain = BusGain(recipe.Category, Now) * recipe.DefaultVolume * _limiter.CurrentGain;
            if (gain <= 0f)
                return false;

            AudioClip clip = ResolveClip(id);
            if (clip == null)
                return false;

            _musicSource.Stop();
            _musicSource.spatialBlend = 0f;
            _musicSource.loop = recipe.Loop;
            _musicSource.clip = clip;
            _musicSource.volume = gain > 1f ? 1f : gain;
            _musicSource.pitch = 1f;
            _musicSource.Play();

            _musicPlaying = true;
            _musicCategory = recipe.Category;
            _musicDefaultVolume = recipe.DefaultVolume;
            return true;
        }

        /// <summary>按当前总线/闪避/限幅重算正在播放的音乐音量（滑条/静音/动态变化后调用）。</summary>
        void ApplyMusicVolume()
        {
            if (!_musicPlaying || _musicSource == null)
                return;

            float gain = BusGain(_musicCategory, Now) * _musicDefaultVolume * _limiter.CurrentGain;
            if (gain < 0f) gain = 0f;
            if (gain > 1f) gain = 1f;
            _musicSource.volume = gain;
        }

        void StopMusicInternal()
        {
            _musicPlaying = false;
            if (_musicSource == null)
                return;
            _musicSource.Stop();
            _musicSource.clip = null;
        }

        // ==================================================================
        // 环境底床（海浪 + 海风 + 垫底三层循环 + 鸟鸣点缀）
        // ==================================================================

        /// <summary>
        /// 起播底床三层循环，并按镜头距离刷新衰减；随后开始鸟鸣点缀例程。
        /// 任一层因监听器未就绪/总线静音/资产缺失起不来时不影响其它层（返回是否有层成功起播），
        /// 未成功的层由 <see cref="Update"/> 的节流点重试起播（见 <see cref="RetryPendingBedLayers"/>）。
        /// </summary>
        bool StartAmbientBedInternal()
        {
            bool started = false;
            for (int i = 0; i < _bedMix.LayerCount; i++)
                started |= StartBedLayer(i);

            // _bedActive 语义 = 「底床已启用」，与是否已有层真正出声无关（首播可能全部被拒，
            // 等 Update 节流点补播成功）；鸟鸣例程只看它，与循环层的管理互不干扰。
            _bedActive = true;
            RefreshAmbientDistance();
            StartBirdRoutine();
            return started;
        }

        /// <summary>起播第 i 层；失败记入待重试（<see cref="_bedLayerPending"/>），成功后由
        /// <see cref="_loopSources"/> 正常管理（音量跟随总线/层权重/镜头距离）。</summary>
        bool StartBedLayer(int index)
        {
            if (StartLoop(_bedMix.LayerId(index), _bedMix.GetWeightAt(index)))
            {
                _bedLayerPending[index] = false;
                return true;
            }

            _bedLayerPending[index] = true;
            return false;
        }

        /// <summary>
        /// 首播被拒的底床层在 Update 节流点重试：成功即清掉待重试标记进常规管理；
        /// 一直失败也只是每 0.25s 一次字典/增益查询（资产缺失的告警在剪辑解析处只发一次，不刷屏）。
        /// </summary>
        void RetryPendingBedLayers()
        {
            for (int i = 0; i < _bedMix.LayerCount; i++)
            {
                if (_bedLayerPending[i])
                    StartBedLayer(i);
            }
        }

        void StopAmbientBedInternal()
        {
            _bedActive = false;
            for (int i = 0; i < _bedMix.LayerCount; i++)
            {
                _bedLayerPending[i] = false;
                StopLoop(_bedMix.LayerId(i));
            }

            _ambientDistanceGain = 1f;
        }

        /// <summary>
        /// 按镜头离场景中心的**水平**距离重算底床衰减（Y 不参与：镜头俯仰/抬高不应造成误衰减）。
        /// 拿不到主相机（无渲染路径的测试场景）时按满增益处理。
        /// </summary>
        void RefreshAmbientDistance()
        {
            float gain = 1f;
            Camera camera = Camera.main;
            if (camera != null)
            {
                Vector3 p = camera.transform.position;
                float distance = AmbientBedRules.CameraDistance(
                    p.x, p.z, _ambientCenter.x, _ambientCenter.z);
                gain = AmbientBedRules.DistanceGain(distance);
            }

            _ambientDistanceGain = gain;
            ApplyLoopVolumes();
        }

        void StartBirdRoutine()
        {
            if (_birdRoutine == null)
                _birdRoutine = StartCoroutine(BirdRoutine());
        }

        void StopBirdRoutine()
        {
            if (_birdRoutine != null)
            {
                StopCoroutine(_birdRoutine);
                _birdRoutine = null;
            }
        }

        /// <summary>
        /// 鸟鸣点缀：按 <see cref="AmbientBedMix"/> 配置的随机间隔触发一个变奏，
        /// 音量随镜头距离一并轻微衰减（与底床同进退）。
        /// </summary>
        IEnumerator BirdRoutine()
        {
            while (true)
            {
                double wait = _bedMix.NextBirdInterval(_ambientRng.NextDouble());
                yield return new WaitForSecondsRealtime((float)wait);

                if (!_bedActive)
                    yield break;

                SfxId variant = AudioEventMapper.SeagullVariantForRoll((float)_ambientRng.NextDouble());
                if (BusGain(AudioCategory.Ambient, Now) > 0f)
                {
                    PlayInternal(variant, Vector3.zero,
                        _bedMix.BirdVolumeScale * _ambientDistanceGain, 1f);
                }
            }
        }

        AudioSource NextVoiceSource()
        {
            AudioSource source = _voicePool[_voiceCursor];
            _voiceCursor++;
            if (_voiceCursor >= _voicePool.Length)
                _voiceCursor = 0;
            return source;
        }

        AudioSource NextLoopSource()
        {
            for (int i = 0; i < _loopPool.Length; i++)
            {
                if (!_loopPool[i].isPlaying)
                    return _loopPool[i];
            }

            // 全忙时拒绝本次起播（返回 null，调用方放弃），不偷第 0 路：
            // 偷路会顶掉正在播的循环音，而 _loopSources 里仍登记着旧 id，状态从此错位。
            if (!_loopExhaustedWarned)
            {
                _loopExhaustedWarned = true;
                global::CheckersBrawl.Core.Log.Warn("[AudioService] 循环源池（" + LoopSourceCount
                                 + " 路）全忙，本次循环音不起播（只告警一次）。");
            }
            return null;
        }

        /// <summary>
        /// 剪辑解析（变奏感知）：解析成**剪辑组**后按 id 缓存；
        /// 有多个变奏时每次播放随机取一个（与 <see cref="AudioVariation"/> 一起消解重复感）。
        /// </summary>
        AudioClip ResolveClip(SfxId id)
        {
            AudioClip[] clips = ResolveClips(id);
            if (clips == null || clips.Length == 0)
                return null;
            if (clips.Length == 1)
                return clips[0];

            return clips[_variationRng.Next(clips.Length)];
        }

        /// <summary>
        /// 剪辑组解析优先级：Resources 约定路径
        /// （主变奏 + <c>_2</c>/<c>_3</c>… 变奏，见 <see cref="Game2AudioAssets.TargetFileNames"/>）
        /// → 运行时合成回退。结果（含空数组）会缓存，避免每次播放都查找。
        /// </summary>
        AudioClip[] ResolveClips(SfxId id)
        {
            if (_clips.TryGetValue(id, out AudioClip[] cached))
                return cached;

            string[] names = Game2AudioAssets.TargetFileNames(id);
            var resolved = new List<AudioClip>(names.Length);

            for (int i = 0; i < names.Length; i++)
            {
                AudioClip clip = Resources.Load<AudioClip>(ResourcesPrefix + names[i]);
                if (clip != null)
                    resolved.Add(clip);
            }

            // 搬运登记的 id 有变奏没解析到 → 多半是资产没拷全，早点告警（否则只是少几个变奏，静默无声）
            if (Game2AudioAssets.IsPorted(id) && resolved.Count < names.Length)
            {
                global::CheckersBrawl.Core.Log.Warn("[AudioService] " + id + " 的变奏资产缺 " + (names.Length - resolved.Count)
                                 + "/" + names.Length + " 个（已解析到的变奏仍会播放）；"
                                 + "请跑 CheckersBrawl/音频/生成程序化音频资产（幂等）或检查 Resources/CheckersBrawlAudio。");
            }

            // 声音内容已清空（Resources/CheckersBrawlAudio 的 wav 全部移除）：wav 缺失时
            // 不再走运行时合成回退——合成音也是被清掉的内容。恢复声音时删掉本守卫即可。
            if (resolved.Count == 0)
            {
                AudioClip[] none = new AudioClip[0];
                _clips[id] = none;
                return none;
            }

            AudioClip[] result = resolved.ToArray();
            _clips[id] = result;
            return result;
        }

        /// <summary>
        /// 运行时合成回退：用 <c>AudioClip.Create</c> 现场生成 PCM。
        /// 与离线 wav 资产同源（都走 <see cref="SynthRenderer"/>），因此两条路出声一致。
        /// </summary>
        AudioClip BuildRuntimeClip(SfxId id)
        {
            // 纯外部素材（如底床垫底）没有合成实现：资产缺失就静音，而不是回落成别的音色
            if (!SynthRenderer.CanRender(id))
            {
                global::CheckersBrawl.Core.Log.Warn("[AudioService] " + id + " 是外部搬运素材且资产缺失，本次静音（无合成回退）。");
                return null;
            }

            try
            {
                float[] pcm = SynthRenderer.CreateRuntimeClipBody(id, out int sampleRate, out int channels);
                if (pcm == null || pcm.Length == 0 || channels <= 0)
                    return null;

                AudioClip clip = AudioClip.Create(
                    SfxCatalog.AssetFileName(id), pcm.Length / channels, channels, sampleRate, false);
                clip.SetData(pcm, 0);
                // 非 AssetDatabase 资产，Unity 不会替我们卸载：登记下来，OnDestroy 统一销毁。
                _synthClips.Add(clip);
                return clip;
            }
            catch (Exception e)
            {
                global::CheckersBrawl.Core.Log.Error("[AudioService] 运行时合成失败 " + id + ": " + e.Message);
                return null;
            }
        }

        // ==================================================================
        // AudioListener 容错
        // ==================================================================

        /// <summary>
        /// 没有 AudioListener 时：只告警一次、跳过本次播放、不抛异常。
        /// 找到后缓存判定直接放行；未命中则按 <see cref="ListenerProbeRetrySeconds"/> 限频重扫——
        /// 爆炸多目标同帧结算会连续走播放路径，逐次 <c>FindObjectOfType</c> 全场扫描是纯浪费，
        /// 而"后补监听器立即恢复发声"的兜底语义保留（延迟至多一个间隔）。
        /// </summary>
        bool EnsureListener()
        {
            if (_listenerPresent)
                return true;

            double now = Now;
            if (now < _nextListenerProbeTime)
                return false;

            _nextListenerProbeTime = now + ListenerProbeRetrySeconds;
            _listenerPresent = FindObjectOfType<AudioListener>() != null;
            _listenerCheckDone = true;

            if (!_listenerPresent && !_listenerWarned)
            {
                _listenerWarned = true;
                global::CheckersBrawl.Core.Log.Warn("[AudioService] 当前场景没有 AudioListener，音频将不发声（仅告警一次）。");
            }

            return _listenerPresent;
        }

        /// <summary>供测试/诊断：是否已确认存在监听器。</summary>
        public bool ListenerPresent => _listenerPresent;

        /// <summary>供诊断：监听器检查是否执行过。</summary>
        public bool ListenerCheckDone => _listenerCheckDone;
    }
}
