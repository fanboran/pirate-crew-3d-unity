using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleInteractionController
    {
        int _groupPlaced;
        bool _hasPlacementTarget;
        bool _placementTargetValid;
        LineRenderer _placementGuide;
        Material _placementGuideMaterial;
        MaterialPropertyBlock _placementGuideColors;
        static readonly int PlacementBaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int PlacementLegacyColor = Shader.PropertyToID("_Color");

        public int PlacementRemaining => IsPlacementActive ? PlaceModuleRules.GroupSize(_opWeapon) - _groupPlaced : 0;
        public bool HasValidPlacementTarget => IsPlacementActive && _placementTargetValid;
        public bool HasCommittedPlacement => IsPlacementActive && _groupPlaced > 0;
        public bool IsPlacementActive => _state == InteractionState.OperationActive && _opModule == OperationModuleKind.Place;

        void ResetPlacement()
        {
            _groupPlaced = 0;
            _hasPlacementTarget = false;
            _placementTargetValid = false;
            if (_placementGuide != null) _placementGuide.enabled = false;
        }

        void DisposePlacementGuide()
        {
            if (_placementGuideMaterial != null) Destroy(_placementGuideMaterial);
            if (_placementGuide != null) Destroy(_placementGuide.gameObject);
        }

        void HandlePlaceOperation()
        {
            bool overUi = IsPointerOverUi();
            if (!overUi && TryPlacementPointer(_intent.PointerScreenPosition, out var point))
            {
                _placeParams = new PlaceParams(point);
                _hasPlacementTarget = true;
                _placementTargetValid = battle.TryPlacementSite(_opWeapon, _selected, point, out var center);
                Vector3 half = PlaceModuleRules.HalfExtents(_opWeapon);
                ShowPlacementGuide(_placementTargetValid ? center : point + Vector3.up * half.y,
                    half, _placementTargetValid);
            }
            else
            {
                _hasPlacementTarget = _placementTargetValid = false;
                if (_placementGuide != null) _placementGuide.enabled = false;
            }
            if (_intent.PrimaryPressed)
                TryPlaceAtPointer(_intent.PointerScreenPosition, overUi);
            else if (_placementTargetValid && _intent.ConfirmPressed)
                TryPlaceAt(_placeParams.TargetPosition);
        }

        bool TryPlacementPointer(Vector2 pointer, out Vector3 point)
        {
            point = default;
            if (battleCamera == null || battle == null) return false;
            // Match normal aiming's camera/pixel transform, but never fall back to a guessed floor.
            Ray ray = AimRay(pointer);
            var world = battle.PhysicsWorld;
            if (!world.Raycast(ray.origin, ray.direction, 500f, out point, out Vector3 normal, out bool water)
                || water || normal.y < .8f) return false;
            // An obstacle may be the frontmost ray hit. Do not place through it onto a different surface.
            return world.TerrainCollision != null && world.TerrainCollision.Raycast(ray.origin,
                ray.direction, 500f, out var land) && Vector3.SqrMagnitude(land.Point - point) < .0025f
                && land.Kind == BallisticHitKind.Floor;
        }

        /// <summary>Placed items consume actual projected world clicks, never HUD clicks.</summary>
        public bool TryPlaceAtPointer(Vector2 pointer, bool pointerOverUi) => !pointerOverUi && IsPlacementActive
            && TryPlacementPointer(pointer, out var ground) && TryPlaceAt(ground);

        /// <summary>同一部署命令供指针、确认键与正式对局自动化调用。每次都会重新验地面和占位。</summary>
        public bool TryPlaceAt(Vector3 groundPoint)
        {
            if (!IsPlacementActive || _selected == null || !_selected.Alive || PlacementRemaining <= 0
                || battle == null || BattlePause.IsPaused || WaitingForReceipt)
                return false;
            bool first = _groupPlaced == 0;
            if (!battle.TryDeployPlacement(_opWeapon, _selected, groundPoint, first)) return false;

            _groupPlaced++;
            if (first) PublishAction(_selected, BattleActionKind.UseWeapon);
            _placementTargetValid = false;
            if (PlacementRemaining <= 0) FinishPlacementGroup();
            return true;
        }

        /// <summary>落过一件才可主动收手；已经落下的物件和扣掉的库存不会被 Esc 回滚。</summary>
        public bool FinishPlacementGroup()
        {
            if (!HasCommittedPlacement || _selected == null) return false;
            _state = InteractionRules.Advance(_state, InteractionTrigger.ConfirmOperation);
            EventBus.Publish(BattleEvents.OperationChanged, new OperationChangedPayload(
                _selected.CrewId, true, _opWeapon, false, OperationModuleKind.Place));
            ResetPlacement();
            return true;
        }

        void ShowPlacementGuide(Vector3 center, Vector3 half, bool valid)
        {
            if (_placementGuide == null)
            {
                // Unity 的原生资源只能在主线程运行阶段创建，反序列化/组件构造时还不能用。
                _placementGuideColors ??= new MaterialPropertyBlock();
                _placementGuideMaterial = PixelartMaterialFactory.Create("PlacementGuide", Color.white);
                if (_placementGuideMaterial == null) return;
                var root = new GameObject("PlacementGuide");
                root.transform.SetParent(transform, false);
                _placementGuide = root.AddComponent<LineRenderer>();
                _placementGuide.useWorldSpace = false;
                _placementGuide.positionCount = 16;
                _placementGuide.startWidth = _placementGuide.endWidth = .053f;
                _placementGuide.sharedMaterial = _placementGuideMaterial;
                _placementGuide.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _placementGuide.receiveShadows = false;
            }
            _placementGuide.transform.position = center;
            _placementGuide.transform.localScale = half;
            _placementGuide.SetPosition(0, new Vector3(-1, -1, -1));
            _placementGuide.SetPosition(1, new Vector3(1, -1, -1));
            _placementGuide.SetPosition(2, new Vector3(1, -1, 1));
            _placementGuide.SetPosition(3, new Vector3(-1, -1, 1));
            _placementGuide.SetPosition(4, new Vector3(-1, -1, -1));
            _placementGuide.SetPosition(5, new Vector3(-1, 1, -1));
            _placementGuide.SetPosition(6, new Vector3(1, 1, -1));
            _placementGuide.SetPosition(7, new Vector3(1, -1, -1));
            _placementGuide.SetPosition(8, new Vector3(1, 1, -1));
            _placementGuide.SetPosition(9, new Vector3(1, 1, 1));
            _placementGuide.SetPosition(10, new Vector3(1, -1, 1));
            _placementGuide.SetPosition(11, new Vector3(1, 1, 1));
            _placementGuide.SetPosition(12, new Vector3(-1, 1, 1));
            _placementGuide.SetPosition(13, new Vector3(-1, -1, 1));
            _placementGuide.SetPosition(14, new Vector3(-1, 1, 1));
            _placementGuide.SetPosition(15, new Vector3(-1, 1, -1));
            var color = valid ? new Color(.25f, 1f, .65f) : new Color(1f, .33f, .31f);
            _placementGuide.startColor = _placementGuide.endColor = color;
            _placementGuideColors.SetColor(PlacementBaseColor, color);
            _placementGuideColors.SetColor(PlacementLegacyColor, color);
            _placementGuide.SetPropertyBlock(_placementGuideColors);
            _placementGuide.enabled = true;
        }
    }
}
