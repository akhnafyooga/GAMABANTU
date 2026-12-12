using GAMABANTU.Shared;

namespace GAMABANTU.Api.Tests;

/// <summary>One row per situation in docs/06-step-guide.md.</summary>
public sealed class TaskGuideTests
{
    private static TaskGuide For(JobStatus status, bool photos, bool requester) =>
        TaskGuide.For(new() { Status = status, ProofSubmitted = photos, Price = 75_000 }, requester, requester ? "Raka" : "Putri");

    [Theory]
    [InlineData(JobStatus.Open, false, "Step 2 of 5 · Waiting for a Tasker", "Looking for a Tasker", "Waiting for a Tasker")]
    [InlineData(JobStatus.AwaitingPayment, false, "Step 3 of 5 · Your turn", "Pay to start the job", "Your turn: pay Rp 75.000")]
    [InlineData(JobStatus.InProgress, false, "Step 4 of 5 · Waiting for Raka", "Raka is on it", "Waiting for Raka")]
    [InlineData(JobStatus.InProgress, true, "Step 5 of 5 · Your turn", "Check Raka’s work", "Your turn: check the photos")]
    [InlineData(JobStatus.Completed, true, "Done", "All finished", "Done")]
    [InlineData(JobStatus.Cancelled, false, "Cancelled", "Task cancelled", "Cancelled")]
    public void Requester_sees(JobStatus status, bool photos, string header, string title, string line) =>
        Check(For(status, photos, true), header, title, line);

    [Theory]
    [InlineData(JobStatus.Open, false, "Step 2 of 5 · Open to everyone", "Want this job?", "Open to everyone")]
    [InlineData(JobStatus.AwaitingPayment, false, "Step 3 of 5 · Waiting for Putri", "Don’t start yet", "Waiting for Putri")]
    [InlineData(JobStatus.InProgress, false, "Step 4 of 5 · Your turn", "Do the job", "Your turn: do the job")]
    [InlineData(JobStatus.InProgress, true, "Step 5 of 5 · Waiting for Putri", "Putri is checking your work", "Waiting for Putri")]
    [InlineData(JobStatus.Completed, true, "Done", "Rp 75.000 is yours", "Done")]
    [InlineData(JobStatus.Cancelled, false, "Cancelled", "Putri cancelled this job", "Cancelled")]
    public void Tasker_sees(JobStatus status, bool photos, string header, string title, string line) =>
        Check(For(status, photos, false), header, title, line);

    [Theory]
    [InlineData(JobStatus.AwaitingPayment, false)]
    [InlineData(JobStatus.InProgress, false)]
    [InlineData(JobStatus.InProgress, true)]
    public void After_a_claim_it_is_always_exactly_one_persons_turn(JobStatus status, bool photos) =>
        Assert.True(For(status, photos, true).YourTurn ^ For(status, photos, false).YourTurn);

    private static void Check(TaskGuide g, string header, string title, string line)
    {
        Assert.Equal((header, title, line), (g.Header, g.Title, g.Line));
        Assert.Equal(g.YourTurn, g.Action is not null);
        Assert.Equal(g.Running, g.Next is not null);
    }
}
