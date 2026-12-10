using System;
using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;
using Object = UnityEngine.Object;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 炽沙风蚀台（Blender 雅丹砂岩群岛 + 交互式高度场沙痕缓冲）：
    /// 遵循雪沙交互高度场算法：以世界空间正交 RenderTexture 缓冲记录棋子跳跃落坑/着地推沙环、
    /// 受击/落定滑沙拖沟与雕刻滚石滚过的实时压痕（R）、侧推浅金沙棱（G）与风蚀缓平（B），
    /// 经有限差分扰动法线、压暗槽底高度场 AO，驱动所有沙面真实随交互留痕。
    /// </summary>
    public sealed class DesertSandseaDemo : MotifDemoBase
    {
        const string SandShader = "CheckersBrawl/PixelSandSea";
        const string StampShader = "Hidden/CheckersBrawl/PixelSandDeformStamp";
        const int DeformResolution = 512;
        const float BoulderRadius = 0.24f;
        const float PrewarmDuration = 2.10f;
        const float PrewarmStep = 0.06f;

        static readonly int ModeId = Shader.PropertyToID("_Mode");
        static readonly int MidColorId = Shader.PropertyToID("_MidColor");
        static readonly int ShadeColorId = Shader.PropertyToID("_ShadeColor");
        static readonly int FreshColorId = Shader.PropertyToID("_FreshColor");
        static readonly int DampColorId = Shader.PropertyToID("_DampColor");
        static readonly int GlintColorId = Shader.PropertyToID("_GlintColor");
        static readonly int SandSeaYId = Shader.PropertyToID("_SandSeaY");
        static readonly int ScratchStrengthId = Shader.PropertyToID("_ScratchStrength");

        static readonly int SandDeformTexId = Shader.PropertyToID("_SandDeformTex");
        static readonly int SandDeformBoundsId = Shader.PropertyToID("_SandDeformBounds");
        static readonly int DeformBoundsId = Shader.PropertyToID("_DeformBounds");
        static readonly int WindDecayId = Shader.PropertyToID("_WindDecay");
        static readonly int FreshDecayId = Shader.PropertyToID("_FreshDecay");
        static readonly int StampCountId = Shader.PropertyToID("_StampCount");
        static readonly int StampsId = Shader.PropertyToID("_Stamps");
        static readonly int StampVelId = Shader.PropertyToID("_StampVel");

        readonly List<MotifLabMeshUtil.BillboardParticle> _dust = new List<MotifLabMeshUtil.BillboardParticle>(56);
        readonly List<Vector3> _verts = new List<Vector3>(256);
        readonly List<Color32> _colors = new List<Color32>(256);
        readonly List<int> _tris = new List<int>(384);

        readonly Vector4[] _stampBuffer = new Vector4[10];
        readonly Vector4[] _stampVelBuffer = new Vector4[10];
        int _pendingStampCount;

        GameObject _sourceModel;
        Transform _mainCap;
        Transform _westCap;
        Transform _boulderTransform;
        Transform _blueCrew;
        Transform _redCrew;

        Vector3 _mainCenter;
        Vector3 _westCenter;
        Vector3 _deckForward;   // points from arch ruin toward open sunny battle sand on MesaMain
        Vector3 _deckRight;
        Vector3 _westWalkAxis;

        Vector2 _lastBoulderPosXZ;
        Vector2 _lastBluePosXZ;
        Vector2 _lastRedPosXZ;
        bool _blueWasAirborne;
        bool _redWasAirborne;
        Quaternion _boulderSpin = Quaternion.identity;

        RenderTexture _deformRtA;
        RenderTexture _deformRtB;
        Material _stampMat;
        Vector4 _deformBounds = new Vector4(-9f, -7f, 18f, 14f);

        Mesh _dustMesh;
        float _sandstormBoost;
        float _lastSimTime;
        bool _isPrewarming;

        public override string Id => "desert-sandsea";

        public override void SetSourceModel(GameObject model)
        {
            _sourceModel = model;
        }

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#E5BB74"),
            AmbientColor = Hex("#835E3A"),
            SunColor = Hex("#FFF4D8"),
            SunIntensity = 1.25f,
            SunEuler = new Vector3(60f, 132f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.15f, 0.88f, 0.05f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 15.2f,
        };

        protected override void OnBuild()
        {
            _dust.Clear();
            _sandstormBoost = 0f;
            _lastSimTime = 0f;
            _mainCap = null;
            _westCap = null;
            _boulderTransform = null;
            _blueCrew = null;
            _redCrew = null;

            InitDeformTargets();

            // 1. Restore praised original golden wind-rippled desert sand sea palette (shader defaults)
            Material sandSeaMat = MotifLabMeshUtil.LoadShaderMaterial(SandShader, "Desert_SandSeaMat", CreatedAssets);
            if (sandSeaMat != null)
            {
                sandSeaMat.SetFloat(ModeId, 0f);
                sandSeaMat.SetFloat(MaterialProps.NoOutline, 1f);
                sandSeaMat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeOff);
                sandSeaMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            Mesh seaMesh = MotifLabMeshUtil.BuildHorizontalPlaneMesh("DesertSea_Mesh", 80f, 80f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "DesertSandSea", seaMesh, sandSeaMat,
                new Vector3(0f, -0.35f, 0f), Quaternion.identity, CreatedAssets,
                castShadows: false, receiveShadows: true);

            // 2. Blender-modeled Yardang desert archipelago & rolling carved boulder
            Dictionary<string, Material> slotMaterials = BuildSlotMaterials();
            Transform mainRuin = null;
            Transform eastCap = null;
            if (_sourceModel != null)
            {
                GameObject modelRoot = Object.Instantiate(_sourceModel, Root, false);
                modelRoot.name = "DesertSandsea_BlenderKit";
                ConfigureKitHierarchy(
                    modelRoot.transform,
                    slotMaterials,
                    out _mainCap,
                    out _westCap,
                    out eastCap,
                    out mainRuin,
                    out _boulderTransform);
            }

            _mainCenter = GetWorldBoundsCenter(_mainCap, new Vector3(0f, 1.05f, 0f));
            _westCenter = GetWorldBoundsCenter(_westCap, new Vector3(4.5f, 2.00f, -1.2f));
            Vector3 ruinCenter = GetWorldBoundsCenter(mainRuin, _mainCenter + new Vector3(0f, 0f, -1f));

            Vector3 away = _mainCenter - ruinCenter;
            away.y = 0f;
            _deckForward = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            _deckRight = new Vector3(-_deckForward.z, 0f, _deckForward.x);

            Vector3 westTowardMain = _mainCenter - _westCenter;
            westTowardMain.y = 0f;
            Vector3 westFwd = westTowardMain.sqrMagnitude > 1e-4f ? westTowardMain.normalized : Vector3.right;
            _westWalkAxis = new Vector3(-westFwd.z, 0f, westFwd.x);

            Bounds allSandBounds = new Bounds(_mainCenter, Vector3.one * 2f);
            if (_mainCap != null && _mainCap.TryGetComponent<MeshRenderer>(out var mrMain)) allSandBounds.Encapsulate(mrMain.bounds);
            if (_westCap != null && _westCap.TryGetComponent<MeshRenderer>(out var mrWest)) allSandBounds.Encapsulate(mrWest.bounds);
            if (eastCap != null && eastCap.TryGetComponent<MeshRenderer>(out var mrEast)) allSandBounds.Encapsulate(mrEast.bounds);
            allSandBounds.Expand(new Vector3(2.4f, 0f, 2.4f));
            _deformBounds = new Vector4(
                allSandBounds.min.x,
                allSandBounds.min.z,
                Mathf.Max(14f, allSandBounds.size.x),
                Mathf.Max(12f, allSandBounds.size.z));
            Shader.SetGlobalVector(SandDeformBoundsId, _deformBounds);

            // 3. Legless chess-piece units + rolling stone prop interacting physically with sand
            EvalBlueHopState(0f, out Vector3 blueStart, out _, out _, out _);
            GameObject blueGo = MotifLabMeshUtil.SpawnCrewProxy(Root, "Desert_CrewBlue", isRedTeam: false,
                blueStart, 0f, CreatedAssets);
            _blueCrew = blueGo.transform;

            EvalRedHopState(0f, out Vector3 redStart, out _, out _, out _);
            GameObject redGo = MotifLabMeshUtil.SpawnCrewProxy(Root, "Desert_CrewRed", isRedTeam: true,
                redStart, 0f, CreatedAssets);
            _redCrew = redGo.transform;

            // 4. Layered blowing desert wind-sand streaks & grains sweeping across full 45-deg viewport
            _dustMesh = MotifLabMeshUtil.CreateParticleMesh(Root, "DesertWindDust", CreatedAssets);
            var rng = new System.Random(20261213);
            for (int i = 0; i < 88; i++)
            {
                bool isStreak = i < 56;
                bool pale = rng.NextDouble() < 0.64;
                float period = 2.7f + (float)rng.NextDouble() * 1.1f;
                float speed = isStreak ? (6.4f + (float)rng.NextDouble() * 2.2f) : (5.2f + (float)rng.NextDouble() * 1.8f);
                _dust.Add(new MotifLabMeshUtil.BillboardParticle
                {
                    Origin = new Vector3(
                        9.5f + (float)rng.NextDouble() * 2.5f,
                        0.10f + (float)rng.NextDouble() * (isStreak ? 2.85f : 3.80f),
                        (float)(rng.NextDouble() - 0.5) * 18.0f + 2.5f),
                    Velocity = new Vector3(-speed, isStreak ? 0.04f : 0.14f, -(1.6f + (float)rng.NextDouble() * 0.9f)),
                    Period = period,
                    Phase = (float)rng.NextDouble() * period,
                    DriftAmp = isStreak ? 0.16f : 0.30f,
                    WidthPixels = isStreak ? (pale ? 8.0f : 6.0f) : 2.0f,
                    HeightPixels = isStreak ? 1.6f : 2.0f,
                    Color = pale
                        ? new Color32(255, 242, 198, (byte)(isStreak ? 210 : 225))
                        : new Color32(232, 162, 74, (byte)(isStreak ? 190 : 180)),
                });
            }

            PrewarmTrails();
        }

        void InitDeformTargets()
        {
            if (_deformRtA == null)
            {
                _deformRtA = new RenderTexture(DeformResolution, DeformResolution, 0, RenderTextureFormat.ARGB32)
                {
                    name = "Desert_SandDeform_A",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _deformRtA.Create();
            }

            if (_deformRtB == null)
            {
                _deformRtB = new RenderTexture(DeformResolution, DeformResolution, 0, RenderTextureFormat.ARGB32)
                {
                    name = "Desert_SandDeform_B",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _deformRtB.Create();
            }

            if (_stampMat == null)
            {
                Shader sh = Shader.Find(StampShader);
                if (sh != null)
                    _stampMat = new Material(sh) { name = "Desert_SandDeformStampMat" };
            }

            ClearDeformTargets();
        }

        void ClearDeformTargets()
        {
            ClearRt(_deformRtA);
            ClearRt(_deformRtB);
            Shader.SetGlobalTexture(SandDeformTexId, _deformRtA);
        }

        static void ClearRt(RenderTexture rt)
        {
            if (rt == null) return;
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = prev;
        }

        Dictionary<string, Material> BuildSlotMaterials()
        {
            var map = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            // Golden desert sand palette: rich burnt-ochre compressed troughs + warm sun-gold pushed berms
            Material capMat = MotifLabMeshUtil.LoadShaderMaterial(SandShader, "Mat_Desert_IslandSand", CreatedAssets);
            if (capMat != null)
            {
                capMat.SetFloat(ModeId, 2f);
                capMat.SetColor(MaterialProps.BaseColor, Hex("#F2C674"));
                capMat.SetColor(MidColorId, Hex("#D69944"));
                capMat.SetColor(ShadeColorId, Hex("#9F6224"));
                capMat.SetColor(FreshColorId, Hex("#FFE6A4"));
                capMat.SetColor(DampColorId, Hex("#894B1C"));
                capMat.SetColor(GlintColorId, Hex("#FFF6D4"));
                capMat.SetFloat(SandSeaYId, -0.35f);
                capMat.SetFloat(ScratchStrengthId, 2.05f);
                capMat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeOff);
                capMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            map["Desert_IslandSand"] = capMat;

            Material apronMat = MotifLabMeshUtil.LoadShaderMaterial(SandShader, "Mat_Desert_SandApron", CreatedAssets);
            if (apronMat != null)
            {
                apronMat.SetFloat(ModeId, 2f);
                apronMat.SetColor(MaterialProps.BaseColor, Hex("#D99B44"));
                apronMat.SetColor(MidColorId, Hex("#BD7D2F"));
                apronMat.SetColor(ShadeColorId, Hex("#8A501E"));
                apronMat.SetColor(FreshColorId, Hex("#F2CC82"));
                apronMat.SetColor(DampColorId, Hex("#7E461A"));
                apronMat.SetColor(GlintColorId, Hex("#F9ECC2"));
                apronMat.SetFloat(SandSeaYId, -0.35f);
                apronMat.SetFloat(ScratchStrengthId, 1.25f);
                apronMat.SetFloat(MaterialProps.NoOutline, 1f);
                apronMat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeOff);
                apronMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            map["Desert_SandApron"] = apronMat;

            map["Desert_SandstoneLight"] = BuildSandstoneMat("Mat_Desert_SandstoneLight", "#E2AC66", "#BC7C42", "#7C4826");
            map["Desert_SandstoneWarm"] = BuildSandstoneMat("Mat_Desert_SandstoneWarm", "#C47D42", "#9A592A", "#64361A");
            map["Desert_RockShadow"] = BuildSandstoneMat("Mat_Desert_RockShadow", "#8E522C", "#6E3C1E", "#4A2511");

            Material relicGold = MakeMetalMat("Mat_Desert_RelicGold", "#F2C448", noOutline: false);
            if (relicGold != null)
                relicGold.SetColor(MaterialProps.RimLightColor, new Color(1.0f, 0.92f, 0.62f, 0.80f));
            map["Desert_RelicGold"] = relicGold;

            map["Desert_DryShrub"] = MakeToonMat("Mat_Desert_DryShrub", "#6E7944", 3f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePrioritySmall);

            return map;
        }

        Material BuildSandstoneMat(string name, string litHex, string midHex, string shadeHex)
        {
            Material mat = MotifLabMeshUtil.LoadShaderMaterial(SandShader, name, CreatedAssets);
            if (mat != null)
            {
                mat.SetFloat(ModeId, 1f);
                mat.SetColor(MaterialProps.BaseColor, Hex(litHex));
                mat.SetColor(MidColorId, Hex(midHex));
                mat.SetColor(ShadeColorId, Hex(shadeHex));
                mat.SetColor(FreshColorId, Hex("#F7D99E"));
                mat.SetColor(DampColorId, Hex("#B47638"));
                mat.SetFloat(SandSeaYId, -0.35f);
                mat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeAuto);
                mat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            return mat;
        }

        static void ConfigureKitHierarchy(
            Transform kitRoot,
            Dictionary<string, Material> slotMaterials,
            out Transform mainCap,
            out Transform westCap,
            out Transform eastCap,
            out Transform mainRuin,
            out Transform boulder)
        {
            mainCap = null;
            westCap = null;
            eastCap = null;
            mainRuin = null;
            boulder = null;

            for (int c = 0; c < kitRoot.childCount; c++)
            {
                Transform child = kitRoot.GetChild(c);
                string childName = child.name;

                if (childName == "Desert_MainSandCap") mainCap = child;
                else if (childName == "Desert_WestSandCap") westCap = child;
                else if (childName == "Desert_EastSandCap") eastCap = child;
                else if (childName == "Desert_MainRuin") mainRuin = child;
                else if (childName == "Desert_RollingBoulder") boulder = child;

                if (childName == "Desert_WestRelic" ||
                    childName == "Desert_MainRuin" ||
                    childName == "Desert_MainShrubs" ||
                    childName == "Desert_EastShrub" ||
                    childName == "Desert_RollingBoulder")
                    child.gameObject.AddComponent<OutlineSeparate>();
                else
                    child.gameObject.AddComponent<OutlineGroup>();

                MeshRenderer[] renderers = child.GetComponentsInChildren<MeshRenderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    MeshRenderer mr = renderers[r];
                    mr.shadowCastingMode = childName == "Desert_SandAprons"
                        ? UnityEngine.Rendering.ShadowCastingMode.Off
                        : UnityEngine.Rendering.ShadowCastingMode.On;
                    mr.receiveShadows = true;

                    Material[] shared = mr.sharedMaterials;
                    Material[] replaced = new Material[shared.Length];
                    for (int i = 0; i < shared.Length; i++)
                    {
                        Material src = shared[i];
                        string cleanName = src != null ? src.name.Replace(" (Instance)", "").Trim() : string.Empty;
                        replaced[i] = slotMaterials.TryGetValue(cleanName, out Material mapped)
                            ? mapped
                            : slotMaterials["Desert_SandstoneWarm"];
                    }
                    mr.sharedMaterials = replaced;
                }
            }
        }

        static Vector3 GetWorldBoundsCenter(Transform tr, Vector3 fallback)
        {
            if (tr == null) return fallback;
            MeshRenderer mr = tr.GetComponentInChildren<MeshRenderer>();
            return mr != null ? mr.bounds.center : tr.position;
        }

        static Vector2 TriangleWaypoints(float idx, float rX, float rZ)
        {
            int k = ((Mathf.FloorToInt(idx) % 3) + 3) % 3;
            switch (k)
            {
                case 0: return new Vector2(-0.55f * rX, -0.40f * rZ);
                case 1: return new Vector2( 0.65f * rX, -0.15f * rZ);
                default: return new Vector2(0.05f * rX,  0.58f * rZ);
            }
        }

        /// <summary>
        /// Authentic chess-piece pawn cadence on MesaMain (back-right half):
        /// [0.00..0.42] hop arc -> [0.42..0.68] landing skid plowing furrow -> [0.68..1.00] settle.
        /// </summary>
        void EvalBlueHopState(float t, out Vector3 groundPos, out float hopHeight, out bool isAirborne, out bool isSkidding)
        {
            const float cycle = 1.28f;
            float u = Mathf.Repeat(t / cycle, 3f);
            int leg = Mathf.FloorToInt(u);
            float f = u - leg;

            Vector2 a = TriangleWaypoints(leg, 0.85f, 0.62f);
            Vector2 b = TriangleWaypoints(leg + 1, 0.85f, 0.62f);
            Vector2 dir = (b - a).normalized;

            float moveFrac;
            if (f < 0.42f)
            {
                float s = f / 0.42f;
                moveFrac = s * 0.72f;
                hopHeight = 4f * 0.52f * s * (1f - s);
                isAirborne = true;
                isSkidding = false;
            }
            else if (f < 0.68f)
            {
                float s = (f - 0.42f) / 0.26f;
                float ease = 1f - (1f - s) * (1f - s);
                moveFrac = 0.72f + ease * 0.28f;
                hopHeight = 0f;
                isAirborne = false;
                isSkidding = s < 0.85f;
            }
            else
            {
                moveFrac = 1.0f;
                hopHeight = 0f;
                isAirborne = false;
                isSkidding = false;
            }

            Vector2 local = Vector2.Lerp(a, b, moveFrac);
            Vector3 anchor = _mainCenter + _deckForward * 0.16f + _deckRight * 0.72f;
            Vector3 world = anchor + _deckRight * local.x + _deckForward * local.y;
            groundPos = SampleCapSurface(_mainCap, world.x, world.z, _mainCenter.y);
            if (dir.sqrMagnitude < 1e-4f) dir = Vector2.right;
        }

        /// <summary>
        /// High-bluff pawn sentry hops back-and-forth across MesaWest crown, leaving round crater rings.
        /// </summary>
        void EvalRedHopState(float t, out Vector3 groundPos, out float hopHeight, out bool isAirborne, out bool isSkidding)
        {
            const float cycle = 1.45f;
            float u = Mathf.Repeat(t / cycle, 2f);
            int leg = Mathf.FloorToInt(u);
            float f = u - leg;

            float x0 = leg == 0 ? -0.44f : 0.44f;
            float x1 = -x0;
            float moveFrac;
            if (f < 0.44f)
            {
                float s = f / 0.44f;
                moveFrac = s * 0.80f;
                hopHeight = 4f * 0.44f * s * (1f - s);
                isAirborne = true;
                isSkidding = false;
            }
            else if (f < 0.66f)
            {
                float s = (f - 0.44f) / 0.22f;
                moveFrac = 0.80f + (1f - (1f - s) * (1f - s)) * 0.20f;
                hopHeight = 0f;
                isAirborne = false;
                isSkidding = s < 0.78f;
            }
            else
            {
                moveFrac = 1f;
                hopHeight = 0f;
                isAirborne = false;
                isSkidding = false;
            }

            float lx = Mathf.Lerp(x0, x1, moveFrac);
            Vector3 world = _westCenter + _westWalkAxis * lx;
            groundPos = SampleCapSurface(_westCap, world.x, world.z, _westCenter.y);
        }

        Vector3 EvalBoulderPos(float t)
        {
            // Clearly visible foreground open-sand curve on MesaMain (front-left/center, clear of Blue Crew)
            float ph = t * 0.92f;
            Vector3 center = _mainCenter + _deckForward * 0.36f - _deckRight * 0.48f;
            Vector3 p = center + _deckRight * (Mathf.Sin(ph) * 0.82f) + _deckForward * (Mathf.Cos(ph * 2.0f) * 0.34f);
            return SampleCapSurface(_mainCap, p.x, p.z, _mainCenter.y);
        }

        void PrewarmTrails()
        {
            _isPrewarming = true;
            ClearDeformTargets();
            _boulderSpin = Quaternion.identity;

            EvalBlueHopState(-PrewarmDuration, out Vector3 b0, out _, out bool bAir, out _);
            EvalRedHopState(-PrewarmDuration, out Vector3 r0, out _, out bool rAir, out _);
            Vector3 s0 = EvalBoulderPos(-PrewarmDuration);

            _lastBluePosXZ = new Vector2(b0.x, b0.z);
            _lastRedPosXZ = new Vector2(r0.x, r0.z);
            _lastBoulderPosXZ = new Vector2(s0.x, s0.z);
            _blueWasAirborne = bAir;
            _redWasAirborne = rAir;

            int steps = Mathf.RoundToInt(PrewarmDuration / PrewarmStep);
            for (int i = 1; i <= steps; i++)
            {
                float simT = -PrewarmDuration + i * PrewarmStep;
                SimulateActorsAndStamp(simT, PrewarmStep);
            }

            _lastSimTime = 0f;
            _isPrewarming = false;
        }

        void SimulateActorsAndStamp(float simT, float dt)
        {
            _pendingStampCount = 0;

            // 1. Carved stone rolling across foreground open dune, plowing continuous furrow + side ridges
            Vector3 boulderSurf = EvalBoulderPos(simT);
            Vector2 bXZ = new Vector2(boulderSurf.x, boulderSurf.z);
            Vector2 bDelta = bXZ - _lastBoulderPosXZ;
            float bDist = bDelta.magnitude;
            Vector2 bDir = bDist > 1e-4f ? (bDelta / bDist) : new Vector2(_deckRight.x, _deckRight.z);

            if (bDist > 1e-4f)
            {
                int sub = Mathf.Clamp(Mathf.CeilToInt(bDist / 0.08f), 1, 4);
                for (int k = 1; k <= sub; k++)
                {
                    Vector2 p = Vector2.Lerp(_lastBoulderPosXZ, bXZ, k / (float)sub);
                    QueueStamp(p.x, p.y, radius: 0.22f, depth: 0.90f, bDir, rimAmount: 0.85f, isCrater: false);
                }

                float angleDelta = (bDist / BoulderRadius) * Mathf.Rad2Deg;
                Vector3 rollAxis = new Vector3(bDir.y, 0f, -bDir.x).normalized;
                if (rollAxis.sqrMagnitude > 1e-4f)
                    _boulderSpin = Quaternion.AngleAxis(angleDelta, rollAxis) * _boulderSpin;
            }
            else
            {
                QueueStamp(bXZ.x, bXZ.y, radius: 0.22f, depth: 0.90f, bDir, rimAmount: 0.85f, isCrater: false);
            }
            _lastBoulderPosXZ = bXZ;

            if (_boulderTransform != null)
            {
                _boulderTransform.position = boulderSurf + new Vector3(0f, BoulderRadius - 0.038f, 0f);
                _boulderTransform.rotation = _boulderSpin;
            }

            // 2. Blue Crew: chess-piece hop arc -> circular landing crater + post-landing slide skid
            EvalBlueHopState(simT, out Vector3 blueGround, out float blueHopY, out bool blueAir, out bool blueSkid);
            Vector2 blueXZ = new Vector2(blueGround.x, blueGround.z);
            Vector2 blueDelta = blueXZ - _lastBluePosXZ;
            Vector2 blueDir = blueDelta.sqrMagnitude > 1e-6f ? blueDelta.normalized : new Vector2(_deckRight.x, _deckRight.z);

            if (_blueWasAirborne && !blueAir)
            {
                // Touchdown impact crater + radial pushed sand ring matching capsule base radius
                QueueStamp(blueXZ.x, blueXZ.y, radius: 0.26f, depth: 0.92f, blueDir, rimAmount: 0.88f, isCrater: true);
            }
            else if (blueSkid && blueDelta.magnitude > 1e-4f)
            {
                Vector2 mid = (_lastBluePosXZ + blueXZ) * 0.5f;
                QueueStamp(mid.x, mid.y, radius: 0.21f, depth: 0.78f, blueDir, rimAmount: 0.78f, isCrater: false);
                QueueStamp(blueXZ.x, blueXZ.y, radius: 0.21f, depth: 0.82f, blueDir, rimAmount: 0.82f, isCrater: false);
            }
            _blueWasAirborne = blueAir;
            _lastBluePosXZ = blueXZ;

            if (_blueCrew != null)
            {
                float sinkY = blueAir ? 0f : -0.022f;
                _blueCrew.position = blueGround + new Vector3(0f, blueHopY + sinkY, 0f);
                float yaw = Mathf.Atan2(blueDir.x, blueDir.y) * Mathf.Rad2Deg;
                _blueCrew.rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            // 3. Red Crew on MesaWest: chess-piece hop & landing craters
            EvalRedHopState(simT, out Vector3 redGround, out float redHopY, out bool redAir, out bool redSkid);
            Vector2 redXZ = new Vector2(redGround.x, redGround.z);
            Vector2 redDelta = redXZ - _lastRedPosXZ;
            Vector2 redDir = redDelta.sqrMagnitude > 1e-6f ? redDelta.normalized : new Vector2(_westWalkAxis.x, _westWalkAxis.z);

            if (_redWasAirborne && !redAir)
            {
                QueueStamp(redXZ.x, redXZ.y, radius: 0.25f, depth: 0.90f, redDir, rimAmount: 0.85f, isCrater: true);
            }
            else if (redSkid && redDelta.magnitude > 1e-4f)
            {
                QueueStamp(redXZ.x, redXZ.y, radius: 0.20f, depth: 0.76f, redDir, rimAmount: 0.74f, isCrater: false);
            }
            _redWasAirborne = redAir;
            _lastRedPosXZ = redXZ;

            if (_redCrew != null)
            {
                float sinkY = redAir ? 0f : -0.02f;
                _redCrew.position = redGround + new Vector3(0f, redHopY + sinkY, 0f);
                Vector3 aim = (_mainCenter - redGround);
                float yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
                _redCrew.rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            FlushDeformPass(dt);
        }

        void QueueStamp(float wx, float wz, float radius, float depth, Vector2 dir, float rimAmount, bool isCrater)
        {
            if (_pendingStampCount >= _stampBuffer.Length)
                return;
            _stampBuffer[_pendingStampCount] = new Vector4(wx, wz, radius, depth);
            _stampVelBuffer[_pendingStampCount] = new Vector4(dir.x, dir.y, rimAmount, isCrater ? 1f : 0f);
            _pendingStampCount++;
        }

        void FlushDeformPass(float dt)
        {
            if (_stampMat == null || _deformRtA == null || _deformRtB == null)
                return;

            _stampMat.SetVector(DeformBoundsId, _deformBounds);
            float windRate = _isPrewarming ? 0.012f : (0.022f + _sandstormBoost * 0.08f);
            _stampMat.SetFloat(WindDecayId, Mathf.Clamp01(dt * windRate));
            _stampMat.SetFloat(FreshDecayId, Mathf.Clamp01(dt * (windRate * 2.4f)));
            _stampMat.SetInt(StampCountId, _pendingStampCount);
            if (_pendingStampCount > 0)
            {
                _stampMat.SetVectorArray(StampsId, _stampBuffer);
                _stampMat.SetVectorArray(StampVelId, _stampVelBuffer);
            }

            Graphics.Blit(_deformRtA, _deformRtB, _stampMat);
            (_deformRtA, _deformRtB) = (_deformRtB, _deformRtA);
            Shader.SetGlobalTexture(SandDeformTexId, _deformRtA);
        }

        static Vector3 SampleCapSurface(Transform cap, float worldX, float worldZ, float fallbackY)
        {
            if (cap == null)
                return new Vector3(worldX, fallbackY, worldZ);

            MeshFilter mf = cap.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
                return new Vector3(worldX, fallbackY, worldZ);

            Mesh mesh = mf.sharedMesh;
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            Transform t = mf.transform;
            float bestY = float.MinValue;

            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = t.TransformPoint(verts[tris[i]]);
                Vector3 b = t.TransformPoint(verts[tris[i + 1]]);
                Vector3 c = t.TransformPoint(verts[tris[i + 2]]);
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.y <= 0.0001f)
                    continue;

                if (PointInTriXZ(worldX, worldZ, a, b, c, out float y))
                {
                    if (y > bestY)
                        bestY = y;
                }
            }

            return new Vector3(worldX, bestY > float.MinValue ? bestY : fallbackY, worldZ);
        }

        static bool PointInTriXZ(float px, float pz, Vector3 a, Vector3 b, Vector3 c, out float y)
        {
            float v0x = c.x - a.x, v0z = c.z - a.z;
            float v1x = b.x - a.x, v1z = b.z - a.z;
            float v2x = px - a.x, v2z = pz - a.z;

            float dot00 = v0x * v0x + v0z * v0z;
            float dot01 = v0x * v1x + v0z * v1z;
            float dot02 = v0x * v2x + v0z * v2z;
            float dot11 = v1x * v1x + v1z * v1z;
            float dot12 = v1x * v2x + v1z * v2z;

            float denom = dot00 * dot11 - dot01 * dot01;
            if (Mathf.Abs(denom) < 1e-6f)
            {
                y = 0f;
                return false;
            }
            float inv = 1f / denom;
            float u = (dot11 * dot02 - dot01 * dot12) * inv;
            float v = (dot00 * dot12 - dot01 * dot02) * inv;
            if (u >= -0.02f && v >= -0.02f && u + v <= 1.02f)
            {
                y = a.y + u * (c.y - a.y) + v * (b.y - a.y);
                return true;
            }
            y = 0f;
            return false;
        }

        public override void Step(float simTime, float deltaTime)
        {
            _sandstormBoost = Mathf.Max(0f, _sandstormBoost - deltaTime * 1.15f);

            float jump = simTime - _lastSimTime;
            if (jump < -0.05f)
            {
                PrewarmTrails();
                jump = simTime;
            }

            if (jump > 0.14f)
            {
                int sub = Mathf.Clamp(Mathf.CeilToInt(jump / PrewarmStep), 1, 24);
                float subDt = jump / sub;
                for (int i = 1; i <= sub; i++)
                    SimulateActorsAndStamp(_lastSimTime + i * subDt, subDt);
            }
            else if (deltaTime > 0f || simTime == 0f)
            {
                SimulateActorsAndStamp(simTime, Mathf.Max(deltaTime, 0.001f));
            }
            _lastSimTime = simTime;

            MotifLabMeshUtil.UpdateBillboardParticles(
                _dustMesh, _dust, _verts, _colors, _tris,
                CameraTransform, simTime * (1f + _sandstormBoost * 0.9f), tiltStretchDeg: 8f);
        }

        public override void TriggerAction() => _sandstormBoost = 1.0f;

        public override void ResetState()
        {
            _sandstormBoost = 0f;
            _lastSimTime = 0f;
            if (_mainCap != null)
                PrewarmTrails();
            else
                ClearDeformTargets();
        }

        public override void Cleanup()
        {
            Shader.SetGlobalTexture(SandDeformTexId, null);
            if (_deformRtA != null) { _deformRtA.Release(); Object.DestroyImmediate(_deformRtA); _deformRtA = null; }
            if (_deformRtB != null) { _deformRtB.Release(); Object.DestroyImmediate(_deformRtB); _deformRtB = null; }
            if (_stampMat != null) { Object.DestroyImmediate(_stampMat); _stampMat = null; }
            base.Cleanup();
        }
    }
}
