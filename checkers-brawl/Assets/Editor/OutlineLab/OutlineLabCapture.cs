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
            "atlas.png","a-b-monochrome.png","a-b-prism.png","glaze.png","glaze-only.png",
            "states.png","states-low.png","mixed.png","wall.png","states-no-markers.png","atlas-original-pass.png",
            "disabled-mixed.png","disabled-wall.png",
            "prism-instrument.png","prism-instrument-rear.png","prism-instrument-outline.png",
            "prism-instrument-disabled.png","disabled-camera-a.png","disabled-camera-b.png",
            "atlas-later.png","glaze-base.png",
            "mono-top-a.png","mono-top-b.png","mono-top-c.png","mono-near.png","mono-near-base.png"
        };
        static readonly string[] ClipNames={"rarity-motion","glaze-motion","states-orbit","prism-instrument-orbit","disabled-camera"};
        const int FirstCameraWitness=17;
        static readonly Vector3 BandFocus=new Vector3(0,1.27f,-4.98f);
        const int FirstTopWitness=21, NearWitness=24, NearOriginal=25;
        static readonly Vector3 MonoHead=new Vector3(-9.75f,.30f+1.43f*1.30f,-4.73f);
        static readonly Vector3 RareHead=new Vector3(-1.95f,.30f+1.43f*1.12f,5.30f);
        static bool Armed=>SessionState.GetBool(ArmedKey,false);
        static OutlineLabHost _lab;
        static RenderTexture _target;
        static Texture2D _full,_small;
        static Color32[] _canvas, _monochrome, _locked, _firstBandCamera, _earlyAtlas, _glazeBoth, _glazeOnly, _farOriginal, _topA, _topB, _nearA;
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

                int stillCount=_heroOnly?FirstCameraWitness:ShotNames.Length;
                if (_shot<stillCount)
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
                    bool expected=shot!=10 && shot!=13 && shot!=14 && shot!=NearOriginal;
                    if (OutlineIdRegistry.HasStyles != expected)
                        throw new InvalidOperationException("Outline state variant activation mismatch on "+ShotNames[shot]);
                    if (shot==0) _earlyAtlas=_full.GetPixels32();
                    if (shot==1) _monochrome=_full.GetPixels32();
                    if (shot==2) _failedWitness=!VerifyProbeDifference(_monochrome,_full.GetPixels32());
                    if (shot==3) _glazeBoth=_full.GetPixels32();
                    if (shot==4) _glazeOnly=_full.GetPixels32();
                    if (shot==5) _locked=_full.GetPixels32();
                    if (shot==9) _failedWitness|=!VerifyDisabledInterior(_locked,_full.GetPixels32());
                    if (shot==12) _failedWitness|=!VerifyDisabledOcclusion(_full.GetPixels32());
                    if (shot==FirstCameraWitness) _firstBandCamera=_full.GetPixels32();
                    if (shot==FirstCameraWitness+1)
                        _failedWitness|=!VerifyStationaryBandPhase(_firstBandCamera,_full.GetPixels32());
                    if (shot==19) _failedWitness|=!VerifyOutlineMotion(_earlyAtlas,_full.GetPixels32());
                    if (shot==20) _failedWitness|=!VerifySeparateGlaze(_glazeBoth,_glazeOnly,_full.GetPixels32());
                    if (shot==10)
                    {
                        _farOriginal=_full.GetPixels32();
                        _failedWitness|=!VerifySingleRow(_earlyAtlas,_farOriginal,RareHead,true,"rarity, standard view");
                    }
                    if (shot==FirstTopWitness) _topA=_full.GetPixels32();
                    if (shot==FirstTopWitness+1) _topB=_full.GetPixels32();
                    if (shot==FirstTopWitness+2)
                    {
                        _failedWitness|=!VerifyTopCycle(_topA,_topB,_full.GetPixels32());
                        _failedWitness|=!VerifySingleRow(_topA,_farOriginal,MonoHead,false,"monochrome, 54m / normal zoom");
                    }
                    if (shot==NearWitness) _nearA=_full.GetPixels32();
                    if (shot==NearOriginal)
                        _failedWitness|=!VerifySingleRow(_nearA,_full.GetPixels32(),MonoHead,false,"monochrome, 31m / close projection");
                    if (shot==0 || shot==10 || shot>=FirstTopWitness)
                    {
                        ReadNativeCanvas(_full.GetPixels32());
                        string name=Path.GetFileNameWithoutExtension(ShotNames[shot])+"-canvas-1x.png";
                        File.WriteAllBytes(Path.Combine(_out,name),_small.EncodeToPNG());
                    }
                    File.WriteAllBytes(Path.Combine(_out,ShotNames[shot]),_full.EncodeToPNG());
                    Debug.Log("[OutlineLab] "+ShotNames[shot]);
                    return;
                }

                int c=_shot-stillCount+(_heroOnly?3:0);
                if (!_clips || c>=(_heroOnly?4:ClipNames.Length))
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
                ReadNativeCanvas(pixels);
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
            _lab.MainCamera.GetComponent<PixelartCameraRig>().deriveOrthographicSize=true;
            bool cameraWitness=shot==FirstCameraWitness || shot==FirstCameraWitness+1;
            bool lateAtlas=shot==19, glazeBase=shot==20, topWitness=shot>=FirstTopWitness;
            _lab.Select(cameraWitness?2:lateAtlas||topWitness?0:glazeBase?1:shot>=13?3:shot<3||shot==10?0:shot<5?1:2);
            _lab.SetBypass(shot==10 || shot==NearOriginal);
            _lab.SetClock(shot==FirstTopWitness+1?1.35135f:shot==FirstTopWitness+2 ? .67568f:
                topWitness ? 2.02703f : lateAtlas?3.24f:1.5f);
            _lab.SetTestCaption(shot!=1 && shot!=2);
            _lab.SetLightAngle(32f);
            _lab.SetGlazeView(shot==4?2:glazeBase?3:0);
            _lab.SetProbe(shot==1?2:shot==2?3:7);
            _lab.SetStateSelection(shot==7?4:shot==11||shot==12||cameraWitness?5:0);
            _lab.SetLow(shot==6);
            _lab.SetOverlays(shot!=9);
            _lab.SetObstruction(shot==8||shot==12);
            if (shot==8 || shot==12) _lab.MoveShutter(shot==12?-2.90f:2.92f);
            if(shot==NearWitness || shot==NearOriginal)
            {
                // Real camera and projection changes, not the game's post-composite digital crop.
                // This preserves the integer 2x presentation, so a sampled block is one art texel.
                var camera=_lab.MainCamera;
                var rig=camera.GetComponent<PixelartCameraRig>();
                rig.deriveOrthographicSize=false;
                camera.orthographicSize=.5f*PixelScaleContract.ReferenceVisibleMeters/1.64f;
                _lab.SetView(OutlineLabHost.HomeYaw,new Vector3(-9.75f,1.25f,-4.73f),31f);
            }
            else if(cameraWitness)
            {
                PixelartZoom.SetImmediate(1.57f);
                _lab.SetView(OutlineLabHost.HomeYaw+(shot==FirstCameraWitness?-21f:28f),BandFocus);
            }
            else if(shot>=13 && shot<FirstCameraWitness)
            {
                _lab.SetHero(shot==15?8:shot==16?10:0);
                _lab.SetView(OutlineLabHost.HomeYaw+(shot==14?199f:20f));
            }
        }

        static void PoseClip(int clip,int frame)
        {
            if (frame==0)
            {
                _lab.MainCamera.GetComponent<PixelartCameraRig>().deriveOrthographicSize=true;
                _lab.Select(clip==4?2:clip);
                _lab.SetTestCaption(true);
                _lab.SetBypass(false);
                _lab.SetLow(false);
                _lab.SetOverlays(true);
                _lab.SetObstruction(clip==2);
                if(clip==4)
                {
                    _lab.SetStateSelection(5);
                    PixelartZoom.SetImmediate(1.57f);
                }
            }
            float phase=frame/59f;
            _lab.SetClock(frame/(float)Fps);
            if (clip==0)
            {
                if(frame==0 || frame==20 || frame==40)
                    _lab.SetProbe(frame==0?7:frame==20?8:9);
            }
            else if (clip==1)
            {
                if(frame==0 || frame==20 || frame==40) _lab.SetGlazeView(frame/20);
                _lab.SetLightAngle(32f);
                _lab.SetView(OutlineLabHost.HomeYaw+Mathf.Sin(phase*6.283185f)*13);
            }
            else if (clip==2)
            {
                if(frame==0 || frame==20 || frame==40)
                    _lab.SetStateSelection(frame==0?1:frame==20?4:5);
                if(frame==30) _lab.SetLow(true);
                _lab.MoveShutter(Mathf.Lerp(-6.75f,2.95f,Mathf.SmoothStep(0f,1f,phase)));
                _lab.SetView(OutlineLabHost.HomeYaw+Mathf.Sin(phase*6.283185f)*19);
            }
            else if(clip==3)
            {
                if(frame==0 || frame==26 || frame==47)
                    _lab.SetHero(frame==0?0:frame==26?8:10);
                _lab.SetLightAngle(32+Mathf.Sin(phase*6.283185f)*26);
                _lab.SetView(OutlineLabHost.HomeYaw+20+phase*360f);
            }
            else
            {
                // A camera-facing stencil should not follow the changing face normals.
                _lab.SetView(OutlineLabHost.HomeYaw+24f*Mathf.Cos(phase*6.2831853f),BandFocus);
            }
        }

        static void ReadNativeCanvas(Color32[] pixels)
        {
            // Runtime uses an exact 2x upscale. Read one texel per 2x2 block, not a resampled screenshot.
            int w=W/2;
            for(int y=0;y<H/2;++y)
                for(int x=0;x<w;++x) _canvas[y*w+x]=AtArtPixel(pixels,x,y);
            _small.SetPixels32(_canvas);
            _small.Apply(false,false);
        }

        static Color32 AtArtPixel(Color32[] pixels,int x,int y)=>pixels[(2*y+1)*W+2*x+1];
        static int Gray(Color32 c)=>(c.r+c.g+c.b)/3;
        static bool Achromatic(Color32 c)=>Mathf.Max(c.r,c.g,c.b)-Mathf.Min(c.r,c.g,c.b)<12;

        static bool VerifyTopCycle(Color32[] a,Color32[] b,Color32[] c)
        {
            var s=_lab.MainCamera.WorldToScreenPoint(MonoHead)*.5f;
            int x0=Mathf.RoundToInt(s.x),y0=Mathf.RoundToInt(s.y);
            for(int x=x0-10;x<=x0+10;x++)
            for(int y=y0+9;y<=y0+33;y++)
            {
                Color32 p=AtArtPixel(a,x,y),q=AtArtPixel(b,x,y),r=AtArtPixel(c,x,y);
                if(!Achromatic(p)||!Achromatic(q)||!Achromatic(r)) continue;
                int v=Gray(p),w=Gray(q),z=Gray(r);
                if(v>=210 && w>=80 && w<=192 && z<=55)
                {
                    Debug.Log($"[OutlineLab] fixed top canvas pixel ({x},{H/2-1-y}): {v} -> {w} -> {z}, camera unchanged.");
                    return true;
                }
            }
            Debug.LogError("[OutlineLab] fixed top outline did not pass through white, grey and near-black.");
            return false;
        }

        static bool VerifySingleRow(Color32[] styled,Color32[] original,Vector3 head,bool chromatic,string label)
        {
            var s=_lab.MainCamera.WorldToScreenPoint(head)*.5f;
            int x0=Mathf.RoundToInt(s.x),y0=Mathf.RoundToInt(s.y);
            int measured=0,maxWidth=0;
            for(int x=x0-8;x<=x0+8;x++)
            {
                int streak=0,largest=0;
                for(int y=y0+6;y<=y0+45;y++)
                {
                    Color32 p=AtArtPixel(styled,x,y),q=AtArtPixel(original,x,y);
                    int gap=Mathf.Max(Mathf.Abs(p.r-q.r),Mathf.Abs(p.g-q.g),Mathf.Abs(p.b-q.b));
                    bool hit=gap>=57 && (chromatic ? p.b-p.r>=44 : Gray(p)>=205 && Achromatic(p));
                    streak=hit?streak+1:0;
                    largest=Mathf.Max(streak,largest);
                }
                if(largest>0) ++measured;
                maxWidth=Mathf.Max(largest,maxWidth);
            }
            bool ok=measured>=10 && maxWidth==1;
            string info=$"[OutlineLab] {label}: one-pixel silhouette, {measured} columns, widest run {maxWidth} canvas pixel(s).";
            if(ok) Debug.Log(info); else Debug.LogError(info);
            return ok;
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

        static bool VerifyOutlineMotion(Color32[] a,Color32[] b)
        {
            int monochrome=0,rarity=0;
            for(int y=H-790;y<H-583;y++) for(int x=150;x<362;x++)
            {
                var c=a[y*W+x];var d=b[y*W+x];
                if(Mathf.Abs(c.r-c.g)<=4 && Mathf.Abs(d.r-d.g)<=4 && Mathf.Abs(c.r-d.r)>=12)
                    ++monochrome;
            }
            for(int y=H-408;y<H-242;y++) for(int x=145;x<1770;x++)
            {
                var c=a[y*W+x];var d=b[y*W+x];
                if(Mathf.Max(Mathf.Abs(c.r-d.r),Mathf.Abs(c.g-d.g),Mathf.Abs(c.b-d.b))>=14)
                    ++rarity;
            }
            string metric=$"[OutlineLab] outline motion: {monochrome} neutral reference pixels; {rarity} rarity edge pixels.";
            bool ok=monochrome>=80 && rarity>=140;
            if(ok) Debug.Log(metric); else Debug.LogError(metric);
            return ok;
        }

        static bool VerifySeparateGlaze(Color32[] together,Color32[] glaze,Color32[] original)
        {
            Vector3 c=_lab.MainCamera.WorldToScreenPoint(new Vector3(7.70f,1.28f,-5.47f));
            int affectedByGlaze=0, retainedGlazeInGaps=0, hasBand=0;
            int cy=Mathf.RoundToInt(c.y),cx=Mathf.RoundToInt(c.x);
            for(int y=cy-28;y<=cy+28;y++) for(int x=cx-39;x<=cx+39;x++)
            {
                int i=y*W+x;
                var a=together[i];var b=glaze[i];var d=original[i];
                bool changed=Mathf.Max(Mathf.Abs(b.r-d.r),Mathf.Abs(b.g-d.g),Mathf.Abs(b.b-d.b))>=12;
                if(changed) ++affectedByGlaze;
                if(changed && a.Equals(b)) ++retainedGlazeInGaps;
                if(!a.Equals(b) && RedWarning(a)) ++hasBand;
            }
            bool ok=affectedByGlaze>=300 && retainedGlazeInGaps>=150 && hasBand>=100;
            string metric=$"[OutlineLab] independent cosmetic glaze: {affectedByGlaze} changed; {retainedGlazeInGaps} identical gaps when locked; {hasBand} separate red bands.";
            if(ok) Debug.Log(metric); else Debug.LogError(metric);
            return ok;
        }

        static bool VerifyStationaryBandPhase(Color32[] a,Color32[] b)
        {
            static bool SaturatedBand(Color32 c)=>c.r>150 && c.r>c.g+64 && c.r>c.b+54;
            int redA=0,redB=0,diff=0,total=0;
            // A fixed patch entirely inside the locked object's silhouette from both angles.
            for(int y=H/2-30;y<H/2+30;y+=2)
            for(int x=W/2-46;x<W/2+46;x+=2)
            {
                bool before=SaturatedBand(a[y*W+x]), after=SaturatedBand(b[y*W+x]);
                if(before) ++redA;
                if(after) ++redB;
                if(before!=after) ++diff;
                ++total;
            }
            bool ok=redA>total/5 && redB>total/5 && redA<total/2 && redB<total/2 && diff<=total/30;
            string metric=$"[OutlineLab] screen stripe phase after 49 degree camera orbit: {redA}/{redB} saturated pixels; {diff}/{total} different classifications.";
            if(ok) Debug.Log(metric); else Debug.LogError(metric);
            return ok;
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
