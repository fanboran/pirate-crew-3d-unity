using UnityEngine;

namespace CheckersBrawl.OutlineLab
{
    public sealed partial class OutlineLabHost
    {
        void BuildHeroBench()
        {
            Transform r=Section(3,"IV | Prism instrument close-up").transform;
            var heroBase=FinishMaterial("Optical bench / charcoal finish",C(42,57,74));
            Plate(r,"Hero bench",0,-.31f,0,25f,25f,.31f,heroBase);
            Plate(r,"Anthracite edge",0,0,0,8.55f,6.30f,.246f,_shell);
            Plate(r,"Cool stone insert",0,.23f,0,8.12f,6.03f,.154f,_plinth);
            _hero=SampleAt(r,"Prism Instrument",0,.06f,3.25f,.384f,true);
            _hero.Primary=C(235,244,246);
            _hero.Secondary=C(24,39,64);
            _hero.Inside=.51f;
            _hero.Speed=.57f;
            _hero.Frequency=.77f;
            Apply(_hero);

            var d=new OutlineLabMesh.Data();
            for(int i=0;i<29;++i)
            {
                float a=-3.87f+i*.276f;
                float len=i%7==0?.26f:.105f;
                d.Strip(new Vector2(a,2.83f),new Vector2(a,2.83f-len),.027f);
                d.Strip(new Vector2(a,-2.83f),new Vector2(a,-2.83f+len),.027f);
            }
            MeshObject(r,"Bench calibration",new Vector3(0,.394f,0),
                Own(d.Build("Prism bench rules")),_softInk);
        }
    }
}
