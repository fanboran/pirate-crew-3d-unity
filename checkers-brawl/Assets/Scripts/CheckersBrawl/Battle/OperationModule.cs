using System.Collections.Generic;
using CheckersBrawl.Data;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 操作模组种类（操作与交互 §6 模组体系；交互层不为单件武器改状态机，
    /// 武器格声明用哪个模组接入）。
    /// </summary>
    public enum OperationModuleKind
    {
        /// <summary>标准投掷模组（三参数，服务跳跃与没有独立操作模组的武器）。</summary>
        StandardThrow = 0,

        /// <summary>
        /// 放置模组：木箱和幻彩能量块走点地部署，一组在同回合内逐件摆放。
        /// </summary>
        Place = 1,

        /// <summary>
        /// 直线发射模组（骨架槽）：原作加农炮走直线——将来宿主：加农炮（§2 直线发射组）。
        /// 拖拽炮尾手势/蓄力阈值留 TODO 桩，当前只验证调度链路。
        /// </summary>
        LineLaunch = 2,

        /// <summary>对实际地形点选、真空间命中；不生成弹体或常驻放置物。</summary>
        FieldTarget = 3,
    }

    /// <summary>
    /// 武器格 → 操作模组的路由注册表（纯 C#，武器系统地基）。
    ///
    /// 已定案的专用武器在此注册；未登记武器回退 <see cref="OperationModuleKind.StandardThrow"/>。
    /// 调度消费方：<see cref="BattleInteractionController"/>（SelectWeapon 查表后按模组分派）。
    /// </summary>
    public static class OperationModuleRegistry
    {
        static readonly Dictionary<WeaponId, OperationModuleKind> _byId =
            NewDefaults();

        static Dictionary<WeaponId, OperationModuleKind> NewDefaults() => new()
        {
            { WeaponId.WoodenCrate, OperationModuleKind.Place },
            { WeaponId.GunpowderBarrel, OperationModuleKind.Place },
        };

        /// <summary>已登记的专用路由数。</summary>
        public static int Count => _byId.Count;

        /// <summary>登记一条武器 → 模组路由（逐格定案时调用；同 id 重复登记后写覆盖）。</summary>
        public static void Register(WeaponId id, OperationModuleKind kind)
        {
            _byId[id] = kind;
        }

        /// <summary>查路由（未登记返回 false）。</summary>
        public static bool TryGet(WeaponId id, out OperationModuleKind kind)
        {
            return _byId.TryGetValue(id, out kind);
        }

        /// <summary>武器的操作模组（未登记回退 <see cref="OperationModuleKind.StandardThrow"/>）。</summary>
        public static OperationModuleKind ModuleFor(WeaponId id)
        {
            return TryGet(id, out OperationModuleKind kind) ? kind : OperationModuleKind.StandardThrow;
        }

        /// <summary>复原内建路由（测试隔离用；运行期无调用方）。</summary>
        public static void Clear()
        {
            _byId.Clear();
            foreach (var route in NewDefaults()) _byId.Add(route.Key, route.Value);
        }
    }
}
