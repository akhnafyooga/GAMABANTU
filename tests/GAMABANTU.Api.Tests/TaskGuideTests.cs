using GAMABANTU.Shared;

namespace GAMABANTU.Api.Tests;

/// <summary>One row per situation in docs/06-step-guide.md.</summary>
public sealed class TaskGuideTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Local);

    private static TaskItem Task(JobStatus status) => new()
    {
        Status = status, Price = 75_000, RequesterId = "putri", TaskerId = "raka", NeededBy = new(2026, 12, 15),
        ClaimedAt = Now, DoneAt = status == JobStatus.Checking ? Now : null, HeldAt = Now, HeldBy = "putri", HeldFrom = JobStatus.InProgress,
    };

    private static TaskItem Situation(string name) => name switch
    {
        "late" => With(Task(JobStatus.InProgress), t => t.NeededBy = new(2026, 12, 11)),
        "fix" => With(Task(JobStatus.InProgress), t => (t.DoneAt, t.FixUsed, t.FixAskedAt) = (Now, true, Now)),
        "cancel" => With(Task(JobStatus.InProgress), t => t.CancelAskedAt = Now),
        "door" => With(Task(JobStatus.InProgress), t => t.NobodyHereAt = Now),
        "account" => With(Task(JobStatus.Cancelled), t => (t.EndedWith, t.Refund) = (FlowAction.GiveUp, RefundState.NeedsAccount)),
        "refund" => With(Task(JobStatus.Cancelled), t => (t.EndedWith, t.Refund) = (FlowAction.GiveUp, RefundState.OnItsWay)),
        "refunded" => With(Task(JobStatus.Cancelled), t => (t.EndedWith, t.Refund) = (FlowAction.GiveUp, RefundState.Sent)),
        _ => Task(Enum.Parse<JobStatus>(name)),
    };

    private static TaskItem With(TaskItem t, Action<TaskItem> change) { change(t); return t; }

    private static TaskGuide For(string situation, bool requester) => TaskGuide.For(Situation(situation), requester, requester ? "Raka" : "Putri", Now);

    [Theory]
    [InlineData("Open", "Step 2 of 5 · Waiting for a Tasker", "Looking for a Tasker", "Waiting for a Tasker")]
    [InlineData("AwaitingPayment", "Step 3 of 5 · Your turn", "Pay to start the job", "Your turn: pay Rp 75.000")]
    [InlineData("InProgress", "Step 4 of 5 · Waiting for Raka", "Raka is on it", "Waiting for Raka")]
    [InlineData("cancel", "Step 4 of 5 · Waiting for Raka", "You asked to cancel", "Waiting for Raka")]
    [InlineData("late", "Step 4 of 5 · Your turn", "Raka is late", "Your turn: refund or more time")]
    [InlineData("door", "Step 4 of 5 · Your turn", "Raka can’t find you", "Your turn: answer Raka")]
    [InlineData("fix", "Step 4 of 5 · Waiting for Raka", "Raka is fixing it", "Waiting for Raka")]
    [InlineData("Checking", "Step 5 of 5 · Your turn", "Check Raka’s work", "Your turn: check the work")]
    [InlineData("OnHold", "On hold · Waiting for support", "Support is checking this", "On hold")]
    [InlineData("Completed", "Done", "All finished", "Done")]
    [InlineData("Cancelled", "Cancelled", "Task cancelled", "Cancelled")]
    [InlineData("account", "Your turn", "Where should we send your Rp 75.000?", "Your turn: add your bank account")]
    [InlineData("refund", "Refund on its way", "Rp 75.000 is on its way back to you", "Refund on its way")]
    [InlineData("refunded", "Refunded", "You got Rp 75.000 back", "Refunded")]
    public void Requester_sees(string situation, string header, string title, string line) => Check(For(situation, true), header, title, line);

    [Theory]
    [InlineData("Open", "Step 2 of 5 · Open to everyone", "Want this job?", "Open to everyone")]
    [InlineData("AwaitingPayment", "Step 3 of 5 · Waiting for Putri", "Don’t start yet", "Waiting for Putri")]
    [InlineData("InProgress", "Step 4 of 5 · Your turn", "Do the job", "Your turn: do the job")]
    [InlineData("cancel", "Step 4 of 5 · Your turn", "Putri wants to cancel", "Your turn: answer Putri")]
    [InlineData("late", "Step 4 of 5 · Waiting for Putri", "You’re late", "Waiting for Putri")]
    [InlineData("door", "Step 4 of 5 · Waiting for Putri", "We told Putri you’re there", "Waiting for Putri")]
    [InlineData("fix", "Step 4 of 5 · Your turn", "Putri asked for a fix", "Your turn: send the fix")]
    [InlineData("Checking", "Step 5 of 5 · Waiting for Putri", "Putri is checking your work", "Waiting for Putri")]
    [InlineData("OnHold", "On hold · Waiting for support", "Support is checking this", "On hold")]
    [InlineData("Completed", "Done", "Rp 75.000 is yours", "Done")]
    [InlineData("Cancelled", "Cancelled", "Putri cancelled this job", "Cancelled")]
    [InlineData("refund", "Cancelled", "You gave up this job", "Cancelled")]
    public void Tasker_sees(string situation, string header, string title, string line) => Check(For(situation, false), header, title, line);

    [Theory]
    [InlineData("AwaitingPayment")]
    [InlineData("InProgress")]
    [InlineData("cancel")]
    [InlineData("late")]
    [InlineData("door")]
    [InlineData("fix")]
    [InlineData("Checking")]
    public void After_a_claim_it_is_always_exactly_one_persons_turn(string situation) =>
        Assert.True(For(situation, true).YourTurn ^ For(situation, false).YourTurn);

    [Theory]
    [InlineData("Open", "Open until the end of Tuesday.")]
    [InlineData("AwaitingPayment", "Pay by 10.00 tomorrow, or the task is cancelled.")]
    [InlineData("cancel", "If Raka doesn’t answer by 10.00 tomorrow, you get your money back.")]
    [InlineData("door", "Answer by 10.30 today, or support steps in.")]
    [InlineData("Checking", "If you don’t answer by 10.00 on Tuesday, Raka gets the money.")]
    public void The_box_says_what_happens_by_itself(string situation, string clock)
    {
        // "End of Tuesday" is written for Jakarta; on a computer in another time zone it is a time of day.
        if (situation == "Open" && TimeZoneInfo.Local.BaseUtcOffset != TimeSpan.FromHours(7)) return;
        Assert.Equal(clock, For(situation, true).Clock);
    }

    private static void Check(TaskGuide g, string header, string title, string line)
    {
        Assert.Equal((header, title, line), (g.Header, g.Title, g.Line));
        Assert.Equal(g.YourTurn, g.Action is not null);
    }
}
