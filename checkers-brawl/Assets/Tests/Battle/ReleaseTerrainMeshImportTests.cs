#if UNITY_EDITOR
using System.Collections.Generic;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.SceneArt;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class ReleaseTerrainMeshImportTests
    {
        [Test]
        public void FormalTerrainProxySourcesArePlayerReadableIncludingInactiveSwitchyardPorts()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(LevelSceneKitCatalog.AssetPath);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(LevelAssetLibrary.Levels, Is.Not.Empty);
            var levelsChecked = new HashSet<int>();
            int meshes = 0;
            foreach (var level in LevelAssetLibrary.Levels)
            {
                Assert.That(level.bakedPieces, Is.Not.Empty, $"L{level.levelNumber} 缺场景件");
                foreach (var piece in level.bakedPieces)
                {
                    Assert.That(catalog.TryFindPiece(level.levelNumber, piece.pieceId, out var prefab), Is.True);
                    foreach (TerrainSurfaceMarker marker in prefab.GetComponentsInChildren<TerrainSurfaceMarker>(true))
                    {
                        Mesh mesh = TerrainSurfaceRules.MeshFor(marker);
                        Assert.That(mesh, Is.Not.Null, marker.name);
                        string path = AssetDatabase.GetAssetPath(mesh);
                        Assert.That(path, Is.Not.Empty, marker.name);
                        bool playerReadable = AssetImporter.GetAtPath(path) is ModelImporter source
                            ? source.isReadable : mesh.isReadable;
                        Assert.That(playerReadable, Is.True,
                            $"L{level.levelNumber} {mesh.name} at {path}：Editor 可能能碰撞，但 Player 动态生成需要可读取。");
                        meshes++;
                        levelsChecked.Add(level.levelNumber);
                    }
                }
            }
            Assert.That(levelsChecked.Count, Is.EqualTo(LevelAssetLibrary.Levels.Count));
            Assert.That(levelsChecked, Does.Contain(7));
            Assert.That(meshes, Is.GreaterThan(7), "不能空跑");
        }
    }
}
#endif
