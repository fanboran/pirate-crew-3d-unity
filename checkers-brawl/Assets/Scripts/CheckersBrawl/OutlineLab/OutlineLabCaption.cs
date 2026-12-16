using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.OutlineLab
{
    /// <summary>Small fixed bitmap alphabet for the photographed world labels. No live font atlas edits.</summary>
    sealed class OutlineLabCaption : MonoBehaviour
    {
        static readonly Dictionary<char,string> Glyph=new Dictionary<char,string>
        {
            ['A']="0E11111F111111", ['B']="1E11111E11111E", ['C']="0F10101010100F",
            ['D']="1E11111111111E", ['E']="1F10101E10101F", ['F']="1F10101E101010",
            ['G']="0F10101711110F", ['H']="1111111F111111", ['I']="0E04040404040E",
            ['J']="0702020212120C", ['K']="11121418141211", ['L']="1010101010101F",
            ['M']="111B1515111111", ['N']="11191915131311", ['O']="0E11111111110E",
            ['P']="1E11111E101010", ['Q']="0E11111115120D", ['R']="1E11111E141211",
            ['S']="0F10100E01011E", ['T']="1F040404040404", ['U']="1111111111110E",
            ['V']="11111111110A04", ['W']="11111115151B11", ['X']="11110A040A1111",
            ['Y']="11110A04040404", ['Z']="1F01020408101F",
            ['0']="0E11131519110E", ['1']="040C040404040E", ['2']="0E11010204081F",
            ['3']="1E01010601111E", ['4']="02060A121F0202", ['5']="1F10101E01011E",
            ['6']="0E10101E11110E", ['7']="1F010204080808", ['8']="0E11110E11110E",
            ['9']="0E11110F01010E", ['+']="0004041F040400", ['-']="0000001F000000",
            ['/']="01010204081010"
        };
        MeshFilter _filter;
        Mesh _mesh;
        string _label;
        float _cell;
        public string Text
        {
            get=>_label;
            set
            {
                if(_label==value) return;
                _label=value;
                if(_mesh!=null) Destroy(_mesh);
                _mesh=Render(value,_cell);
                _filter.sharedMesh=_mesh;
            }
        }

        public void Bind(Material m,float size,string text)
        {
            _cell=size/64f;
            _filter=gameObject.AddComponent<MeshFilter>();
            var r=gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial=m;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            Text=text;
        }

        void OnDestroy(){if(_mesh!=null) Destroy(_mesh);}

        static int Hex(char c)=>c<='9'?c-'0':c-'A'+10;
        static Mesh Render(string text,float cell)
        {
            var data=new OutlineLabMesh.Data();
            float x0=-.5f*cell*(text.Length*6-1);
            for(int j=0;j<text.Length;++j)
            {
                if(!Glyph.TryGetValue(text[j],out string pattern)) continue;
                for(int r=0;r<7;++r)
                {
                    int bits=16*Hex(pattern[r*2])+Hex(pattern[r*2+1]);
                    for(int c=0;c<5;++c)
                    {
                        if((bits & (1<<(4-c)))==0) continue;
                        int start=c;
                        while(c+1<5 && (bits & (1<<(3-c)))!=0) ++c;
                        float x=x0+(j*6+start)*cell, u=x0+(j*6+c+1)*cell;
                        float y=(2.5f-r)*cell;
                        data.Quad(new Vector3(x,y,0),new Vector3(u,y,0),
                            new Vector3(u,y+cell,0),new Vector3(x,y+cell,0));
                    }
                }
            }
            return data.Build("Pixel label "+text);
        }
    }
}
