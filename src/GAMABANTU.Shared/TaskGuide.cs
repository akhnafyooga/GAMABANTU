namespace GAMABANTU.Shared;

/// <summary>
/// What one person should know about a task right now: the step, whose turn it is and what comes next.
/// Every screen reads this, so they can't disagree.
/// </summary>
public sealed record TaskGuide
{
    public static readonly IReadOnlyList<string> Steps = ["Post", "Claim", "Pay", "Work", "Check"];

    /// <summary>1 to 5. After the last step it is 6, so all steps count as finished.</summary>
    public required int Step { get; init; }
    public bool YourTurn { get; init; }

    /// <summary>"Your turn", "Waiting for Raka", "Done" or "Cancelled".</summary>
    public required string Turn { get; init; }
    public required string Title { get; init; }
    public required string Text { get; init; }

    /// <summary>What this person has to do, for lists and buttons. Set only when it is their turn.</summary>
    public string? Action { get; init; }
    public string? Next { get; init; }

    public bool Running => Step <= Steps.Count && Turn != Cancelled;
    public string Header => Running ? $"Step {Step} of {Steps.Count} · {Turn}" : Turn;
    public string Line => YourTurn && Running && Action is not null ? $"{Turn}: {char.ToLowerInvariant(Action[0])}{Action[1..]}" : Turn;

    private const string Cancelled = "Cancelled";
    private const string Yours = "Your turn";

    public static TaskGuide For(TaskItem t, bool isRequester, string otherName)
    {
        var price = Fmt.Rp(t.Price);
        var wait = $"Waiting for {otherName}";
        return (t.Status, t.ProofSubmitted, isRequester) switch
        {
            (JobStatus.Open, _, true) => new()
            {
                Step = 2, Turn = "Waiting for a Tasker", Title = "Looking for a Tasker",
                Text = "You don’t pay anything yet. We’ll tell you when someone claims it.",
                Next = "you pay, then the Tasker starts",
            },
            (JobStatus.Open, _, false) => new()
            {
                Step = 2, Turn = "Open to everyone", Title = "Want this job?",
                Text = $"Claim it only if you can really do it. You can message {otherName} after you claim.",
                Next = $"{otherName} pays, then you start",
            },
            (JobStatus.AwaitingPayment, _, true) => new()
            {
                Step = 3, YourTurn = true, Turn = Yours, Title = "Pay to start the job", Action = $"Pay {price}",
                Text = $"{otherName} will do this. We keep the money until you confirm the job is done.",
                Next = $"{otherName} starts the job",
            },
            (JobStatus.AwaitingPayment, _, false) => new()
            {
                Step = 3, Turn = wait, Title = "Don’t start yet",
                Text = $"{otherName} hasn’t paid. We’ll tell you when you can start.",
                Next = "you do the job",
            },
            (JobStatus.InProgress, false, true) => new()
            {
                Step = 4, Turn = wait, Title = $"{otherName} is on it",
                Text = $"You paid {price}. We keep it until you confirm the job is done.",
                Next = $"you check {otherName}’s photos",
            },
            (JobStatus.InProgress, false, false) => new()
            {
                Step = 4, YourTurn = true, Turn = Yours, Title = "Do the job", Action = "Do the job",
                Text = $"{otherName} has paid. When you finish, press “I’m done” and add a photo.",
                Next = $"{otherName} checks your photos",
            },
            (JobStatus.InProgress, true, true) => new()
            {
                Step = 5, YourTurn = true, Turn = Yours, Title = $"Check {otherName}’s work", Action = "Check the photos",
                Text = "Happy with it? Confirm the job is done.",
                Next = $"{price} goes to {otherName}",
            },
            (JobStatus.InProgress, true, false) => new()
            {
                Step = 5, Turn = wait, Title = $"{otherName} is checking your work",
                Text = "Your photos are sent.",
                Next = $"you get {price}",
            },
            (JobStatus.Completed, _, true) => new()
            {
                Step = 6, Turn = "Done", Title = "All finished", Text = $"{price} went to {otherName}.",
            },
            (JobStatus.Completed, _, false) => new()
            {
                Step = 6, Turn = "Done", Title = $"{price} is yours", Text = "It’s in your earnings.",
            },
            (_, _, true) => new()
            {
                Step = 1, Turn = Cancelled, Title = "Task cancelled",
                Text = string.IsNullOrEmpty(t.CancelReason) ? "You didn’t pay anything." : $"Reason: {t.CancelReason}. You didn’t pay anything.",
            },
            _ => new()
            {
                Step = 1, Turn = Cancelled, Title = $"{otherName} cancelled this job", Text = "You can look for another one.",
            },
        };
    }
}
