namespace GAMABANTU.Shared;

/// <summary>Everything that can happen to a task. Saved as numbers, so only add at the end.</summary>
public enum FlowAction
{
    // People
    Cancel, Claim, GiveBack, AskOther, Pay, Arrive, NobodyHere, ImHere, Done, GiveUp, AskCancel, KeepTask, AgreeCancel,
    RefundLate, MoreTime, Confirm, AskFix, Report, Answer, Solved,
    // Support
    SupportRefund, SupportPay, SupportContinue,
    // Clocks
    NobodyClaimed, NotPaid, NoAnswerAtDoor, CancelUnanswered, FixUnanswered, NotConfirmed, NeverDone, SupportLate,
}

public enum FlowWho { Requester, Tasker, NewTasker, Either, Reporter, NotReporter, Support, Clock }

/// <summary>One row of the flow table. <see cref="To"/> is null when the step stays the same.</summary>
public sealed record FlowRule(FlowAction Action, FlowWho Who, JobStatus From, JobStatus? To = null, Money? Money = null)
{
    /// <summary>Extra condition, with the current time.</summary>
    public Func<TaskItem, DateTime, bool>? When { get; init; }
    /// <summary>For clocks: the moment it goes off.</summary>
    public Func<TaskItem, DateTime?>? At { get; init; }
}

/// <summary>What the person filled in. Each action uses only the parts it needs.</summary>
public sealed record FlowInput(string Reason = "", string Text = "", IReadOnlyList<string>? Photos = null, DateOnly? Day = null, string Code = "", PayMethod Method = PayMethod.Qris)
{
    public List<string> PhotoList => [.. (Photos ?? []).Take(TaskLimits.PhotosMax)];
}

public sealed record FlowClock(FlowAction Action, DateTime At);

public enum PaymentResult { Started, Ignored, SentBack }

/// <summary>How long things may take. All in one place, so a demo can shorten them.</summary>
public static class FlowTimes
{
    public static readonly TimeSpan Pay = TimeSpan.FromHours(24);
    public static readonly TimeSpan PayReminder = TimeSpan.FromHours(12);
    public static readonly TimeSpan NobodyHere = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan CancelAnswer = TimeSpan.FromHours(24);
    public static readonly TimeSpan FixAnswer = TimeSpan.FromDays(2);
    public static readonly TimeSpan Confirm = TimeSpan.FromDays(3);
    public static readonly TimeSpan ConfirmReminder = TimeSpan.FromDays(2);
    public static readonly TimeSpan AfterNeededBy = TimeSpan.FromDays(3);
    public static readonly TimeSpan Support = TimeSpan.FromDays(7);
    public const int MaxDaysAhead = 60;
}

/// <summary>
/// The whole flow of a task in one table (docs/09-flow.md). The website shows only what <see cref="Can"/> allows,
/// and <see cref="Do"/> is the only way to move a task.
/// </summary>
public static class TaskFlow
{
    public const string Support = "support";
    public const string Clock = "clock";
    public const int MaxUnpaidClaims = 3;

    private static bool Fixing(TaskItem t) => t.FixAskedAt is not null;

    /// <summary>Working, nobody is asking for anything, and the Tasker never said "I'm done".</summary>
    private static bool Plain(TaskItem t) => !Fixing(t) && t.CancelAskedAt is null && t.NobodyHereAt is null;

    private static bool EverDone(TaskItem t) => t.DoneAt is not null;

    /// <summary>The "needed by" day is over and the Tasker never said "I'm done".</summary>
    public static bool IsLate(TaskItem t, DateTime now) =>
        t.Status == JobStatus.InProgress && !EverDone(t) && t.NeededBy is { } day && Compare(now, EndOf(day)) >= 0;

    public static readonly IReadOnlyList<FlowRule> Rules =
    [
        // Open
        new(FlowAction.Claim, FlowWho.NewTasker, JobStatus.Open, JobStatus.AwaitingPayment),
        new(FlowAction.Cancel, FlowWho.Requester, JobStatus.Open, JobStatus.Cancelled),
        new(FlowAction.NobodyClaimed, FlowWho.Clock, JobStatus.Open, JobStatus.Cancelled) { At = t => EndOf(t.NeededBy) },

        // Claimed, not paid
        new(FlowAction.Pay, FlowWho.Requester, JobStatus.AwaitingPayment, JobStatus.InProgress, Money.Held),
        new(FlowAction.AskOther, FlowWho.Requester, JobStatus.AwaitingPayment, JobStatus.Open),
        new(FlowAction.Cancel, FlowWho.Requester, JobStatus.AwaitingPayment, JobStatus.Cancelled),
        new(FlowAction.GiveBack, FlowWho.Tasker, JobStatus.AwaitingPayment, JobStatus.Open),
        new(FlowAction.Report, FlowWho.Either, JobStatus.AwaitingPayment) { When = (t, _) => !t.ProblemReported },
        // A payment that is already running may finish first.
        new(FlowAction.NotPaid, FlowWho.Clock, JobStatus.AwaitingPayment, JobStatus.Cancelled) { At = t => Later(PayBefore(t), t.CheckoutUntil) },

        // Working
        new(FlowAction.Arrive, FlowWho.Tasker, JobStatus.InProgress) { When = (t, _) => t.ArrivedAt is null && !Fixing(t) },
        new(FlowAction.NobodyHere, FlowWho.Tasker, JobStatus.InProgress) { When = (t, _) => t.ArrivedAt is null && Plain(t) },
        new(FlowAction.ImHere, FlowWho.Requester, JobStatus.InProgress) { When = (t, _) => t.NobodyHereAt is not null },
        new(FlowAction.NoAnswerAtDoor, FlowWho.Clock, JobStatus.InProgress, JobStatus.OnHold) { At = t => t.NobodyHereAt + FlowTimes.NobodyHere },
        new(FlowAction.Done, FlowWho.Tasker, JobStatus.InProgress, JobStatus.Checking),
        new(FlowAction.GiveUp, FlowWho.Tasker, JobStatus.InProgress, JobStatus.Cancelled, Money.Refunded),
        new(FlowAction.AskCancel, FlowWho.Requester, JobStatus.InProgress) { When = (t, now) => Plain(t) && !IsLate(t, now) },
        new(FlowAction.KeepTask, FlowWho.Requester, JobStatus.InProgress) { When = (t, _) => t.CancelAskedAt is not null },
        new(FlowAction.AgreeCancel, FlowWho.Tasker, JobStatus.InProgress, JobStatus.Cancelled, Money.Refunded) { When = (t, _) => t.CancelAskedAt is not null },
        new(FlowAction.CancelUnanswered, FlowWho.Clock, JobStatus.InProgress, JobStatus.Cancelled, Money.Refunded) { At = t => t.CancelAskedAt + FlowTimes.CancelAnswer },
        new(FlowAction.RefundLate, FlowWho.Requester, JobStatus.InProgress, JobStatus.Cancelled, Money.Refunded) { When = (t, now) => IsLate(t, now) && t.NobodyHereAt is null },
        new(FlowAction.MoreTime, FlowWho.Requester, JobStatus.InProgress) { When = IsLate },
        new(FlowAction.NeverDone, FlowWho.Clock, JobStatus.InProgress, JobStatus.Cancelled, Money.Refunded) { When = (t, _) => !EverDone(t), At = t => EndOf(t.NeededBy) + FlowTimes.AfterNeededBy },
        new(FlowAction.FixUnanswered, FlowWho.Clock, JobStatus.InProgress, JobStatus.OnHold) { At = t => t.FixAskedAt + FlowTimes.FixAnswer },
        new(FlowAction.Confirm, FlowWho.Requester, JobStatus.InProgress, JobStatus.Completed, Money.Paid),
        new(FlowAction.Report, FlowWho.Either, JobStatus.InProgress, JobStatus.OnHold),

        // Checking
        new(FlowAction.Confirm, FlowWho.Requester, JobStatus.Checking, JobStatus.Completed, Money.Paid),
        new(FlowAction.AskFix, FlowWho.Requester, JobStatus.Checking, JobStatus.InProgress) { When = (t, _) => !t.FixUsed },
        new(FlowAction.Report, FlowWho.Either, JobStatus.Checking, JobStatus.OnHold),
        new(FlowAction.NotConfirmed, FlowWho.Clock, JobStatus.Checking, JobStatus.Completed, Money.Paid) { At = t => t.DoneAt + FlowTimes.Confirm },

        // On hold
        new(FlowAction.Solved, FlowWho.Reporter, JobStatus.OnHold, JobStatus.InProgress) { When = (t, _) => t.HeldFrom != JobStatus.Checking },
        new(FlowAction.Solved, FlowWho.Reporter, JobStatus.OnHold, JobStatus.Checking) { When = (t, _) => t.HeldFrom == JobStatus.Checking },
        new(FlowAction.Answer, FlowWho.NotReporter, JobStatus.OnHold) { When = (t, _) => !t.HeldAnswered },
        new(FlowAction.SupportRefund, FlowWho.Support, JobStatus.OnHold, JobStatus.Cancelled, Money.Refunded),
        new(FlowAction.SupportPay, FlowWho.Support, JobStatus.OnHold, JobStatus.Completed, Money.Paid),
        new(FlowAction.SupportContinue, FlowWho.Support, JobStatus.OnHold, JobStatus.InProgress) { When = (t, _) => t.HeldFrom != JobStatus.Checking },
        new(FlowAction.SupportContinue, FlowWho.Support, JobStatus.OnHold, JobStatus.Checking) { When = (t, _) => t.HeldFrom == JobStatus.Checking },
        // Once the Tasker said "I'm done", a clock can't decide who is right. See NeedsSupport.
        new(FlowAction.SupportLate, FlowWho.Clock, JobStatus.OnHold, JobStatus.Cancelled, Money.Refunded) { When = (t, _) => !EverDone(t), At = t => t.HeldAt + FlowTimes.Support },

        // A report after the end reaches support, but moves no money.
        new(FlowAction.Report, FlowWho.Either, JobStatus.Completed) { When = (t, _) => !t.ProblemReported },
    ];

    public static bool Can(TaskItem t, FlowAction action, string by, DateTime now) => Find(t, action, by, now) is not null;

    private static FlowRule? Find(TaskItem t, FlowAction action, string by, DateTime now) =>
        Rules.FirstOrDefault(r => r.Action == action && r.From == t.Status && Is(r.Who, t, by) && (r.When?.Invoke(t, now) ?? true)
            && (r.Who != FlowWho.Clock || r.At!(t) is not null));

    private static bool Is(FlowWho who, TaskItem t, string by) => by.Length > 0 && who switch
    {
        FlowWho.Support => by == Support,
        FlowWho.Clock => by == Clock,
        FlowWho.Requester => by == t.RequesterId,
        FlowWho.Tasker => by == t.TaskerId,
        FlowWho.Either => by == t.RequesterId || by == t.TaskerId,
        FlowWho.Reporter => by == t.HeldBy,
        FlowWho.NotReporter => by != t.HeldBy && (by == t.RequesterId || by == t.TaskerId),
        _ => by is not (Support or Clock) && by != t.RequesterId && !t.PastTaskers.Contains(by),
    };

    /// <summary>Does the action. Returns null when it worked, or a sentence for the person when it didn't; then nothing changed.</summary>
    public static string? Do(TaskItem t, FlowAction action, string by, DateTime now, FlowInput? input = null, bool testMode = false)
    {
        input ??= new();
        if (Find(t, action, by, now) is not { } rule) return "This task just changed. Look at it again.";
        if (Missing(t, action, input, now, testMode) is { } missing) return missing;

        var text = input.Text.Trim();
        switch (action)
        {
            case FlowAction.Claim:
                (t.TaskerId, t.ClaimedAt) = (by, now);
                break;
            case FlowAction.GiveBack or FlowAction.AskOther:
                t.PastTaskers.Add(t.TaskerId!);
                (t.TaskerId, t.ClaimedAt, t.CheckoutUntil, t.ProblemReported) = (null, null, null, false);
                break;
            case FlowAction.Cancel:
                t.CancelReason = input.Reason;
                break;
            case FlowAction.Pay:
                (t.PaidAt, t.PaidWith, t.CheckoutUntil, t.ProblemReported) = (now, input.Method, null, false);
                t.ArrivalCode = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1000, 10_000).ToString();
                break;
            case FlowAction.Arrive:
                (t.ArrivedAt, t.NobodyHereAt) = (now, null);
                break;
            case FlowAction.NobodyHere:
                (t.NobodyHereAt, t.NobodyHerePhotos) = (now, input.PhotoList);
                break;
            case FlowAction.ImHere:
                t.NobodyHereAt = null;
                break;
            case FlowAction.AskCancel:
                (t.CancelAskedAt, t.CancelReason) = (now, input.Reason);
                break;
            case FlowAction.KeepTask:
                (t.CancelAskedAt, t.CancelReason) = (null, null);
                break;
            case FlowAction.MoreTime:
                (t.NeededBy, t.CancelAskedAt, t.RemindedAt) = (input.Day, null, null);
                break;
            case FlowAction.Done:
                if (Fixing(t)) (t.FixedPhotos, t.FixedNote) = (input.PhotoList, text);
                else (t.ProofPhotos, t.ProofNote) = (input.PhotoList, text);
                (t.ProofSubmitted, t.DoneAt) = (true, now);
                (t.FixAskedAt, t.CancelAskedAt, t.NobodyHereAt, t.CancelReason) = (null, null, null, null);
                break;
            case FlowAction.AskFix:
                (t.FixUsed, t.FixAskedAt, t.FixMessage, t.FixPhotos) = (true, now, text, input.PhotoList);
                break;
            case FlowAction.Report:
                t.ProblemReported = true;
                break;
            case FlowAction.Answer:
                t.HeldAnswered = true;
                break;
            case FlowAction.SupportRefund or FlowAction.SupportPay or FlowAction.SupportContinue:
                t.SupportNote = text;
                break;
        }

        if (rule.To == JobStatus.OnHold)
        {
            (t.HeldFrom, t.HeldAt, t.HeldAnswered, t.ProblemReported) = (t.Status, now, false, true);
            t.HeldBy = action switch { FlowAction.Report => by, FlowAction.NoAnswerAtDoor => t.TaskerId, _ => t.RequesterId };
        }
        else if (t.Status == JobStatus.OnHold && rule.To is not null)
        {
            (t.HeldFrom, t.HeldAt, t.HeldBy, t.HeldAnswered, t.ProblemReported) = (null, null, null, false, false);
            RestartClocks(t, rule.To.Value, now);
        }

        if (rule.To is { } to)
        {
            (t.Status, t.RemindedAt) = (to, null);
            if (to == JobStatus.Completed) t.CompletedAt = now;
            if (to is JobStatus.Completed or JobStatus.Cancelled) t.EndedWith = action;
        }
        if (rule.Money is { } money)
        {
            t.Money = money;
            if (money == Money.Refunded) t.Refund = FirstRefundState(t.PaidWith);
        }
        t.UpdatedAt = now;
        return null;
    }

    /// <summary>Back from On hold: whatever was waiting gets its full time again.</summary>
    private static void RestartClocks(TaskItem t, JobStatus to, DateTime now)
    {
        if (to == JobStatus.Checking) t.DoneAt = now;
        if (to != JobStatus.InProgress) return;
        t.NobodyHereAt = null;
        if (t.CancelAskedAt is not null) t.CancelAskedAt = now;
        if (t.FixAskedAt is not null) t.FixAskedAt = now;
        if (t.NeededBy < Today(now)) t.NeededBy = Today(now);
    }

    /// <summary>What the person still has to fill in, or null.</summary>
    private static string? Missing(TaskItem t, FlowAction action, FlowInput input, DateTime now, bool testMode)
    {
        var text = input.Text.Trim();
        // Test mode asks for no proof, no explanation and no arrival code, so nobody gets stuck while trying the app.
        if (testMode && action is not FlowAction.MoreTime) return text.Length > TaskLimits.DetailsMax ? $"Keep it under {TaskLimits.DetailsMax} letters." : null;
        return action switch
        {
            FlowAction.Done when input.PhotoList.Count == 0 && text.Length < 3 => "Add a photo or write a short note.",
            FlowAction.NobodyHere when input.PhotoList.Count == 0 => "Add a photo of the place.",
            FlowAction.AskFix when text.Length < 5 => "Write what isn’t right.",
            FlowAction.Report or FlowAction.Answer when text.Length < TaskLimits.ReportDetailsMin => "Write what happened.",
            FlowAction.Arrive when input.Code.Trim() != t.ArrivalCode => "That isn’t the right code. Ask for it again.",
            FlowAction.MoreTime when DayProblem(input.Day, now) is { } problem => problem,
            _ when text.Length > TaskLimits.DetailsMax => $"Keep it under {TaskLimits.DetailsMax} letters.",
            _ => null,
        };
    }

    public static string? DayProblem(DateOnly? day, DateTime now) =>
        day is null ? "Choose a day."
        : day < Today(now) ? "Choose today or a later day."
        : day > Today(now).AddDays(FlowTimes.MaxDaysAhead) ? $"Choose a day in the next {FlowTimes.MaxDaysAhead} days."
        : null;

    // ------------------------------------------------------------------ clocks

    /// <summary>What happens by itself if nobody does anything, and when.</summary>
    public static FlowClock? NextClock(TaskItem t) =>
        Rules.Where(r => r.Who == FlowWho.Clock && r.From == t.Status && (r.When?.Invoke(t, default) ?? true))
            .Select(r => (r.Action, At: r.At!(t)))
            .Where(x => x.At is not null)
            .Select(x => new FlowClock(x.Action, x.At!.Value))
            .OrderBy(c => c.At.ToUniversalTime())
            .FirstOrDefault();

    /// <summary>Runs the clock if it is due. Returns what it did.</summary>
    public static FlowAction? RunClock(TaskItem t, DateTime now) =>
        NextClock(t) is { } c && Compare(now, c.At) >= 0 && Do(t, c.Action, Clock, now) is null ? c.Action : null;

    /// <summary>True once per step, when it's time to remind the person whose turn it is.</summary>
    public static bool ReminderDue(TaskItem t, DateTime now) => ReminderAt(t) is { } at && Compare(now, at) >= 0;

    /// <summary>The next moment a clock or a reminder needs this task, so the API knows which tasks to look at.</summary>
    public static DateTime? NextMoment(TaskItem t) =>
        (NextClock(t)?.At, ReminderAt(t)) switch
        {
            (null, var r) => r,
            (var c, null) => c,
            ({ } c, { } r) => Compare(c, r) <= 0 ? c : r,
        };

    private static DateTime? ReminderAt(TaskItem t)
    {
        if (t.RemindedAt is not null) return null;
        return t.Status switch
        {
            JobStatus.AwaitingPayment => t.ClaimedAt + FlowTimes.PayReminder,
            JobStatus.Checking => t.DoneAt + FlowTimes.ConfirmReminder,
            JobStatus.InProgress when !EverDone(t) => EndOf(t.NeededBy),
            _ => null,
        };
    }

    /// <summary>The only case that waits for a person: the Tasker said "I'm done" and support hasn't answered in time.</summary>
    public static bool NeedsSupport(TaskItem t, DateTime now) =>
        t.Status == JobStatus.OnHold && EverDone(t) && t.HeldAt is { } held && Compare(now, held + FlowTimes.Support) >= 0;

    // ------------------------------------------------------------------ payment

    private static DateTime? PayBefore(TaskItem t)
    {
        var (claim, day) = (t.ClaimedAt + FlowTimes.Pay, EndOf(t.NeededBy));
        return claim is null ? day : day is null || Compare(claim.Value, day.Value) < 0 ? claim : day;
    }

    /// <summary>A new payment code can't be used to keep an expired claim alive.</summary>
    public static bool CanStartCheckout(TaskItem t, string by, DateTime now) =>
        Can(t, FlowAction.Pay, by, now) && (PayBefore(t) is not { } before || Compare(now, before) < 0);

    /// <summary>The payment company says money arrived. It can say so twice, or after the task was cancelled.</summary>
    public static PaymentResult PaymentArrived(TaskItem t, CheckoutSession s, DateTime now)
    {
        if (s.Status == CheckoutStatus.Paid) return PaymentResult.Ignored;
        s.Status = CheckoutStatus.Paid;
        if (t.TaskerId == s.TaskerId && Do(t, FlowAction.Pay, t.RequesterId, now, new(Method: s.Method)) is null) return PaymentResult.Started;
        if (t.Status == JobStatus.Cancelled && t.Money == Money.None) (t.Money, t.PaidWith, t.Refund) = (Money.Refunded, s.Method, FirstRefundState(s.Method));
        return PaymentResult.SentBack;
    }

    /// <summary>Bank transfers can't be sent back by the payment company, so we need an account.</summary>
    public static RefundState FirstRefundState(PayMethod? method) =>
        method == PayMethod.VirtualAccount ? RefundState.NeedsAccount : RefundState.OnItsWay;

    // ------------------------------------------------------------------ days are Jakarta days

    private static readonly TimeSpan Jakarta = TimeSpan.FromHours(7);

    public static DateOnly Today(DateTime now) => DateOnly.FromDateTime(now.ToUniversalTime() + Jakarta);

    public static DateTime EndOf(DateOnly day) => DateTime.SpecifyKind(day.AddDays(1).ToDateTime(TimeOnly.MinValue) - Jakarta, DateTimeKind.Utc);

    private static DateTime? EndOf(DateOnly? day) => day is { } d ? EndOf(d) : null;

    private static int Compare(DateTime a, DateTime b) => a.ToUniversalTime().CompareTo(b.ToUniversalTime());

    private static DateTime? Later(DateTime? a, DateTime? b) => a is null || b is null ? a : Compare(a.Value, b.Value) >= 0 ? a : b;
}
