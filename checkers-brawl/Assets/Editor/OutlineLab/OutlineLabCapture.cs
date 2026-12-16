using System;
using System.IO;
using System.Globalization;
using CheckersBrawl.OutlineLab;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using CheckersBrawl.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    [InitializeOnLoad]
    public static class OutlineLabCapture
    {
        const string ArmedKey="PC3D_OutlineLabCapture";
        const int W=1920, H=1080, Fps=12;
        static readonly string[] ShotNames=
        {
            "atlas.png","a-b-monochrome.png","a-b-prism.png","material.png","surface-only.png",
            "states.png","states-low.png","mixed.png","wall.png","states-no-markers.png","atlas-original-pass.png",
            "disabled-mixed.png","disabled-wall.png",
            "prism-instrument.png","prism-instrument-rear.png","prism-instrument-outline.png",
            "prism-instrument-disabled.png"
        };
        static readonly string[] ClipNames={"rarity-motion","material-motion","states-orbit","prism-instrument-orbit"};
        static bool Armed=>SessionState.GetBool(ArmedKey,false);
        static OutlineLabHost _lab;
        static RenderTexture _target;
        static Texture2D _full,_small;
        static Color32[] _canvas, _monochrome, _locked;
        static int _shot,_frame,_last=-1,_waitFrames;
        static string _out;
        static bool _clips, _failedWitness, _stillPosed, _clipPosed, _heroOnly;

        static OutlineLabCapture()
        {
            if (Armed) EditorApplication.update+=Tick;
        }

        public static void BuildAndCaptureHeadless()
        {
            if (Armed) return;
            try
            {
                OutlineLabSceneSetup.Build();
                EditorSceneManager.OpenScene(OutlineLabSceneSetup.ScenePath,OpenSceneMode.Single);
                SessionState.SetBool(ArmedKey,true);
                EditorApplication.update+=Tick;
                EditorApplication.isPlaying=true;
            }
            catch(Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            try
            {
                if (_lab==null)
                {
                    _lab=UnityEngine.Object.FindFirstObjectByType<OutlineLabHost>();
                    if(_lab==null || !_lab.Ready)
                    {
                        _lab=null;
                        if (++_waitFrames>420) throw new InvalidOperationException("Outline Lab did not start.");
                        return;
                    }
                    if (_lab.SpecimenCount<20) throw new InvalidOperationException("Comparison bench is incomplete.");
                    _out=Path.GetFullPath(Environment.GetEnvironmentVariable("PC3D_OUTLINELAB_OUT")
                        ?? "../temp/scene-review/outline-lab");
                    Directory.CreateDirectory(_out);
                    _clips=Environment.GetEnvironmentVariable("PC3D_OUTLINELAB_CLIPS")!="0";
                    _heroOnly=Environment.GetEnvironmentVariable("PC3D_OUTLINELAB_HERO_ONLY")=="1";
                    _shot=_heroOnly?13:0;
                    PixelScaleService.SetScale(PixelScaleContract.PixelScaleDefault);
                    Screen.SetResolution(W,H,false);
                    Time.captureFramerate=Fps;
                    _lab.ExternalClock=true;
                    _target=new RenderTexture(W,H,24,RenderTextureFormat.ARGB32)
                    {
                        name="Outline lab comparison camera",filterMode=FilterMode.Point
                    };
                    _lab.MainCamera.targetTexture=_target;
                    _full=new Texture2D(W,H,TextureFormat.RGB24,false);
                    _small=new Texture2D(W/2,H/2,TextureFormat.RGB24,false);
                    _canvas=new Color32[W*H/4];
                    _waitFrames=4;
                    return;
                }
                if (_last==Time.frameCount) return;
                _last=Time.frameCount;
                if (_waitFrames-- > 0) return;

                if (_shot<ShotNames.Length)
                {
                    int shot=_shot;
                    if (!_stillPosed)
                    {
                        PoseStill(shot);
                        // Page activation and depth/normal registration settle in the real play loop before a manual render.
                        _stillPosed=true;
                        _waitFrames=1;
                        return;
                    }
                    _stillPosed=false;
                    _shot++;
                    ReadCamera();
                    bool expected=shot!=10 && shot!=13 && shot!=14;
                    if (OutlineIdRegistry.HasStyles != expected)
                        throw new InvalidOperationException("Outline state variant activation mismatch on "+ShotNames[shot]);
                    if (shot==1) _monochrome=_full.GetPixels32();
                    if (shot==2) _failedWitness=!VerifyProbeDifference(_monochrome,_full.GetPixels32());
                    if (shot==5) _locked=_full.GetPixels32();
                    if (shot==9) _failedWitness|=!VerifyDisabledInterior(_locked,_full.GetPixels32());
                    if (shot==12) _failedWitness|=!VerifyDisabledOcclusion(_full.GetPixels32());
                    File.WriteAllBytes(Path.Combine(_out,ShotNames[shot]),_full.EncodeToPNG());
                    Debug.Log("[OutlineLab] "+ShotNames[shot]);
                    return;
                }

                int c=_shot-ShotNames.Length+(_heroOnly?3:0);
                if (!_clips || c>=ClipNames.Length)
                {
                    Done(_failedWitness?1:0);
                    return;
                }
                int frame=_frame;
                if (frame==0 && !_clipPosed)
                {
                    PoseClip(c,frame);
                    _clipPosed=true;
                    _waitFrames=1;
                    return;
                }
                if (frame>0)
                    PoseClip(c,frame);
                _frame++;
                var dir=Path.Combine(_out,ClipNames[c]);
                if (frame==0) Directory.CreateDirectory(dir);
                ReadCamera();
                var pixels=_full.GetPixels32();
                int w=W/2;
                for(int y=0;y<H/2;++y)
                    for(int x=0;x<w;++x) _canvas[y*w+x]=pixels[(2*y+1)*W+2*x+1];
                _small.SetPixels32(_canvas);
                _small.Apply(false,false);
                File.WriteAllBytes(Path.Combine(dir,$"frame_{frame:D4}.png"),_small.EncodeToPNG());
                if (_frame>=60)
                {
                    var timestamps=new string[_frame];
                    for(int i=0;i<_frame;++i)
                    {
                        double seconds=Math.Round(i*100.0/Fps)/100.0;
                        timestamps[i]=i+" "+seconds.ToString("F2",CultureInfo.InvariantCulture);
                    }
                    File.WriteAllLines(Path.Combine(dir,"frames.txt"),timestamps);
                    Debug.Log("[OutlineLab] "+ClipNames[c]+": 60 frames @12 fps");
                    _shot++;
                    _frame=0;
                    _clipPosed=false;
                }
            }
            catch(Exception e){Debug.LogException(e);Done(1);}
        }

        static void PoseStill(int shot)
        {
            _lab.Select(shot>=13 ? 3 : shot<3 || shot==10 ? 0 : shot<5 ? 1 : 2);
            _lab.SetBypass(shot==10);
            _lab.SetClock(1.5f);
            _lab.SetTestCaption(shot!=1 && shot!=2);
            _lab.SetLightAngle(32f);
            _lab.SetFinishView(shot==4?2:0);
            _lab.SetProbe(shot==1?2:shot==2?3:7,0);
            _lab.SetStateSelection(shot==7?4:shot==11||shot==12?5:0);
            _lab.SetLow(shot==6);
            _lab.SetOverlays(shot!=9);
            _lab.SetObstruction(shot==8||shot==12);
            if (shot==8 || shot==12) _lab.MoveShutter(shot==12?-2.90f:2.92f);
            if(shot>=13)
            {
                _lab.SetHero(shot==15?8:shot==16?10:0,0);
                _lab.SetView(OutlineLabHost.HomeYaw+(shot==14?199f:20f));
            }
        }

        static void PoseClip(int clip,int frame)
        {
            if (frame==0)
            {
                _lab.Select(clip);
                _lab.SetTestCaption(true);
                _lab.SetBypass(false);
                _lab.SetLow(false);
                _lab.SetOverlays(true);
                _lab.SetObstruction(clip==2);
            }
            float phase=frame/59f;
            _lab.SetClock(frame/(float)Fps);
            if (clip==0)
            {
                if(frame==0 || frame==20 || frame==40)
                    _lab.SetProbe(frame==0?7:frame==20?8:9,0);
            }
            else if (clip==1)
            {
                if(frame==0 || frame==20 || frame==40) _lab.SetFinishView(frame/20);
                _lab.SetLightAngle(32+Mathf.Sin(phase*6.283185f)*57);
                _lab.SetView(OutlineLabHost.HomeYaw+Mathf.Sin(phase*6.283185f)*17);
            }
            else if (clip==2)
            {
                if(frame==0 || frame==20 || frame==40)
                    _lab.SetStateSelection(frame==0?1:frame==20?4:5);
                if(frame==30) _lab.SetLow(true);
                _lab.MoveShutter(Mathf.Lerp(-6.75f,2.95f,Mathf.SmoothStep(0f,1f,phase)));
                _lab.SetView(OutlineLabHost.HomeYaw+Mathf.Sin(phase*6.283185f)*19);
            }
            else
            {
                if(frame==0 || frame==26 || frame==47)
                    _lab.SetHero(frame==0?0:frame==26?8:10,0);
                _lab.SetLightAngle(32+Mathf.Sin(phase*6.283185f)*26);
                _lab.SetView(OutlineLabHost.HomeYaw+20+phase*360f);
            }
        }

        static void ReadCamera()
        {
            _lab.MainCamera.Render();
            var prev=RenderTexture.active;
            try
            {
                RenderTexture.active=_target;
                _full.ReadPixels(new Rect(0,0,W,H),0,0,false);
                _full.Apply(false,false);
            }
            finally { RenderTexture.active=prev; }
        }

        static bool VerifyProbeDifference(Color32[] monochrome,Color32[] prism)
        {
            // Switch only the outline of the fixed near-right specimen. Confirm the main surface in the
            // center is untouched while the actual pixels near its outline respond (not just profile values).
            Vector3 q=_lab.MainCamera.WorldToScreenPoint(new Vector3(9.75f,1.29f,-4.73f));
            int cx=Mathf.RoundToInt(q.x),cy=Mathf.RoundToInt(q.y);
            const int half=126;
            int delta=0, outside=0;
            for(int y=0;y<H;++y)
            for(int x=0;x<W;++x)
            {
                Color32 a=monochrome[y*W+x],b=prism[y*W+x];
                if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)<35) continue;
                if (Math.Abs(x-cx)<half && Math.Abs(y-cy)<half) delta++;
                else outside++;
            }
            bool ok=delta>=20 && outside<=Mathf.Max(220,delta/2);
            string metric=$"[OutlineLab] same-model edge swap: {delta} changed local pixels; {outside} outside witness.";
            if(ok) Debug.Log(metric); else Debug.LogError(metric);
            return ok;
        }

        static bool VerifyDisabledInterior(Color32[] enabled,Color32[] hidden)
        {
            Vector3 c=_lab.MainCamera.WorldToScreenPoint(new Vector3(-2.90f,1.22f,4.43f));
            int withRed=0,withoutRed=0;
            for(int y=-31;y<=31;y++) for(int x=-36;x<=36;x++)
            {
                int i=(Mathf.RoundToInt(c.y)+y)*W+Mathf.RoundToInt(c.x)+x;
                if(RedWarning(enabled[i]))withRed++;
                if(RedWarning(hidden[i]))withoutRed++;
            }
            bool success=withRed>=48 && withoutRed<6;
            string msg=$"[OutlineLab] locked face: {withRed} red witness pixels; {withoutRed} with coverage off.";
            if(success) Debug.Log(msg); else Debug.LogError(msg);
            return success;
        }

        static bool VerifyDisabledOcclusion(Color32[] pixels)
        {
            Vector3 c=_lab.MainCamera.WorldToScreenPoint(new Vector3(-2.90f,1.27f,1.51f));
            int leaks=0;
            for(int y=-25;y<=25;y++) for(int x=-45;x<=45;x++)
            {
                int i=(Mathf.RoundToInt(c.y)+y)*W+Mathf.RoundToInt(c.x)+x;
                if(RedWarning(pixels[i]))leaks++;
            }
            string msg=$"[OutlineLab] opaque shutter: {leaks} forbidden-color leaks on sampled face.";
            if(leaks<6) Debug.Log(msg); else Debug.LogError(msg);
            return leaks<6;
        }

        static bool RedWarning(Color32 p)
            =>p.r>126 && p.r-p.g>38 && p.r-p.b>23;

        static void Done(int code)
        {
            EditorApplication.update-=Tick;
            SessionState.SetBool(ArmedKey,false);
            Time.captureFramerate=0;
            if(_lab!=null && _lab.MainCamera!=null) _lab.MainCamera.targetTexture=null;
            if(_target!=null) UnityEngine.Object.DestroyImmediate(_target);
            if(_full!=null) UnityEngine.Object.DestroyImmediate(_full);
            if(_small!=null) UnityEngine.Object.DestroyImmediate(_small);
            Debug.Log($"[OutlineLab] done code={code} folder={_out}");
            EditorApplication.Exit(code);
        }
    }
}
