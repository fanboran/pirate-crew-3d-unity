namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 整备工坊选项的参数包：按所选选项填对应字段即可。
    /// </summary>
    public readonly struct WorkshopRequest
    {
        public WorkshopRequest(int frameInstanceId = 0, int weaponInstanceId = 0, string branchId = null)
        {
            FrameInstanceId = frameInstanceId;
            WeaponInstanceId = weaponInstanceId;
            BranchId = branchId;
        }

        /// <summary>选项①要撬开的焊死框实例 id。</summary>
        public int FrameInstanceId { get; }

        /// <summary>选项②要进化构筑树的武器实例 id。</summary>
        public int WeaponInstanceId { get; }

        /// <summary>选项②要解锁的分支 id。</summary>
        public string BranchId { get; }

        /// <summary>选项①的参数包。</summary>
        public static WorkshopRequest OpenFrame(int frameInstanceId)
        {
            return new WorkshopRequest(frameInstanceId: frameInstanceId);
        }

        /// <summary>选项②的参数包。</summary>
        public static WorkshopRequest UnlockBranch(int weaponInstanceId, string branchId)
        {
            return new WorkshopRequest(weaponInstanceId: weaponInstanceId, branchId: branchId);
        }
    }

    /// <summary>
    /// 整备工坊选项结算结果。
    /// </summary>
    public sealed class WorkshopResult
    {
        internal WorkshopResult(
            bool success,
            WorkshopOption option,
            string error,
            int addedPieceId,
            int resuppliedWeaponCount,
            int reviveQuotaAfter)
        {
            Success = success;
            Option = option;
            Error = error ?? string.Empty;
            AddedPieceId = addedPieceId;
            ResuppliedWeaponCount = resuppliedWeaponCount;
            ReviveQuotaAfter = reviveQuotaAfter;
        }

        /// <summary>是否成功生效。</summary>
        public bool Success { get; }

        /// <summary>本次尝试的选项。</summary>
        public WorkshopOption Option { get; }

        /// <summary>失败原因（成功时为空串）。</summary>
        public string Error { get; }

        /// <summary>选项④新增的棋子 id（未增援为 0）。</summary>
        public int AddedPieceId { get; }

        /// <summary>选项③补充了弹药的总数限量武器数量。</summary>
        public int ResuppliedWeaponCount { get; }

        /// <summary>结算后剩余复活额度。</summary>
        public int ReviveQuotaAfter { get; }
    }
}
