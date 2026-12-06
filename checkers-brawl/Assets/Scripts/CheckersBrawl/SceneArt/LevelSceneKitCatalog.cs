using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 套件清单：全部 <see cref="LevelSceneKit"/> 的一张表，<c>RuntimeSceneArt</c> 只持有它这一个引用。
    /// 装配链第 ② 步（<c>SceneArtBaker.BuildAll</c>）经 <c>SceneKitBakeRegistry</c> 重建；
    /// 新增关卡时 kit 是新文件、本资产是生成物。
    /// </summary>
    public sealed class LevelSceneKitCatalog : ScriptableObject
    {
        public const string AssetPath = "Assets/Data/Levels/SceneKitCatalog.asset";

        [Tooltip("全部套件，按关卡号、套件键排序；由 SceneKitBakeRegistry 写入。")]
        public List<LevelSceneKit> kits = new List<LevelSceneKit>();

        /// <summary>按「关卡号 + 件 id」取件的 prefab；查不到或件缺 prefab 时返回 false。</summary>
        public bool TryFindPiece(int levelNumber, int pieceId, out GameObject prefab)
        {
            prefab = null;
            for (int k = 0; k < kits.Count; k++)
            {
                LevelSceneKit kit = kits[k];
                if (kit == null || kit.data == null || kit.data.levelNumber != levelNumber)
                    continue;
                SceneKitPieceBinding binding;
                if (LevelSceneKitRules.TryFindPiece(kit.data, pieceId, out binding) && binding.prefab != null)
                {
                    prefab = binding.prefab;
                    return true;
                }
            }

            return false;
        }

        /// <summary>清单里全部套件的数据（跳过空引用），供校验器做结构与覆盖检查。</summary>
        public List<LevelSceneKitData> DataSet()
        {
            var list = new List<LevelSceneKitData>(kits.Count);
            for (int k = 0; k < kits.Count; k++)
            {
                if (kits[k] != null && kits[k].data != null)
                    list.Add(kits[k].data);
            }

            return list;
        }
    }
}
