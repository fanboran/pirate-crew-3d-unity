using System.Collections.Generic;
using CheckersBrawl.MotifLab;
using UnityEngine;

namespace CheckersBrawl.OutlineLab
{
    public sealed partial class OutlineLabHost
    {
        static readonly ShowcaseState[] StateExamples=
        {
            ShowcaseState.Normal,ShowcaseState.Ready,ShowcaseState.Locked,ShowcaseState.Hazard,
            ShowcaseState.Hazard|ShowcaseState.Selected,ShowcaseState.Locked|ShowcaseState.Selected
        };
        static readonly string[] StateLabels=
        {
            "STANDBY","AVAILABLE","LOCKED","HAZARD","HAZARD + SELECT","LOCKED + SELECT"
        };
        readonly List<KeyValuePair<Material,Color>> _marks=new List<KeyValuePair<Material,Color>>();
        readonly GameObject[] _probeMarkers=new GameObject[6];

        static Color StateColor(ShowcaseState resolved)
        {
            if (resolved==ShowcaseState.Hazard) return C(255,152,83);
            if (resolved==ShowcaseState.Locked) return C(152,169,195);
            if (resolved==ShowcaseState.Ready) return C(109,245,195);
            if (resolved==ShowcaseState.Selected) return C(109,185,255);
            return C(200,215,231);
        }

        void ConfigureState(Sample s,ShowcaseState state)
        {
            ShowcaseState primary=OutlineLabStateRules.Resolve(state);
            s.Primary=StateColor(primary);
            s.Secondary=C(33,46,66);
            s.Inside=.36f;
            s.Speed=0;
            s.Frequency=1.19f;
            s.Mode=0;
            s.Hatch=0;
            if (primary==ShowcaseState.Ready)
            {
                s.Mode=5;s.Speed=.64f;s.Mix=.82f;s.Secondary=C(44,116,105);
            }
            else if (primary==ShowcaseState.Locked)
            {
                s.Mode=4;s.Mix=.88f;s.Frequency=1.30f;s.Secondary=C(98,45,66);
                s.Primary=C(255,208,216);s.Inside=.41f;s.Hatch=.88f;
            }
            else if (primary==ShowcaseState.Hazard)
            {
                s.Mode=6;s.Speed=.98f;s.Mix=1f;s.Secondary=C(113,40,53);
            }
            else if (primary==ShowcaseState.Selected)
            {
                s.Mode=1;s.Mix=.95f;
            }
            Apply(s);
        }

        void ApplyStateProbe()
        {
            ConfigureState(_stateProbe,StateExamples[_stateMode]);
            for(int i=0;i<_probeMarkers.Length;++i)
                if(_probeMarkers[i]!=null)_probeMarkers[i].SetActive(i==_stateMode);
            _stateLegend.Text="LIVE   "+StateLabels[_stateMode];
        }

        void ApplyMarkers()
        {
            foreach(var m in _marks)
            {
                Color c=m.Value;
                if(_low)
                {
                    Color gray=Grey(c,.60f,.91f);
                    c=Color.Lerp(c,gray,.96f);
                }
                m.Key.SetColor(BaseId,c);
            }
        }

        void BuildStateBench()
        {
            Transform r=Section(2,"III | Object states, overlap and occlusion").transform;
            Deck(r,"State rehearsal floor");
            Caption(r,"05   OBJECT STATE / READ THE SHAPE",0,.14f,10.36f,4.18f,Chalk);
            var states=new[]{ShowcaseState.Ready,ShowcaseState.Locked,ShowcaseState.Hazard,ShowcaseState.Selected};
            var names=new[]{"AVAILABLE","LOCKED / NO USE","HAZARD","SELECTED"};
            for(int i=0;i<states.Length;++i)
            {
                float x=-8.72f+i*5.82f,z=4.5f;
                Base(r,x,z,4.66f,3.76f);
                var s=SampleAt(r,names[i],x,z,1.27f);
                ConfigureState(s,states[i]);
                AddStateMarker(r,names[i],x,z,.314f,states[i],true);
                Caption(r,names[i],x,.15f,z-2.42f,3.70f,Chalk);
            }

            // Turning off the indicator layer leaves the material silhouette and the teams untouched.
            _shutter=new GameObject("Opaque screen: no outline style").transform;
            _shutter.SetParent(r,false);
            _shutter.localPosition=new Vector3(-2.90f,0,1.75f);
            Plate(_shutter,"Base way",0,0,0,4.12f,.52f,.22f,_plinth);
            Plate(_shutter,"Opaque test wall",0,.22f,0,3.89f,.34f,2.24f,FinishMaterial("Shutter face",C(91,109,129)));
            var rail=new OutlineLabMesh.Data();
            rail.Strip(new Vector2(-1.73f,0),new Vector2(1.73f,0),.132f);
            MeshObject(_shutter,"High edge witness",new Vector3(0,2.468f,0),Own(rail.Build("Top trim")),_ink);
            _shutter.gameObject.SetActive(false);

            Line(r,.72f);
            Caption(r,"06   MIXED STATES / TEAM READABILITY",0,.14f,-.14f,4.10f,Chalk);
            Base(r,0,-4.98f,5.8f,3.74f);
            _stateProbe=SampleAt(r,"State switching specimen",0,-4.98f,1.40f);
            var layer=new GameObject("Switchable markers");
            layer.transform.SetParent(r,false);
            _overlays.Add(layer);
            for(int i=0;i<StateExamples.Length;++i)
                _probeMarkers[i]=AddStateMarker(layer.transform,StateLabels[i],0,-4.98f,.314f,StateExamples[i],false);
            _stateLegend=Caption(r,"LIVE   STANDBY",0,.18f,-8.48f,3.5f,Muted);
            ApplyStateProbe();

            for(int i=0;i<2;++i)
            {
                float x=i==0?-5.1f:5.1f;
                bool red=i==0;
                Plate(r,"Actor scale reference",x,0,-5.00f,3.16f,2.98f,.13f,_plinth);
                MotifLabMeshUtil.SpawnCrewProxy(r,red?"Red team control":"Blue team control",
                    red,new Vector3(x,.132f,-5.00f),180f,_owned);
                Caption(r,red?"RED TEAM":"BLUE TEAM",x,.15f,-7.05f,3.41f,Chalk);
            }
        }

        GameObject AddStateMarker(Transform root,string name,float x,float z,float y,ShowcaseState state,bool switchable)
        {
            var holder=new GameObject(name+" indicators");
            holder.transform.SetParent(root,false);
            holder.transform.localPosition=new Vector3(x,y,z);
            if(switchable)_overlays.Add(holder);
            ShowcaseState primary=OutlineLabStateRules.Resolve(state);
            if(primary==ShowcaseState.Normal) return holder;
            var key=new OutlineLabMesh.Data();
            if(primary==ShowcaseState.Ready)
            {
                for(int i=0;i<4;++i)key.Arc(1.43f,.028f,i*90+12,62,11);
                // Open center-facing caret rather than a solid disc under the unit.
                key.Strip(new Vector2(-.23f,-1.31f),new Vector2(0,-1.10f),.075f);
                key.Strip(new Vector2(.23f,-1.31f),new Vector2(0,-1.10f),.075f);
            }
            else if(primary==ShowcaseState.Locked)
            {
                // Closed opposing jambs and a cross on the front. Steady, not a slow hazard flash.
                for(int k=-1;k<=1;k+=2)
                {
                    float a=k*1.46f,b=k*1.12f;
                    key.Strip(new Vector2(a,-1.13f),new Vector2(a,1.13f),.080f);
                    key.Strip(new Vector2(a,-1.13f),new Vector2(b,-1.13f),.080f);
                    key.Strip(new Vector2(a,1.13f),new Vector2(b,1.13f),.080f);
                }
                key.Strip(new Vector2(-.18f,-1.51f),new Vector2(.18f,-1.14f),.076f);
                key.Strip(new Vector2(-.18f,-1.14f),new Vector2(.18f,-1.51f),.076f);
            }
            else if(primary==ShowcaseState.Hazard)
            {
                // Stacked chevrons on the approach sides and keyed back plate.
                for(int a=-1;a<=1;a+=2)
                {
                    for(int q=-1;q<=1;++q)
                    {
                        float k=q*.58f;
                        key.Strip(new Vector2(k-.21f,a*1.43f),new Vector2(k,a*1.62f),.076f);
                        key.Strip(new Vector2(k+.21f,a*1.43f),new Vector2(k,a*1.62f),.076f);
                    }
                }
                key.Strip(new Vector2(-1.51f,-.70f),new Vector2(-1.51f,.70f),.082f);
                key.Strip(new Vector2(1.51f,-.70f),new Vector2(1.51f,.70f),.082f);
            }
            if(primary!=ShowcaseState.Selected)
                Mark(holder.transform,key,StateColor(primary),"Object condition");
            if(OutlineLabStateRules.ShowSelectionCorners(state))
            {
                var corners=new OutlineLabMesh.Data();
                foreach(float sx in new[]{-1f,1f})foreach(float sz in new[]{-1f,1f})
                {
                    float outer=(primary==ShowcaseState.Selected?1.44f:1.75f);
                    var p=new Vector2(sx*outer,sz*outer);
                    corners.Strip(p,p-new Vector2(sx*.34f,0),.08f);
                    corners.Strip(p,p-new Vector2(0,sz*.34f),.08f);
                }
                Mark(holder.transform,corners,StateColor(ShowcaseState.Selected),"Selection brackets");
            }
            return holder;
        }

        void Mark(Transform parent,OutlineLabMesh.Data data,Color color,string name)
        {
            Material m=MarkMaterial(color);
            _marks.Add(new KeyValuePair<Material,Color>(m,color));
            MeshObject(parent,name,Vector3.zero,Own(data.Build(name)),m);
        }
    }
}
