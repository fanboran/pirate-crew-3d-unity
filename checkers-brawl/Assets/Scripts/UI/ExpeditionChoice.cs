using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CheckersBrawl.UI
{
    /// <summary>预览不作选择。Tab、手柄导航与鼠标悬停读同一份说明，点击仍由原行按钮决定。</summary>
    public sealed class ExpeditionChoice : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        internal Action Inspect;
        public void OnPointerEnter(PointerEventData eventData) => Inspect?.Invoke();
        public void OnSelect(BaseEventData eventData) => Inspect?.Invoke();
    }
}
