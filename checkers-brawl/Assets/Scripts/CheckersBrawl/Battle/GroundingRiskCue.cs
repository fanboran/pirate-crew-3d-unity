using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Battle
{
    /// <summary>局部脚边标：只读交互和实地，绝不改变动作、碰撞、相机或可选物件。</summary>
    [DefaultExecutionOrder(510)]
    public sealed class GroundingRiskCue : MonoBehaviour
    {
        const int WorldOverlayLayer = 31;
        static readonly Color32 Ink = new Color32(27, 22, 32, 215);
        static readonly Color32 Coral = new Color32(251, 126, 109, 239);
        static readonly Color32 Amber = new Color32(248, 193, 115, 230);
        readonly List<Vector3> _vertices = new List<Vector3>(100);
        readonly List<Color32> _colors = new List<Color32>(100);
        readonly List<int> _indices = new List<int>(160);
        readonly Probe _standing = new Probe();
        readonly Probe _landing = new Probe();

        BattleInteractionController _input;
        BattleController _battle;
        BattleCameraDriver _driver;
        Camera _camera;
        Mesh _mesh;
        MeshRenderer _renderer;
        Material _material;
        bool _materialChecked;
        GroundingEdge? _builtStanding, _builtLanding;
        bool _standingInk, _landingInk;
        float _meshVerifiedUntil;

        /// <summary>只报告实际已画世界标，不将不可见、只算出候选的方向报成可见证据。</summary>
        public GroundingEdge? DisplayedStanding { get; private set; }
        public GroundingEdge? DisplayedLanding { get; private set; }

        internal static void Attach(BattleInteractionController input, BattleController battle,
            Camera camera, BattleCameraDriver driver)
        {
            if (input == null || battle == null || camera == null) return;
            var root = new GameObject("GroundingRiskCue · 脚边提示");
            root.layer = WorldOverlayLayer;
            root.transform.SetParent(input.transform, false);
            var cue = root.AddComponent<GroundingRiskCue>();
            cue._input = input;
            cue._battle = battle;
            cue._camera = camera;
            cue._driver = driver;
        }

        void LateUpdate()
        {
            DisplayedStanding = null;
            DisplayedLanding = null;
            CrewBase crew = _input != null ? _input.SelectedCharacter : null;
            bool control = _battle != null && _battle.CurrentTeam != null && _battle.CurrentTeam.AiControlled == false &&
                !_battle.CurrentTeam.IsTurnComplete && crew != null && crew.Alive && crew.IsGrounded &&
                crew.TeamIndex == _battle.CurrentTeam.TeamIndex && _battle.CurrentTeam.SelectedCharacter == crew &&
                (crew.CurrentAction.CanThrow || crew.CurrentAction.CanShoot) && !crew.IsMoving(.0625f);
            bool hidden = _input == null || !_input.isActiveAndEnabled || _camera == null || !_camera.enabled ||
                BattlePause.IsPaused || BattleUiBridge.ConfirmDialogOpen || (_driver != null && _driver.OverviewActive) ||
                (_battle != null && (_battle.IsMatchOver || _battle.Supplies?.Busy == true));
            if (!GroundingCueRules.Allows(_input != null ? _input.State : InteractionState.FreeCamera,
                    _input != null && _input.OperationIsWeapon, control, hidden))
            {
                Hide();
                return;
            }

            bool shootingView = _input.IsOperationActive;
            Vector3 half = crew.WorldHalfExtents;
            Vector3 foot = crew.PhysicsCenter - Vector3.up * half.y;
            BallisticHit aim = shootingView ? _input.AimImpactHit : BallisticHit.None;
            bool standingInView = InView(foot);
            bool aimInView = shootingView && !_input.AimPathObstructed && !_input.AimTargetClamped &&
                _input.AimFlightSeconds > 0f && aim.Kind == BallisticHitKind.Floor && aim.Normal.y >= .63f &&
                (aim.SurfacePoint - foot).sqrMagnitude > 3.24f && InView(aim.SurfacePoint);
            if (!standingInView && !aimInView)
            {
                Hide();
                return;
            }

            BattlePhysicsWorld world = _battle.PhysicsWorld;
            float now = Time.unscaledTime;
            GroundingEdge? standing = standingInView &&
                _standing.Read(world, foot, half, crew.CrewId, now, out var edge) && CanSeeMark(world, edge)
                ? edge : (GroundingEdge?)null;
            GroundingEdge? landing = aimInView &&
                _landing.Read(world, aim.SurfacePoint, half, crew.CrewId, now, out var target) && CanSeeMark(world, target)
                ? target : (GroundingEdge?)null;
            if (!standing.HasValue && !landing.HasValue)
            {
                Hide();
                return;
            }

            // View gates refresh every frame; expensive support probes for vertices run only when the
            // geometry changes or the sampled collision floor revalidates (moving/collapsing stages).
            if (!Same(standing, _builtStanding) || !Same(landing, _builtLanding) ||
                now >= _meshVerifiedUntil)
            {
                _vertices.Clear();
                _colors.Clear();
                _indices.Clear();
                _standingInk = standing.HasValue && AddMark(world, standing.Value, predicted: false);
                _landingInk = landing.HasValue && AddMark(world, landing.Value, predicted: true);
                _builtStanding = standing;
                _builtLanding = landing;
                _meshVerifiedUntil = now + .14f;
                if (_indices.Count == 0 || !EnsureView())
                {
                    Hide();
                    return;
                }
                _mesh.Clear();
                _mesh.SetVertices(_vertices);
                _mesh.SetColors(_colors);
                _mesh.SetTriangles(_indices, 0);
                _mesh.RecalculateBounds();
            }
            DisplayedStanding = _standingInk ? standing : null;
            DisplayedLanding = _landingInk ? landing : null;
            if (_renderer != null) _renderer.enabled = DisplayedStanding.HasValue || DisplayedLanding.HasValue;
        }

        bool InView(Vector3 worldPoint) =>
            GroundingCueRules.InPlayViewport(_camera.WorldToViewportPoint(worldPoint));

        bool VisibleSurface(BattlePhysicsWorld world, Vector3 at)
        {
            Vector3 origin = _camera.transform.position;
            Vector3 delta = at - origin;
            float distance = delta.magnitude;
            // Conservative geometric occlusion plus depth test. No warning through roofs or scenery.
            return distance > .10f && !world.TerrainCollision.Raycast(origin, delta / distance,
                Mathf.Max(0f, distance - .09f), out _);
        }

        bool CanSeeMark(BattlePhysicsWorld world, in GroundingEdge edge)
        {
            Vector3 middle = MarkCenter(edge) + Vector3.up * GroundingCueRules.SurfaceLift;
            return InView(middle) && VisibleSurface(world, middle);
        }

        static bool Same(GroundingEdge? a, GroundingEdge? b)
        {
            if (!a.HasValue || !b.HasValue) return a.HasValue == b.HasValue;
            var first = a.Value;
            var second = b.Value;
            return first.Kind == second.Kind && first.Outward == second.Outward &&
                Mathf.Abs(first.Distance - second.Distance) < .012f && (first.Foot - second.Foot).sqrMagnitude < .00015f;
        }

        static Vector3 MarkCenter(in GroundingEdge edge) =>
            edge.Foot + edge.Outward * Mathf.Clamp(edge.Distance - .30f, .035f, edge.Distance);

        bool AddMark(BattlePhysicsWorld world, in GroundingEdge edge, bool predicted)
        {
            Vector3 outward = edge.Outward;
            Vector3 side = Vector3.Cross(Vector3.up, outward);
            Vector3 middle = MarkCenter(edge);
            if (!GroundingCueRules.TryMatchSurface(world, middle, edge.Foot.y, .25f, out middle))
                return false;
            middle.y += GroundingCueRules.SurfaceLift;

            int count = _indices.Count;
            bool shelf = edge.Kind == GroundingEdgeKind.LowerLanding;
            Color32 paint = shelf ? Amber : Coral;
            Color32 outline = Ink;
            if (predicted)
            {
                paint.a = (byte)(paint.a * .65f);
                outline.a = (byte)(outline.a * .68f);
            }

            // Water/limit: two outward-facing bracket corners. Lower floor: a dashed single lip.
            // Different silhouettes as well as colors; projected marker is lighter, not an extra range circle.
            if (shelf)
            {
                Stripe(world, middle, outward, side, -.45f, -.22f, -.02f, .032f, outline, paint);
                Stripe(world, middle, outward, side, -.10f, .10f, -.02f, .032f, outline, paint);
                Stripe(world, middle, outward, side, .22f, .45f, -.02f, .032f, outline, paint);
            }
            else
            {
                Stripe(world, middle, outward, side, -.47f, -.15f, -.02f, .043f, outline, paint);
                Stripe(world, middle, outward, side, .15f, .47f, -.02f, .043f, outline, paint);
                Stripe(world, middle, outward, side, -.47f, -.41f, -.16f, -.01f, outline, paint);
                Stripe(world, middle, outward, side, .41f, .47f, -.16f, -.01f, outline, paint);
            }
            return _indices.Count > count;
        }

        // Form a thin, pixel-colored stripe with ink outline. Each quad must be supported on the same height band.
        void Stripe(BattlePhysicsWorld world, Vector3 at, Vector3 outward, Vector3 side,
            float left, float right, float inside, float outside, Color32 outline, Color32 paint)
        {
            const float stroke = .019f;
            if (!Quad(world, at, outward, side, left, right, inside, outside, .050f, paint))
                return;
            Quad(world, at, outward, side, left - stroke, right + stroke, inside - stroke, inside, .039f, outline);
            Quad(world, at, outward, side, left - stroke, right + stroke, outside, outside + stroke, .039f, outline);
            Quad(world, at, outward, side, left - stroke, left, inside, outside, .039f, outline);
            Quad(world, at, outward, side, right, right + stroke, inside, outside, .039f, outline);
        }

        bool Quad(BattlePhysicsWorld world, Vector3 at, Vector3 outward, Vector3 side,
            float left, float right, float inside, float outside, float lift, Color32 color)
        {
            Vector3 a = at + side * left + outward * inside;
            Vector3 b = at + side * left + outward * outside;
            Vector3 c = at + side * right + outward * outside;
            Vector3 d = at + side * right + outward * inside;
            float height = at.y - GroundingCueRules.SurfaceLift;
            if (!GroundingCueRules.TryMatchSurface(world, a, height, .22f, out a) ||
                !GroundingCueRules.TryMatchSurface(world, b, height, .22f, out b) ||
                !GroundingCueRules.TryMatchSurface(world, c, height, .22f, out c) ||
                !GroundingCueRules.TryMatchSurface(world, d, height, .22f, out d))
                return false;
            Vector3 up = Vector3.up * lift;
            int n = _vertices.Count;
            _vertices.Add(transform.InverseTransformPoint(a + up));
            _vertices.Add(transform.InverseTransformPoint(b + up));
            _vertices.Add(transform.InverseTransformPoint(c + up));
            _vertices.Add(transform.InverseTransformPoint(d + up));
            for (int i = 0; i < 4; i++) _colors.Add(color);
            _indices.Add(n); _indices.Add(n + 1); _indices.Add(n + 2);
            _indices.Add(n); _indices.Add(n + 2); _indices.Add(n + 3);
            return true;
        }

        bool EnsureView()
        {
            if (_materialChecked) return _material != null;
            _materialChecked = true;
            _material = PixelartMaterialFactory.CreateTransparentUnlit("GroundingCueDepthInk", Color.white, true);
            if (_material == null) return false;
            // Keep the world hint behind the default transparent trajectory and HUD.
            _material.renderQueue = (int)RenderQueue.Transparent - 5;
            _mesh = new Mesh { name = "GroundingCueLocalMarks" };
            _mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            return true;
        }

        void Hide()
        {
            DisplayedStanding = null;
            DisplayedLanding = null;
            if (_renderer != null) _renderer.enabled = false;
        }

        void OnDisable() => Hide();

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }

        sealed class Probe
        {
            Vector3 _anchor;
            int _crew = int.MinValue;
            float _recheck, _next;
            bool _found;
            GroundingEdge _edge;

            internal bool Read(BattlePhysicsWorld world, Vector3 foot, Vector3 half, int crew,
                float now, out GroundingEdge edge)
            {
                edge = default;
                bool shifted = crew != _crew || (foot - _anchor).sqrMagnitude > .037f;
                if (shifted && now < _next) return false; // No lingering warning on a moved aim point.
                if (shifted || now >= _recheck)
                {
                    _anchor = foot;
                    _crew = crew;
                    _next = now + .082f;
                    _recheck = now + .17f; // moving or collapsing terrain can change at a static point
                    _found = GroundingCueRules.TryFind(world, foot, half, out _edge);
                }
                if (!_found) return false;
                edge = _edge;
                return true;
            }
        }
    }
}
