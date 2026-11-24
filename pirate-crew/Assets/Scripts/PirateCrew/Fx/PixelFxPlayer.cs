using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// pixelfx 精灵表播放器：把 <see cref="PixelFxSheet"/> 切出的 Sprite[] 按 fps 播放，
    /// 播完自毁（或循环）。与生成侧解耦——只认帧数组与播放参数。
    ///
    /// 【时间基准】用 <c>Time.deltaTime</c>（受 timeScale 影响）：命中顿帧时特效同步冻结，
    /// 与「顿帧是打击感的一部分」口径一致。
    /// 【排序】SpriteRenderer.sortingOrder 默认 45（压在场景之上、UI 之下）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PixelFxPlayer : MonoBehaviour
    {
        /// <summary>特效默认渲染排序（高于场景物件、低于 HUD）。</summary>
        public const int DefaultSortingOrder = 45;

        SpriteRenderer _renderer;
        Sprite[] _frames;
        float _fps = 30f;
        bool _loop;
        float _age;
        bool _playing;

        void Awake()
        {
            _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sortingOrder = DefaultSortingOrder;
            // 无光照：不设材质时 URP 给默认受光精灵，场景里没有 2D 光会把特效红阶乘成暗色。
            if (FxSpriteMaterial.Shared != null)
                _renderer.material = FxSpriteMaterial.Shared;
        }

        /// <summary>开始播放；<paramref name="worldHeight"/> 决定世界尺寸（整帧高）。</summary>
        public void Play(Sprite[] frames, float fps, bool loop, float worldHeight, Color tint,
            int sortingOrder = DefaultSortingOrder)
        {
            if (frames == null || frames.Length == 0)
            {
                Destroy(gameObject);
                return;
            }

            _frames = frames;
            _fps = fps > 0f ? fps : 30f;
            _loop = loop;
            _age = 0f;
            _playing = true;

            if (_renderer == null)
                _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.color = tint;
            _renderer.sortingOrder = sortingOrder;
            _renderer.sprite = _frames[0];

            // sprite 高度 = 1 世界单位（切图 ppu = frameHeight），此处按目标高度整体缩放。
            transform.localScale = Vector3.one * Mathf.Max(0.01f, worldHeight);
        }

        void Update()
        {
            if (!_playing || _frames == null || _frames.Length == 0)
                return;

            _age += Time.deltaTime;
            int index = Mathf.FloorToInt(_age * _fps);

            if (index >= _frames.Length)
            {
                if (!_loop)
                {
                    _playing = false;
                    Destroy(gameObject);
                    return;
                }

                index %= _frames.Length;
            }

            _renderer.sprite = _frames[index];
        }
    }
}
