using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>活动平台挪走后，常驻道具失去地基，不能在原处留下悬空的碰撞。</summary>
    public sealed class PlacedPropSupport : MonoBehaviour
    {
        BattleController _battle;
        int _id, _ticks;
        Vector3 _center, _half;

        internal void Bind(BattleController battle, int id, Vector3 center, Vector3 half)
        {
            _battle = battle;
            _id = id;
            _center = center;
            _half = half;
            _ticks = id % 5;
        }

        void FixedUpdate()
        {
            if (_battle == null || ++_ticks % 5 != 0) return;
            if (!_battle.IsPlacedPropStillSupported(_center, _half))
                _battle.RemovePlacedProp(_id);
        }
    }
}
