using UnityEngine;
using UnityEngine.Rendering;
using CheckersBrawl.Rendering.PostLine;

namespace CheckersBrawl.OutlineLab
{
    public sealed partial class OutlineLabHost
    {
        static readonly string[] ModeLabels={"ORIGINAL","SOLID","ZEBRA","PRISM","DASH","BREATHE","SCAN",
            "HEIGHT GRAD","FLOW GRAD","DITHER GRAD","LOCKED NET"};
        static readonly string[] FinishLabels={"MATTE","METAL","GLASS","SPECTRAL"};
        static readonly Color Neutral=C(75,77,83), Chalk=C(223,232,237), Muted=C(142,166,184);
        static readonly Color[] Rarities={
            C(200,214,225), C(65,242,132), C(80,172,255),
            C(207,124,255), C(255,199,69), C(255,90,124)
        };

        sealed class Part
        {
            public Material Material;
            public string Role;
            public Color Color;
        }

        sealed class Sample
        {
            public readonly System.Collections.Generic.List<Part> Parts=new System.Collections.Generic.List<Part>();
            public Color Primary, Secondary;
            public int Mode, Finish;
            public float Mix=1f, Speed=.64f, Frequency=.67f, Inside=.63f, Hatch;
        }

        Sample SampleAt(Transform parent,string name,float x,float z,float scale,float y=.30f,bool instrument=false)
        {
            var sample=new Sample{Primary=Chalk,Secondary=C(21,35,54)};
            _samples.Add(sample);
            var slot=new GameObject(name);
            slot.transform.SetParent(parent,false);
            slot.transform.localPosition=new Vector3(x,y,z);
            if (!instrument)
            {
                Material reference=FinishMaterial(name+" / dark neutral reference",Neutral);
                sample.Parts.Add(new Part{Material=reference,Role="Custom",Color=Neutral});
                slot.transform.localScale=Vector3.one*scale;
                MeshObject(slot.transform,name,Vector3.zero,_hexReference,reference);
                return sample;
            }
            slot.AddComponent<OutlineGroup>();

            var inst=Instantiate(specimenPrefab,slot.transform,false);
            foreach(var t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (t.name!="PrismFront") continue;
                // Authoring marker, not an importer-axis assumption: land the optic facing the home camera.
                Vector3 normal=slot.transform.InverseTransformDirection(t.position-inst.transform.position);
                if (normal.x*normal.x+normal.z*normal.z>.001f)
                {
                    float heading=Mathf.Atan2(normal.x,normal.z)*Mathf.Rad2Deg;
                    inst.transform.localRotation=Quaternion.AngleAxis(Mathf.DeltaAngle(heading,180),Vector3.up)
                        *inst.transform.localRotation;
                }
                break;
            }
            var renderers=inst.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length==0)
                throw new System.InvalidOperationException("The specimen is missing mesh renderers.");
            Bounds bounds=renderers[0].bounds;
            var reused=new System.Collections.Generic.Dictionary<Material,Material>();
            foreach(var r in renderers)
            {
                bounds.Encapsulate(r.bounds);
                Material[] mats=r.sharedMaterials;
                for(int j=0;j<mats.Length;++j)
                {
                    var src=mats[j];
                    if (src==null)
                        throw new System.InvalidOperationException("Every specimen slot needs a source material.");
                    if(!reused.TryGetValue(src,out var target))
                    {
                        string role=src.name.StartsWith("Prism_",System.StringComparison.Ordinal)
                            ? src.name.Substring(6).Split('.')[0] : "Custom";
                        Color original=src.HasProperty(BaseId)?src.GetColor(BaseId):
                            src.HasProperty("_Color")?src.color:Neutral;
                        target=FinishMaterial(name+" / "+role,original);
                        reused.Add(src,target);
                        sample.Parts.Add(new Part{Material=target,Role=role,Color=original});
                    }
                    mats[j]=target;
                }
                r.sharedMaterials=mats;
            }
            Vector3 offset=slot.transform.InverseTransformPoint(new Vector3(
                bounds.center.x,bounds.min.y,bounds.center.z));
            inst.transform.localPosition-=offset;
            slot.transform.localScale=Vector3.one*(2f*scale/Mathf.Max(.001f,bounds.size.x,bounds.size.z));
            return sample;
        }

        void Apply(Sample s)
        {
            Color primary=s.Primary, secondary=s.Secondary;
            if (_low)
            {
                primary=Grey(s.Primary,.78f,.94f);
                secondary=Grey(s.Secondary,.19f,.49f);
            }
            primary.a=s.Inside;
            secondary.a=_low?0:1;
            foreach(var part in s.Parts)
            {
                Color body=part.Color, tint=part.Color;
                Color rim=new Color(0,0,0,0);
                int finish=0;
                switch(part.Role)
                {
                    case "Enamel":
                    case "EnamelEdge":
                        bool edge=part.Role=="EnamelEdge";
                        body=edge?C(59,129,155):C(36,84,118);
                        tint=edge?C(86,155,180):body;
                        finish=s.Finish;
                        if(finish==1)
                        {
                            body=edge?C(152,110,58):C(103,71,53);
                            tint=C(255,222,164);
                            rim=C(247,211,131,.72f);
                        }
                        else if(finish==2)
                        {
                            body=C(99,162,178);
                            tint=edge?C(104,192,199):C(58,153,166);
                            rim=C(218,245,249,.83f);
                        }
                        break;
                    case "Iron": body=C(48,61,80);tint=C(132,165,175);finish=1;break;
                    case "Seam": body=C(28,38,56);break;
                    case "Brass": body=C(178,125,63);tint=C(255,211,128);finish=1;break;
                    case "PaleBrass": body=C(228,181,105);tint=C(255,232,177);finish=1;break;
                    case "DarkBrass": body=C(109,73,50);tint=C(190,147,97);finish=1;break;
                    case "Ivory": body=C(230,220,177);break;
                    case "Coral": body=C(239,107,72);break;
                    case "Glass": body=C(75,171,190);tint=C(77,163,190);finish=2;break;
                    case "GlassEdge": body=C(103,189,203);tint=C(112,216,224);finish=2;break;
                    case "Optic": body=C(66,193,181);tint=C(91,244,225);finish=4;break;
                    case "OpticDark": body=C(25,105,126);tint=C(65,175,184);finish=4;break;
                    default: finish=s.Finish; tint=s.Primary; break;
                }
                Material m=part.Material;
                if (_low) rim=Grey(rim,0,1);
                m.SetColor(BaseId,body);
                m.SetColor(TintId,tint);
                m.SetColor(RimId,rim);
                m.SetColor(StyleA,primary);
                m.SetColor(StyleB,secondary);
                m.SetVector(StyleId,_bypass?Vector4.zero:new Vector4(s.Mode,s.Mix,s.Speed,s.Frequency));
                m.SetVector(OverlayId,new Vector4(!_layers || _bypass?0f:s.Hatch,3.25f,0,0));
                m.SetColor(HatchColorId,_low?C(232,232,232,.62f):C(251,83,110,.62f));
                m.SetFloat(FinishId,finish);
                m.SetFloat(LowId,_low?.91f:0f);
                bool glass=finish==2;
                m.SetFloat("_SrcBlend",glass?(float)BlendMode.SrcAlpha:(float)BlendMode.One);
                m.SetFloat("_DstBlend",glass?(float)BlendMode.OneMinusSrcAlpha:(float)BlendMode.Zero);
                m.renderQueue=glass?2470:(int)RenderQueue.Geometry;
            }
        }

        static Color Grey(Color c,float min,float max)
        {
            float g=Mathf.Clamp(.213f*c.r+.715f*c.g+.072f*c.b,min,max);
            return new Color(g,g,g,c.a);
        }

        void Deck(Transform root,string k)
        {
            Plate(root,k,0,-.30f,.70f,24.4f,20.9f,.30f,_shell);
            var grid=new OutlineLabMesh.Data();
            // Physical comparison grid: edge ticks only, no line under or through a sample.
            for(int i=0;i<=22;++i)
            {
                float x=-11f+i;
                float l=(i%5==0?.31f:.15f);
                grid.Strip(new Vector2(x,-9.58f+l),new Vector2(x,-9.58f),.030f);
                grid.Strip(new Vector2(x,10.93f-l),new Vector2(x,10.93f),.030f);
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
            Caption(r,"01   RARITY / DARK HEX PRISM",0,.14f,10.36f,4.1f,Chalk);
            var tiers=new[]{"COMMON","UNCOMMON","RARE","EPIC","LEGEND","RELIC"};
            for(int i=0;i<6;++i)
            {
                float x=-9.75f+i*3.9f,z=5.30f;
                Base(r,x,z,3.29f,2.80f);
                Sample s=SampleAt(r,tiers[i],x,z,1.12f);
                s.Mode=1;s.Primary=Rarities[i];s.Inside=.78f;Apply(s);
                Caption(r,tiers[i],x,.19f,z-1.87f,3.5f,Chalk);
                // Position, label, and number stay readable when the brightness and hue are compared separately.
                Pips(r,x,z-2.44f,i+1);
            }
            Line(r,1.95f);
            Caption(r,"02   EDGE GRADIENTS / SAME SURFACE",0,.14f,1.03f,4.0f,Chalk);
            var labels=new[]{"ZEBRA","SPECTRAL","HEIGHT GRAD","FLOW GRAD","DITHER GRAD","A/B SWITCH"};
            int[] mode={2,3,7,8,9,0};
            for(int i=0;i<labels.Length;++i)
            {
                float x=-9.75f+i*3.9f,z=-4.73f;
                Base(r,x,z,3.29f,3.52f);
                Sample s=SampleAt(r,labels[i],x,z,1.30f);
                ConfigureSwatch(s,mode[i]);
                if(i==labels.Length-1)
                {
                    _probe=s;
                    ConfigureSwatch(s,7);
                    _probeMode=7;
                }
                Apply(s);
                Caption(r,labels[i],x,.22f,z-2.27f,3.55f,Chalk);
            }
            _probeLegend=Caption(r,"A/B   HEIGHT GRAD / MATTE",0,.18f,-8.16f,3.5f,Muted);
        }

        static void ConfigureSwatch(Sample s,int mode)
        {
            s.Mode=mode;
            s.Hatch=0;
            s.Speed=mode==3?-.51f:.57f;
            s.Frequency=.79f;
            s.Inside=.84f;
            s.Primary=Chalk;
            s.Secondary=C(21,35,54);
            if(mode==7){s.Primary=C(255,229,171);s.Secondary=C(163,104,250);}
            if(mode==8){s.Primary=C(129,247,249);s.Secondary=C(247,124,217);}
            if(mode==9){s.Primary=C(255,237,182);s.Secondary=C(107,157,255);}
            if(mode==10)
            {
                s.Mode=4;s.Hatch=.87f;s.Speed=0f;s.Inside=.40f;
                s.Primary=C(253,201,205);s.Secondary=C(96,39,62);
            }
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
            Caption(r,"03   MATERIAL / LIGHT-DRIVEN EDGES",0,.14f,10.36f,4.3f,Chalk);
            var finish=new[]{"LACQUER","POLISHED BRASS","TINTED HOUSING","SPECTRAL SKIN"};
            for(int i=0;i<4;++i)
            {
                float x=-8.65f+i*(17.30f/3f),z=4.29f;
                Base(r,x,z,4.8f,3.8f);
                if(i==2) Backing(r,x,z);
                Sample s=SampleAt(r,finish[i],x,z,1.46f);
                s.Finish=i;Apply(s);
                Caption(r,finish[i],x,.13f,z-2.55f,3.6f,Chalk);
            }
            Line(r,1.28f);
            Caption(r,"04   INDEPENDENT / SKIN + CONTOUR",0,.14f,.45f,4.3f,Chalk);
            var cases=new[]{"EDGE ONLY","SKIN ONLY","EDGE + SKIN"};
            for(int i=0;i<3;++i)
            {
                float x=(i-1)*7.48f,z=-5.05f;
                Base(r,x,z,5.4f,3.8f);
                Sample s=SampleAt(r,cases[i],x,z,1.52f);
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
