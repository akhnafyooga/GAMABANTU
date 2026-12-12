using System.Net;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GAMABANTU.Api.Tests;

/// <summary>Like online: no test tools, only test mode.</summary>
public sealed class DemoFactory : ApiFactory
{
    public override bool TestMode => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("TestTools", "false");
    }
}

public sealed class DemoTests(DemoFactory factory) : IClassFixture<DemoFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task OkAsync(Task<HttpResponseMessage> call)
    {
        var r = await call;
        Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync(Ct)}");
    }

    private async Task<HttpClient> DemoAsync()
    {
        var c = factory.CreateClient();
        await OkAsync(c.PostAsync("/api/auth/demo", null, Ct));
        return c;
    }

    private static Task SwitchAsync(HttpClient c) => OkAsync(c.PostAsync("/api/auth/demo/switch", null, Ct));
    private static Task<AppState> StateAsync(HttpClient c) => c.GetJsonAsync<AppState>("/api/updates");
    private static Task ActAsync(HttpClient c, int id, FlowAction a) => OkAsync(c.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(a, null)));

    private static async Task ClaimedAndPaidAsync(HttpClient c, int id)
    {
        await SwitchAsync(c);
        await OkAsync(c.PostAsync($"/api/tasks/{id}/claim", null, Ct));
        await SwitchAsync(c);
        var s = await (await c.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(PayMethod.Qris, null))).ReadAsync<CheckoutSession>();
        await OkAsync(c.PostAsync($"/api/pay/{s.Id}", null, Ct));
    }

    [Fact]
    public async Task One_visitor_plays_both_sides()
    {
        var c = await DemoAsync();
        var state = await StateAsync(c);
        Assert.Equal(("Dimas", "Nadia"), (state.User!.FirstName, state.DemoOther));
        Assert.Equal(4, state.Tasks.Count);
        var id = state.Tasks.First(t => t.RequesterId == state.User.Id).Id;

        await ClaimedAndPaidAsync(c, id);
        await SwitchAsync(c);
        await ActAsync(c, id, FlowAction.Done);
        await SwitchAsync(c);
        await ActAsync(c, id, FlowAction.Confirm);
        await OkAsync(c.PostJsonAsync($"/api/tasks/{id}/reviews", new ReviewRequest(5, "Great")));
        await SwitchAsync(c);
        state = await StateAsync(c);
        Assert.Equal(("Nadia", "Dimas"), (state.User!.FirstName, state.DemoOther));
        Assert.Single(state.Payouts);
    }

    [Fact]
    public async Task The_demo_can_also_play_support_and_the_clock()
    {
        var c = await DemoAsync();
        var state = await StateAsync(c);
        var id = state.Tasks.First(t => t.RequesterId == state.User!.Id).Id;
        await ClaimedAndPaidAsync(c, id);
        await OkAsync(c.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(FlowAction.Report, new FlowInput("Other", "Something is wrong here."))));
        await OkAsync(c.PostAsync($"/api/dev/tasks/{id}/SupportRefund", null, Ct));
        Assert.Equal(JobStatus.Cancelled, (await c.GetJsonAsync<TaskItem>($"/api/tasks/{id}")).Status);
    }

    [Fact]
    public async Task Demo_and_real_people_never_meet()
    {
        var (one, two, visitor) = (await DemoAsync(), await DemoAsync(), factory.CreateClient());
        var mine = (await StateAsync(one)).Tasks.Select(t => t.Id).ToHashSet();
        Assert.DoesNotContain((await StateAsync(two)).Tasks, t => mine.Contains(t.Id));
        Assert.DoesNotContain((await StateAsync(visitor)).Tasks, t => mine.Contains(t.Id));
        Assert.DoesNotContain(await visitor.GetJsonAsync<List<TaskItem>>("/api/tasks"), t => mine.Contains(t.Id));
        foreach (var id in mine)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/tasks/{id}", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await two.GetAsync($"/api/tasks/{id}", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await two.PostAsync($"/api/tasks/{id}/claim", null, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await two.PostAsync($"/api/dev/tasks/{id}/late", null, Ct)).StatusCode);
        }

        // A real person's open task.
        var real = 0;
        await factory.WithDbAsync(async db =>
        {
            if (!await db.Users.AnyAsync(u => u.Id == "real-person", Ct)) db.Users.Add(new UserEntity { Id = "real-person", Email = "real.person@mail.ugm.ac.id", Name = "Real Person" });
            var t = new TaskEntity { RequesterId = "real-person", Title = "Real task", Details = "A task from a real person.", Location = "Sekip", Price = 20_000, Status = JobStatus.Open, CreatedAt = DateTime.UtcNow };
            db.Tasks.Add(t);
            await db.SaveChangesAsync(Ct);
            real = t.Id;
        });
        Assert.Contains((await StateAsync(visitor)).Tasks, t => t.Id == real);
        Assert.DoesNotContain((await StateAsync(one)).Tasks, t => t.Id == real);
        Assert.Equal(HttpStatusCode.Conflict, (await one.PostAsync($"/api/tasks/{real}/claim", null, Ct)).StatusCode);
        // Without the test tools, nobody signs in as a real person.
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.PostJsonAsync("/api/auth/dev", new DevSignInRequest("Real Person", "real.person@mail.ugm.ac.id"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await one.PostJsonAsync("/api/dev/card", new CardDecision(true))).StatusCode);
    }

    [Fact]
    public async Task Old_demos_are_deleted_and_new_ones_stay()
    {
        var (old, fresh) = (await DemoAsync(), await DemoAsync());
        var (gone, kept) = ((await StateAsync(old)).User!.Id, (await StateAsync(fresh)).User!.Id);
        var id = (await StateAsync(old)).Tasks.First(t => t.RequesterId == gone).Id;
        await ClaimedAndPaidAsync(old, id);
        await OkAsync(old.PostJsonAsync($"/api/tasks/{id}/messages", new MessageRequest("Hello")));

        var pair = DemoAccounts.PairOf(gone)!;
        await factory.WithDbAsync(db => db.Users.Where(u => u.Id.StartsWith(pair)).ExecuteUpdateAsync(s => s.SetProperty(u => u.JoinedAt, DateTime.UtcNow.AddDays(-3)), Ct));
        await using (var scope = factory.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<OldDemos>().DeleteAsync(Ct);

        await factory.WithDbAsync(async db =>
        {
            Assert.False(await db.Users.AnyAsync(u => u.Id.StartsWith(pair), Ct));
            Assert.False(await db.Tasks.AnyAsync(t => t.RequesterId.StartsWith(pair), Ct));
            Assert.False(await db.Messages.AnyAsync(m => m.TaskId == id, Ct));
            Assert.True(await db.Users.AnyAsync(u => u.Id == kept, Ct));
        });
        Assert.Null((await StateAsync(old)).User); // Signed out.
    }
}

public sealed class DemoClosedTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Without_test_mode_there_is_no_demo() =>
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().PostAsync("/api/auth/demo", null, TestContext.Current.CancellationToken)).StatusCode);
}
