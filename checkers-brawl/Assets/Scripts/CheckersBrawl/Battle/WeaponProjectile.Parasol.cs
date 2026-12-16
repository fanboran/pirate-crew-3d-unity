using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class WeaponProjectile
    {
        ParasolGlideRules.State _parasol;
        bool _closeParasol;
        Transform[] _petals;
        Vector3[] _petalScales;

        public bool IsParasolGliding => _stats.Id == WeaponId.ParachuteBomb && _parasol.Open && !_detonated;

        void InitializeParasolChime()
        {
            _parasol = ParasolGlideRules.Begin(_velocity, _battle != null ? _battle.LevelNumber : 1);
            _closeParasol = false;
            _boardItemView = BoardFieldItemView.Attach(transform, "ParasolChime", _halfExtents);
            if (_boardItemView == null) return;
            var petals = new System.Collections.Generic.List<Transform>(2);
            foreach (var shape in _boardItemView.GetComponentsInChildren<MeshRenderer>())
                if (shape.gameObject.name.Contains("CanopyPetals")) petals.Add(shape.transform);
            _petals = petals.ToArray();
            _petalScales = new Vector3[_petals.Length];
            for (int i = 0; i < _petals.Length; i++) _petalScales[i] = _petals[i].localScale;
            ShowParasol(false);
        }

        bool TryRequestParasolClose()
        {
            if (!IsParasolGliding) return false;
            _closeParasol = true;
            return true;
        }

        float PrepareParasolGravity(float gravity, float dt)
        {
            if (_stats.Id != WeaponId.ParachuteBomb) return gravity;
            bool before = _parasol.Open;
            float now = ParasolGlideRules.PrepareStep(ref _parasol, ref _velocity, gravity, dt, _closeParasol);
            _closeParasol = false;
            if (before != _parasol.Open) ShowParasol(_parasol.Open);
            return now;
        }

        void ShowParasol(bool open)
        {
            if (_petals == null) return;
            for (int i = 0; i < _petals.Length; i++)
                _petals[i].localScale = Vector3.Scale(_petalScales[i],
                    open ? new Vector3(1.4f, 1f, 1.4f) : new Vector3(.34f, .81f, .34f));
        }
    }
}
