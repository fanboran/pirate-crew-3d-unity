using UnityEngine;

namespace CheckersBrawl.Rendering.PostLine
{
    /// <summary>
    /// 「这棵子树自成一体」标记：挂了它的节点及其后代不并入外层 <see cref="OutlineGroup"/>，
    /// 各自（这个节点之下）共用一个独立的物体编号。用在嵌在整体里、却要在像素块里赢过整体的小件
    /// 上——鸟的眼睛挂在头的下面，要有自己的编号和更高的优先级，才能稳定占到一个像素。
    /// 由 <see cref="OutlineIdRegistry"/> 在发号时读取（从渲染器往上找，谁先碰到算谁）。
    /// </summary>
    [DisallowMultipleComponent]
    public class OutlineSeparate : MonoBehaviour
    {
    }
}
