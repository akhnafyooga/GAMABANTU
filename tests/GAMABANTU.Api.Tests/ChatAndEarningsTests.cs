using System.Net;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Tests;

public sealed class ChatAndEarningsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Url(int id) => $"/api/tasks/{id}/messages";
    private static Task<HttpResponseMessage> SayAsync(HttpClient client, int id, string text) => client.PostJsonAsync(Url(id), new MessageRequest(text));
    private static Task<List<ChatMessage>> ReadAsync(HttpClient client, int id) => client.GetJsonAsync<List<ChatMessage>>(Url(id));
    private static Task<AppState> StateAsync(HttpClient client) => client.GetJsonAsync<AppState>("/api/updates");
    private static async Task OkAsync(Task<HttpResponseMessage> call) => Assert.True((await call) is { IsSuccessStatusCode: true } r, "The call was refused.");
    private static Task ActAsync(HttpClient client, int id, FlowAction action, FlowInput? input = null) => OkAsync(client.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(action, input)));

    private async Task<(HttpClient Requester, HttpClient Tasker, int Id)> ClaimedAsync()
    {
        var (requester, tasker) = (await factory.StudentAsync(), await factory.StudentAsync());
        var draft = new TaskDraft("Carry a desk to Sekip", "One small desk from my kos to a friend's place.", Category.Custom, "", 35_000, new Place(-7.76812, 110.37345, "Sekip", "Jl. Sekip 12", ""));
        var id = (await (await requester.PostJsonAsync("/api/tasks", draft)).ReadAsync<TaskItem>()).Id;
        await OkAsync(tasker.PostAsync($"/api/tasks/{id}/claim", null, Ct));
        return (requester, tasker, id);
    }

    private static async Task PayAsync(HttpClient requester, int id)
    {
        var session = await (await requester.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(PayMethod.Qris, null))).ReadAsync<CheckoutSession>();
        await OkAsync(requester.PostAsync($"/api/dev/checkouts/{session.Id}/paid", null, Ct));
    }

    private async Task<HttpClient> PaidTaskerAsync()
    {
        var (requester, tasker, id) = await ClaimedAsync();
        await PayAsync(requester, id);
        await ActAsync(tasker, id, FlowAction.Done, new FlowInput(Text: "It is in the room."));
        await ActAsync(requester, id, FlowAction.Confirm);
        return tasker;
    }

    [Fact]
    public async Task Both_people_see_each_others_messages_and_what_is_new()
    {
        var (requester, tasker, id) = await ClaimedAsync();
        await OkAsync(SayAsync(requester, id, "  Can you come at 3?  "));
        await OkAsync(SayAsync(requester, id, "Or at 4?"));

        Assert.Equal(["Can you come at 3?", "Or at 4?"], (await ReadAsync(tasker, id)).Select(m => m.Text));
        var news = await StateAsync(tasker);
        Assert.Equal(new ChatSummary(id, 2, 2), Assert.Single(news.Chats));
        Assert.Single(news.Notices, n => n.Href == $"messages/{id}" && !n.Read); // Two messages, one notification.
        Assert.Equal(new ChatSummary(id, 2, 0), Assert.Single((await StateAsync(requester)).Chats));

        await OkAsync(tasker.PostAsync($"{Url(id)}/read", null, Ct));
        news = await StateAsync(tasker);
        Assert.Equal(0, Assert.Single(news.Chats).Unread);
        Assert.DoesNotContain(news.Notices, n => n.Href == $"messages/{id}" && !n.Read);

        await OkAsync(SayAsync(requester, id, "Thank you"));
        Assert.Single((await StateAsync(tasker)).Notices, n => n.Href == $"messages/{id}" && !n.Read);
    }

    [Fact]
    public async Task Strangers_and_visitors_cannot_read_or_write()
    {
        var (requester, _, id) = await ClaimedAsync();
        await OkAsync(SayAsync(requester, id, "Come at 3"));
        var stranger = await factory.StudentAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(Url(id), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SayAsync(stranger, id, "Hello")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"{Url(id)}/read", null, Ct)).StatusCode);
        Assert.Empty((await StateAsync(stranger)).Chats);

        var visitor = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Url(id), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SayAsync(visitor, id, "Hello")).StatusCode);
    }

    [Fact]
    public async Task The_next_tasker_never_sees_the_old_chat_and_the_old_one_loses_it()
    {
        var (requester, first, id) = await ClaimedAsync();
        await OkAsync(SayAsync(requester, id, "My room is number 7"));
        await ActAsync(first, id, FlowAction.GiveBack, new FlowInput("My schedule changed"));
        Assert.Equal(HttpStatusCode.NotFound, (await first.GetAsync(Url(id), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await requester.GetAsync(Url(id), Ct)).StatusCode);

        var second = await factory.StudentAsync();
        await OkAsync(second.PostAsync($"/api/tasks/{id}/claim", null, Ct));
        Assert.Empty(await ReadAsync(second, id));
        Assert.Empty((await StateAsync(second)).Chats);
        Assert.Empty(await ReadAsync(requester, id));
    }

    [Fact]
    public async Task Phone_numbers_are_hidden_until_the_task_is_paid()
    {
        var (requester, tasker, id) = await ClaimedAsync();
        await OkAsync(SayAsync(tasker, id, "call 0812 3456 7890"));
        Assert.Equal($"call {ChatRules.HiddenNumber}", Assert.Single(await ReadAsync(requester, id)).Text);
        await OkAsync(SayAsync(tasker, id, string.Join(", ", Enumerable.Repeat("081234567890", 35)))); // Hiding makes it longer than what was typed.
        await PayAsync(requester, id);
        await OkAsync(SayAsync(tasker, id, "call 0812 3456 7890"));
        Assert.Equal("call 0812 3456 7890", (await ReadAsync(requester, id))[^1].Text);
    }

    [Fact]
    public async Task A_finished_task_keeps_its_chat_but_takes_no_new_messages()
    {
        var (requester, tasker, id) = await ClaimedAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await SayAsync(tasker, id, "   ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SayAsync(tasker, id, new string('a', ChatRules.MaxLength + 1))).StatusCode);
        await OkAsync(SayAsync(tasker, id, "On my way"));
        await PayAsync(requester, id);
        await ActAsync(tasker, id, FlowAction.Done, new FlowInput(Text: "It is in the room."));
        await ActAsync(requester, id, FlowAction.Confirm);

        Assert.Equal(HttpStatusCode.Conflict, (await SayAsync(requester, id, "Thanks")).StatusCode);
        Assert.Single(await ReadAsync(requester, id));
        Assert.Equal(1, Assert.Single((await StateAsync(requester)).Chats).Count);
    }

    private const string Photo = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private static Task<HttpResponseMessage> ShowAsync(HttpClient client, int id, string photo, string text = "") => client.PostJsonAsync(Url(id), new MessageRequest(text, photo));

    [Fact]
    public async Task Photos_work_after_payment_and_only_the_two_people_can_open_them()
    {
        var (requester, tasker, id) = await ClaimedAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await ShowAsync(tasker, id, Photo)).StatusCode);
        await PayAsync(requester, id);
        Assert.Equal(HttpStatusCode.BadRequest, (await ShowAsync(tasker, id, "data:image/png;base64,aGVsbG8=")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ShowAsync(tasker, id, "/api/tasks/1/photos/secret.png")).StatusCode);
        await OkAsync(ShowAsync(tasker, id, Photo)); // No words needed.

        var message = Assert.Single(await ReadAsync(requester, id));
        Assert.Equal("", message.Text);
        var opened = await requester.GetAsync(message.Photo, Ct);
        Assert.True(opened.Headers.CacheControl!.NoCache); // Asks again each time, so a shared laptop doesn't show it to the next person.
        var again = new HttpRequestMessage(HttpMethod.Get, message.Photo);
        again.Headers.IfNoneMatch.Add(opened.Headers.ETag!);
        Assert.Equal(HttpStatusCode.NotModified, (await requester.SendAsync(again, Ct)).StatusCode);
        await OkAsync(tasker.GetAsync(message.Photo, Ct));
        var stranger = await factory.StudentAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(message.Photo, Ct)).StatusCode);
        Assert.False((await factory.CreateClient().GetAsync(message.Photo, Ct)).IsSuccessStatusCode);

        var support = await factory.SignInAsync("support@ugm.ac.id", "Sari Support");
        Assert.Equal(HttpStatusCode.NotFound, (await support.GetAsync(message.Photo!.Replace("/api/", "/api/support/"), Ct)).StatusCode); // No report, no look.
        await ActAsync(requester, id, FlowAction.Report, new FlowInput("Something else", "This is not my desk"));
        var seen = Assert.Single((await support.GetJsonAsync<SupportCase>($"/api/support/tasks/{id}")).Messages);
        await OkAsync(support.GetAsync(seen.Photo, Ct));
    }

    [Fact]
    public async Task Withdrawing_needs_a_bank_account_and_works_once()
    {
        var tasker = await PaidTaskerAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await tasker.PostAsync("/api/earnings/withdraw", null, Ct)).StatusCode);
        await OkAsync(tasker.PutJsonAsync("/api/me/payout-account", new PayoutAccount { Bank = "BCA", AccountNumber = "1234567890", AccountName = "Test Student" }));

        // Pressed five times at the same moment.
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => tasker.PostAsync("/api/earnings/withdraw", null, Ct)));
        Assert.Equal(35_000, (await Assert.Single(answers, a => a.IsSuccessStatusCode).ReadAsync<WithdrawReply>()).Amount);
        Assert.Equal(4, answers.Count(a => a.StatusCode == HttpStatusCode.Conflict));
        Assert.True(Assert.Single((await StateAsync(tasker)).Payouts).Withdrawn);

        var me = (await StateAsync(tasker)).User!.Id;
        await factory.WithDbAsync(async db => Assert.Equal(35_000, (await db.Withdrawals.SingleAsync(w => w.UserId == me, Ct)).Amount));
    }

    [Fact]
    public async Task Withdrawing_takes_only_my_own_money()
    {
        var (first, second) = (await PaidTaskerAsync(), await PaidTaskerAsync());
        await OkAsync(first.PutJsonAsync("/api/me/payout-account", new PayoutAccount { Bank = "BCA", AccountNumber = "1234567890", AccountName = "Test Student" }));
        await OkAsync(first.PostAsync("/api/earnings/withdraw", null, Ct));
        Assert.False(Assert.Single((await StateAsync(second)).Payouts).Withdrawn);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsync("/api/earnings/withdraw", null, Ct)).StatusCode);
    }
}
