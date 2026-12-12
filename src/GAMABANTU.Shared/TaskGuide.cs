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

    /// <summary>"Your turn", "Waiting for Raka", "Done", "Cancelled" or "Refunded".</summary>
    public required string Turn { get; init; }
    public required string Title { get; init; }
    public required string Text { get; init; }

    /// <summary>What this person has to do, for lists and buttons. Set only when it is their turn.</summary>
    public string? Action { get; init; }
    public string? Next { get; init; }

    /// <summary>What happens by itself if nobody does anything.</summary>
    public string? Clock { get; init; }

    public bool OnHold { get; init; }
    public bool Running => Next is not null;
    public string Header => OnHold ? $"On hold · {Turn}" : Running ? $"Step {Step} of {Steps.Count} · {Turn}" : Turn;
    public string Line => YourTurn && Action is not null ? $"{Turn}: {char.ToLowerInvariant(Action[0])}{Action[1..]}" : OnHold ? "On hold" : Turn;

    private const string Yours = "Your turn";

    public static TaskGuide For(TaskItem t, bool isRequester, string otherName, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        var guide = t.Status switch
        {
            JobStatus.Cancelled => Cancelled(t, isRequester, otherName),
            JobStatus.OnHold => Held(t, isRequester, otherName),
            JobStatus.InProgress => isRequester ? WorkingForRequester(t, otherName, now) : WorkingForTasker(t, otherName, now),
            _ => Simple(t, isRequester, otherName),
        };
        return guide with { Clock = ClockText(t, isRequester, otherName, now) };
    }

    private static TaskGuide Simple(TaskItem t, bool isRequester, string other)
    {
        var price = Fmt.Rp(t.Price);
        var wait = $"Waiting for {other}";
        return (t.Status, isRequester) switch
        {
            (JobStatus.Open, true) => new()
            {
                Step = 2, Turn = "Waiting for a Tasker", Title = "Looking for a Tasker",
                Text = "You don’t pay anything yet. We’ll tell you when someone claims it.",
                Next = "you pay, then the Tasker starts",
            },
            (JobStatus.Open, false) => new()
            {
                Step = 2, Turn = "Open to everyone", Title = "Want this job?",
                // No name here: visitors who aren't logged in see this too.
                Text = "Claim it only if you can really do it. You can send messages after you claim.",
                Next = "the requester pays, then you start",
            },
            (JobStatus.AwaitingPayment, true) => new()
            {
                Step = 3, YourTurn = true, Turn = Yours, Title = "Pay to start the job", Action = $"Pay {price}",
                Text = $"{other} will do this. We keep the money until you confirm the job is done.",
                Next = $"{other} starts the job",
            },
            (JobStatus.AwaitingPayment, false) => new()
            {
                Step = 3, Turn = wait, Title = "Don’t start yet",
                Text = $"{other} hasn’t paid. We’ll tell you when you can start.",
                Next = "you do the job",
            },
            (JobStatus.Checking, true) => new()
            {
                Step = 5, YourTurn = true, Turn = Yours, Title = $"Check {other}’s work", Action = "Check the work",
                Text = t.FixUsed ? $"{other} sent the fix. Happy with it? Confirm the job is done." : "Happy with it? Confirm the job is done.",
                Next = $"{price} goes to {other}",
            },
            (JobStatus.Checking, false) => new()
            {
                Step = 5, Turn = wait, Title = $"{other} is checking your work",
                Text = t.FixUsed ? "Your fix is sent." : "Your work is sent.",
                Next = $"you get {price}",
            },
            (_, true) => new()
            {
                Step = 6, Turn = "Done", Title = "All finished",
                Text = t.EndedWith switch
                {
                    FlowAction.NotConfirmed => $"You didn’t answer for 3 days, so {price} went to {other}.",
                    FlowAction.SupportPay => $"Support decided that {price} goes to {other}.{SupportSays(t)}",
                    _ => $"{price} went to {other}.",
                },
            },
            _ => new()
            {
                Step = 6, Turn = "Done", Title = $"{price} is yours",
                Text = t.EndedWith == FlowAction.SupportPay ? $"Support decided that it goes to you. It’s in your earnings.{SupportSays(t)}" : "It’s in your earnings.",
            },
        };
    }

    private static TaskGuide WorkingForRequester(TaskItem t, string other, DateTime now)
    {
        var price = Fmt.Rp(t.Price);
        var wait = $"Waiting for {other}";
        var check = $"you check {other}’s work";
        if (t.NobodyHereAt is not null)
        {
            return new()
            {
                Step = 4, YourTurn = true, Turn = Yours, Title = $"{other} can’t find you", Action = $"Answer {other}",
                Text = $"{other} is at the place, but nobody is there. Tell {other} you’re coming.", Next = check,
            };
        }
        if (t.FixAskedAt is not null)
        {
            return new() { Step = 4, Turn = wait, Title = $"{other} is fixing it", Text = $"You asked for a fix. We still keep your {price}.", Next = check };
        }
        if (TaskFlow.IsLate(t, now))
        {
            return new()
            {
                Step = 4, YourTurn = true, Turn = Yours, Title = $"{other} is late", Action = "Refund or more time",
                Text = $"The job was needed by {Fmt.Date(t.NeededBy!.Value)}. You can take your money back or give {other} more time.", Next = check,
            };
        }
        if (t.CancelAskedAt is not null)
        {
            return new()
            {
                Step = 4, Turn = wait, Title = "You asked to cancel",
                Text = $"If {other} agrees, you get {price} back. If the job is already done, {other} can send the work to you.",
                Next = $"{other} answers",
            };
        }
        return new()
        {
            Step = 4, Turn = wait, Title = $"{other} is on it",
            Text = $"You paid {price}. We keep it until you confirm the job is done.", Next = check,
        };
    }

    private static TaskGuide WorkingForTasker(TaskItem t, string other, DateTime now)
    {
        var price = Fmt.Rp(t.Price);
        var wait = $"Waiting for {other}";
        var check = $"{other} checks your work";
        if (t.NobodyHereAt is not null)
        {
            return new() { Step = 4, Turn = wait, Title = $"We told {other} you’re there", Text = $"Please wait a moment. You can also message {other}.", Next = "you do the job" };
        }
        if (t.FixAskedAt is not null)
        {
            return new()
            {
                Step = 4, YourTurn = true, Turn = Yours, Title = $"{other} asked for a fix", Action = "Send the fix",
                Text = $"Read what isn’t right. When it’s fixed, press “It’s fixed”. {other} can ask for a fix only once.", Next = check,
            };
        }
        if (TaskFlow.IsLate(t, now))
        {
            return new()
            {
                Step = 4, Turn = wait, Title = "You’re late",
                Text = $"{other} can take the money back or give you more time. Already finished? Press “I’m done” now.", Next = check,
            };
        }
        if (t.CancelAskedAt is not null)
        {
            return new()
            {
                Step = 4, YourTurn = true, Turn = Yours, Title = $"{other} wants to cancel", Action = $"Answer {other}",
                Text = $"If you agree, {other} gets the money back. If you already finished the job, send your work.", Next = "the job is cancelled, or you send your work",
            };
        }
        return new()
        {
            Step = 4, YourTurn = true, Turn = Yours, Title = "Do the job", Action = "Do the job",
            Text = $"{other} has paid. When you finish, press “I’m done”.", Next = check,
        };
    }

    private static TaskGuide Held(TaskItem t, bool isRequester, string other)
    {
        var mine = t.HeldBy == (isRequester ? t.RequesterId : t.TaskerId);
        return new()
        {
            Step = t.HeldFrom == JobStatus.Checking ? 5 : 4, OnHold = true, Turn = "Waiting for support", Title = "Support is checking this",
            Text = $"The money is safe. {(mine ? $"If you and {other} solve it yourselves, press “It’s solved”." : t.HeldAnswered ? "Support has your side too. We’ll tell you what they decide." : $"There’s a problem with this task. Tell support what happened from your side.")}",
            Next = "support gives the money back, pays the Tasker, or lets the job continue",
        };
    }

    private static string SupportSays(TaskItem t) => t.SupportNote.Length > 0 ? $" Their reason: “{t.SupportNote}”" : "";

    private static TaskGuide Cancelled(TaskItem t, bool isRequester, string other)
    {
        var price = Fmt.Rp(t.Price);
        var reason = string.IsNullOrEmpty(t.CancelReason) ? "" : $"Reason: {t.CancelReason}. ";
        if (!isRequester)
        {
            var (title, text) = t.EndedWith switch
            {
                FlowAction.GiveUp => ("You gave up this job", $"{other} gets the money back."),
                FlowAction.AgreeCancel => ("This job is cancelled", $"You agreed to cancel it. {other} gets the money back."),
                FlowAction.NotPaid => ("This job is cancelled", $"{other} didn’t pay in time."),
                FlowAction.RefundLate or FlowAction.NeverDone => ("This job is cancelled", $"It wasn’t finished in time, so {other} gets the money back."),
                FlowAction.CancelUnanswered => ("This job is cancelled", $"You didn’t answer within 24 hours, so {other} gets the money back."),
                FlowAction.SupportRefund => ("This job is cancelled", $"Support decided that {other} gets the money back.{SupportSays(t)}"),
                FlowAction.SupportLate => ("This job is cancelled", $"The problem wasn’t solved in 7 days, so {other} gets the money back."),
                _ => ($"{other} cancelled this job", reason + "You can look for another one."),
            };
            return new() { Step = 1, Turn = "Cancelled", Title = title, Text = text };
        }

        var why = t.EndedWith switch
        {
            FlowAction.NobodyClaimed => "Nobody claimed it in time. ",
            FlowAction.NotPaid => "It wasn’t paid in time. ",
            FlowAction.GiveUp => $"{other} can’t do it any more. ",
            FlowAction.AgreeCancel => $"{other} agreed to cancel. ",
            FlowAction.CancelUnanswered => $"{other} didn’t answer within 24 hours. ",
            FlowAction.RefundLate or FlowAction.NeverDone => $"{other} didn’t finish it in time. ",
            FlowAction.SupportRefund => $"Support decided to give your money back.{SupportSays(t)} ",
            FlowAction.SupportLate => "The problem wasn’t solved in 7 days. ",
            _ => reason,
        };
        return t.Refund switch
        {
            RefundState.NeedsAccount => new()
            {
                Step = 1, YourTurn = true, Turn = Yours, Title = $"Where should we send your {price}?", Action = "Add your bank account",
                Text = why + (t.PaidWith == PayMethod.Qris ? "We couldn’t send it back the way you paid, so we need a bank account." : "You paid by bank transfer, so we need an account to send it back to."),
            },
            RefundState.OnItsWay => new() { Step = 1, Turn = "Refund on its way", Title = $"{price} is on its way back to you", Text = $"{why}You don’t have to do anything." },
            RefundState.Sent => new() { Step = 1, Turn = "Refunded", Title = $"You got {price} back", Text = why.TrimEnd() },
            _ => new() { Step = 1, Turn = "Cancelled", Title = "Task cancelled", Text = $"{why}You didn’t pay anything." },
        };
    }

    private static string? ClockText(TaskItem t, bool isRequester, string other, DateTime now)
    {
        if (TaskFlow.NextClock(t) is not { } clock) return null;
        var by = Fmt.By(clock.At, now);
        return (clock.Action, isRequester) switch
        {
            (FlowAction.NobodyClaimed, _) => $"Open until {by}.",
            (FlowAction.NotPaid, true) => $"Pay by {by}, or the task is cancelled.",
            (FlowAction.NotPaid, false) => $"If {other} doesn’t pay by {by}, the job is cancelled.",
            (FlowAction.NoAnswerAtDoor, true) => $"Answer by {by}, or support steps in.",
            (FlowAction.NoAnswerAtDoor, false) => $"If {other} doesn’t answer by {by}, support steps in.",
            (FlowAction.CancelUnanswered, true) => $"If {other} doesn’t answer by {by}, you get your money back.",
            (FlowAction.CancelUnanswered, false) => $"Answer by {by}, or {other} gets the money back.",
            (FlowAction.FixUnanswered, true) => $"If {other} doesn’t send the fix by {by}, support steps in.",
            (FlowAction.FixUnanswered, false) => $"Send the fix by {by}, or support steps in.",
            (FlowAction.NotConfirmed, true) => $"If you don’t answer by {by}, {other} gets the money.",
            (FlowAction.NotConfirmed, false) => $"If {other} doesn’t answer by {by}, you get the money.",
            (FlowAction.SupportLate, true) => $"If support hasn’t answered by {by}, you get your money back.",
            (FlowAction.SupportLate, false) => $"If support hasn’t answered by {by}, {other} gets the money back.",
            (FlowAction.NeverDone, _) when !TaskFlow.IsLate(t, now) => $"Needed by {Fmt.By(TaskFlow.EndOf(t.NeededBy!.Value), now)}.",
            (FlowAction.NeverDone, true) => $"If nothing happens by {by}, you get your money back.",
            (FlowAction.NeverDone, false) => $"If nothing happens by {by}, {other} gets the money back.",
            _ => null,
        };
    }
}
