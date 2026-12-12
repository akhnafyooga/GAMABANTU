namespace GAMABANTU.Shared;

// What people on the support list see and send. Nobody else gets any of this.

/// <summary>GET /api/support. Everything that waits for support, the most urgent first.</summary>
/// <param name="Own">How many are about the person who is looking. Someone else in support has to decide those.</param>
public sealed record SupportInbox(List<SupportCase> Cases, List<SupportCard> Cards, List<SupportRefund> Refunds, int Own);

/// <summary>A problem with a task. Reports is empty when a clock put the task on hold.</summary>
/// <param name="Late">Support should have answered by now.</param>
/// <param name="Messages">The chat between the two people. Only filled in when one case is opened.</param>
public sealed record SupportCase(TaskItem Task, List<Person> People, List<ProblemReport> Reports, DateTime At, bool Late, List<ChatMessage> Messages)
{
    /// <summary>The money is held and support has to say who gets it. Otherwise it only has to be read.</summary>
    public bool NeedsDecision => Task.Status == JobStatus.OnHold;
}

/// <param name="UsedBy">The email of another account that already has this NIM.</param>
public sealed record SupportCard(string UserId, string AccountName, string Email, CardKind Kind, string CardName, string Nim, string Why, DateTime? SentAt, bool Late, string? UsedBy);

public sealed record SupportRefund(int Id, int TaskId, string Title, int Amount, DateTime At, string Bank, string AccountNumber, string AccountName);

/// <summary>POST /api/support/tasks/{id}/decide. One of the Support actions, and why. Both people read the note.</summary>
public sealed record SupportDecision(FlowAction Action, string Note);

/// <summary>POST /api/support/cards/{userId}/decide</summary>
public sealed record SupportCardDecision(bool Ok, string Reason = "");

/// <summary>POST /api/support/refunds/{id}/sent, with a photo of the transfer receipt.</summary>
public sealed record RefundSentRequest(string Receipt);

public static class SupportRules
{
    public const int NoteMin = 10, NoteMax = 300;

    /// <summary>Why a card is refused. The person reads this and tries again.</summary>
    public static readonly IReadOnlyList<string> CardReasons =
    [
        "The photo is too blurry to read.",
        "The name or NIM on the photo is different from what you wrote.",
        "This isn’t a UGM card or a UGM registration letter.",
        "The card belongs to someone else.",
    ];

    public static bool IsDecision(FlowAction a) => a is FlowAction.SupportRefund or FlowAction.SupportPay or FlowAction.SupportContinue;

    public static string? NoteProblem(string? note) => (note ?? "").Trim().Length switch
    {
        < NoteMin => "Write why, so both people understand.",
        > NoteMax => $"Keep it under {NoteMax} letters.",
        _ => null,
    };
}
