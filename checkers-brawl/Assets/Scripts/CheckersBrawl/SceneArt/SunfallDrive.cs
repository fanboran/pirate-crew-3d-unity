using CheckersBrawl.Rendering.PostLine;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>熔岩与瀑布共用地热实验场的着色器，但描边策略逐材质登记。</summary>
    [ExecuteAlways]
    public sealed class SunfallDrive : MonoBehaviour
    {
        public const string LavaShader = "CheckersBrawl/PixelLavaSurface";

        void OnEnable()
        {
            OutlineIdRegistry.RegisterExtraShader(LavaShader);
            OutlineIdRegistry.Invalidate();
        }

        void OnDisable() => OutlineIdRegistry.Invalidate();
    }
}
