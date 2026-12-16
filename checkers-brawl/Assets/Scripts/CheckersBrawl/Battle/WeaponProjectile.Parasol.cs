using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class WeaponProjectile
    {
        ParasolGlideRules.State _parasol;
        bool _closeParasol;
        Vector3 _playerFan;
        ParasolFanView _fanView;

        public bool IsPlayerFanning => IsParasolGliding && _playerFan.sqrMagnitude > .001f;

        internal bool CanReceiveParasolFan(CrewBase acting) =>
            acting != null && _owner == acting && _stats.Id == WeaponId.ParachuteBomb
            && IsInFlight && !_parasol.Spent && Time.frameCount > _launchFrame;

        internal void SetPlayerFan(Vector3 fan)
        {
            _playerFan = IsParasolGliding ? fan : Vector3.zero;
            if (_fanView == null && _playerFan.sqrMagnitude > .001f)
                _fanView = ParasolFanView.Attach(transform);
            if (_fanView != null)
                _fanView.UpdateDirection(transform.position + Vector3.up * .32f, _playerFan);
        }
        Transform[] _petals;
        Vector3[] _petalScales;

        public bool IsParasolGliding => _stats.Id == WeaponId.ParachuteBomb && _parasol.Open && !_detonated;

        void InitializeParasolChime()
        {
            _parasol = ParasolGlideRules.Begin(_velocity, _battle != null ? _battle.LevelNumber : 1);
            _closeParasol = false;
            _playerFan = Vector3.zero;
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
            float now = ParasolGlideRules.PrepareStep(ref _parasol, ref _velocity, gravity, dt, _closeParasol, _playerFan);
            _closeParasol = false;
            if (before != _parasol.Open)
            {
                ShowParasol(_parasol.Open);
                if (!_parasol.Open) SetPlayerFan(Vector3.zero);
            }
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
