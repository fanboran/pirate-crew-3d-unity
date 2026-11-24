using PirateCrew.Rendering.Pixelart;
using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// Fx 精灵（伤害跳字 / pixelfx 特效帧）共用的**无光照** sprite 材质（懒创建，全 Fx 共享一份）。
    /// 【为什么必须显式无光照】SpriteRenderer 不设材质时用 URP 默认受光精灵，场景里没有 2D 光，
    /// 会被乘成暗色——跳字/特效的红阶全部发黑。Sprites/Default 无光照，取用走
    /// <see cref="PixelartShaders"/> 单一口（全仓裸 Shader.Find 只许在它内部）。
    /// </summary>
    public static class FxSpriteMaterial
    {
        static Material _shared;

        public static Material Shared
        {
            get
            {
                if (_shared == null)
                {
                    Shader shader = PixelartShaders.Find("Sprites/Default");
                    if (shader != null)
                        _shared = new Material(shader) { name = "FxSpriteUnlit" };
                }
                return _shared;
            }
        }
    }
}
