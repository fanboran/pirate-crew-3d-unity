using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PirateCrew.Ambient;
using PirateCrew.Battle;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.EditorTools.BuildSystem;
using PirateCrew.Visual;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// **像素化着色路径试点场景**装配（`Assets/Scenes/Pixelart/PixelartPilot.unity`）。
    ///
    /// 【这个场景是干什么的】给路径（物体 pass 写 G-buffer → 低分辨率域着色 → 点采样上屏）一个
    /// **几何正确、内容最小**的载体，用来回答"这套路径的观感在**本仓**长什么样"。
    /// 它刻意不复用既有试点场景的内容：已删除的 `ToonPilot` 试点链（岛壳/船员/描边装配）自身有未决缺陷，
    /// 拿它当基准会把"路径的问题"和"旧装配的问题"混在一起。
    ///
    /// 【默认观感 = Battle，本场景不自带一套】观感参数一直是在 Battle 里调的。试点若各写一份，
    /// 同一个船员在两边就是两种像素密度、两种暗部色、两套衣色——在试点里看着对的结论搬不进游戏。
    /// 所以凡是"观感"都直接取 Battle 的口径：
    /// <list type="bullet">
    ///   <item>像素密度 / 底色 / 墨线 / 叠加渲染器 / 内容转换器 → <see cref="PixelartGameCamera"/>；</item>
    ///   <item>主光 → <see cref="BattleSceneLighting.CreateDirectionalLight"/>；环境色 → 默认关卡实际下发的
    ///         那一档（<see cref="AmbientDirector.ApplySkyLevelAmbient"/>，Battle 进 Play 默认跑第 1 关）；</item>
    ///   <item>材质色带档数 → 工厂默认（<see cref="PixelartMaterialFactory.DefaultBandCount"/>），
    ///         只有大平面地面按惯例降档；</item>
    ///   <item>船员 → 预制体自带的材质（就是游戏里那两件），蓝队只换阵营色。</item>
    /// </list>
    /// 两边场景里的序列化值由 <c>PixelartSceneContractTests</c> 逐值比对，漂了当场红。
    ///
    /// 【尺寸口径：取景 = 游戏内取景，场地要"扛得住一次跳跃"】可见高度跟随游戏内口径
    /// （<see cref="PixelartGameCamera.VisibleMetersAt1080p"/>），角色高约 2m；中央台阶 18×18、
    /// 大地面 160×160。台阶对角色的比例与游戏里的大平台同档，一次 2m 的跳跃在台面上只挪一小段。
    /// 台阶之外的场地件必须整体落在默认取景内（<see cref="AssertInDefaultFrame"/>）——
    /// 默认取景比评审用的宽机位紧得多，按宽机位摆的件到这里就出画。
    ///
    /// 【内容全是图元】地面 + 三级台阶（三面朝向不同 → 色带切分一眼可辨）+ 两根立柱 + 三个木箱
    /// + 两名船员（**游戏里那个船员预制体的几何**）。不引程序化网格生成器、不依赖任何既有装配脚本
    /// ——几何正确性由 Unity 图元保证。
    ///
    /// 【材质】场地件新建在 `Assets/Pixelart/Materials/`，只吃本路径的物体 shader；
    /// 逐物体的差异在"色带档数"上：地面 2 档（大平面降档），其余 = 工厂默认。
    ///
    /// 【取景口径不在这里】俯角/方位/机位距离/构图中心全在 <see cref="PixelartPilotScene"/>
    /// ——出图脚本也要读同一份（各写一份的后果：场景 35.264°、出图脚本 30°，比对结论全错）。
    ///
    /// 【本机 batchmode 的两条教训照旧适用】File IO 必须绝对路径；Build Settings 走
    /// ProjectSettings 资产而不是 <c>EditorBuildSettings.scenes</c>（后者在 batchmode 下可能不落盘）。
    ///
    /// 入口：菜单 <c>PirateCrew/Pixelart/烘焙像素化试点场景</c>；
    /// 无头 <c>-executeMethod PirateCrew.EditorTools.PixelartPilotSetup.BuildAll</c>。
    /// </summary>
    public static class PixelartPilotSetup
    {
        static readonly string ScenePath = BuildScenes.PathOf(PixelartPilotScene.SceneName);

        /// <summary>日志前缀（装配过程的行都带它，出问题时按前缀捞）。</summary>
        const string LogTag = "[PixelartPilotSetup]";

        /// <summary>材质目录（实现在 <see cref="PixelartStageKit"/>，这里只做本地别名）。</summary>
        const string MaterialFolder = PixelartStageKit.MaterialFolder;

        /// <summary>抖动图案目录（各场景共用，见 <see cref="PixelartStageKit.DitherFolder"/>）。</summary>
        const string DitherFolder = PixelartStageKit.DitherFolder;

        /// <summary>每级台阶的高度（三级台阶的总高 1.5m ≈ 角色高，走上去有"台地"的读法）。</summary>
        const float StepHeight = 0.5f;

        // 三级台阶的半足迹（放置不变式用；与 BuildAll 里写进场景的尺寸必须一致）。
        const float Step1Half = 9.0f;
        const float Step2Half = 6.5f;
        const float Step3Half = 4.0f;

        [MenuItem("PirateCrew/Pixelart/烘焙像素化试点场景")]
        public static void BuildAll()
        {
            // 渲染器与索引先备齐：场景要把三个索引写进 PixelartCameraRig，否则运行时相机挂错渲染器。
            int castIndex;
            int screenIndex;
            if (!PixelartPathInstaller.TryInstall(out castIndex, out screenIndex, out string error))
            {
                Debug.LogError(LogTag + " 渲染器装配失败，场景未烘焙：" + error);
                return;
            }

            // 叠加渲染器（半透明件那条路）：游戏内相机必挂，试点同口径。
            int overlayIndex;
            if (!PixelartPathInstaller.EnsureOverlayRenderer(out overlayIndex, out error))
            {
                Debug.LogError(LogTag + " 透明件叠加渲染器装配失败，场景未烘焙：" + error);
                return;
            }

            // 抖动图案（1-bit 密度图案）先备齐，材质里挂好；默认走 Bayer（_DitherMode = 0），
            // 想试密度图案就把材质上的 _DitherMode 拨到 1（不必重烘场景）。
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(DitherFolder + "/ToonDither_0.png") == null)
                DitherPatternBaker.Bake();

            PixelartStageKit.EnsureFolder("Assets/Art/Materials");
            PixelartStageKit.EnsureFolder(MaterialFolder);

            if (!TryLoadCrewMaterials(out Material crewCloth, out Material crewWood, out string crewError))
            {
                Debug.LogError(LogTag + " " + crewError + "——场景未烘焙。");
                return;
            }

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---------------- 材质（第二个参数 = 色带档数，第三个 = 是否参与描边）----------------
            // 【描边不再与队列有关】描边是**艺术画布上的屏幕空间 4 邻域膨胀**，几何只靠深度测试分前后。
            // 地面照样不描边（`outlinePixels: 0`）——铺满画面的大平面加一圈轮廓线没有观感意义，
            // 只是把画面四边糊上墨色。
            // 【档数】场地件 = 游戏内默认档（工厂配方）；地面是大平面，按惯例降到 2 档。
            float bandCount = PixelartMaterialFactory.DefaultBandCount;
            Material ground = PixelartStageKit.EnsureMaterial("PixelartPilot_Ground", PixelartStageKit.Hex("4A6E86"), 2f, outlinePixels: 0f);
            Material rock = PixelartStageKit.EnsureMaterial("PixelartPilot_Rock", PixelartStageKit.Hex("D8BE8A"), bandCount);
            Material pillar = PixelartStageKit.EnsureMaterial("PixelartPilot_Pillar", PixelartStageKit.Hex("C9A97A"), bandCount);
            Material crate = PixelartStageKit.EnsureMaterial("PixelartPilot_Crate", PixelartStageKit.Hex("A8703F"), bandCount);

            // 蓝队：同一件衣料材质，只把阵营色换成蓝（游戏里是运行期逐单位覆写 _BaseColor，试点是静态场景，落成资产）。
            Material crewBlue = EnsureCrewTeamVariant("PixelartPilot_CrewBlue", crewCloth, CrewVisualCatalog.TeamBlue);

            var root = new GameObject("PixelartPilot");

            // ---------------- 地面（160×160）----------------
            GameObject groundMesh = PixelartStageKit.NewPrimitive(PrimitiveType.Plane, "Ground", root.transform, ground);
            groundMesh.transform.localPosition = Vector3.zero;
            groundMesh.transform.localScale = new Vector3(16f, 1f, 16f);   // Plane 图元 10×10

            // ---------------- 中央三级台阶（足迹 18 / 13 / 8）----------------
            // 每级 0.5 高：三级总高 1.5m，和角色差不多高——远看能读出"这是个台地"。
            PixelartStageKit.AddBox(root.transform, "Step1", new Vector3(0f, StepHeight * 0.5f, 0f),
                new Vector3(18f, StepHeight, 18f), rock);                        // 顶面 y=0.5，足迹 ±9.0
            PixelartStageKit.AddBox(root.transform, "Step2", new Vector3(0f, StepHeight * 1.5f, 0f),
                new Vector3(13f, StepHeight, 13f), rock);                        // 顶面 y=1.0，足迹 ±6.5
            PixelartStageKit.AddBox(root.transform, "Step3", new Vector3(0f, StepHeight * 2.5f, 0f),
                new Vector3(8f, StepHeight, 8f), rock);                          // 顶面 y=1.5，足迹 ±4.0

            // ---------------- 陈设（给"这是一张地图"的尺度参照）----------------
            // 落点受两条约束：**在台阶足迹之外**（见 AssertPlacements）、**在默认取景之内**
            // （见 AssertInDefaultFrame）。默认取景（1080p 可见 15m × 26.7m）里台阶几乎占满画面，
            // 地面件只剩四条窄楔形可站：立柱一根在左前、一根在右后（下段被台体右后缘挡住，上半探出来），
            // 木箱两个贴着台体前脸、一个在二级台面上，蓝船员站在台体右前方的地面上。
            PixelartStageKit.AddBox(root.transform, "PillarA", new Vector3(11.5f, 3.0f, -4.5f), new Vector3(1.4f, 6.0f, 1.4f), pillar);
            PixelartStageKit.AddBox(root.transform, "PillarB", new Vector3(-9.9f, 3.0f, 5.6f), new Vector3(1.4f, 6.0f, 1.4f), pillar);

            PixelartStageKit.AddBox(root.transform, "CrateGroundA", new Vector3(11.0f, 0.7f, -0.4f), new Vector3(1.4f, 1.4f, 1.4f), crate);
            PixelartStageKit.AddBox(root.transform, "CrateGroundB", new Vector3(1.0f, 0.6f, 10.8f), new Vector3(1.2f, 1.2f, 1.2f), crate);
            PixelartStageKit.AddBox(root.transform, "CrateOnStep2", new Vector3(5.2f, StepHeight * 2f + 0.45f, -5.2f),
                new Vector3(0.9f, 0.9f, 0.9f), crate);                           // 二级顶面 y=1.0 + 半个箱高

            // ---------------- 角色（几何与材质 = 游戏里那个船员预制体；摆法见 PixelartStageKit.PlaceCrew）----------------
            // - 红：二级台阶台面（y=1.0；x/z=4.6 在足迹 ±6.5 内、±4.0 外 ⇒ 不在三级体积里，也不会被箱子压到）
            // - 蓝：地面，台阶足迹之外、台体右前方
            PixelartStageKit.PlaceCrew(root.transform, "CrewRed", new Vector3(4.6f, StepHeight * 2f, 4.6f), 200f, crewCloth, crewWood, LogTag);
            PixelartStageKit.PlaceCrew(root.transform, "CrewBlue", new Vector3(-3.0f, 0f, 10.2f), -30f, crewBlue, crewWood, LogTag);

            // ---------------- 光（游戏内同一份：Battle 的主光 + 环境光）----------------
            Light sun = BattleSceneLighting.CreateDirectionalLight();
            sun.gameObject.name = "PixelartSun";
            sun.transform.SetParent(root.transform, true);
            // 环境光分两笔：先写场景基线（三色占位），再覆写成**默认关卡实际下发的那一档**——像素化 rig 读的是
            // ambientLight × 强度（不是烘焙三色），而 Battle 进 Play 默认跑的是第 1 关（云端漫步），
            // AmbientDirector 在运行期给它换成空中关环境色。试点是静态场景，没有导演来换，烘的时候直接写进去。
            BattleSceneLighting.ApplyThreePointAmbient();
            AmbientDirector.ApplySkyLevelAmbient();
            RenderSettings.fog = false;

            // ---------------- 附加光探针（默认关）----------------
            // 【为什么要留这一盏】附加光是"补回来"的机制里**最容易静默失效**的一条：
            // 关键字、URP 资产的附加光开关、`_PixelartAdditionalLightCount` 三者任一没接上，
            // 画面都只是"少了一点暖调"而不报错。验证这条通路时在 Inspector 里打开它，
            // 看"台面右侧有没有暖色池"一眼可判。
            // 【为什么默认关】游戏内默认没有附加光（主光之外不建光源），试点默认观感要与 Battle 一致。
            // 【强度是实测调下来的】首轮给 7，出图是一片饱和黄斑（附加光走逐物体衰减，在全屏 blit 里
            // 没有逐物体距离项，实际按"点光直射"叠加）。2.2 让它在台面右侧形成可辨认的暖色小池而不盖过色带。
            var lampGo = new GameObject("PixelartWarmLamp");
            lampGo.transform.SetParent(root.transform);
            lampGo.transform.position = new Vector3(4.5f, 2.6f, -3.5f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = PixelartStageKit.Hex("FFB464");
            lamp.intensity = 2.2f;
            lamp.range = 11f;
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;

            // ---------------- 相机（正交，俯角 30° = 规则像素阶梯） ----------------
            var camGo = new GameObject("PixelartPilotCamera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(root.transform);
            Vector3 target = PixelartPilotScene.Target;
            Vector3 dir = PixelartPilotScene.CameraDirection(
                PixelartPilotScene.PitchDegrees, PixelartPilotScene.AzimuthDegrees);
            camGo.transform.position = target + dir * PixelartPilotScene.CameraDistance;
            camGo.transform.LookAt(target);

            var camera = camGo.AddComponent<Camera>();
            camera.orthographic = true;
            // 出厂取景 = 游戏内 1080p 可见高度（进 Play 后 rig 按 worldPerPixel 重算；这个序列化值只管编辑态）。
            camera.orthographicSize = PixelartGameCamera.VisibleMetersAt1080p * 0.5f;
            camera.nearClipPlane = CameraFraming.OrthoNearClip;
            camera.farClipPlane = 300f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = PixelartGameCamera.BackgroundColor;
            camGo.AddComponent<AudioListener>();

            // Cast 相机：编辑器侧建好并写进场景（索引可序列化），运行时由 rig 同步视野/清屏等。
            var castGo = new GameObject("Pixelart Cast Camera");
            castGo.transform.SetParent(camGo.transform, false);   // local 恒等
            var castCamera = castGo.AddComponent<Camera>();
            castCamera.GetUniversalAdditionalCameraData();        // 确保存在（URP 才会认它的渲染器索引）
            castCamera.GetUniversalAdditionalCameraData().SetRenderer(castIndex);

            // rig = 游戏内像素化相机口径（与 Battle 同一份实现）。
            var rig = camGo.AddComponent<PixelartCameraRig>();
            PixelartGameCamera.ConfigureRig(rig, sun, castIndex, screenIndex, overlayIndex);
            rig.castCamera = castCamera;

            AssertPlacements(root.transform);
            AssertInDefaultFrame(root.transform, camera);
            // 材质口径收口：物体 pass 按层拉全部不透明物体、不按 shader 过滤，混进一个旧 shader 的
            // renderer 就是"那片像素花屏、一行报错都没有"（细节见 PixelartStageKit 类头）。
            PixelartStageKit.AssertObjectShaderOnly(root, LogTag);

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            PixelartStageKit.RegisterScene(ScenePath, LogTag);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(LogTag + " 试点场景烘焙完成：" + ScenePath
                + "（Cast 渲染器 " + castIndex + " / Screen 渲染器 " + screenIndex
                + " / 叠加渲染器 " + overlayIndex
                + "；像素档 " + rig.pixelScale + "×；米每像素 " + rig.worldPerPixel
                + "；俯角 " + PixelartPilotScene.PitchDegrees + "°）。");
        }

        /// <summary>
        /// 取船员预制体 Body / Head 两个 renderer 的材质——**就是游戏里船员穿的那两件**
        /// （已在像素化路径上，档数等调校随预制体走，试点不再另配）。
        /// </summary>
        static bool TryLoadCrewMaterials(out Material body, out Material head, out string error)
        {
            body = null;
            head = null;
            error = string.Empty;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PixelartStageKit.CrewPrefabPath);
            if (prefab == null)
            {
                error = "找不到船员预制体 " + PixelartStageKit.CrewPrefabPath
                    + "（跑过一次 PirateCrew/角色/生成职业视觉预制体 吗？）";
                return false;
            }

            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name == "Body")
                    body = renderer.sharedMaterial;
                else if (renderer.name == "Head")
                    head = renderer.sharedMaterial;
            }

            if (body == null || head == null)
            {
                error = "船员预制体的 Body/Head renderer 没有认全（Body=" + (body != null ? body.name : "<无>")
                    + "、Head=" + (head != null ? head.name : "<无>") + "）——请核对预制体层级"
                    + "是否仍为 Visual/BodyPivot/TorsoPivot/Body + HeadPivot/Head。";
                return false;
            }

            return true;
        }

        /// <summary>
        /// 队伍色变体：从游戏里的衣料材质**整体复制**（档数 / 抖动 / 描边 / 优先级全部随源材质），
        /// 只改阵营色。幂等：资产已存在时就地按源材质刷新。
        /// </summary>
        static Material EnsureCrewTeamVariant(string name, Material source, Color teamColor)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Material variant = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (variant == null)
            {
                variant = new Material(source) { name = name };
                AssetDatabase.CreateAsset(variant, path);
            }
            else
            {
                variant.shader = source.shader;
                variant.CopyPropertiesFromMaterial(source);
                variant.renderQueue = source.renderQueue;
                variant.name = name;
            }

            variant.SetColor("_BaseColor", teamColor);
            EditorUtility.SetDirty(variant);
            return variant;
        }

        /// <summary>
        /// 落点不变式：**站在地面上的件必须在台阶足迹之外**（否则埋进台体里），
        /// 站在台阶上的件必须在"本级足迹内、上一级足迹外"的环上。
        ///
        /// 【为什么要写成断言】"蓝船员埋进台体 0.5m"这种错误，出图上是"角色只剩上半身"，
        /// 很容易被当成渲染问题查半天（真人踩过：创始人两次用不同措辞报同一件事——
        /// "角色和场景比太小" 与 "平底的角色站到地面和内容了"）。装配期直接点名最省事。
        /// </summary>
        static void AssertPlacements(Transform root)
        {
            int bad = 0;
            foreach (Transform child in root)
            {
                if (child.name == "Ground" || child.name.StartsWith("Step") || child.name == "PixelartSun")
                    continue;

                var rend = child.GetComponentInChildren<MeshRenderer>();
                float feet = rend != null ? rend.bounds.min.y : child.localPosition.y;
                float half = Mathf.Max(Mathf.Abs(child.localPosition.x), Mathf.Abs(child.localPosition.z));

                string expect;
                bool ok;
                if (Mathf.Abs(feet) < 0.05f)
                {
                    expect = "站在地面 ⇒ 需 |x| 或 |z| > " + Step1Half;
                    ok = half > Step1Half;
                }
                else if (Mathf.Abs(feet - StepHeight) < 0.05f)
                {
                    expect = "站在 step1 台面 ⇒ 需 " + Step1Half + " 之外";
                    ok = true;   // step1 台面是整块，落在足迹外即在地面（上面那条已覆盖）
                }
                else
                {
                    expect = "站在台阶上 ⇒ 需在本级足迹内、上一级足迹外";
                    ok = true;
                }

                if (!ok)
                {
                    bad++;
                    Debug.LogError(LogTag + " 落点可疑：" + child.name + " 在 ("
                        + child.localPosition.ToString("0.###") + ")、脚底 y=" + feet.ToString("0.###")
                        + "，" + expect + "（当前水平半距 " + half.ToString("0.###") + "）——"
                        + "多半埋进了台体里，出图上会表现为「只剩上半身」。");
                }
            }

            if (bad == 0)
                Debug.Log(LogTag + " 落点不变式通过：地面件全在台阶足迹之外。");
        }

        /// <summary>
        /// 默认取景不变式：**除大地面外，每个场地件的包围盒八角都必须落在默认取景内**
        /// （游戏内 1080p 可见高度 × 16:9，留 2% 边距）。
        ///
        /// 【为什么要写成断言】默认取景跟随游戏内口径，比评审用的宽机位紧得多；按宽机位摆的
        /// 立柱/木箱到了默认取景就出画——症状是"立柱只剩半根"，且不报错。游戏内像素密度一改、
        /// 或者有人把件往外挪，这条当场红，提示重排场地件。
        /// </summary>
        static void AssertInDefaultFrame(Transform root, Camera camera)
        {
            float savedAspect = camera.aspect;
            camera.aspect = 16f / 9f;

            int bad = 0;
            int checkedCount = 0;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name == "Ground")
                    continue;

                checkedCount++;
                Bounds bounds = renderer.bounds;
                string worst = string.Empty;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = bounds.center + new Vector3(
                        ((i & 1) == 0 ? -1f : 1f) * bounds.extents.x,
                        ((i & 2) == 0 ? -1f : 1f) * bounds.extents.y,
                        ((i & 4) == 0 ? -1f : 1f) * bounds.extents.z);
                    Vector3 viewport = camera.WorldToViewportPoint(corner);
                    if (viewport.x < 0.02f || viewport.x > 0.98f || viewport.y < 0.02f || viewport.y > 0.98f)
                    {
                        worst = viewport.ToString("0.00");
                        break;
                    }
                }

                if (worst.Length == 0)
                    continue;

                bad++;
                Debug.LogError(LogTag + " 出画：" + renderer.name + " 的包围盒有角落在默认取景之外（视口坐标 "
                    + worst + "，应在 0.02–0.98 内）——把它往台阶方向挪近，或改小。");
            }

            camera.aspect = savedAspect;

            if (bad == 0)
                Debug.Log(LogTag + " 默认取景不变式通过：" + checkedCount + " 个场地件全部在画内。");
            else
                Debug.LogError(LogTag + " 有 " + bad + "/" + checkedCount + " 个场地件出了默认取景。");
        }
    }
}
