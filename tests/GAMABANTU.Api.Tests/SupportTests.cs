using System.Net;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Tests;

public sealed class SupportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Photo = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private const string Why = "The photos show the room is clean.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<HttpClient> SupportAsync() => factory.SignInAsync("support@ugm.ac.id", "Sari Support");
    private static Task<SupportInbox> InboxAsync(HttpClient support) => support.GetJsonAsync<SupportInbox>("/api/support");
    private static Task<AppState> StateAsync(HttpClient client) => client.GetJsonAsync<AppState>("/api/updates");
    private static async Task OkAsync(Task<HttpResponseMessage> call) => Assert.True((await call) is { IsSuccessStatusCode: true }, "The call was refused.");
    private static async Task IsAsync(HttpStatusCode status, Task<HttpResponseMessage> call) => Assert.Equal(status, (await call).StatusCode);
    private static Task<HttpResponseMessage> ActAsync(HttpClient client, int id, FlowAction action, FlowInput? input = null) => client.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(action, input));
    private static Task<HttpResponseMessage> DecideAsync(HttpClient client, int id, FlowAction action, string note = Why) => client.PostJsonAsync($"/api/support/tasks/{id}/decide", new SupportDecision(action, note));

    private static async Task<int> PostAsync(HttpClient requester)
    {
        var draft = new TaskDraft("Clean my kos room", "One room, about 3 by 4 metres, near Sekip.", Category.Cleaning, "", 60_000, new Place(-7.76812, 110.37345, "Sekip", "Jl. Sekip 12", ""));
        return (await (await requester.PostJsonAsync("/api/tasks", draft)).ReadAsync<TaskItem>()).Id;
    }

    private static async Task PayAsync(HttpClient requester, int id, PayMethod method)
    {
        var session = await (await requester.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(method, method == PayMethod.Qris ? null : "BCA"))).ReadAsync<CheckoutSession>();
        await OkAsync(requester.PostAsync($"/api/dev/checkouts/{session.Id}/paid", null, Ct));
    }

    /// <summary>Paid, the Tasker says it's done, and the requester reports a problem with a photo.</summary>
    private async Task<(HttpClient Requester, HttpClient Tasker, int Id)> OnHoldAsync(PayMethod method = PayMethod.Qris)
    {
        var (requester, tasker) = (await factory.StudentAsync(), await factory.StudentAsync());
        var id = await PostAsync(requester);
        await OkAsync(tasker.PostAsync($"/api/tasks/{id}/claim", null, Ct));
        await PayAsync(requester, id, method);
        await OkAsync(requester.PostJsonAsync($"/api/tasks/{id}/messages", new MessageRequest("The window is still dirty")));
        await OkAsync(ActAsync(tasker, id, FlowAction.Done, new FlowInput(Photos: [Photo])));
        await OkAsync(ActAsync(requester, id, FlowAction.Report, new FlowInput("The work isn’t right", "The floor is still wet", [Photo])));
        return (requester, tasker, id);
    }

    [Fact]
    public async Task Only_people_on_the_support_list_get_in()
    {
        var (requester, _, id) = await OnHoldAsync();
        foreach (var url in new[] { "/api/support", $"/api/support/tasks/{id}" }) await IsAsync(HttpStatusCode.NotFound, requester.GetAsync(url, Ct));
        await IsAsync(HttpStatusCode.NotFound, DecideAsync(requester, id, FlowAction.SupportRefund));
        await IsAsync(HttpStatusCode.Unauthorized, factory.CreateClient().GetAsync("/api/support", Ct));
        Assert.Null((await StateAsync(requester)).SupportWaiting);
        Assert.Equal(JobStatus.OnHold, (await StateAsync(requester)).Tasks.Single(t => t.Id == id).Status);
    }

    [Fact]
    public async Task Support_sees_both_sides_and_the_money_goes_where_they_say()
    {
        var support = await SupportAsync();
        var (requester, tasker, id) = await OnHoldAsync();
        await OkAsync(ActAsync(tasker, id, FlowAction.Answer, new FlowInput(Text: "I mopped it just now", Photos: [Photo])));

        var news = await StateAsync(support);
        Assert.True(news.SupportWaiting > 0);
        Assert.Single(news.Notices, n => n.Href == "support" && !n.Read);
        Assert.Contains((await InboxAsync(support)).Cases, c => c.Task.Id == id && c.NeedsDecision);

        var view = await support.GetJsonAsync<SupportCase>($"/api/support/tasks/{id}");
        Assert.Equal(["The floor is still wet", "I mopped it just now"], view.Reports.Select(r => r.Details));
        Assert.Equal("The window is still dirty", Assert.Single(view.Messages).Text);
        Assert.Equal("", view.Task.ArrivalCode);
        foreach (var photo in view.Reports.SelectMany(r => r.Photos).Concat(view.Task.ProofPhotos))
        {
            await OkAsync(support.GetAsync(photo, Ct));
            await IsAsync(HttpStatusCode.NotFound, requester.GetAsync(photo, Ct));
        }

        await IsAsync(HttpStatusCode.BadRequest, DecideAsync(support, id, FlowAction.SupportPay, "ok"));
        await IsAsync(HttpStatusCode.BadRequest, DecideAsync(support, id, FlowAction.Confirm));
        await OkAsync(DecideAsync(support, id, FlowAction.SupportPay));
        await IsAsync(HttpStatusCode.NotFound, DecideAsync(support, id, FlowAction.SupportRefund)); // Too late: it was decided.

        var after = await StateAsync(tasker);
        Assert.Equal((JobStatus.Completed, Why), (after.Tasks.Single(t => t.Id == id).Status, after.Tasks.Single(t => t.Id == id).SupportNote));
        Assert.Equal(60_000, Assert.Single(after.Payouts).Amount);
        Assert.Contains(after.Notices, n => n.Text.Contains(Why));
        Assert.DoesNotContain((await InboxAsync(support)).Cases, c => c.Task.Id == id);
        await IsAsync(HttpStatusCode.NotFound, support.GetAsync(view.Task.ProofPhotos[0], Ct)); // The case is closed, so are its photos.
    }

    [Fact]
    public async Task Continue_gives_the_job_back_and_a_solved_problem_leaves_the_list()
    {
        var support = await SupportAsync();
        var (requester, _, id) = await OnHoldAsync();
        await OkAsync(DecideAsync(support, id, FlowAction.SupportContinue));
        Assert.Equal(JobStatus.Checking, (await StateAsync(requester)).Tasks.Single(t => t.Id == id).Status);

        (requester, _, id) = await OnHoldAsync();
        await OkAsync(ActAsync(requester, id, FlowAction.Solved));
        Assert.DoesNotContain((await InboxAsync(support)).Cases, c => c.Task.Id == id);
    }

    [Fact]
    public async Task A_report_before_payment_only_has_to_be_read()
    {
        var support = await SupportAsync();
        var (requester, tasker) = (await factory.StudentAsync(), await factory.StudentAsync());
        var id = await PostAsync(requester);
        await OkAsync(tasker.PostAsync($"/api/tasks/{id}/claim", null, Ct));
        await OkAsync(ActAsync(tasker, id, FlowAction.Report, new FlowInput("Something else", "They asked me to pay first")));
        await OkAsync(ActAsync(tasker, id, FlowAction.GiveBack)); // The report must not disappear with the Tasker.

        var found = Assert.Single((await InboxAsync(support)).Cases, c => c.Task.Id == id);
        Assert.False(found.NeedsDecision);
        Assert.Contains(found.People, p => p.Id == found.Reports[0].FromId);
        await IsAsync(HttpStatusCode.Conflict, DecideAsync(support, id, FlowAction.SupportRefund));
        await OkAsync(support.PostAsync($"/api/support/tasks/{id}/read", null, Ct));
        Assert.DoesNotContain((await InboxAsync(support)).Cases, c => c.Task.Id == id);
    }

    [Fact]
    public async Task Nobody_decides_about_their_own_task()
    {
        var (requester, _, id) = await OnHoldAsync();
        var (support, other) = (await SupportAsync(), await factory.SignInAsync("support2@ugm.ac.id", "Budi Support"));
        var me = (await support.GetJsonAsync<UserAccount>("/api/me")).Id;
        await factory.WithDbAsync(db => db.Tasks.Where(t => t.Id == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.TaskerId, me), Ct));

        var inbox = await InboxAsync(support);
        Assert.DoesNotContain(inbox.Cases, c => c.Task.Id == id);
        Assert.Equal(1, inbox.Own);
        await IsAsync(HttpStatusCode.NotFound, support.GetAsync($"/api/support/tasks/{id}", Ct));
        await IsAsync(HttpStatusCode.NotFound, DecideAsync(support, id, FlowAction.SupportPay));
        await OkAsync(DecideAsync(other, id, FlowAction.SupportRefund));
        Assert.Equal(Money.Refunded, (await StateAsync(requester)).Tasks.Single(t => t.Id == id).Money);
    }

    [Fact]
    public async Task A_bank_transfer_refund_is_sent_once_with_a_receipt()
    {
        var support = await SupportAsync();
        var (requester, tasker, id) = await OnHoldAsync(PayMethod.VirtualAccount);
        await OkAsync(DecideAsync(support, id, FlowAction.SupportRefund));
        Assert.DoesNotContain((await InboxAsync(support)).Refunds, r => r.TaskId == id); // No account to send it to yet.

        await OkAsync(requester.PutJsonAsync("/api/me/payout-account", new PayoutAccount { Bank = "BNI", AccountNumber = "0123456789", AccountName = "Test Student" }));
        var refund = Assert.Single((await InboxAsync(support)).Refunds, r => r.TaskId == id);
        Assert.Equal((60_000, "BNI", "0123456789"), (refund.Amount, refund.Bank, refund.AccountNumber));

        var url = $"/api/support/refunds/{refund.Id}/sent";
        await IsAsync(HttpStatusCode.BadRequest, support.PostJsonAsync(url, new RefundSentRequest("")));
        await OkAsync(support.PostJsonAsync(url, new RefundSentRequest(Photo)));
        await IsAsync(HttpStatusCode.NotFound, support.PostJsonAsync(url, new RefundSentRequest(Photo)));

        var mine = Assert.Single((await StateAsync(requester)).Refunds);
        Assert.Equal(RefundState.Sent, mine.State);
        await OkAsync(requester.GetAsync(mine.Receipt, Ct));
        await IsAsync(HttpStatusCode.NotFound, tasker.GetAsync(mine.Receipt, Ct));
        Assert.Equal(RefundState.Sent, (await StateAsync(requester)).Tasks.Single(t => t.Id == id).Refund);
    }

    [Fact]
    public async Task A_QRIS_refund_is_not_on_the_list()
    {
        var support = await SupportAsync();
        var (_, _, id) = await OnHoldAsync();
        await OkAsync(DecideAsync(support, id, FlowAction.SupportRefund));
        Assert.DoesNotContain((await InboxAsync(support)).Refunds, r => r.TaskId == id);
    }

    [Fact]
    public async Task Opening_a_card_is_written_down_and_a_yes_uses_the_name_on_the_card()
    {
        var support = await SupportAsync();
        var student = await factory.SignInAsync("rizky.p@mail.ugm.ac.id", "Kiki");
        await OkAsync(student.PostJsonAsync("/api/me/student-card", ApiFactory.Card("24/812345/TK/81234", "Muhammad Rizky")));

        var card = Assert.Single((await InboxAsync(support)).Cards, c => c.Email == "rizky.p@mail.ugm.ac.id");
        await IsAsync(HttpStatusCode.NotFound, student.GetAsync($"/api/support/cards/{card.UserId}/photo", Ct));
        await OkAsync(support.GetAsync($"/api/support/cards/{card.UserId}/photo", Ct));
        await factory.WithDbAsync(async db => Assert.Equal(1, await db.CardViews.CountAsync(v => v.UserId == card.UserId, Ct)));

        var url = $"/api/support/cards/{card.UserId}/decide";
        await IsAsync(HttpStatusCode.BadRequest, support.PostJsonAsync(url, new SupportCardDecision(false, "I don't like it")));
        await OkAsync(support.PostJsonAsync(url, new SupportCardDecision(true)));
        var me = await student.GetJsonAsync<UserAccount>("/api/me");
        Assert.Equal((CardState.Checked, "Muhammad Rizky"), (me.Card.State, me.Name));
        await IsAsync(HttpStatusCode.NotFound, support.GetAsync($"/api/support/cards/{card.UserId}/photo", Ct));
    }

    [Fact]
    public async Task A_refused_card_says_why_and_a_used_NIM_can_not_be_approved()
    {
        var support = await SupportAsync();
        var first = await factory.SignInAsync("first.owner@mail.ugm.ac.id", "First Owner");
        await OkAsync(first.PostJsonAsync("/api/me/student-card", ApiFactory.Card("24/823456/TK/82345", "First Owner")));
        var second = await factory.SignInAsync("second.owner@mail.ugm.ac.id", "Second Owner");
        await OkAsync(second.PostJsonAsync("/api/me/student-card", ApiFactory.Card("24/823456/TK/82345", "Second Owner")));

        var card = Assert.Single((await InboxAsync(support)).Cards, c => c.Email == "second.owner@mail.ugm.ac.id");
        Assert.Equal("first.owner@mail.ugm.ac.id", card.UsedBy);
        var url = $"/api/support/cards/{card.UserId}/decide";
        await IsAsync(HttpStatusCode.Conflict, support.PostJsonAsync(url, new SupportCardDecision(true)));
        await OkAsync(support.PostJsonAsync(url, new SupportCardDecision(false, SupportRules.CardReasons[3])));
        var me = await second.GetJsonAsync<UserAccount>("/api/me");
        Assert.Equal((CardState.Refused, SupportRules.CardReasons[3]), (me.Card.State, me.Card.Reason));
    }
}
