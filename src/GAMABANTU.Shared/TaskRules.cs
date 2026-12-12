namespace GAMABANTU.Shared;

/// <summary>
/// Lifecycle rules in one place, so the client hides actions the API would reject.
/// The API enforces the same rules server-side. <see cref="TaskFlow"/> has the full set; the API moves to it in step 6 of docs/07.
/// </summary>
public static class TaskRules
{
    /// <summary>Requesters can change details only while nobody has claimed the task.</summary>
    public static bool CanEdit(TaskItem t) => t.Status == JobStatus.Open;

    /// <summary>Requesters can cancel for free until they pay.</summary>
    public static bool CanCancel(TaskItem t) => t.Status is JobStatus.Open or JobStatus.AwaitingPayment;

    /// <summary>Taskers can back out of a job until the requester pays.</summary>
    public static bool CanRelease(TaskItem t) => t.Status == JobStatus.AwaitingPayment;

    public static bool CanPay(TaskItem t) => t.Status == JobStatus.AwaitingPayment;

    /// <summary>WhatsApp numbers are shared only once escrow holds the money.</summary>
    public static bool ContactUnlocked(TaskItem t) => t.Status is JobStatus.InProgress or JobStatus.Completed;

    public static bool CanSubmitProof(TaskItem t) => t.Status == JobStatus.InProgress && !t.ProofSubmitted;

    public static bool CanConfirm(TaskItem t) => t.Status is JobStatus.InProgress or JobStatus.Checking;

    public static bool CanReview(TaskItem t) => t.Status == JobStatus.Completed;

    public static bool CanReport(TaskItem t) => t.Status is JobStatus.AwaitingPayment or JobStatus.InProgress or JobStatus.Completed && !t.ProblemReported;
}
