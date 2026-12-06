using CheckersBrawl.EditorTools.SceneKits;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 装配链第 ② 步的入口：遍历场景套件注册表（<see cref="SceneKitBakeRegistry"/>），把每个已登记的
    /// 套件烘成 kit 资产，再重建套件清单（<c>Assets/Data/Levels/SceneKitCatalog.asset</c>）。
    ///
    /// 套件自己带烘焙器：烘焙器类上的 <see cref="SceneKitBakerAttribute"/> 登记套件键、关卡号、
    /// 件 id 与 prefab 路径，注册表据此写 kit（件 id → prefab）；装配链第 ② 步只认本类的
    /// <see cref="BuildAll"/> 名义，新增一关的场景件不用改这里。失败语义在注册表：任一烘焙器
    /// 失败就不重建清单（保留上一版绑定），全部成功才重建并读回复检。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/烘焙/场景套件（全部）
    ///   无头: -batchmode -nographics -quit -executeMethod CheckersBrawl.EditorTools.SceneArtBaker.BuildAll
    /// </summary>
    public static class SceneArtBaker
    {
        [MenuItem("CheckersBrawl/烘焙/场景套件（全部）")]
        public static void BuildAll()
        {
            SceneKitBakeRegistry.BuildAll();
            Debug.Log("[SceneArtBaker] 装配链第 ② 步完成：已登记的套件全部烘成 kit，套件清单已重建。");
        }
    }
}
