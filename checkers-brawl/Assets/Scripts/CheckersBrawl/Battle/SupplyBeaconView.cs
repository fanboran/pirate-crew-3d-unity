using CheckersBrawl.Rendering.PostLine;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>空投在场上的 3D 演出。位置、领取时机与奖励完全由调用者决定。</summary>
    [DisallowMultipleComponent]
    public sealed partial class SupplyBeaconView : MonoBehaviour
    {
        /// <summary>生成到第一次触地的表现时长；不是领取、物理或回合规则。</summary>
        public const float DescentSeconds = 0.90f;
        /// <summary>触发至壳体退场的表现时长；物理箱可在整段内被推走。</summary>
        public const float RevealSeconds = 0.66f;
        const float CloseSeconds = 0.19f;
        const float FloorGap = 0.012f;

        enum Pose { Descending, Landed, Open, Closing, Gone }
        Pose _pose;
        float _age;
        float _hoodOffset;
        float _yaw;
        Transform _payload;
        GameObject _closed, _open, _hood;
        Color32 _signal;
        Vector3 _closePosition;
        Vector3 _closeScale;

        /// <summary>在确定的地表中心生成表现；没有碰撞体、触发器、可交互层或奖励逻辑。</summary>
        public static SupplyBeaconView Spawn(Vector3 floor, int levelNumber)
        {
            var host = new GameObject(nameof(SupplyBeaconView));
            host.transform.position = floor;
            var view = host.AddComponent<SupplyBeaconView>();
            view.Setup(levelNumber);
            return view;
        }

        /// <summary>按物理箱的世界底心走，包括开锁后被撞飞或跌落的这段时间。</summary>
        public void FollowFloor(Vector3 worldFloor) => transform.position = worldFloor;

        /// <summary>战斗决定触达时，壳体在其当前物理位置解封、自退。可以重复调用，不重放。</summary>
        public void Reveal()
        {
            if (_payload == null || _pose == Pose.Open || _pose == Pose.Closing || _pose == Pose.Gone)
                return;
            _pose = Pose.Open;
            _age = 0f;
            SetHood(false);
            DrawPose();
        }

        /// <summary>撤回未领空投；已开始的解封动画不被常规清理打断。</summary>
        public void Dismiss()
        {
            if (_payload == null || _pose == Pose.Open || _pose == Pose.Closing || _pose == Pose.Gone)
                return;
            _closePosition = _payload.localPosition;
            _closeScale = _payload.localScale;
            _pose = Pose.Closing;
            _age = 0f;
        }

        void Setup(int levelNumber)
        {
            var shell = LookFor(levelNumber, out _signal, out _yaw);
            _payload = new GameObject("空投舱 · 3D").transform;
            _payload.SetParent(transform, false);
            _payload.localRotation = Quaternion.Euler(0f, _yaw, 0f);
            _payload.gameObject.AddComponent<OutlineGroup>();
            var art = Resources.Load<SupplyBeaconViewArt>(SupplyBeaconViewArt.ResourceKey);
            if (art != null)
            {
                if (art.Prefab(shell, false) == null || art.Prefab(shell, true) == null)
                {
                    Debug.LogError("[SupplyBeaconView] 空投壳体资源不全，改用陶壳。");
                    shell = SupplyBeaconViewArt.Shell.Ceramic;
                }
                _closed = CloneModel(art.Prefab(shell, false));
                _open = CloneModel(art.Prefab(shell, true));
                FitOpenFootprint(_closed, _open);
                SetVisible(_open, false);
                _hood = CloneModel(art.Canopy);
                if (_closed != null)
                {
                    var renderer = _closed.GetComponentInChildren<MeshRenderer>(true);
                    _hoodOffset = renderer == null ? 0.65f : renderer.bounds.max.y - transform.position.y - 0.04f;
                }
            }
            else
            {
                Debug.LogError("[SupplyBeaconView] Resources 缺少空投表演资产，保留落点标记。");
            }
            InitSignals();
            DrawPose();
        }

        // 盖片张开的读形用纵向行程；横向不超过带碰撞的闭壳包络，避免把触箱者扫进壳里。
        void FitOpenFootprint(GameObject closed, GameObject open)
        {
            if (closed == null || open == null) return;
            var lid = open.GetComponentInChildren<MeshRenderer>();
            var shell = closed.GetComponentInChildren<MeshRenderer>();
            if (lid == null || shell == null) return;
            var origin = transform.position;
            var outer = shell.bounds;
            var opened = lid.bounds;
            float x = RadiusOnAxis(outer.min.x, outer.max.x, origin.x) /
                Mathf.Max(.001f, RadiusOnAxis(opened.min.x, opened.max.x, origin.x));
            float z = RadiusOnAxis(outer.min.z, outer.max.z, origin.z) /
                Mathf.Max(.001f, RadiusOnAxis(opened.min.z, opened.max.z, origin.z));
            float width = Mathf.Min(1f, Mathf.Min(x, z) * .96f);
            open.transform.localScale = new Vector3(width, 1f, width);
        }

        static float RadiusOnAxis(float low, float high, float origin) =>
            Mathf.Max(Mathf.Abs(low - origin), Mathf.Abs(high - origin));

        GameObject CloneModel(GameObject source)
        {
            if (source == null)
                return null;
            var model = Instantiate(source, _payload, false);
            // 预制只有网格。之后换资产时也不能让美术层意外拦到棋子或射线。
            foreach (var body in model.GetComponentsInChildren<Rigidbody>(true))
            {
                body.isKinematic = true;
                body.detectCollisions = false;
            }
            foreach (var collider in model.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            return model;
        }

        void Update()
        {
            if (_payload == null)
                return;
            // 壳体和有碰撞的箱体同一时间轴；暂停不能留下已看不见但仍占位的箱。
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;
            _age += dt;
            if (_pose == Pose.Descending && _age >= DescentSeconds)
            {
                _pose = Pose.Landed;
                _age -= DescentSeconds;
            }
            if ((_pose == Pose.Open && _age >= RevealSeconds) ||
                (_pose == Pose.Closing && _age >= CloseSeconds))
            {
                _pose = Pose.Gone;
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
            DrawPose();
        }

        void DrawPose()
        {
            switch (_pose)
            {
                case Pose.Descending:
                {
                    float t = Mathf.Clamp01(_age / DescentSeconds);
                    float fall = 1f - Smooth(t);
                    _payload.localPosition =
                        new Vector3(0.55f * fall, 5.1f * fall + FloorGap, -0.36f * fall);
                    _payload.localRotation =
                        Quaternion.Euler(4f * fall, _yaw + 12f * fall, -11f * fall);
                    _payload.localScale = Vector3.one;
                    SetHood(true,
                        new Vector3(0f, _hoodOffset, 0f),
                        Quaternion.Euler(0f, 8f * fall, 10f * fall),
                        0.85f + 0.15f * Smooth(t * 2f));
                    DrawSignals(t, -1f, -1f);
                    break;
                }
                case Pose.Landed:
                {
                    // 壳体触地回弹，伞盖先卸张力再收拢离开；待领时模型保持密封。
                    float t = _age / 0.30f;
                    float squash = t < 1f ? Mathf.Sin(t * Mathf.PI * 2f) * (1f - t) * 0.18f : 0f;
                    _payload.localPosition = Vector3.up * FloorGap;
                    _payload.localRotation = Quaternion.Euler(0f, _yaw, 0f);
                    _payload.localScale = new Vector3(1f + squash * 0.25f, 1f - squash, 1f + squash * 0.25f);
                    float pack = Smooth(_age / 0.31f);
                    SetHood(_age < 0.31f, new Vector3(pack * 0.38f, _hoodOffset + pack * 0.44f, 0f),
                        Quaternion.Euler(0f, -20f * pack, 36f * pack), Mathf.Lerp(1f, 0.02f, pack));
                    DrawSignals(1f, _age, -1f);
                    break;
                }
                case Pose.Open:
                {
                    float t = _age / RevealSeconds;
                    const float unlock = .16f;
                    bool opened = t >= unlock && _open != null;
                    float lift = Smooth((t - unlock) / .24f);
                    float fold = Smooth((t - .65f) / .35f);
                    SetVisible(_closed, !opened);
                    SetVisible(_open, opened);
                    // 锁扣先收紧，盖片沿上方揭开，空腔停一拍再回收；物品只在领取人头顶出现。
                    float height = opened ? Mathf.Lerp(.76f, 1.07f, lift) : Mathf.Lerp(1f, .80f, Smooth(t / unlock));
                    float shrink = Mathf.Lerp(1f, .012f, fold);
                    _payload.localPosition = new Vector3(0f,
                        FloorGap + .15f * Mathf.Sin(lift * Mathf.PI) + fold * .20f, 0f);
                    _payload.localRotation = Quaternion.Euler(0f, _yaw, 0f);
                    _payload.localScale = new Vector3(shrink, shrink * height, shrink);
                    DrawSignals(1f, -1f, Mathf.Clamp01((t - unlock * .65f) / (1f - unlock * .65f)));
                    break;
                }
                case Pose.Closing:
                {
                    float t = Smooth(_age / CloseSeconds);
                    _payload.localPosition = _closePosition + Vector3.up * (0.32f * t);
                    _payload.localScale = _closeScale * (1f - t);
                    DrawSignals(-1f, -1f, t);
                    break;
                }
            }
        }

        void SetHood(bool visible, Vector3 position = default, Quaternion rotation = default, float scale = 1f)
        {
            if (_hood == null)
                return;
            if (visible)
            {
                _hood.transform.localPosition = position;
                _hood.transform.localRotation = rotation;
                _hood.transform.localScale = Vector3.one * scale;
            }
            SetVisible(_hood, visible);
        }

        static void SetVisible(GameObject item, bool visible)
        {
            if (item != null && item.activeSelf != visible)
                item.SetActive(visible);
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static SupplyBeaconViewArt.Shell LookFor(int levelNumber, out Color32 signal, out float yaw)
        {
            yaw = 16f;
            switch (levelNumber)
            {
                case 5: // 熔日天炉：冷青落点与高亮热流错开。
                    signal = new Color32(129, 249, 255, 255);
                    return SupplyBeaconViewArt.Shell.Ceramic;
                case 6: // 极夜星仪：厚冰颌是本地轮廓，暖色在雪地上可辨。
                    signal = new Color32(255, 185, 110, 255);
                    yaw = 36f;
                    return SupplyBeaconViewArt.Shell.Ice;
                case 7: // 零号交换机：薄荷壳保留，提示不与满地浅绿撞色。
                    signal = new Color32(210, 175, 255, 255);
                    yaw = 25f;
                    return SupplyBeaconViewArt.Shell.Matrix;
                case 8: // 千嶂飞练：黑白墨色间只留少量暖信号。
                    signal = new Color32(255, 204, 117, 255);
                    return SupplyBeaconViewArt.Shell.Ceramic;
                case 9: // 飞轮总装厂：机件对应矩阵折翼，冷白蓝区别黄黑工位。
                    signal = new Color32(163, 226, 255, 255);
                    yaw = -14f;
                    return SupplyBeaconViewArt.Shell.Matrix;
                case 11: // 沙地：深釉底与冷色标记共同落在亮砂上。
                    signal = new Color32(190, 208, 255, 255);
                    return SupplyBeaconViewArt.Shell.Ceramic;
                default: // 云端漫步及未知关以暗边、白芯与异色提示维持识别。
                    signal = new Color32(147, 246, 218, 255);
                    return SupplyBeaconViewArt.Shell.Ceramic;
            }
        }
    }
}
