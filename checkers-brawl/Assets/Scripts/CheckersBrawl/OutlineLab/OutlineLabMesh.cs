using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.OutlineLab
{
    /// <summary>Neutral test coupons only: one intentional silhouette, shared by each material and state.</summary>
    static class OutlineLabMesh
    {
        public static Mesh Specimen()
        {
            return Solid("Twelve-sided material sample", 12, (i, r) =>
            {
                float a = (i + .5f) * Mathf.PI * 2f / 12f;
                return new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
            }, new[]
            {
                new Vector2(.77f,0f), new Vector2(.94f,.065f), new Vector2(1f,.13f),
                new Vector2(1f,.28f), new Vector2(.90f,.35f), new Vector2(.83f,.365f),
                new Vector2(.83f,.50f), new Vector2(.98f,.57f), new Vector2(.98f,.66f),
                new Vector2(.82f,.84f), new Vector2(.64f,.86f), new Vector2(.71f,.99f),
                new Vector2(.61f,1.12f), new Vector2(.49f,1.17f), new Vector2(.35f,1.22f),
                new Vector2(.21f,1.22f)
            });
        }

        public static Mesh Plate(float width, float depth, float height)
        {
            float w=width*.5f, d=depth*.5f;
            float cut=Mathf.Min(.31f, Mathf.Min(w,d)*.38f);
            var points = new[]
            {
                new Vector2(-w+cut,d), new Vector2(w-cut,d), new Vector2(w,d-cut), new Vector2(w,-d+cut),
                new Vector2(w-cut,-d), new Vector2(-w+cut,-d), new Vector2(-w,-d+cut), new Vector2(-w,d-cut)
            };
            float rim=Mathf.Min(.035f,height*.30f);
            return Solid("Chamfered neutral base",8,(i,r)=>new Vector2(
                points[i].x-Mathf.Sign(points[i].x)*r, points[i].y-Mathf.Sign(points[i].y)*r),
                new[]{new Vector2(rim,0),new Vector2(0,rim),new Vector2(0,height-rim),new Vector2(rim,height)});
        }

        static Mesh Solid(string name, int sides, System.Func<int,float,Vector2> point, Vector2[] section)
        {
            var data = new Data();
            for(int j=0;j<sides;j++)
            {
                int k=(j+1)%sides;
                Vector3 Position(int i,int level)
                {
                    Vector2 p=point(i,section[level].x);
                    return new Vector3(p.x,section[level].y,p.y);
                }
                for(int s=0;s<section.Length-1;s++)
                {
                    float a=(float)s/(section.Length-1), b=(float)(s+1)/(section.Length-1);
                    data.Quad(Position(j,s),Position(k,s),Position(k,s+1),Position(j,s+1),a,b);
                }
                int top=section.Length-1;
                data.Tri(Vector3.up*section[top].y,Position(j,top),Position(k,top));
                data.Tri(Vector3.zero,Position(k,0),Position(j,0));
            }
            return data.Build(name);
        }

        public sealed class Data
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<int> _indices = new List<int>();

            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float bottom=0,float top=1)
            {
                int i=_v.Count;
                _v.Add(a);_v.Add(b);_v.Add(c);_v.Add(d);
                _uv.Add(new Vector2(0,bottom));_uv.Add(new Vector2(1,bottom));
                _uv.Add(new Vector2(1,top));_uv.Add(new Vector2(0,top));
                _indices.Add(i);_indices.Add(i+1);_indices.Add(i+2);
                _indices.Add(i);_indices.Add(i+2);_indices.Add(i+3);
            }

            public void Tri(Vector3 a,Vector3 b,Vector3 c)
            {
                int i=_v.Count;
                _v.Add(a);_v.Add(b);_v.Add(c);
                _uv.Add(Vector2.zero);_uv.Add(Vector2.right);_uv.Add(Vector2.one);
                _indices.Add(i);_indices.Add(i+1);_indices.Add(i+2);
            }

            public void Strip(Vector2 a, Vector2 b, float width)
            {
                var n=new Vector2(b.y-a.y,a.x-b.x).normalized*(width*.5f);
                Vector3 P(Vector2 p)=>new Vector3(p.x,0,p.y);
                Quad(P(a+n),P(b+n),P(b-n),P(a-n));
            }

            public void Arc(float radius,float width,float first,float sweep,int steps)
            {
                for(var j=0;j<steps;j++)
                {
                    float a=(first+sweep*j/steps)*Mathf.Deg2Rad;
                    float b=(first+sweep*(j+1)/steps)*Mathf.Deg2Rad;
                    Vector3 Point(float t,float r)=>new Vector3(Mathf.Sin(t)*r,0,Mathf.Cos(t)*r);
                    Quad(Point(a,radius+width),Point(b,radius+width),
                        Point(b,radius-width),Point(a,radius-width));
                }
            }

            public Mesh Build(string name)
            {
                var mesh=new Mesh {name=name,hideFlags=HideFlags.DontSave};
                mesh.SetVertices(_v);
                mesh.SetUVs(0,_uv);
                mesh.SetTriangles(_indices,0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
