using UnityEngine;

namespace CheckersBrawl.Rendering.Pixelart
{
    /// <summary>
    /// 像素化场景的**装配契约常量**（运行时侧单一真源）。
    ///
    /// 【为什么要有这一层】像素场景（试点 + 样板关）装配时会把像素档位、环境光、主光
    /// **序列化进场景文件**；编辑器侧的装配器（<c>PixelartStageKit</c> 等）从这里取值写入，
    /// 契约测试（<c>PixelartSceneContractTests</c>）读场景 YAML 时也跟这里比对。
    /// 序列化副本不会随常量自动更新：常量改了而场景没重跑装配器，场景会静默停在旧值——
    /// 常量单源 ≠ 场景单源，序列化副本必须有人钉住，而钉它的测试在编辑器程序集外，
    /// 所以这组常量必须住在**运行时**程序集。
    /// </summary>
    public static class PixelartSceneContract
    {
        /// <summary>像素档位契约值 = 出图口径常量（场景序列化的 rig.pixelScale 必须等于它）。</summary>
        public static int PixelScale { get { return PixelartPilotScene.PixelScale; } }

        /// <summary>环境光（暗部色）sRGB hex。暗面 = albedo × 本色，明显暗于亮面、明显亮于墨线。
        ///
        /// 取同色相但更暗的 #313D57：偏蓝的同明度值会把暗面推成"海军蓝"、且加法项抬亮过大；
        /// 更暗之后暗面回到"暗蓝灰"，与亮面/墨线的分离度更大。
        /// 这是美术旋钮（不是机制）——要回退只改这一个 hex + 重烘像素场景。</summary>
        public const string AmbientHex = "333C4A";

        /// <summary>主光色 sRGB hex。
        ///
        /// 暖白会把受光面推成米黄（实测：砼 albedo #9E988A 在暖主光下受光面成 #B0A58F），
        /// 故取纯中性 #FFFFFF，不让乘子带暖色。同为美术旋钮，回退只改这一个 hex + 重烘像素场景。</summary>
        public const string SunColorHex = "FFFFFF";

        /// <summary>主光欧拉角（度）：仰角 58° 是"三档色带分离"的推导值，方位 140° 是左上光惯例。</summary>
        public static readonly Vector3 SunEulerDegrees = new Vector3(58f, 140f, 0f);

        /// <summary>环境光 Color（sRGB 语义；解析口径与 <see cref="PixelartMaterialFactory.Hex"/> 同一）。</summary>
        public static Color AmbientColor { get { return PixelartMaterialFactory.Hex(AmbientHex); } }

        /// <summary>主光 Color（sRGB 语义）。</summary>
        public static Color SunColor { get { return PixelartMaterialFactory.Hex(SunColorHex); } }
    }
}
