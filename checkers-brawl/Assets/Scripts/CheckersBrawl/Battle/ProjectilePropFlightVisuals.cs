using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>只替换弹体的可见子树。既有弹体根、刚体、碰撞盒和武器状态均不写入。</summary>
    public sealed class ProjectilePropFlightVisuals : MonoBehaviour
    {
        WeaponProjectile _projectile;
        Quaternion _flightHeading;
        Vector3 _baseScale;
        float _spinDegrees;
        float _spinRate;
        bool _alertToken;

        public static bool IsMappedWeapon(WeaponId id) => id == WeaponId.Banana || id == WeaponId.Dynamite
            || id == WeaponId.CherryBomb;

        /// <summary>在标准弹体 Initialize 后调用；没登记或加载失败时保持原表现。</summary>
        public static bool TryReplace(WeaponId id, WeaponProjectile projectile, ProjectileProfile profile, Vector3 launchVelocity)
        {
            if (!IsMappedWeapon(id) || projectile == null)
                return false;
            if (projectile.GetComponentInChildren<ProjectilePropFlightVisuals>(true) != null)
                return true;

            var art = Resources.Load<ProjectilePropViewArt>(ProjectilePropViewArt.ResourceKey);
            if (art == null) return false;
            bool alert = id == WeaponId.Dynamite;
            bool cherry = id == WeaponId.CherryBomb;
            GameObject source = alert ? Resources.Load<GameObject>(ProjectilePropViewArt.AlertTokenKey)
                : cherry ? Resources.Load<CherrySplitArt>(CherrySplitArt.ResourceKey)?.Fruit : art.Banana;
            if (source == null) return false;

            Renderer[] previous = projectile.GetComponentsInChildren<Renderer>(true);
            var pivot = new GameObject(alert ? "DynamiteAlertWindchime" : cherry ? "CherryFruitFlight" : "SpringBananaFlight");
            // 验证失败的模型永不激活：不让误加在资源里的碰撞体或行为有一帧进战斗。
            pivot.SetActive(false);
            pivot.transform.SetParent(projectile.transform, false);
            GameObject model = Instantiate(source, pivot.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            var dimensions = new Vector3(profile.ColliderWidth, profile.ColliderHeight, profile.ColliderDepth);
            if (model.GetComponentsInChildren<Collider>(true).Length != 0
                || model.GetComponentsInChildren<Rigidbody>(true).Length != 0
                || model.GetComponentsInChildren<MonoBehaviour>(true).Length != 0
                || !TryBounds(model.transform, out Bounds bounds)
                || !TryFit(bounds.center, bounds.size, dimensions, out float scale, out Vector3 offset)
                || (alert && !art.TryColorAlertToken(model)))
            {
                Destroy(pivot);
                Debug.LogWarning($"[ProjectilePropFlightVisuals] {id} 外观资源无效，已保留旧外观。");
                return false;
            }

            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = offset;
            // Unity 根可由原 prefab 缩放；在可见边界抵消它，不能反过来改变碰撞体大小。
            Vector3 parentScale = projectile.transform.lossyScale;
            pivot.transform.localScale = new Vector3(InverseMagnitude(parentScale.x),
                InverseMagnitude(parentScale.y), InverseMagnitude(parentScale.z));

            int layer = projectile.gameObject.layer;
            uint renderGroup = 1u;
            foreach (var r in previous)
            {
                if (r == null || !r.enabled) continue;
                layer = r.gameObject.layer;
                renderGroup = r.renderingLayerMask;
                break;
            }
            foreach (var t in pivot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask = renderGroup;

            var animation = pivot.AddComponent<ProjectilePropFlightVisuals>();
            animation._projectile = projectile;
            animation._alertToken = alert;
            animation._baseScale = pivot.transform.localScale;
            var local = projectile.transform.InverseTransformDirection(launchVelocity);
            // 两件原件都用 X 作主要可读轴：蕉身长轴沿飞行方向摆正，围绕局部 Z 翻滚。
            float yaw = local.x * local.x + local.z * local.z > 0.0001f
                ? -Mathf.Atan2(local.z, local.x) * Mathf.Rad2Deg : 0f;
            animation._flightHeading = Quaternion.Euler(0f, yaw, 0f);
            animation._spinRate = Mathf.Lerp(alert ? 105f : 180f, alert ? 240f : 430f,
                Mathf.InverseLerp(0f, 16f, launchVelocity.magnitude));
            pivot.transform.localRotation = animation._flightHeading;
            foreach (var r in previous)
                if (r != null) r.enabled = false;
            pivot.SetActive(true);
            return true;
        }

        void LateUpdate()
        {
            if (_projectile == null) return;
            if (_projectile.IsInFlight)
            {
                _spinDegrees = Mathf.Repeat(_spinDegrees + _spinRate * Time.deltaTime, 360f);
                transform.localRotation = _flightHeading * Quaternion.AngleAxis(_spinDegrees, Vector3.forward);
            }
            // 脉动仅提醒「待触发」；与引爆条件、实际时间和碰撞数据没有连线。
            if (_alertToken)
                transform.localScale = _baseScale * (0.965f + 0.035f * Mathf.Sin(Time.time * 11f));
        }

        /// <summary>用可见包围盒的包围球对齐旧碰撞盒中心，保证滚动后外形也不会超出最窄一轴。</summary>
        public static bool TryFit(Vector3 sourceCenter, Vector3 sourceSize, Vector3 colliderSize,
            out float scale, out Vector3 offset)
        {
            scale = 0f;
            offset = Vector3.zero;
            float diameter = sourceSize.magnitude;
            float available = Mathf.Min(colliderSize.x, Mathf.Min(colliderSize.y, colliderSize.z));
            if (sourceSize.x < 0f || sourceSize.y < 0f || sourceSize.z < 0f
                || !Finite(sourceCenter.x) || !Finite(sourceCenter.y) || !Finite(sourceCenter.z)
                || !Finite(diameter) || !Finite(available)
                || diameter <= 0.0001f || available <= 0f)
                return false;
            scale = available * 0.97f / diameter;
            offset = -sourceCenter * scale;
            return true;
        }

        static bool TryBounds(Transform root, out Bounds union)
        {
            union = default;
            bool found = false;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || filter.GetComponent<MeshRenderer>() == null)
                    continue;
                Matrix4x4 intoRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Bounds b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 p = intoRoot.MultiplyPoint3x4(corner);
                    if (found) union.Encapsulate(p);
                    else { union = new Bounds(p, Vector3.zero); found = true; }
                }
            }
            return found;
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static float InverseMagnitude(float value) => Mathf.Abs(value) > 0.0001f ? 1f / Mathf.Abs(value) : 1f;
    }
}
