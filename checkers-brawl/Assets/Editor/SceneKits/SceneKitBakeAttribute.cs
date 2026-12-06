using System;

namespace CheckersBrawl.EditorTools.SceneKits
{
    /// <summary>
    /// 把一个套件烘焙器登记进套件注册表。挂在「含 <c>public static void Bake()</c> 的静态类」上：
    /// 装配链第 ② 步找出全部挂了本特性的类，逐个 Bake，再按这里登记的元数据写出 kit 资产、重建套件清单。
    /// 新增一关的场景件 = 新建一个带本特性的烘焙器文件。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class SceneKitBakerAttribute : Attribute
    {
        /// <param name="key">套件键（小写下划线，全仓唯一；也是 kit 资产的文件名）。</param>
        /// <param name="levelNumber">归属关卡号。</param>
        /// <param name="pieceIds">本套件提供的件 id（关卡内唯一；整场件通常只有一个）。</param>
        /// <param name="modelPath">套件主模型的资产路径（溯源信息，写进 kit）。</param>
        /// <param name="prefabPath">件的 prefab 路径；整场件可以直接写 FBX 路径。</param>
        /// <param name="blenderSource">产出该套件的 Blender 无头脚本（仓库相对路径，溯源信息）。</param>
        public SceneKitBakerAttribute(string key, int levelNumber, int[] pieceIds, string modelPath, string prefabPath,
            string blenderSource)
        {
            Key = key;
            LevelNumber = levelNumber;
            PieceIds = pieceIds ?? new int[0];
            ModelPath = modelPath;
            PrefabPath = prefabPath;
            BlenderSource = blenderSource;
        }

        public string Key { get; }

        public int LevelNumber { get; }

        public int[] PieceIds { get; }

        public string ModelPath { get; }

        public string PrefabPath { get; }

        public string BlenderSource { get; }
    }
}
