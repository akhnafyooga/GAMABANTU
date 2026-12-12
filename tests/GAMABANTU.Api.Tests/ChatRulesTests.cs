using GAMABANTU.Shared;

namespace GAMABANTU.Api.Tests;

public sealed class ChatRulesTests
{
    private static TaskItem Task(JobStatus status, string? tasker = "raka") => new() { RequesterId = "dimas", TaskerId = tasker, Status = status };

    [Theory]
    [InlineData(JobStatus.Open, false)]
    [InlineData(JobStatus.AwaitingPayment, true)]
    [InlineData(JobStatus.InProgress, true)]
    [InlineData(JobStatus.Completed, false)]
    [InlineData(JobStatus.Checking, true)]
    [InlineData(JobStatus.OnHold, true)]
    [InlineData(JobStatus.Cancelled, false)]
    public void Writing_is_open_from_claim_to_done(JobStatus status, bool expected) =>
        Assert.Equal(expected, ChatRules.CanWrite(Task(status, status == JobStatus.Open ? null : "raka")));

    [Fact]
    public void Only_the_two_people_on_the_task_can_read()
    {
        var task = Task(JobStatus.InProgress);
        Assert.True(ChatRules.CanRead(task, "dimas"));
        Assert.True(ChatRules.CanRead(task, "raka"));
        Assert.False(ChatRules.CanRead(task, "salsa"));
        Assert.False(ChatRules.CanRead(Task(JobStatus.Open, null), "dimas"));
    }

    [Theory]
    [InlineData("call 0812 3456 7890 ok")]
    [InlineData("call +62 812-3456-7890 ok")]
    [InlineData("call 0812.3456.7890 ok")]
    public void Phone_numbers_are_hidden_before_payment_only(string text)
    {
        Assert.Equal($"call {ChatRules.HiddenNumber} ok", ChatRules.Clean(text, JobStatus.AwaitingPayment));
        Assert.Equal(text, ChatRules.Clean(text, JobStatus.InProgress));
    }

    [Theory]
    [InlineData("I can come at 08.30, room 812")]
    [InlineData("The price is Rp 1.800.000")]
    public void Times_and_prices_stay(string text) => Assert.Equal(text, ChatRules.Clean(text, JobStatus.AwaitingPayment));

    [Fact]
    public void Empty_and_too_long_messages_are_refused()
    {
        Assert.Null(ChatRules.Clean("   ", JobStatus.InProgress));
        Assert.Null(ChatRules.Clean(new string('a', ChatRules.MaxLength + 1), JobStatus.InProgress));
    }
}
