using System.Linq;
using CheckersBrawl.SceneArt;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Tests
{
    public class BattleBackdropTests
    {
        [TestCase(6, "CheckersBrawl/PixelAuroraBackdrop")]
        [TestCase(7, "CheckersBrawl/PixelCyberVoid")]
        public void FullScreenBackdrop_IsDrawnAfterSkyboxAndBeforeTransparentForeground(
            int levelNumber, string shaderName)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(LevelSceneKitCatalog.AssetPath);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.TryFindPiece(levelNumber, 1, out var stage), Is.True);
            var backdrops = stage.GetComponentsInChildren<Renderer>(true)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(mat => mat != null && mat.shader != null && mat.shader.name == shaderName)
                .ToArray();
            Assert.That(backdrops, Has.Length.EqualTo(1), "正式 Battle 套件必须接入该天幕");
            Assert.That(backdrops[0].renderQueue,
                Is.InRange((int)RenderQueue.GeometryLast + 1, (int)RenderQueue.Transparent - 1),
                "无深度写入的天空不能进不透明阶段，否则会被默认天空盒盖掉");
        }
    }
}
