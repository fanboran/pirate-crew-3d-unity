using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.SceneArt;

namespace CheckersBrawl.SceneArt.Tests
{
    /// <summary>
    /// 套件清单的查表与结构自检（纯 C#，不碰 Unity 对象）。
    /// 件 id 只要求关卡内唯一是这套结构的要点：新增套件不必扩全局枚举，靠这里钉住。
    /// </summary>
    public class LevelSceneKitRulesTests
    {
        static LevelSceneKitData Kit(int levelNumber, string key, params int[] pieceIds)
        {
            var kit = new LevelSceneKitData { levelNumber = levelNumber, suiteKey = key };
            for (int i = 0; i < pieceIds.Length; i++)
                kit.pieces.Add(new SceneKitPieceBinding { pieceId = pieceIds[i] });
            return kit;
        }

        [Test]
        public void TryFindPiece_HitsByLevelAndPieceId()
        {
            var kits = new List<LevelSceneKitData> { Kit(1, "cloud_walk", 1), Kit(3, "third_kit", 4) };
            SceneKitPieceBinding binding;

            Assert.That(LevelSceneKitRules.TryFindPiece(kits, 3, 4, out binding), Is.True);
            Assert.That(binding.pieceId, Is.EqualTo(4));
        }

        [Test]
        public void TryFindPiece_SamePieceIdInAnotherLevel_IsAnotherPiece()
        {
            var kits = new List<LevelSceneKitData> { Kit(1, "cloud_walk", 1), Kit(2, "other_kit", 1) };
            SceneKitPieceBinding binding;

            Assert.That(LevelSceneKitRules.TryFindPiece(kits, 2, 1, out binding), Is.True);
            Assert.That(LevelSceneKitRules.TryFindPiece(kits, 3, 1, out binding), Is.False);
        }

        [Test]
        public void TryFindPiece_MissingPieceId_ReturnsFalse()
        {
            var kits = new List<LevelSceneKitData> { Kit(1, "cloud_walk", 1) };
            SceneKitPieceBinding binding;

            Assert.That(LevelSceneKitRules.TryFindPiece(kits, 1, 2, out binding), Is.False);
            Assert.That(binding.pieceId, Is.EqualTo(0));
        }

        [Test]
        public void TryFindPiece_NullKitInList_IsSkipped()
        {
            var kits = new List<LevelSceneKitData> { null, Kit(1, "cloud_walk", 1) };
            SceneKitPieceBinding binding;

            Assert.That(LevelSceneKitRules.TryFindPiece(kits, 1, 1, out binding), Is.True);
        }

        [Test]
        public void Problems_CleanList_IsEmpty()
        {
            var kits = new List<LevelSceneKitData> { Kit(1, "cloud_walk", 1), Kit(2, "other_kit", 1), Kit(3, "third_kit", 4) };

            Assert.That(LevelSceneKitRules.Problems(kits), Is.Empty);
        }

        [Test]
        public void Problems_DuplicatePieceIdWithinOneLevel_IsReported()
        {
            var kits = new List<LevelSceneKitData> { Kit(1, "cloud_walk", 1, 1) };

            Assert.That(LevelSceneKitRules.Problems(kits), Has.Some.Contains("pieceId 1 重复"));
        }

        [Test]
        public void Problems_SamePieceIdAcrossTwoKitsOfOneLevel_IsReported()
        {
            var kits = new List<LevelSceneKitData> { Kit(1, "cloud_walk", 1), Kit(1, "cloud_walk_extra", 1) };

            Assert.That(LevelSceneKitRules.Problems(kits), Has.Some.Contains("pieceId 1 重复"));
        }

        [Test]
        public void Problems_BadLevelKeyAndPieceIds_AreReported()
        {
            var kits = new List<LevelSceneKitData> { Kit(0, "", 0, -2), Kit(1, "cloud_walk"), Kit(1, "cloud_walk", 1) };

            List<string> problems = LevelSceneKitRules.Problems(kits);
            Assert.That(problems, Has.Some.Contains("关卡号 0 无效"));
            Assert.That(problems, Has.Some.Contains("套件键为空"));
            Assert.That(problems, Has.Some.Contains("pieceId 0 无效"));
            Assert.That(problems, Has.Some.Contains("pieceId -2 无效"));
            Assert.That(problems, Has.Some.Contains("没有任何件"));
            Assert.That(problems, Has.Some.Contains("套件键重复"));
        }
    }
}
