namespace GAMABANTU.Shared;

/// <summary>When an account can be deleted. Money and open work come first, so nobody loses any.</summary>
public static class AccountRules
{
    /// <summary>The name that stays on finished tasks.</summary>
    public const string DeletedName = "Deleted account";

    public static bool IsOver(JobStatus s) => s is JobStatus.Completed or JobStatus.Cancelled;

    /// <summary>Null when nothing is in the way, or a sentence that says what to do first.</summary>
    public static string? CannotDelete(bool openTask, bool refundWaiting, bool moneyToWithdraw) =>
        openTask ? "You still have an open task or job. Finish or cancel it first."
        : refundWaiting ? "We still owe you a refund. Wait until you have it."
        : moneyToWithdraw ? "You still have earnings. Withdraw them first."
        : null;
}
