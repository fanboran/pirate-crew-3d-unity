using UnityEngine;

namespace CheckersBrawl.Rendering.PostLine
{
    /// <summary>
    /// 「这一整棵子树是一整个物体」标记：挂在物体根节点上，它下面的全部渲染器共用一个物体编号——
    /// 部件之间不出接触线（翅膀根、喙根、脖子），棱线按同一物体内部处理，像素块归属优先级与
    /// 边缘光取第一个被扫到的部件材质。子树里挂了 <see cref="OutlineSeparate"/> 的节点除外。
    /// 由 <see cref="OutlineIdRegistry"/> 在发号时读取。
    ///
    /// 【为什么需要】一个东西常由多个渲染器拼成（鸟 = 身体 / 头 / 喙 / 双翅；单位 = 身体 / 头 /
    /// 饰件）。不标记的话每个渲染器各算一个物体，部件相接处会被当成"贴地、贴墙的接触处"画线
    /// ——第 1 关实测：海鸥翅膀根、单位脖子各多出一条深线。接触线要的是**不同东西之间**的线，
    /// 边界由拼装方用本标记声明。
    /// </summary>
    [DisallowMultipleComponent]
    public class OutlineGroup : MonoBehaviour
    {
    }
}
