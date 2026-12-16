using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Debugging;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.OutlineLab
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed partial class OutlineLabHost : MonoBehaviour
    {
        public const string SampleShaderName="CheckersBrawl/OutlineLabSpecimen";
        const string MarkShaderName="CheckersBrawl/OutlineLabMark";
        public const float HomeYaw=135f;
        [SerializeField] Camera mainCamera;
        [SerializeField] DebugOrbitCamera orbit;
        [SerializeField] Light keyLight;
        [SerializeField] GameObject specimenPrefab;
        readonly List<Object> _owned=new List<Object>();
        readonly List<Sample> _samples=new List<Sample>();
        readonly List<Transform> _captions=new List<Transform>();
        readonly List<GameObject> _overlays=new List<GameObject>();
        readonly GameObject[] _pages=new GameObject[4];

        static readonly int ClockId=Shader.PropertyToID("_PostLineStyleTime");
        static readonly int StyleId=Shader.PropertyToID("_OutlineStyle");
        static readonly int StyleA=Shader.PropertyToID("_OutlineStyleA");
        static readonly int StyleB=Shader.PropertyToID("_OutlineStyleB");
        static readonly int OverlayId=Shader.PropertyToID("_OutlineOverlay");
        static readonly int HatchColorId=Shader.PropertyToID("_OutlineHatchColor");
        static readonly int BaseId=Shader.PropertyToID("_BaseColor");
        static readonly int TintId=Shader.PropertyToID("_TintColor");
        static readonly int FinishId=Shader.PropertyToID("_Finish");
        static readonly int LowId=Shader.PropertyToID("_LowChroma");
        static readonly int RimId=Shader.PropertyToID("_RimLightColor");

        Shader _specShader, _markShader;
        Mesh _hexReference;
        Sample _probe, _stateProbe, _finishProbe, _hero;
        Transform _shutter;
        OutlineLabCaption _probeLegend, _stateLegend, _finishLegend;
        Material _shell, _plinth, _ink, _softInk;
        TMP_FontAsset _captionFont;
        Font _font;
        float _clock;
        bool _ready, _low, _running=true, _hud=true, _layers=true, _obstruct, _returnToOrbit, _bypass;
        int _page, _probeMode, _probeFinish, _stateMode, _finishView, _lightView, _heroMode, _heroFinish;

        public Camera MainCamera=>mainCamera;
        public bool Ready=>_ready;
        public int Page=>_page;
        public bool ExternalClock{get;set;}
        public int SpecimenCount=>_samples.Count;

        public void Bind(Camera camera, DebugOrbitCamera orbitCamera, Light light, GameObject prefab)
        {
            mainCamera=camera;
            orbit=orbitCamera;
            keyLight=light;
            specimenPrefab=prefab;
        }

        void Start()
        {
            _specShader=PixelartShaders.Load(SampleShaderName);
            _markShader=PixelartShaders.Load(MarkShaderName);
            if (_specShader==null || _markShader==null || mainCamera==null || orbit==null || keyLight==null)
                throw new System.InvalidOperationException("Outline Lab: camera, light or shader not bound.");
            if (specimenPrefab==null)
                throw new System.InvalidOperationException("Outline Lab is missing the authored prism instrument.");
            var projectFont=Resources.Load<TMP_FontAsset>("Fonts/ZhengGeDianHei16");
            if (projectFont==null || projectFont.sourceFontFile==null)
                throw new System.InvalidOperationException("描边实验室缺少项目字体正格点黑。");
            _font=projectFont.sourceFontFile;
            // Use the game's font face with a private atlas: packing lab captions must never
            // serialize additional glyphs or rewrite the shared UI font asset in play mode.
            _captionFont=Own(TMP_FontAsset.CreateFontAsset(_font,16,1,projectFont.atlasRenderMode,
                512,512,AtlasPopulationMode.Dynamic,false));
            _captionFont.hideFlags=HideFlags.HideAndDontSave;
            Own(_captionFont.atlasTexture);
            Own(_captionFont.material);
            foreach(string title in PageTitles) OutlineLabCaption.RequireGlyphs(_captionFont,title);
            foreach(string hint in HudHints) OutlineLabCaption.RequireGlyphs(_captionFont,hint);
            foreach(string mode in ModeLabels) OutlineLabCaption.RequireGlyphs(_captionFont,mode);
            foreach(string finish in FinishLabels) OutlineLabCaption.RequireGlyphs(_captionFont,finish);
            OutlineIdRegistry.RegisterExtraShader(SampleShaderName);
            _hexReference=Own(OutlineLabMesh.ReferenceHex());
            _shell=FinishMaterial("Graphite stage", C(48,57,73));
            _plinth=FinishMaterial("Blue slate base", C(70,85,99));
            _ink=MarkMaterial(C(155,175,189,.8f));
            _softInk=MarkMaterial(C(119,146,160,.52f));
            BuildAtlas();
            BuildFinishBench();
            BuildStateBench();
            BuildHeroBench();
            Select(0);
            _ready=true;
        }

        void OnDestroy()
        {
            foreach(var thing in _owned) if (thing!=null) Destroy(thing);
            Shader.SetGlobalFloat(ClockId,0);
            OutlineIdRegistry.Invalidate();
        }

        void Update()
        {
            if (!_ready || ExternalClock) return;
            if (_running) _clock+=Time.unscaledDeltaTime;
            if (Input.GetKeyDown(KeyCode.Alpha1)) Select(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Select(1);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Select(2);
            if (Input.GetKeyDown(KeyCode.Alpha4)) Select(3);
            if (Input.GetKeyDown(KeyCode.Tab)) Select((_page+1)%_pages.Length);
            if (Input.GetKeyDown(KeyCode.C)) SetLow(!_low);
            if (Input.GetKeyDown(KeyCode.B)) SetBypass(!_bypass);
            if (Input.GetKeyDown(KeyCode.V)) SetOverlays(!_layers);
            if (Input.GetKeyDown(KeyCode.F1)) _hud=!_hud;
            if (Input.GetKeyDown(KeyCode.P)) _running=!_running;
            if (Input.GetKeyDown(KeyCode.O) && _page==2) SetObstruction(!_obstruct);
            if (Input.GetKeyDown(KeyCode.M))
            {
                if (_page==0) SetProbe(_probeMode,(_probeFinish+1)%4);
                if (_page==3) SetHero(_heroMode,(_heroFinish+1)%4);
                if (_page==1)
                {
                    _lightView=(_lightView+1)%3;
                    SetLightAngle(32f+_lightView*62f);
                }
            }
            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (_page==2) SetStateSelection((_stateMode+1)%6);
                else if (_page==1) SetFinishView((_finishView+1)%4);
                else if (_page==3) SetHero((_heroMode+1)%ModeLabels.Length,_heroFinish);
                else SetProbe((_probeMode+1)%ModeLabels.Length,_probeFinish);
            }
            if (Input.GetKeyDown(KeyCode.R))
            {
                _clock=0;
                SetLow(false);
                SetBypass(false);
                SetOverlays(true);
                SetObstruction(false);
                SetProbe(7,0);
                SetStateSelection(0);
                SetFinishView(0);
                SetHero(0,0);
                _lightView=0;
                SetLightAngle(32f);
                PixelartZoom.SetImmediate(_page==3?1.86f:1f);
                SetView(_page==3?HomeYaw+20f:HomeYaw);
            }
            if (Input.GetKeyDown(KeyCode.F))
            {
                _returnToOrbit=!_returnToOrbit;
                SetView(_returnToOrbit ? HomeYaw+30f : HomeYaw);
            }
        }

        void LateUpdate()
        {
            if (!_ready) return;
            SetClock(_clock);
        }

        public void Select(int page)
        {
            _page=Mathf.Clamp(page,0,_pages.Length-1);
            for(var i=0;i<_pages.Length;++i)
                if (_pages[i]!=null) _pages[i].SetActive(i==_page);
            _returnToOrbit=false;
            PixelartZoom.SetImmediate(_page==3?1.86f:1f);
            SetView(_page==3?HomeYaw+20f:HomeYaw);
            OutlineIdRegistry.Invalidate();
        }

        public void SetView(float yaw)
        {
            orbit.Configure(_page==3?new Vector3(0f,2.25f,0):new Vector3(0f,.63f,.32f),yaw,30f,54f);
            UpdateCaptions();
        }

        public void SetClock(float time)
        {
            _clock=time;
            Shader.SetGlobalFloat(ClockId,time);
            UpdateCaptions();
        }

        void UpdateCaptions()
        {
            foreach(var t in _captions)
                if (t.gameObject.activeInHierarchy) t.rotation=mainCamera.transform.rotation;
        }

        public void SetProbe(int mode,int finish)
        {
            _probeMode=Mathf.Clamp(mode,0,ModeLabels.Length-1);
            _probeFinish=Mathf.Clamp(finish,0,3);
            if (_probe==null) return;
            ConfigureSwatch(_probe,_probeMode);
            _probe.Finish=_probeFinish;
            Apply(_probe);
            if (_probeLegend!=null)
                _probeLegend.Text="对照  "+ModeLabels[_probeMode]+" / "+FinishLabels[_probeFinish];
            OutlineIdRegistry.Invalidate();
        }

        public void SetFinishView(int view)
        {
            _finishView=Mathf.Clamp(view,0,3);
            if (_finishProbe==null) return;
            _finishProbe.Finish=_finishView==1 || _finishView==3 ? 0 : 3;
            _finishProbe.Mode=_finishView==2 || _finishView==3 ? 0 : 3;
            Apply(_finishProbe);
            if (_finishLegend!=null)
                _finishLegend.Text=new[]{"描边和表皮","仅描边","仅表皮","无强化"}[_finishView];
            OutlineIdRegistry.Invalidate();
        }

        public void SetHero(int mode,int finish)
        {
            _heroMode=Mathf.Clamp(mode,0,ModeLabels.Length-1);
            _heroFinish=Mathf.Clamp(finish,0,3);
            if (_hero==null) return;
            ConfigureSwatch(_hero,_heroMode);
            _hero.Finish=_heroFinish;
            Apply(_hero);
            OutlineIdRegistry.Invalidate();
        }

        public void SetTestCaption(bool visible)
        {
            if (_probeLegend!=null) _probeLegend.gameObject.SetActive(visible);
        }

        public void SetBypass(bool value)
        {
            _bypass=value;
            foreach(var s in _samples) Apply(s);
            OutlineIdRegistry.Invalidate();
        }

        public void SetLow(bool value)
        {
            _low=value;
            foreach(var s in _samples) Apply(s);
            ApplyMarkers();
            OutlineIdRegistry.Invalidate();
        }

        public void SetOverlays(bool value)
        {
            _layers=value;
            foreach(var go in _overlays) go.SetActive(value);
            foreach(var sample in _samples) Apply(sample);
            OutlineIdRegistry.Invalidate();
        }

        public void SetObstruction(bool value)
        {
            _obstruct=value;
            if (_shutter!=null) _shutter.gameObject.SetActive(value);
            OutlineIdRegistry.Invalidate();
        }

        public void MoveShutter(float x)
        {
            if (_shutter!=null)
            {
                Vector3 p=_shutter.localPosition;
                p.x=x;
                _shutter.localPosition=p;
            }
        }

        public void SetStateSelection(int index)
        {
            _stateMode=Mathf.Clamp(index,0,5);
            if (_stateProbe==null) return;
            ApplyStateProbe();
            OutlineIdRegistry.Invalidate();
        }

        public void SetLightAngle(float yaw)
        {
            keyLight.transform.rotation=Quaternion.Euler(53f,yaw,0);
            var rig=mainCamera.GetComponent<PixelartCameraRig>();
            if (rig!=null) rig.PushLightGlobals();
        }


        static readonly string[] PageTitles={"稀有度与流动描边","材质、表皮和轮廓","场景状态与遮挡","折光仪近观"};
        const string HudTitle="状态描边实验室  /  ";
        const string HudNavigation="     [1-4 / Tab] 换页    [右拖 / 滚轮] 检视";
        const string HudToggles="     B 原描边   C 低彩   P 暂停   F 侧视   R 复位";
        static readonly string[] HudHints={HudTitle,HudNavigation,HudToggles,
            "空格 换对照描边   M 换表皮","空格 换右侧对照   M 转主光",
            "空格 改状态   O 遮挡   V 指示层","空格 换描边   M 换表皮"};

        void OnGUI()
        {
            if (!_ready || !_hud || ExternalClock) return;
            string title=PageTitles[_page];
            if (_page==3) title+="  "+ModeLabels[_heroMode]+" / "+FinishLabels[_heroFinish];
            float scale=Mathf.Max(.65f,Mathf.Min(Screen.width/1440f,1.2f));
            var style=new GUIStyle(GUI.skin.label)
            {
                font=_font,fontSize=17,alignment=TextAnchor.MiddleLeft,
                normal={textColor=new Color(.91f,.95f,1f)}
            };
            Matrix4x4 old=GUI.matrix;
            Color oldColor=GUI.color;
            GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(scale,scale,1));
            GUI.color=new Color(.07f,.10f,.15f,.91f);
            GUI.DrawTexture(new Rect(22,19,930,63),Texture2D.whiteTexture);
            GUI.color=Color.white;
            GUI.Label(new Rect(37,22,905,25),HudTitle+title+HudNavigation,style);
            GUI.Label(new Rect(37,48,905,24),HudHints[_page+3]+HudToggles,style);
            GUI.matrix=old;
            GUI.color=oldColor;
        }

        static Color C(int r,int g,int b,float a=1)=>new Color(r/255f,g/255f,b/255f,a);
        T Own<T>(T thing) where T:Object
        {
            _owned.Add(thing);
            return thing;
        }

        Material FinishMaterial(string name, Color color)
        {
            var m=Own(new Material(_specShader){name=name,hideFlags=HideFlags.DontSave});
            m.SetColor(BaseId,color);
            m.SetFloat("_Stamped",0);
            return m;
        }

        Material MarkMaterial(Color color)
        {
            var m=Own(new Material(_markShader){hideFlags=HideFlags.DontSave});
            m.SetColor(BaseId,color);
            return m;
        }

        MeshRenderer MeshObject(Transform parent,string name,Vector3 p,Mesh mesh,Material material)
        {
            var go=new GameObject(name);
            go.transform.SetParent(parent,false);
            go.transform.localPosition=p;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            if (material.shader==_markShader)
            {
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
            }
            return renderer;
        }

        GameObject Section(int id,string name)
        {
            var go=new GameObject(name);
            go.transform.SetParent(transform,false);
            _pages[id]=go;
            return go;
        }

        MeshRenderer Plate(Transform parent,string name,float x,float y,float z,float w,float d,float h,Material m)
            => MeshObject(parent,name,new Vector3(x,y,z),Own(OutlineLabMesh.Plate(w,d,h)),m);

        OutlineLabCaption Caption(Transform parent,string value,float x,float y,float z,float size,Color color)
        {
            var go=new GameObject("Caption "+value);
            go.transform.SetParent(parent,false);
            go.transform.localPosition=new Vector3(x,y,z);
            var t=go.AddComponent<OutlineLabCaption>();
            t.Bind(_captionFont,MarkMaterial(color),size,value);
            _captions.Add(go.transform);
            return t;
        }
    }
}
