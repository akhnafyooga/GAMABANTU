using GAMABANTU.Shared;

namespace GAMABANTU.Api.Tests;

/// <summary>docs/09-flow.md: one test per row of section 3, and the proofs from section 7.</summary>
public sealed class TaskFlowTests
{
    private const string Putri = "putri", Raka = "raka", Salsa = "salsa", Clock = TaskFlow.Clock, Support = TaskFlow.Support;
    private static readonly string[] Photo = ["photo"];

    /// <summary>10.00 in Jakarta. The task is needed by the end of the 15th.</summary>
    private DateTime now = new(2026, 12, 12, 3, 0, 0, DateTimeKind.Utc);
    private readonly TaskItem t = new() { Title = "Clean my room", Price = 75_000, RequesterId = Putri, NeededBy = new(2026, 12, 15) };

    private void Do(FlowAction a, string by, FlowInput? input = null) => Assert.Null(TaskFlow.Do(t, a, by, now, input));

    private void Refused(FlowAction a, string by, FlowInput? input = null)
    {
        var before = System.Text.Json.JsonSerializer.Serialize(t);
        Assert.NotNull(TaskFlow.Do(t, a, by, now, input));
        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(t));
    }

    private void Wait(TimeSpan time) => now += time;

    /// <summary>Nothing happens a minute before the clock, and the expected thing happens right on time.</summary>
    private void ClockDoes(TimeSpan after, FlowAction expected)
    {
        Wait(after - TimeSpan.FromMinutes(1));
        Assert.Null(TaskFlow.RunClock(t, now));
        Wait(TimeSpan.FromMinutes(1));
        Assert.Equal(expected, TaskFlow.RunClock(t, now));
    }

    private void Ends(JobStatus status, Money money) => Assert.Equal((status, money), (t.Status, t.Money));

    private TaskFlowTests Claimed() { Do(FlowAction.Claim, Raka); return this; }
    private TaskFlowTests Working(PayMethod method = PayMethod.Qris) { Claimed(); Do(FlowAction.Pay, Putri, new(Method: method)); return this; }
    private TaskFlowTests Checking() { Working(); Do(FlowAction.Done, Raka, new(Photos: Photo)); return this; }
    private TaskFlowTests Fixing() { Checking(); Do(FlowAction.AskFix, Putri, new(Text: "The window is dirty")); return this; }
    private TaskFlowTests Late() { Working(); now = TaskFlow.EndOf(t.NeededBy!.Value); return this; }

    // ------------------------------------------------------------------ before payment

    [Fact]
    public void Nobody_claims_it()
    {
        ClockDoes(TaskFlow.EndOf(t.NeededBy!.Value) - now, FlowAction.NobodyClaimed);
        Ends(JobStatus.Cancelled, Money.None);
    }

    [Fact]
    public void Two_Taskers_claim_together_and_the_first_gets_it()
    {
        Do(FlowAction.Claim, Raka);
        Refused(FlowAction.Claim, Salsa);
        Assert.Equal(Raka, t.TaskerId);
    }

    [Fact]
    public void The_Tasker_gives_it_back_and_cannot_take_it_again()
    {
        Claimed().Do(FlowAction.GiveBack, Raka);
        Ends(JobStatus.Open, Money.None);
        Refused(FlowAction.Claim, Raka);
        Do(FlowAction.Claim, Salsa);
    }

    [Fact]
    public void The_requester_asks_for_another_Tasker()
    {
        Claimed().Do(FlowAction.AskOther, Putri);
        Assert.Null(t.TaskerId);
        Refused(FlowAction.Claim, Raka);
        Do(FlowAction.Claim, Salsa);
    }

    [Fact]
    public void The_requester_never_pays()
    {
        Claimed();
        Assert.False(TaskFlow.ReminderDue(t, now + TimeSpan.FromHours(11.9)));
        Assert.True(TaskFlow.ReminderDue(t, now + TimeSpan.FromHours(12)));
        ClockDoes(TimeSpan.FromHours(24), FlowAction.NotPaid);
        Ends(JobStatus.Cancelled, Money.None);
    }

    [Fact]
    public void The_needed_by_day_ends_before_payment()
    {
        now = TaskFlow.EndOf(t.NeededBy!.Value) - TimeSpan.FromHours(2);
        Claimed().ClockDoes(TimeSpan.FromHours(2), FlowAction.NotPaid);
    }

    // ------------------------------------------------------------------ payment

    private CheckoutSession Code() => new() { TaskId = t.Id, TaskerId = t.TaskerId, Amount = t.Price, Method = PayMethod.VirtualAccount };

    [Fact]
    public void A_running_payment_may_finish_before_the_task_closes()
    {
        Claimed().Wait(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(5));
        Assert.True(TaskFlow.CanStartCheckout(t, Putri, now));
        t.CheckoutUntil = now + Catalog.CheckoutWindow;
        Wait(TimeSpan.FromMinutes(10));
        Assert.Null(TaskFlow.RunClock(t, now));
        Assert.False(TaskFlow.CanStartCheckout(t, Putri, now)); // A new code can't keep it open for ever.
        ClockDoes(TimeSpan.FromMinutes(5), FlowAction.NotPaid);
    }

    [Fact]
    public void Money_that_comes_in_after_a_cancel_goes_back()
    {
        Claimed();
        var code = Code();
        Do(FlowAction.Cancel, Putri);
        Assert.Equal(PaymentResult.SentBack, TaskFlow.PaymentArrived(t, code, now));
        Ends(JobStatus.Cancelled, Money.Refunded);
        Assert.Equal(RefundState.NeedsAccount, t.Refund);
    }

    [Fact]
    public void Money_for_an_earlier_Tasker_does_not_pay_the_next_one()
    {
        Claimed();
        var code = Code();
        Do(FlowAction.AskOther, Putri);
        Do(FlowAction.Claim, Salsa);
        Assert.Equal(PaymentResult.SentBack, TaskFlow.PaymentArrived(t, code, now));
        Ends(JobStatus.AwaitingPayment, Money.None);
    }

    [Fact]
    public void The_same_payment_reported_twice_counts_once()
    {
        Claimed();
        var code = Code();
        Assert.Equal(PaymentResult.Started, TaskFlow.PaymentArrived(t, code, now));
        Assert.Equal(PaymentResult.Ignored, TaskFlow.PaymentArrived(t, code, now));
        Ends(JobStatus.InProgress, Money.Held);
    }

    // ------------------------------------------------------------------ after payment

    [Fact]
    public void The_Tasker_cannot_do_it_any_more()
    {
        Working().Do(FlowAction.GiveUp, Raka);
        Ends(JobStatus.Cancelled, Money.Refunded);
    }

    [Fact]
    public void Asking_to_cancel_ends_with_yes_or_already_done_or_the_clock()
    {
        Working().Do(FlowAction.AskCancel, Putri);
        Do(FlowAction.KeepTask, Putri);
        Do(FlowAction.AskCancel, Putri);
        Do(FlowAction.Done, Raka, new(Photos: Photo));
        Ends(JobStatus.Checking, Money.Held);
    }

    [Fact]
    public void Agreeing_to_cancel_gives_the_money_back()
    {
        Working().Do(FlowAction.AskCancel, Putri);
        Do(FlowAction.AgreeCancel, Raka);
        Ends(JobStatus.Cancelled, Money.Refunded);
    }

    [Fact]
    public void No_answer_to_a_cancel_gives_the_money_back()
    {
        Working().Do(FlowAction.AskCancel, Putri);
        ClockDoes(TimeSpan.FromHours(24), FlowAction.CancelUnanswered);
        Ends(JobStatus.Cancelled, Money.Refunded);
    }

    [Fact]
    public void Nobody_is_at_the_door()
    {
        Working();
        Refused(FlowAction.NobodyHere, Raka); // Needs a photo.
        Do(FlowAction.NobodyHere, Raka, new(Photos: Photo));
        Do(FlowAction.ImHere, Putri);
        Do(FlowAction.NobodyHere, Raka, new(Photos: Photo));
        ClockDoes(TimeSpan.FromMinutes(30), FlowAction.NoAnswerAtDoor);
        Assert.Equal((JobStatus.OnHold, Raka), (t.Status, t.HeldBy));
    }

    [Fact]
    public void Only_the_right_person_has_the_arrival_code()
    {
        Working();
        Assert.Matches("^[1-9][0-9]{3}$", t.ArrivalCode);
        Refused(FlowAction.Arrive, Raka, new(Code: "0000"));
        Refused(FlowAction.Arrive, Salsa, new(Code: t.ArrivalCode));
        Do(FlowAction.Arrive, Raka, new(Code: t.ArrivalCode));
        Refused(FlowAction.NobodyHere, Raka, new(Photos: Photo));
    }

    [Fact]
    public void A_late_Tasker_can_be_refunded_from_the_next_day()
    {
        Working().Refused(FlowAction.RefundLate, Putri);
        now = TaskFlow.EndOf(t.NeededBy!.Value);
        Assert.True(TaskFlow.ReminderDue(t, now));
        Do(FlowAction.RefundLate, Putri);
        Ends(JobStatus.Cancelled, Money.Refunded);
    }

    [Fact]
    public void More_time_starts_the_clock_again()
    {
        Late();
        Refused(FlowAction.MoreTime, Putri);
        Refused(FlowAction.MoreTime, Putri, new(Day: new(2026, 12, 15)));
        Do(FlowAction.MoreTime, Putri, new(Day: new(2026, 12, 20)));
        Assert.False(TaskFlow.IsLate(t, now));
        ClockDoes(TaskFlow.EndOf(new DateOnly(2026, 12, 23)) - now, FlowAction.NeverDone);
    }

    [Fact]
    public void Both_go_quiet()
    {
        Late().ClockDoes(TimeSpan.FromDays(3), FlowAction.NeverDone);
        Ends(JobStatus.Cancelled, Money.Refunded);
    }

    [Fact]
    public void The_requester_can_confirm_early()
    {
        Working().Do(FlowAction.Confirm, Putri);
        Ends(JobStatus.Completed, Money.Paid);
    }

    [Fact]
    public void A_fix_can_be_asked_once_with_a_message()
    {
        Checking().Refused(FlowAction.AskFix, Putri);
        Do(FlowAction.AskFix, Putri, new(Text: "The window is dirty"));
        Do(FlowAction.Done, Raka, new(Text: "Cleaned it again"));
        Assert.Equal(("Cleaned it again", 1), (t.FixedNote, t.ProofPhotos.Count)); // The first work stays as evidence.
        Refused(FlowAction.AskFix, Putri, new(Text: "Still dirty, sorry"));
        Do(FlowAction.Report, Putri, new(Text: "Still dirty"));
    }

    [Fact]
    public void No_answer_to_a_fix_brings_support()
    {
        Fixing().ClockDoes(TimeSpan.FromDays(2), FlowAction.FixUnanswered);
        Ends(JobStatus.OnHold, Money.Held);
    }

    [Fact]
    public void Nobody_gets_free_work_after_the_Tasker_said_done()
    {
        Fixing().Refused(FlowAction.AskCancel, Putri);
        now = TaskFlow.EndOf(t.NeededBy!.Value) + TimeSpan.FromHours(1);
        Refused(FlowAction.RefundLate, Putri);
        Do(FlowAction.GiveUp, Raka);
        Ends(JobStatus.Cancelled, Money.Refunded);
    }

    [Fact]
    public void The_requester_does_not_answer()
    {
        Checking();
        Assert.False(TaskFlow.ReminderDue(t, now + TimeSpan.FromDays(1.9)));
        Assert.True(TaskFlow.ReminderDue(t, now + TimeSpan.FromDays(2)));
        ClockDoes(TimeSpan.FromDays(3), FlowAction.NotConfirmed);
        Ends(JobStatus.Completed, Money.Paid);
    }

    [Fact]
    public void Confirming_is_final_and_a_later_report_moves_no_money()
    {
        Checking().Do(FlowAction.Confirm, Putri);
        Refused(FlowAction.AskFix, Putri, new(Text: "I changed my mind"));
        Do(FlowAction.Report, Putri, new(Text: "Something is missing"));
        Ends(JobStatus.Completed, Money.Paid);
    }

    // ------------------------------------------------------------------ refunds and problems

    [Theory]
    [InlineData(PayMethod.Qris, RefundState.OnItsWay)]
    [InlineData(PayMethod.VirtualAccount, RefundState.NeedsAccount)]
    public void Only_bank_transfers_need_an_account(PayMethod method, RefundState state)
    {
        Working(method).Do(FlowAction.GiveUp, Raka);
        Assert.Equal(state, t.Refund);
    }

    [Theory]
    [InlineData(FlowAction.SupportRefund, JobStatus.Cancelled, Money.Refunded)]
    [InlineData(FlowAction.SupportPay, JobStatus.Completed, Money.Paid)]
    [InlineData(FlowAction.SupportContinue, JobStatus.Checking, Money.Held)]
    public void Support_decides(FlowAction decision, JobStatus status, Money money)
    {
        Checking().Do(FlowAction.Report, Raka, new(Text: "They don't answer"));
        Refused(decision, Putri);
        Do(decision, Support);
        Ends(status, money);
    }

    [Fact]
    public void Only_the_reporter_says_it_is_solved_and_the_clock_starts_again()
    {
        Checking().Wait(TimeSpan.FromDays(2));
        Do(FlowAction.Report, Putri, new(Text: "Something broke"));
        Do(FlowAction.Answer, Raka, new(Text: "It was broken before"));
        Refused(FlowAction.Solved, Raka);
        Do(FlowAction.Solved, Putri);
        ClockDoes(TimeSpan.FromDays(3), FlowAction.NotConfirmed);
    }

    [Fact]
    public void A_problem_before_done_is_refunded_after_7_days()
    {
        Working().Do(FlowAction.Report, Putri, new(Text: "Nobody came"));
        ClockDoes(TimeSpan.FromDays(7), FlowAction.SupportLate);
        Ends(JobStatus.Cancelled, Money.Refunded);
    }

    [Fact]
    public void A_problem_after_done_waits_for_a_person()
    {
        Fixing().Do(FlowAction.Report, Putri, new(Text: "Still not right"));
        Assert.Null(TaskFlow.NextClock(t));
        Assert.False(TaskFlow.NeedsSupport(t, now));
        Assert.True(TaskFlow.NeedsSupport(t, now + TimeSpan.FromDays(7)));
    }

    // ------------------------------------------------------------------ proofs

    private static readonly FlowInput Anything = new("Reason", "Some text here", Photo, new(2026, 12, 14));
    private static readonly string[] Everyone = [Putri, Raka, Salsa, Support, Clock];

    [Fact]
    public void Random_walks_never_get_stuck_and_the_money_ends_in_one_place()
    {
        var seen = new HashSet<JobStatus>();
        for (var seed = 0; seed < 3000; seed++)
        {
            var random = new Random(seed);
            var at = now;
            var task = new TaskItem { Title = "Walk", Price = 50_000, RequesterId = Putri, NeededBy = TaskFlow.Today(at).AddDays(random.Next(3)) };
            for (var step = 0; step < 25 && task.Status is not (JobStatus.Completed or JobStatus.Cancelled); step++)
            {
                seen.Add(task.Status);
                if (TaskFlow.RunClock(task, at) is null)
                {
                    var paidBefore = task.Money;
                    var moves = (from a in Enum.GetValues<FlowAction>() from person in Everyone.Where(p => p != Clock) where TaskFlow.Can(task, a, person, at) select (a, person)).ToList();
                    var (action, who) = moves[random.Next(moves.Count)];
                    Assert.Null(TaskFlow.Do(task, action, who, at, Anything with { Code = task.ArrivalCode, Day = TaskFlow.Today(at).AddDays(2) }));
                    if (paidBefore is Money.Paid or Money.Refunded) Assert.Equal(paidBefore, task.Money);
                }
                Assert.Equal(task.PaidAt is not null, task.Money != Money.None);

                // Someone always has a way on: a clock, or support in the one case a clock can't decide.
                if (task.Status is JobStatus.Completed or JobStatus.Cancelled) break;
                Assert.True(TaskFlow.NextClock(task) is not null || (task.Status == JobStatus.OnHold && task.DoneAt is not null));

                // Both people always have a way out.
                Assert.Contains(Enum.GetValues<FlowAction>(), a => a != FlowAction.Claim && TaskFlow.Can(task, a, Putri, at) || task.Status == JobStatus.OnHold);
                if (task.TaskerId is { } tasker) Assert.Contains(Enum.GetValues<FlowAction>(), a => TaskFlow.Can(task, a, tasker, at) || task.Status == JobStatus.OnHold);
                at += TimeSpan.FromHours(random.Next(30));
            }

            // From wherever it stopped, doing nothing also ends it.
            for (var i = 0; i < 5 && TaskFlow.NextClock(task) is { } clock; i++) TaskFlow.RunClock(task, clock.At);
            if (task.Status == JobStatus.OnHold) Assert.Null(TaskFlow.Do(task, FlowAction.SupportRefund, Support, at));
            Assert.True(task.Status is JobStatus.Completed or JobStatus.Cancelled);
            Assert.Equal(task.PaidAt is null ? Money.None : task.Status == JobStatus.Completed ? Money.Paid : Money.Refunded, task.Money);
        }
        Assert.Equal(5, seen.Count); // Every step that isn't an end was visited.
    }

    [Fact]
    public void Every_step_can_reach_an_end()
    {
        foreach (var start in Enum.GetValues<JobStatus>().Except([JobStatus.Completed, JobStatus.Cancelled]))
        {
            Assert.Contains(TaskFlow.Rules, r => r.From == start && r.Who == FlowWho.Clock);
            foreach (var who in new[] { FlowWho.Requester, FlowWho.Tasker }.Where(w => start != JobStatus.Open || w == FlowWho.Requester))
                Assert.Contains(TaskFlow.Rules, r => r.From == start && (r.Who == who || r.Who is FlowWho.Either or FlowWho.Reporter));
        }
    }

    [Fact]
    public void Every_move_by_someone_else_tells_the_other_person()
    {
        FlowAction[] silent = [FlowAction.Answer, FlowAction.Report]; // A report tells them only when it stops the task.
        t.TaskerId = Raka;
        foreach (var rule in TaskFlow.Rules.Where(r => !silent.Contains(r.Action)))
            Assert.NotNull(FlowNotices.For(rule.Action, t, rule.Who is FlowWho.Tasker or FlowWho.NewTasker, "Sam"));
    }
}
