using UnityEngine;
using UnityEngine.Rendering;
using CheckersBrawl.Rendering.PostLine;

namespace CheckersBrawl.OutlineLab
{
    public sealed partial class OutlineLabHost
    {
        static readonly string[] ModeLabels={"ORIGINAL","SOLID","ZEBRA","PRISM","DASH","BREATHE","SCAN"};
        static readonly string[] FinishLabels={"MATTE","METAL","GLASS","SPECTRAL"};
        static readonly Color Neutral=C(82,102,124), Chalk=C(223,232,237), Muted=C(142,166,184);
        static readonly Color[] Rarities={
            C(200,214,225), C(65,242,132), C(80,172,255),
            C(207,124,255), C(255,199,69), C(255,90,124)
        };

        sealed class Sample
        {
            public Material Material;
            public Color Base, Primary, Secondary;
            public int Mode, Finish;
            public float Mix=1f, Speed=.64f, Frequency=.67f, Inside=.34f;
        }

        Sample SampleAt(Transform parent,string name,float x,float z,float scale,float y=.30f)
        {
            var m=FinishMaterial(name,Neutral);
            var sample=new Sample{Material=m,Base=Neutral,Primary=Chalk,Secondary=C(21,35,54)};
            _samples.Add(sample);
            Vector3 p=new Vector3(x,y,z);
            if (specimenPrefab==null)
            {
                m.SetFloat("_Stamped",1);
                var model=MeshObject(parent,name,p,_specimen,m);
                model.transform.localScale=Vector3.one*scale;
            }
            else
            {
                var slot=new GameObject(name);
                slot.transform.SetParent(parent,false);
                slot.transform.localPosition=p;
                var inst=Instantiate(specimenPrefab,slot.transform,false);
                var renderers=inst.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length==0)
                {
                    inst.SetActive(false);
                    var fallback=MeshObject(slot.transform,"Fallback",Vector3.zero,_specimen,m);
                    fallback.transform.localScale=Vector3.one*scale;
                }
                else
                {
                    slot.AddComponent<OutlineGroup>();
                    Bounds bounds=renderers[0].bounds;
                    foreach(var r in renderers)
                    {
                        bounds.Encapsulate(r.bounds);
                        Material[] mats=r.sharedMaterials;
                        for(int j=0;j<mats.Length;++j) mats[j]=m;
                        r.sharedMaterials=mats;
                    }
                    Vector3 offset=slot.transform.InverseTransformPoint(new Vector3(
                        bounds.center.x,bounds.min.y,bounds.center.z));
                    inst.transform.localPosition-=offset;
                    slot.transform.localScale=Vector3.one*(2f*scale/Mathf.Max(.001f,bounds.size.x,bounds.size.z));
                }
            }
            return sample;
        }

        void Apply(Sample s)
        {
            Material m=s.Material;
            Color primary=s.Primary, secondary=s.Secondary;
            if (_low)
            {
                primary=Grey(s.Primary,.78f,.94f);
                secondary=Grey(s.Secondary,.19f,.49f);
            }
            Color body=s.Base;
            Color rim=new Color(0,0,0,0);
            Color tint=s.Primary;
            if (s.Finish==1)
            {
                body=C(99,76,50);
                tint=C(255,221,161);
                rim=C(248,203,117,.90f);
            }
            if (s.Finish==2)
            {
                body=C(112,172,193);
                tint=C(113,184,210);
                rim=C(234,250,255,.96f);
            }
            if (_low)
                rim=Grey(rim,0,1);
            primary.a=s.Inside;
            secondary.a=_low?0:1;
            m.SetColor(BaseId,body);
            m.SetColor(TintId,tint);
            m.SetColor(RimId,rim);
            m.SetColor(StyleA,primary);
            m.SetColor(StyleB,secondary);
            m.SetVector(StyleId,_bypass?Vector4.zero:new Vector4(s.Mode,s.Mix,s.Speed,s.Frequency));
            m.SetFloat(FinishId,s.Finish);
            m.SetFloat(LowId,_low?.91f:0f);
            bool glass=s.Finish==2;
            m.SetFloat("_SrcBlend",glass?(float)BlendMode.SrcAlpha:(float)BlendMode.One);
            m.SetFloat("_DstBlend",glass?(float)BlendMode.OneMinusSrcAlpha:(float)BlendMode.Zero);
            m.renderQueue=glass?2470:(int)RenderQueue.Geometry;
        }

        static Color Grey(Color c,float min,float max)
        {
            float g=Mathf.Clamp(.213f*c.r+.715f*c.g+.072f*c.b,min,max);
            return new Color(g,g,g,c.a);
        }

        void Deck(Transform root,string k)
        {
            Plate(root,k,0,-.30f,.10f,24.4f,19.7f,.30f,_shell);
            var grid=new OutlineLabMesh.Data();
            // Physical comparison grid: edge ticks only, no line under or through a sample.
            for(int i=0;i<=22;++i)
            {
                float x=-11f+i;
                float l=(i%5==0?.31f:.15f);
                grid.Strip(new Vector2(x,-9.58f+l),new Vector2(x,-9.58f),.030f);
                grid.Strip(new Vector2(x,9.73f-l),new Vector2(x,9.73f),.030f);
            }
            for(int i=0;i<10;++i)
            {
                float z=-9f+i*2;
                grid.Strip(new Vector2(-11.9f,z),new Vector2(-11.72f,z),.037f);
                grid.Strip(new Vector2(11.72f,z),new Vector2(11.9f,z),.037f);
            }
            MeshObject(root,"Frame graduations",new Vector3(0,.007f,0),Own(grid.Build("Graduations")),_softInk);
        }

        void Line(Transform root, float z)
        {
            var d=new OutlineLabMesh.Data();
            d.Strip(new Vector2(-11.6f,z),new Vector2(11.6f,z),.035f);
            MeshObject(root,"Section rule",new Vector3(0,.014f,0),Own(d.Build("Section rule")),_softInk);
        }

        void Base(Transform r,float x,float z,float w=3.20f,float d=2.82f)
            =>Plate(r,"Isolated comparison pedestal",x,0,z,w,d,.30f,_plinth);

        void BuildAtlas()
        {
            Transform r=Section(0,"I | Rarity and kinetic outline").transform;
            Deck(r,"Pose-locked atlas");
            Caption(r,"01   RARITY / SAME SPECIMEN",0,.39f,8.97f,4.1f,Chalk);
            var tiers=new[]{"COMMON","UNCOMMON","RARE","EPIC","LEGEND","RELIC"};
            for(int i=0;i<6;++i)
            {
                float x=-9.75f+i*3.9f,z=5.30f;
                Base(r,x,z,3.29f,2.80f);
                Sample s=SampleAt(r,tiers[i],x,z,1.12f);
                s.Mode=1;s.Primary=Rarities[i];s.Inside=.52f;Apply(s);
                Caption(r,tiers[i],x,.19f,z-1.87f,3.5f,Chalk);
                // Position, label, and number stay readable when the brightness and hue are compared separately.
                Pips(r,x,z-2.44f,i+1);
            }
            Line(r,1.32f);
            Caption(r,"02   KINETIC / SAME SURFACE",0,.19f,.05f,4.3f,Chalk);
            var labels=new[]{"ORIGINAL","ZEBRA","PRISM","TWO-TONE","A/B SWITCH"};
            int[] mode={0,2,3,6,0};
            for(int i=0;i<5;++i)
            {
                float x=-9.15f+i*4.575f,z=-4.1f;
                Base(r,x,z,3.52f,3.62f);
                Sample s=SampleAt(r,labels[i],x,z,1.36f);
                s.Mode=mode[i];s.Speed=i==2?-.56f:.72f;s.Frequency=.76f;s.Inside=.54f;
                if(i==0)s.Base=C(99,119,136);
                if(i==3){s.Primary=C(99,229,226);s.Secondary=C(142,89,234);}
                if(i==4)_probe=s;
                Apply(s);
                Caption(r,labels[i],x,.22f,z-2.27f,3.55f,Chalk);
            }
            _probeLegend=Caption(r,"A/B   ORIGINAL / MATTE",0,.18f,-8.13f,3.5f,Muted);
        }

        void Pips(Transform r,float x,float z,int n)
        {
            var d=new OutlineLabMesh.Data();
            for(int k=0;k<n;++k)
            {
                float a=x+(k-(n-1)*.5f)*.19f;
                d.Strip(new Vector2(a-.059f,z),new Vector2(a+.059f,z),.10f);
            }
            MeshObject(r,"Printed rank",new Vector3(0,.012f,0),Own(d.Build("Rank marks")),_ink);
        }

        void BuildFinishBench()
        {
            Transform r=Section(1,"II | Material and surface variants").transform;
            Deck(r,"Material comparison stage");
            Caption(r,"03   MATERIAL / LIGHT-DRIVEN EDGES",0,.36f,8.85f,4.3f,Chalk);
            var finish=new[]{"MATTE","POLISHED METAL","TINTED GLASS","SPECTRAL SKIN"};
            for(int i=0;i<4;++i)
            {
                float x=-8.65f+i*(17.30f/3f),z=4.65f;
                Base(r,x,z,4.8f,3.8f);
                if(i==2) Backing(r,x,z);
                Sample s=SampleAt(r,finish[i],x,z,1.64f);
                s.Finish=i;s.Base=C(89,108,123);Apply(s);
                Caption(r,finish[i],x,.13f,z-2.55f,3.6f,Chalk);
            }
            Line(r,.85f);
            Caption(r,"04   INDEPENDENT / SKIN + CONTOUR",0,.19f,-.03f,4.3f,Chalk);
            var cases=new[]{"EDGE ONLY","SKIN ONLY","EDGE + SKIN"};
            for(int i=0;i<3;++i)
            {
                float x=(i-1)*7.48f,z=-4.75f;
                Base(r,x,z,5.4f,3.8f);
                Sample s=SampleAt(r,cases[i],x,z,1.64f);
                s.Finish=i==0?0:3;s.Mode=i==1?0:3;s.Frequency=.72f;s.Speed=i==2?-.48f:.64f;
                s.Inside=.42f;Apply(s);
                TextLabel(r,cases[i],x,z,i==2,s);
            }
        }

        void TextLabel(Transform r,string text,float x,float z,bool control,Sample sample)
        {
            var caption=Caption(r,text,x,.20f,z-2.5f,3.6f,Chalk);
            if(control){_finishLegend=caption;_finishProbe=sample;}
        }

        void Backing(Transform r,float x,float z)
        {
            // Behind the glass, not painted onto it. Angle the light or orbit to verify this.
            for(int i=0;i<8;++i)
            {
                float dx=(i-3.5f)*.36f;
                Plate(r,"Glass transmission backing",x+dx,.301f,z+.42f,.18f,3.39f,.014f,
                    i%2==0?_shell:_plinth);
            }
        }
    }
}
