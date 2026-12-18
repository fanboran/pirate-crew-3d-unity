using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore;

namespace CheckersBrawl.OutlineLab
{
    /// <summary>Project bitmap glyphs as world mesh ink, without a background or font pass over the effect.</summary>
    sealed class OutlineLabCaption : MonoBehaviour
    {
        TMP_FontAsset _font;
        MeshFilter _filter;
        Mesh _mesh;
        string _label;
        float _cell;
        public string Text
        {
            get=>_label;
            set
            {
                if (_label==value) return;
                _label=value;
                if (_mesh!=null) Destroy(_mesh);
                _mesh=Render(value,_cell);
                _filter.sharedMesh=_mesh;
            }
        }

        public void Bind(TMP_FontAsset font,Material material,float size,string text)
        {
            _font=font;
            _cell=size/128f; // 16px source: 4 units at the artwork control = half a world metre.
            _filter=gameObject.AddComponent<MeshFilter>();
            var renderer=gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            Text=text;
        }

        public static void RequireGlyphs(TMP_FontAsset font,string text)
        {
            // Spaces don't need raster data. Any actual missing character should fail the capture,
            // rather than drawing a replacement glyph while leaving the layout test green.
            var lookup=font.characterLookupTable;
            string pending=string.Concat(Array.FindAll(text.ToCharArray(),c=>!char.IsWhiteSpace(c) && !lookup.ContainsKey(c)));
            if (pending.Length==0) return;
            font.TryAddCharacters(pending);
            // Some codepoints reuse an existing glyph. TMP reports no newly packed bitmap there,
            // but the text is valid as long as every codepoint resolves after the request.
            string missing=string.Concat(Array.FindAll(pending.ToCharArray(),c=>!lookup.ContainsKey(c)));
            if (missing.Length>0) throw new InvalidOperationException("描边实验室字体缺字：" + missing);
        }

        void OnDestroy(){if (_mesh!=null) Destroy(_mesh);}

        Mesh Render(string text,float cell)
        {
            RequireGlyphs(_font,text);
            var data=new OutlineLabMesh.Data();
            var lookup=_font.characterLookupTable;
            float width=0;
            foreach (char c in text)
                width+=char.IsWhiteSpace(c)?8f:lookup[c].glyph.metrics.horizontalAdvance;
            float pen=-.5f*width;
            foreach(char c in text)
            {
                if (char.IsWhiteSpace(c)){pen+=8f;continue;}
                Glyph glyph=lookup[c].glyph;
                var rect=glyph.glyphRect;
                var atlas=_font.atlasTextures[glyph.atlasIndex];
                if (!atlas.isReadable || atlas.format!=TextureFormat.Alpha8)
                    throw new InvalidOperationException("描边实验室需要可读的正格点黑点阵。");
                var pixels=atlas.GetPixelData<byte>(0);
                float x0=pen+glyph.metrics.horizontalBearingX;
                float y0=glyph.metrics.horizontalBearingY-rect.height-6f; // center the 16px CJK line
                for (int row=0;row<rect.height;++row)
                {
                    int start=(rect.y+row)*atlas.width+rect.x;
                    for (int x=0;x<rect.width;++x)
                    {
                        if (pixels[start+x]<128) continue;
                        int a=x;
                        while (x+1<rect.width && pixels[start+x+1]>=128) ++x;
                        float left=(x0+a)*cell,right=(x0+x+1)*cell,y=(y0+row)*cell;
                        data.Quad(new Vector3(left,y,0),new Vector3(right,y,0),
                            new Vector3(right,y+cell,0),new Vector3(left,y+cell,0));
                    }
                }
                pen+=glyph.metrics.horizontalAdvance;
            }
            return data.Build("Pixel caption "+text);
        }
    }
}
