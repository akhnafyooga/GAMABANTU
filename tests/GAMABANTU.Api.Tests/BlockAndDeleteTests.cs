using System.Net;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Tests;

public sealed class BlockAndDeleteTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<AppState> StateAsync(HttpClient c, string query = "") => await c.GetJsonAsync<AppState>("/api/updates" + query);
    private static async Task<string> IdAsync(HttpClient c) => (await c.GetJsonAsync<UserAccount>("/api/me")).Id;
    private static async Task OkAsync(Task<HttpResponseMessage> call)
    {
        var r = await call;
        Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync(Ct)}");
    }

    private static async Task<int> PostAsync(HttpClient c)
    {
        var draft = new TaskDraft("Carry a desk to Sekip", "One small desk from my kos to a friend's place.", Category.Custom, "", 35_000, new Place(-7.76812, 110.37345, "Sekip", "Jl. Sekip 12", "Blue gate"));
        return (await (await c.PostJsonAsync("/api/tasks", draft)).ReadAsync<TaskItem>()).Id;
    }

    private static Task<HttpResponseMessage> ActAsync(HttpClient c, int id, FlowAction action, FlowInput? input = null) => c.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(action, input));

    private static async Task<int> PaidAsync(HttpClient requester, HttpClient tasker)
    {
        var id = await PostAsync(requester);
        await OkAsync(tasker.PostAsync($"/api/tasks/{id}/claim", null, Ct));
        var s = await (await requester.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(PayMethod.Qris, null))).ReadAsync<CheckoutSession>();
        await OkAsync(requester.PostAsync($"/api/dev/checkouts/{s.Id}/paid", null, Ct));
        return id;
    }

    [Fact]
    public async Task Blocked_people_do_not_see_or_claim_each_others_jobs_until_unblocked()
    {
        var (a, b) = (await factory.StudentAsync(), await factory.StudentAsync());
        var (idA, idB) = (await IdAsync(a), await IdAsync(b));
        var (fromA, fromB) = (await PostAsync(a), await PostAsync(b));

        await OkAsync(a.PostAsync($"/api/people/{idB}/block", null, Ct));
        await OkAsync(a.PostAsync($"/api/people/{idB}/block", null, Ct)); // Twice is fine.
        foreach (var (who, theirs) in new[] { (a, fromB), (b, fromA) })
        {
            Assert.DoesNotContain((await StateAsync(who, $"?task={theirs}")).Tasks, t => t.Id == theirs);
            Assert.DoesNotContain(await who.GetJsonAsync<List<TaskItem>>("/api/tasks"), t => t.Id == theirs);
            Assert.Equal(HttpStatusCode.NotFound, (await who.GetAsync($"/api/tasks/{theirs}", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await who.PostAsync($"/api/tasks/{theirs}/claim", null, Ct)).StatusCode);
        }

        // Only the one who blocked knows, and only they can undo it.
        var mine = await StateAsync(a);
        Assert.Equal([idB], mine.Blocked!);
        Assert.Contains(mine.People, p => p.Id == idB);
        Assert.Empty((await StateAsync(b)).Blocked!);
        await OkAsync(b.DeleteAsync($"/api/people/{idA}/block", Ct));
        Assert.DoesNotContain((await StateAsync(b)).Tasks, t => t.Id == fromA);

        await OkAsync(a.DeleteAsync($"/api/people/{idB}/block", Ct));
        Assert.Contains((await StateAsync(b)).Tasks, t => t.Id == fromA);
    }

    [Fact]
    public async Task Blocking_does_not_stop_a_task_they_already_share()
    {
        var (a, b) = (await factory.StudentAsync(), await factory.StudentAsync());
        var id = await PaidAsync(a, b);
        await OkAsync(b.PostAsync($"/api/people/{await IdAsync(a)}/block", null, Ct));
        Assert.Contains((await StateAsync(a)).Tasks, t => t.Id == id);
        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync($"/api/tasks/{id}", Ct)).StatusCode);
        await OkAsync(a.PostJsonAsync($"/api/tasks/{id}/messages", new MessageRequest("Hello")));
        await OkAsync(ActAsync(b, id, FlowAction.Done, new(Text: "It is done")));
    }

    [Fact]
    public async Task You_can_not_block_yourself_or_nobody()
    {
        var a = await factory.StudentAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsync($"/api/people/{await IdAsync(a)}/block", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PostAsync("/api/people/nobody/block", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsync("/api/people/nadia/block", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task An_account_with_open_work_or_money_stays()
    {
        var (a, b) = (await factory.StudentAsync(), await factory.StudentAsync());
        var before = (await StateAsync(a)).User!;
        var id = await PaidAsync(a, b);
        await StaysAsync(a, "open task");
        await StaysAsync(b, "open task");
        Assert.Equal((before.Name, before.Email), ((await StateAsync(a)).User!.Name, (await StateAsync(a)).User!.Email));

        await OkAsync(ActAsync(b, id, FlowAction.Done, new(Text: "It is done")));
        await OkAsync(ActAsync(a, id, FlowAction.Confirm));
        await StaysAsync(b, "earnings");

        var refunded = await PaidAsync(a, b);
        await OkAsync(ActAsync(b, refunded, FlowAction.GiveUp));
        await StaysAsync(a, "refund");
    }

    private static async Task StaysAsync(HttpClient c, string why)
    {
        var r = await c.DeleteAsync("/api/me", Ct);
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Contains(why, await r.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Deleting_removes_the_person_and_keeps_the_finished_task()
    {
        var (a, b) = (await factory.StudentAsync(), await factory.StudentAsync());
        var (account, idA) = ((await StateAsync(a)).User!, await IdAsync(a));
        await OkAsync(a.PutJsonAsync("/api/me/payout-account", new PayoutAccount { Bank = "BCA", AccountNumber = "1234567890", AccountName = "Test Student" }));
        var id = await PaidAsync(a, b);
        await OkAsync(ActAsync(b, id, FlowAction.Done, new(Text: "It is done")));
        await OkAsync(ActAsync(a, id, FlowAction.Confirm));
        await OkAsync(b.PostJsonAsync($"/api/tasks/{id}/reviews", new ReviewRequest(5, "Friendly")));
        var otherPhone = await factory.SignInAsync(account.Email);

        await OkAsync(a.DeleteAsync("/api/me", Ct));
        Assert.Null((await StateAsync(a)).User);
        Assert.Null((await StateAsync(otherPhone)).User);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherPhone.GetAsync("/api/me", Ct)).StatusCode);

        var left = await StateAsync(b);
        Assert.Contains(left.Tasks, t => t.Id == id && t.Status == JobStatus.Completed);
        Assert.Equal(AccountRules.DeletedName, left.People.Single(p => p.Id == idA).Name);
        await factory.WithDbAsync(async db =>
        {
            var row = await db.Users.AsNoTracking().SingleAsync(u => u.Id == idA, Ct);
            Assert.DoesNotContain("ugm.ac.id", row.Email);
            Assert.Equal((null, null, null, ""), (row.Nim, row.PayoutAccountNumber, row.PayoutAccountName, row.CardNim));
            var place = (await db.Tasks.AsNoTracking().SingleAsync(t => t.Id == id, Ct)).Place!;
            Assert.Equal(("Sekip", "", ""), (place.Area, place.Address, place.Note));
            Assert.False(await db.Reviews.AnyAsync(r => r.ToId == idA, Ct));
            Assert.False(await db.Notices.AnyAsync(n => n.UserId == idA, Ct));
        });

        // The same email can start again, as someone new.
        Assert.NotEqual(idA, await IdAsync(await factory.SignInAsync(account.Email)));
    }
}
