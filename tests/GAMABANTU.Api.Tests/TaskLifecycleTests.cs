using System.Net;
using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Tests;

public sealed class TaskLifecycleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // Demo students with a checked card (see DevSeed).
    private const string Nadia = "nadia.putri@mail.ugm.ac.id";
    private const string Raka = "raka.aditya@mail.ugm.ac.id";
    private const string Salsa = "salsa.nabila@mail.ugm.ac.id";
    private static readonly string[] Others = [Salsa, "bayu.santoso@mail.ugm.ac.id", "reza.hakim@mail.ugm.ac.id", "ayu.lestari@mail.ugm.ac.id", "fajar.nugroho@mail.ugm.ac.id"];

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x07, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00, 0xFF, 0xDA, 0x00, 0x02, 0x01, 0xFF, 0xD9];
    private static readonly string Photo = "data:image/jpeg;base64," + Convert.ToBase64String(Jpeg);
    private static readonly Place Sekip = new(-7.76812, 110.37345, "Sekip", "Jl. Sekip 12", "Blue gate");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TaskDraft Draft(string title = "Carry a desk to Sekip") =>
        new(title, "One small desk from my kos to a friend's place, about 300 m.", Category.Custom, "", 35_000, Sekip);

    private static async Task<TaskItem> PostAsync(HttpClient client, TaskDraft? draft = null)
    {
        var response = await client.PostJsonAsync("/api/tasks", draft ?? Draft());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<TaskItem>();
    }

    private static Task<HttpResponseMessage> ActAsync(HttpClient client, int id, FlowAction action, FlowInput? input = null) =>
        client.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(action, input));

    private static async Task<TaskItem> DoAsync(HttpClient client, int id, FlowAction action, FlowInput? input = null)
    {
        var response = await ActAsync(client, id, action, input);
        Assert.True(response.IsSuccessStatusCode, $"{action}: {response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return await response.ReadAsync<TaskItem>();
    }

    private static async Task PayAsync(HttpClient requester, int id, PayMethod method = PayMethod.Qris)
    {
        var checkout = await requester.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(method, "BCA"));
        Assert.Equal(HttpStatusCode.OK, checkout.StatusCode);
        var session = await checkout.ReadAsync<CheckoutSession>();
        Assert.Equal(HttpStatusCode.NoContent, (await requester.PostAsync($"/api/dev/checkouts/{session.Id}/paid", null, Ct)).StatusCode);
    }

    /// <summary>Two fresh students, so a person's three unpaid claims never get in the way of another test.</summary>
    private async Task<(HttpClient Requester, HttpClient Tasker, TaskItem Task)> ClaimedAsync(bool paid = false)
    {
        var (requester, tasker) = (await factory.StudentAsync(), await factory.StudentAsync());
        var task = await PostAsync(requester);
        Assert.Equal(HttpStatusCode.OK, (await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct)).StatusCode);
        if (paid) await PayAsync(requester, task.Id);
        return (requester, tasker, task);
    }

    private static Task<AppState> StateAsync(HttpClient client) => client.GetJsonAsync<AppState>("/api/updates");
    private static async Task<TaskItem> SeenByAsync(HttpClient client, int id) => Assert.Single((await StateAsync(client)).Tasks, t => t.Id == id);

    [Fact]
    public async Task A_task_goes_from_posted_to_reviewed_and_both_people_see_every_change()
    {
        var requester = await factory.SignInAsync(Nadia);
        var tasker = await factory.SignInAsync(Raka);
        var outsider = await factory.SignInAsync(Salsa);

        var task = await PostAsync(requester, Draft() with { Photos = [Photo] });
        Assert.Equal((JobStatus.Open, "nadia", "Sekip"), (task.Status, task.RequesterId, task.Location));
        Assert.Equal(JobStatus.Open, (await SeenByAsync(tasker, task.Id)).Status);

        Assert.Equal(HttpStatusCode.OK, (await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct)).StatusCode);
        Assert.Equal((JobStatus.AwaitingPayment, "raka"), await SeenByAsync(requester, task.Id) is var claimed ? (claimed.Status, claimed.TaskerId) : default);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/tasks/{task.Id}", Ct)).StatusCode);

        await PayAsync(requester, task.Id);
        var paid = await SeenByAsync(tasker, task.Id);
        Assert.Equal((JobStatus.InProgress, Money.Held), (paid.Status, paid.Money));

        var code = (await SeenByAsync(requester, task.Id)).ArrivalCode;
        Assert.Equal(4, code.Length);
        Assert.Equal("", paid.ArrivalCode); // The Tasker has to ask for it.
        Assert.NotNull((await DoAsync(tasker, task.Id, FlowAction.Arrive, new(Code: code))).ArrivedAt);

        await DoAsync(tasker, task.Id, FlowAction.Done, new(Text: "Desk is in the hallway.", Photos: [Photo, Photo]));
        var done = await SeenByAsync(requester, task.Id);
        Assert.Equal((JobStatus.Checking, 2), (done.Status, done.ProofPhotos.Count));

        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(tasker, task.Id, FlowAction.Confirm)).StatusCode);
        await DoAsync(requester, task.Id, FlowAction.Confirm);
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(requester, task.Id, FlowAction.Confirm)).StatusCode);

        var mine = await StateAsync(tasker);
        Assert.Equal(35_000, Assert.Single(mine.Payouts, p => p.Title == task.Title && p.Amount == 35_000).Amount);
        Assert.Contains(mine.Notices, n => n.Kind == NoticeKind.Payout && n.Text.StartsWith("Nadia confirmed"));
        Assert.Contains((await StateAsync(requester)).Notices, n => n.Kind == NoticeKind.Claim && n.Href == $"tasks/{task.Id}" && n.Text.StartsWith("Raka claimed"));

        Assert.Equal(HttpStatusCode.BadRequest, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(6, ""))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(5, "Careful with the desk."))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(4, ""))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await tasker.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(4, "Clear instructions."))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(1, ""))).StatusCode);
        var profile = await outsider.GetJsonAsync<PersonProfile>("/api/people/raka");
        Assert.Contains(profile.Reviews, r => r.Comment == "Careful with the desk.");
    }

    [Fact]
    public async Task The_exact_place_is_hidden_until_the_task_is_paid()
    {
        var (requester, tasker, task) = await ClaimedAsync();
        var before = (await SeenByAsync(tasker, task.Id)).Place!;
        Assert.Equal((PlaceRules.Blur(Sekip.Point), "", ""), (before.Point, before.Address, before.Note));
        Assert.Equal(Sekip, (await SeenByAsync(requester, task.Id)).Place);

        await PayAsync(requester, task.Id);
        Assert.Equal(Sekip, (await SeenByAsync(tasker, task.Id)).Place);
    }

    [Fact]
    public async Task Photos_open_only_for_people_who_may_see_them()
    {
        var (requester, tasker, outsider) = (await factory.StudentAsync(), await factory.StudentAsync(), await factory.StudentAsync());
        var visitor = factory.CreateClient();
        var task = await PostAsync(requester, Draft() with { Photos = [Photo] });
        var before = Assert.Single(task.Photos);

        var open = await outsider.GetAsync(before, Ct);
        Assert.Equal((HttpStatusCode.OK, "image/jpeg"), (open.StatusCode, open.Content.Headers.ContentType?.MediaType));
        Assert.Equal(Jpeg, await open.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(before, Ct)).StatusCode);

        await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);
        await PayAsync(requester, task.Id);
        var proof = Assert.Single((await DoAsync(tasker, task.Id, FlowAction.Done, new(Photos: [Photo]))).ProofPhotos);
        Assert.Equal(HttpStatusCode.OK, (await requester.GetAsync(proof, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(proof, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(before, Ct)).StatusCode);

        // Posting it again copies my own photo, but nobody can take a photo from someone else's task.
        var again = await PostAsync(requester, Draft() with { Photos = [before] });
        Assert.NotEqual(before, Assert.Single(again.Photos));
        Assert.Equal(HttpStatusCode.BadRequest, (await outsider.PostJsonAsync("/api/tasks", Draft() with { Photos = [before] })).StatusCode);
    }

    [Theory]
    [InlineData("data:image/jpeg;base64,aGVsbG8=")]
    [InlineData("data:text/html;base64,PGI+")]
    [InlineData("https://example.com/photo.jpg")]
    public async Task Photos_must_be_real_images_and_nothing_stays_behind(string photo)
    {
        var client = await factory.StudentAsync();
        var title = $"Bad photo {Guid.NewGuid():N}";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJsonAsync("/api/tasks", Draft(title) with { Photos = [photo] })).StatusCode);
        await factory.WithDbAsync(async db => Assert.False(await db.Tasks.AnyAsync(t => t.Title == title, Ct)));
    }

    [Fact]
    public async Task Visitors_see_open_tasks_without_names_photos_or_places()
    {
        var task = await PostAsync(await factory.StudentAsync(), Draft() with { Photos = [Photo] });
        var visitor = factory.CreateClient();
        var state = await StateAsync(visitor);
        var seen = Assert.Single(state.Tasks, t => t.Id == task.Id);
        Assert.Equal(("", 0, ""), (seen.RequesterId, seen.Photos.Count, seen.Place!.Address));
        Assert.All(state.Tasks, t => Assert.Equal(JobStatus.Open, t.Status));
        Assert.Empty(state.People);
        Assert.Equal("", (await visitor.GetJsonAsync<TaskItem>($"/api/tasks/{task.Id}")).RequesterId);
        Assert.All(await visitor.GetJsonAsync<List<TaskItem>>("/api/tasks"), t => Assert.Equal("", t.RequesterId));
    }

    [Fact]
    public async Task Only_one_of_many_simultaneous_claims_wins()
    {
        var task = await PostAsync(await factory.SignInAsync(Nadia), Draft("Race for this task"));
        var clients = await Task.WhenAll(Others.Select(email => factory.SignInAsync(email)));

        var responses = await Task.WhenAll(clients.Select(c => c.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(Others.Length - 1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        await factory.WithDbAsync(async db => Assert.Equal(1, await db.Notices.CountAsync(n => n.Href == $"tasks/{task.Id}", Ct)));
    }

    [Fact]
    public async Task Pressing_confirm_twice_at_once_pays_once()
    {
        var (requester, tasker, task) = await ClaimedAsync(paid: true);
        await DoAsync(tasker, task.Id, FlowAction.Done, new(Text: "Finished."));
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ActAsync(requester, task.Id, FlowAction.Confirm)));
        Assert.Single(responses, r => r.IsSuccessStatusCode);
        await factory.WithDbAsync(async db => Assert.Equal(1, await db.Payouts.CountAsync(p => p.TaskId == task.Id, Ct)));
    }

    [Fact]
    public async Task Claiming_has_limits()
    {
        var (requester, tasker) = (await factory.StudentAsync(), await factory.StudentAsync());
        var tasks = new List<TaskItem>();
        for (var i = 0; i <= TaskFlow.MaxUnpaidClaims; i++) tasks.Add(await PostAsync(requester));

        Assert.Equal(HttpStatusCode.Forbidden, (await requester.PostAsync($"/api/tasks/{tasks[0].Id}/claim", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tasker.PostAsync("/api/tasks/999999/claim", null, Ct)).StatusCode);
        foreach (var t in tasks.Take(TaskFlow.MaxUnpaidClaims)) Assert.Equal(HttpStatusCode.OK, (await tasker.PostAsync($"/api/tasks/{t.Id}/claim", null, Ct)).StatusCode);
        var tooMany = await tasker.PostAsync($"/api/tasks/{tasks[^1].Id}/claim", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, tooMany.StatusCode);
        Assert.Contains("TooMany", await tooMany.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Posting_and_claiming_need_a_finished_account_and_a_checked_card()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostJsonAsync("/api/tasks", Draft())).StatusCode);

        var fresh = await factory.SignInAsync("new.student@mail.ugm.ac.id");
        Assert.Equal(HttpStatusCode.Forbidden, (await fresh.PostJsonAsync("/api/tasks", Draft())).StatusCode);
        await fresh.PutJsonAsync("/api/me/setup", new SetupRequest(4, Done: true));
        var noCard = await fresh.PostJsonAsync("/api/tasks", Draft());
        Assert.Equal(HttpStatusCode.Forbidden, noCard.StatusCode);
        Assert.Contains("NeedsCard", await noCard.Content.ReadAsStringAsync(Ct));

        var open = await PostAsync(await factory.SignInAsync(Nadia));
        Assert.Equal(HttpStatusCode.Forbidden, (await fresh.PostAsync($"/api/tasks/{open.Id}/claim", null, Ct)).StatusCode);
    }

    [Theory]
    [InlineData("Hi", "One small desk from my kos.", 35_000, true, "title")]
    [InlineData("Carry a desk", "Short", 35_000, true, "letters")]
    [InlineData("Carry a desk", "One small desk from my kos.", 35_000, false, "place")]
    [InlineData("Carry a desk", "One small desk from my kos.", 5_000, true, "price")]
    [InlineData("Carry a desk", "One small desk from my kos.", 6_000_000, true, "price")]
    public async Task Posting_says_what_is_wrong(string title, string details, int price, bool withPlace, string word)
    {
        var client = await factory.SignInAsync(Nadia);
        var response = await client.PostJsonAsync("/api/tasks", new TaskDraft(title, details, Category.Custom, "Sekip", price, withPlace ? Sekip : null));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(word, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Places_far_away_and_days_in_the_past_are_refused()
    {
        var client = await factory.SignInAsync(Nadia);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJsonAsync("/api/tasks", Draft() with { Place = new(-6.2, 106.8, "Jakarta") })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJsonAsync("/api/tasks", Draft() with { NeededBy = new(2020, 1, 1) })).StatusCode);
    }

    [Fact]
    public async Task Only_the_requester_can_edit_and_only_while_open()
    {
        var (requester, tasker) = (await factory.StudentAsync(), await factory.StudentAsync());
        var task = await PostAsync(requester, Draft() with { Photos = [Photo] });

        Assert.Equal(HttpStatusCode.Forbidden, (await tasker.PutJsonAsync($"/api/tasks/{task.Id}", Draft("Hijacked title"))).StatusCode);
        var edit = await requester.PutJsonAsync($"/api/tasks/{task.Id}", Draft("Carry two desks to Sekip") with { Price = 60_000, Photos = task.Photos });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var edited = await edit.ReadAsync<TaskItem>();
        Assert.Equal(("Carry two desks to Sekip", 60_000), (edited.Title, edited.Price));
        Assert.Equal(task.Photos, edited.Photos);

        await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PutJsonAsync($"/api/tasks/{task.Id}", Draft("Too late"))).StatusCode);
    }

    [Fact]
    public async Task Giving_a_job_back_opens_it_for_everyone_else()
    {
        var (requester, tasker, task) = await ClaimedAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(requester, task.Id, FlowAction.GiveBack)).StatusCode);
        var open = await DoAsync(tasker, task.Id, FlowAction.GiveBack, new("My schedule changed"));
        Assert.Equal((JobStatus.Open, null), (open.Status, open.TaskerId));

        var again = await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);
        Assert.Contains("LeftBefore", await again.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.OK, (await (await factory.StudentAsync()).PostAsync($"/api/tasks/{task.Id}/claim", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Cancelling_is_free_before_paying_and_asks_the_Tasker_after()
    {
        var (requester, tasker, claimed) = await ClaimedAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(tasker, claimed.Id, FlowAction.Cancel)).StatusCode);
        var cancelled = await DoAsync(requester, claimed.Id, FlowAction.Cancel, new("I found help elsewhere"));
        Assert.Equal((JobStatus.Cancelled, "I found help elsewhere"), (cancelled.Status, cancelled.CancelReason));
        Assert.Contains((await StateAsync(tasker)).Notices, n => n.Text.Contains("cancelled"));

        (requester, tasker, var paid) = await ClaimedAsync(paid: true);
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(requester, paid.Id, FlowAction.Cancel)).StatusCode);
        await DoAsync(requester, paid.Id, FlowAction.AskCancel, new("I don’t need it any more"));
        await DoAsync(tasker, paid.Id, FlowAction.AgreeCancel);
        var state = await StateAsync(requester);
        Assert.Equal((Money.Refunded, RefundState.OnItsWay), state.Tasks.Single(t => t.Id == paid.Id) is var t ? (t.Money, t.Refund!.Value) : default);
        Assert.Equal(35_000, Assert.Single(state.Refunds).Amount);
    }

    [Fact]
    public async Task A_bank_refund_waits_for_an_account_number()
    {
        var (requester, tasker) = (await factory.StudentAsync(), await factory.StudentAsync());
        var task = await PostAsync(requester);
        await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);
        await PayAsync(requester, task.Id, PayMethod.VirtualAccount);
        await DoAsync(tasker, task.Id, FlowAction.GiveUp);
        Assert.Equal(RefundState.NeedsAccount, Assert.Single((await StateAsync(requester)).Refunds).State);

        await requester.PutJsonAsync("/api/me/payout-account", new PayoutAccount { Bank = "BCA", AccountNumber = "1234567890", AccountName = "Test Student" });
        var state = await StateAsync(requester);
        Assert.Equal(RefundState.OnItsWay, Assert.Single(state.Refunds).State);
        Assert.Equal(RefundState.OnItsWay, state.Tasks.Single(t => t.Id == task.Id).Refund);
    }

    [Fact]
    public async Task A_payment_that_comes_too_late_goes_back()
    {
        var (requester, _, task) = await ClaimedAsync();
        var session = await (await requester.PostJsonAsync($"/api/tasks/{task.Id}/checkout", new CheckoutRequest(PayMethod.Qris, null))).ReadAsync<CheckoutSession>();
        var same = await (await requester.PostJsonAsync($"/api/tasks/{task.Id}/checkout", new CheckoutRequest(PayMethod.Qris, null))).ReadAsync<CheckoutSession>();
        Assert.Equal(session.Id, same.Id);

        await DoAsync(requester, task.Id, FlowAction.Cancel, new("I found help elsewhere"));
        for (var i = 0; i < 2; i++) await requester.PostAsync($"/api/dev/checkouts/{session.Id}/paid", null, Ct);
        var state = await StateAsync(requester);
        Assert.Equal(JobStatus.Cancelled, state.Tasks.Single(t => t.Id == task.Id).Status);
        Assert.Single(state.Refunds);
    }

    [Fact]
    public async Task A_report_stops_the_job_until_support_decides()
    {
        var (requester, tasker, task) = await ClaimedAsync(paid: true);
        Assert.Equal(HttpStatusCode.BadRequest, (await ActAsync(tasker, task.Id, FlowAction.Report, new("Something else"))).StatusCode);
        Assert.Equal(JobStatus.OnHold, (await DoAsync(tasker, task.Id, FlowAction.Report, new("Something else", "Waited 40 minutes at Sekip.", [Photo]))).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(requester, task.Id, FlowAction.Solved)).StatusCode);
        await DoAsync(requester, task.Id, FlowAction.Answer, new(Text: "I was there the whole time."));
        await factory.WithDbAsync(async db =>
        {
            var reports = await db.Reports.Where(r => r.TaskId == task.Id).OrderBy(r => r.Id).ToListAsync(Ct);
            Assert.Equal(["Something else", "Answer"], reports.Select(r => r.Reason));
            Assert.Equal(HttpStatusCode.NotFound, (await requester.GetAsync(reports[0].Photos[0], Ct)).StatusCode); // Only support sees it.
        });
        Assert.Equal(HttpStatusCode.NoContent, (await requester.PostAsync($"/api/dev/tasks/{task.Id}/SupportRefund", null, Ct)).StatusCode);
        Assert.Equal(JobStatus.Cancelled, (await SeenByAsync(tasker, task.Id)).Status);
        Assert.Contains((await StateAsync(tasker)).Notices, n => n.Text.StartsWith("Support decided"));
    }

    [Fact]
    public async Task Clocks_run_when_anyone_visits_and_only_once()
    {
        var (requester, tasker, task) = await ClaimedAsync();
        await factory.WithDbAsync(async db =>
        {
            var t = await db.Tasks.SingleAsync(x => x.Id == task.Id, Ct);
            t.ClaimedAt = DateTime.UtcNow.AddHours(-25);
            await db.SaveChangesAsync(Ct);
        });

        var visitor = factory.CreateClient();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => StateAsync(visitor)));

        var mine = await SeenByAsync(requester, task.Id);
        Assert.Equal((JobStatus.Cancelled, FlowAction.NotPaid), (mine.Status, mine.EndedWith));
        Assert.Single((await StateAsync(requester)).Notices, n => n.Text.Contains("wasn’t paid in time"));
        Assert.Single((await StateAsync(tasker)).Notices, n => n.Text.Contains("wasn’t paid in time"));
    }

    [Fact]
    public async Task A_reminder_is_sent_once()
    {
        var (requester, _, task) = await ClaimedAsync();
        await factory.WithDbAsync(async db =>
        {
            var t = await db.Tasks.SingleAsync(x => x.Id == task.Id, Ct);
            t.ClaimedAt = DateTime.UtcNow.AddHours(-13);
            await db.SaveChangesAsync(Ct);
        });
        await StateAsync(requester);
        Assert.Single((await StateAsync(requester)).Notices, n => n.Text.Contains("is still waiting"));
    }

    [Fact]
    public async Task The_arrival_code_cannot_be_guessed()
    {
        var (requester, tasker, task) = await ClaimedAsync(paid: true);
        var code = (await SeenByAsync(requester, task.Id)).ArrivalCode;
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.BadRequest, (await ActAsync(tasker, task.Id, FlowAction.Arrive, new(Code: "0000"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(tasker, task.Id, FlowAction.Arrive, new(Code: code))).StatusCode);
    }

    [Theory]
    [InlineData(FlowAction.Claim)]
    [InlineData(FlowAction.Pay)]
    [InlineData(FlowAction.SupportPay)]
    [InlineData(FlowAction.NotPaid)]
    public async Task Nobody_can_claim_pay_or_decide_through_the_back_door(FlowAction action)
    {
        var (requester, tasker, task) = await ClaimedAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(requester, task.Id, action)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(tasker, task.Id, action)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ActAsync(await factory.StudentAsync(), task.Id, action)).StatusCode);
    }
}
