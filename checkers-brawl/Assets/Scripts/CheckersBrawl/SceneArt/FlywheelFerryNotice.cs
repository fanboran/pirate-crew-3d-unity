using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.SceneArt
{
    /// <summary>仅本关的渡台站牌。跟随视口，不在甲板上刷图案，不接收点击。乘客离镜时仍提示。</summary>
    public sealed class FlywheelFerryNotice : MonoBehaviour
    {
        FlywheelFerry _ferry;
        Canvas _overlay;
        RectTransform _panel;
        Image _plate;
        TextMeshProUGUI _label;
#if UNITY_EDITOR
        TMP_FontAsset _editorFont;
#endif
        int _key=-1;
        static readonly Color Night=new Color32(20,39,68,238);
        static readonly Color Danger=new Color32(158,33,44,248);

        public void Bind(FlywheelFerry ferry)
        {
            _ferry=ferry;
            var layer=new GameObject("渡台站牌",typeof(RectTransform),typeof(Canvas));
            _overlay=layer.GetComponent<Canvas>();
            _overlay.renderMode=RenderMode.ScreenSpaceOverlay;
            _overlay.sortingOrder=1;
            _overlay.pixelPerfect=true;
            _plate=new GameObject("墨底",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            _plate.raycastTarget=false;
            _panel=_plate.rectTransform;
            _panel.SetParent(_overlay.transform,false);
            _panel.anchorMin=_panel.anchorMax=Vector2.zero;
            _label=new GameObject("班次",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            _label.rectTransform.SetParent(_panel,false);
            _label.rectTransform.anchorMin=Vector2.zero;
            _label.rectTransform.anchorMax=Vector2.one;
            _label.rectTransform.offsetMin=_label.rectTransform.offsetMax=Vector2.zero;
            _label.raycastTarget=false;
            // 发布包复用预制字体绑定的位图材质。运行时 CreateFontAsset 会去反查
            // TMP 自带的 MobileBitmap；裁剪后的构建里它并不是本作字体实际引用的着色器。
            var face=Resources.Load<TMP_FontAsset>("Fonts/FusionPixel12");
#if UNITY_EDITOR
            // 编辑器批量出图另用临时图集，避免把站牌汉字写回全局资源。
            _editorFont=TMP_FontAsset.CreateFontAsset(face.sourceFontFile,12,face.atlasPadding,
                face.atlasRenderMode,256,256,AtlasPopulationMode.Dynamic,false);
            face=_editorFont;
#endif
            _label.font=face;
            face.atlasTexture.filterMode=FilterMode.Point;
            _label.alignment=TextAlignmentOptions.Center;
            _label.enableWordWrapping=false;
            _label.color=new Color32(255,246,215,255);
            _overlay.enabled=false;
        }

        void OnDestroy()
        {
            if (_overlay!=null) Destroy(_overlay.gameObject);
#if UNITY_EDITOR
            if (_editorFont!=null)
            {
                Destroy(_editorFont.material);
                Destroy(_editorFont.atlasTexture);
                Destroy(_editorFont);
            }
#endif
        }

        void OnDisable()
        {
            if (_overlay!=null) _overlay.enabled=false;
        }

        void LateUpdate() => Present(Camera.main);

        // 录制器可以把同一块站牌临时切到出图镜头；关卡逻辑与文案不在录制端复制。
        public void Present(Camera camera, bool capture=false)
        {
            if (_overlay==null) return;
            if (_ferry==null || !_ferry.Visible || camera==null || Battle.BattlePause.IsPaused)
            {
                _overlay.enabled=false;
                return;
            }
            int w=camera.pixelWidth,h=camera.pixelHeight;
            if (w<100 || h<100) { _overlay.enabled=false; return; }
            int scale=h>=840 ? 2 : 1;
            Vector3 pos=camera.WorldToScreenPoint(_ferry.Top);
            bool off=pos.x<0 || pos.x>w || pos.y<0 || pos.y>h || pos.z<0;
            if (off && !_ferry.HasPassenger) { _overlay.enabled=false; return; }
            var mode=capture ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            if(_overlay.renderMode!=mode) _overlay.renderMode=mode;
            if(capture)
            {
                _overlay.worldCamera=camera;
                _overlay.planeDistance=1f;
            }
            int key=(_ferry.IsFlying ? 100 : 0)+_ferry.RoundsLeft+1000*scale;
            if (key!=_key)
            {
                _key=key;
                _plate.color=_ferry.LastCall || _ferry.StopIndex<0 ? Danger : Night;
                _label.fontSize=12*scale;
                if (_ferry.StopIndex<0) _label.text="飞渡号  已离场";
                else if (_ferry.LastCall)
                    _label.text="请下机  "+_ferry.RoundsLeft+"轮后离场  留乘淘汰";
                else if (_ferry.IsFlying) _label.text="飞渡号  正在前往"+_ferry.CurrentStop;
                else _label.text=_ferry.UntilMove+"轮后到"+_ferry.Destination+"  "+_ferry.RoundsLeft+"轮后离场";
                _panel.sizeDelta=new Vector2(Mathf.Ceil(_label.preferredWidth/scale+14),21)*scale;
            }
            float half=_panel.sizeDelta.x*.5f+6;
            float y=pos.y-4.96f*h/(2*camera.orthographicSize)-13*scale;
            if(y<.11f*h) y=pos.y+4.64f*h/(2*camera.orthographicSize)+13*scale;
            _panel.anchoredPosition=new Vector2(Mathf.Round(Mathf.Clamp(pos.x,half,w-half)),
                Mathf.Round(Mathf.Clamp(y,h*.14f,h*.82f)));
            _overlay.enabled=true;
            if(capture) Canvas.ForceUpdateCanvases();
        }
    }
}
