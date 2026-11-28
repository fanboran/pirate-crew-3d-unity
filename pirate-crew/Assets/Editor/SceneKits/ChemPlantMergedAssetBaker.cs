namespace PirateCrew.EditorTools.SceneKits
{
    /// <summary>
    /// 第 3 关「废弃化工厂」（两关合并版）的套件烘焙器：**直通件**——<c>ChemPlantMerged.fbx</c>
    /// 本体直接充当件 prefab，没有中间 prefab 要烘；<see cref="Bake"/> 只把 FBX 的导入设置对齐
    /// （材质槽名、单位、轴向、缩放，见 <see cref="ChemPlantMergedImport"/>）。
    ///
    /// 【为什么不做成自包含 prefab】这关的件直接以 FBX 本体充当 prefab：运行时材质补扫与
    /// 试点装配器（<c>PixelartChemPlantSetup</c>）的手调色是两套口径，合成一套要给整张图做
    /// 逐材质对比，超出这次「统一件登记」的范围——等这张图重做时再收口成自包含 prefab。
    ///
    /// 【入口】装配链第 ③ 步（<c>SceneArtBaker.BuildAll</c>）经套件注册表调 <see cref="Bake"/>；
    /// 只对齐导入设置另有菜单 <c>PirateCrew/烘焙/化工厂合并件导入设置</c>（ChemPlantMergedImport）。
    /// </summary>
    // 件 id 写 4 = ShowcasePieceId.ChemPlantMergedYard（特性参数必须是常量，枚举强转不算，只能写
    // 字面量）；该值被关卡数据 Assets/Data/Levels/_golden/chem_plant.json 的 bakedPieces 冻结。
    [SceneKitBaker("chem_plant", 3, new[] { 4 },
        modelPath: "Assets/Art/Models/SceneKit/ChemPlantMerged.fbx",
        prefabPath: "Assets/Art/Models/SceneKit/ChemPlantMerged.fbx",
        blenderSource: "tools/blender/scene/chemplant/assemble_chemplant_merged.py")]
    public static class ChemPlantMergedAssetBaker
    {
        /// <summary>
        /// 对齐合并件的 FBX 导入设置；已有正确设置时不重导入。整场件的几何/材质直接来自 FBX，
        /// 本烘焙器不产 prefab、不碰材质资产。
        /// </summary>
        public static void Bake()
        {
            ChemPlantMergedImport.EnsureImportSettings();
        }
    }
}
