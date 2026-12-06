using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 套件里的一个件：关卡资产 <c>bakedPieces[].pieceId</c> 经它解析到 prefab。
    /// 件 id 只要求**关卡内唯一**（查表键是「关卡号 + 件 id」），新套件不必扩全局枚举。
    /// </summary>
    [System.Serializable]
    public struct SceneKitPieceBinding
    {
        public int pieceId;

        /// <summary>该件的 prefab（整场件可以直接以 FBX 本体充当）。</summary>
        public GameObject prefab;
    }

    /// <summary>
    /// 一关场景套件的数据（纯字段，宿主是 <see cref="LevelSceneKit"/> 资产）。
    /// 关卡资产只记「件 id + 摆位」，不认识 prefab；prefab 引用只能落在 Unity 资产上——本类是两者的桥。
    /// 由该套件的烘焙器经 <c>SceneKitBakeRegistry</c> 写出，不手改。
    /// </summary>
    [System.Serializable]
    public sealed class LevelSceneKitData
    {
        public int levelNumber;

        /// <summary>套件键（小写下划线，如 <c>cloud_walk</c>），全仓唯一；也是 kit 资产的文件名。</summary>
        public string suiteKey;

        /// <summary>套件主模型的资产路径。运行时不用，供资产清单与排查。</summary>
        public string modelPath;

        /// <summary>产出该套件的 Blender 无头脚本（仓库相对路径）。运行时不用。</summary>
        public string blenderSource;

        public List<SceneKitPieceBinding> pieces = new List<SceneKitPieceBinding>();
    }

    /// <summary>套件与套件清单的查表、自检规则——纯 C#，无头验证台可直接测。</summary>
    public static class LevelSceneKitRules
    {
        /// <summary>在一个套件里按件 id 找件。</summary>
        public static bool TryFindPiece(LevelSceneKitData kit, int pieceId, out SceneKitPieceBinding binding)
        {
            if (kit != null && kit.pieces != null)
            {
                for (int i = 0; i < kit.pieces.Count; i++)
                {
                    if (kit.pieces[i].pieceId == pieceId)
                    {
                        binding = kit.pieces[i];
                        return true;
                    }
                }
            }

            binding = default;
            return false;
        }

        /// <summary>在清单里按「关卡号 + 件 id」找件。</summary>
        public static bool TryFindPiece(IReadOnlyList<LevelSceneKitData> kits, int levelNumber, int pieceId,
            out SceneKitPieceBinding binding)
        {
            for (int k = 0; k < kits.Count; k++)
            {
                LevelSceneKitData kit = kits[k];
                if (kit == null || kit.levelNumber != levelNumber)
                    continue;
                if (TryFindPiece(kit, pieceId, out binding))
                    return true;
            }

            binding = default;
            return false;
        }

        /// <summary>
        /// 清单的结构自检，返回问题描述（空 = 无问题）：关卡号 ≤ 0、空或重复的套件键、没有件、
        /// 件 id ≤ 0、同一关卡内重复的件 id。件有没有 prefab 由编辑器侧读资产时再查（纯 C# 造不出 prefab）。
        /// </summary>
        public static List<string> Problems(IReadOnlyList<LevelSceneKitData> kits)
        {
            var problems = new List<string>();
            if (kits == null)
            {
                problems.Add("套件清单为空引用");
                return problems;
            }

            var keys = new HashSet<string>();
            var pieceKeys = new HashSet<long>();
            for (int k = 0; k < kits.Count; k++)
            {
                LevelSceneKitData kit = kits[k];
                if (kit == null)
                {
                    problems.Add("套件 #" + k + " 为空引用");
                    continue;
                }

                string tag = "套件 " + (string.IsNullOrEmpty(kit.suiteKey) ? "#" + k : kit.suiteKey) + "：";
                if (kit.levelNumber <= 0)
                    problems.Add(tag + "关卡号 " + kit.levelNumber + " 无效");
                if (string.IsNullOrEmpty(kit.suiteKey))
                    problems.Add(tag + "套件键为空");
                else if (!keys.Add(kit.suiteKey))
                    problems.Add(tag + "套件键重复");
                if (kit.pieces == null || kit.pieces.Count == 0)
                {
                    problems.Add(tag + "没有任何件");
                    continue;
                }

                for (int i = 0; i < kit.pieces.Count; i++)
                {
                    int pieceId = kit.pieces[i].pieceId;
                    if (pieceId <= 0)
                        problems.Add(tag + "件 #" + i + " 的 pieceId " + pieceId + " 无效");
                    else if (!pieceKeys.Add(((long)kit.levelNumber << 32) | (uint)pieceId))
                        problems.Add(tag + "关卡 " + kit.levelNumber + " 内 pieceId " + pieceId + " 重复");
                }
            }

            return problems;
        }
    }
}
