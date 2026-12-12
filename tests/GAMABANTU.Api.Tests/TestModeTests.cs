using System.Net;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.Hosting;

namespace GAMABANTU.Api.Tests;

public sealed class TestModeFactory : ApiFactory
{
    public override bool TestMode => true;
}

public sealed class TestModeWithMidtransFactory : ApiFactory
{
    public override bool TestMode => true;

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Midtrans:ServerKey", "test-key");
    }
}

public sealed class TestModeOffTests(TestModeWithMidtransFactory factory) : IClassFixture<TestModeWithMidtransFactory>
{
    [Fact]
    public async Task Real_payments_switch_test_mode_off()
    {
        var c = await factory.SignInAsync("no.card@mail.ugm.ac.id");
        Assert.False((await c.GetJsonAsync<AppState>("/api/updates")).TestMode);
        var r = await c.PostJsonAsync("/api/tasks", new TaskDraft("Carry a desk to Sekip", "One small desk from my kos to a friend's place.", Category.Custom, "", 35_000, new Place(-7.76812, 110.37345, "Sekip", "", "")));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }
}

/// <summary>Trying the app: new people without a card can do every step, but only on their own tasks.</summary>
public sealed class TestModeTests(TestModeFactory factory) : IClassFixture<TestModeFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task OkAsync(Task<HttpResponseMessage> call)
    {
        var r = await call;
        Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync(Ct)}");
    }

    private static Task<HttpResponseMessage> ActAsync(HttpClient c, int id, FlowAction action) => c.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(action, null));
    private static Task<HttpResponseMessage> ClaimAsync(HttpClient c, int id) => c.PostAsync($"/api/tasks/{id}/claim", null, Ct);

    private static async Task<int> PostAsync(HttpClient c)
    {
        var r = await c.PostJsonAsync("/api/tasks", new TaskDraft("Carry a desk to Sekip", "One small desk from my kos to a friend's place.", Category.Custom, "", 35_000, new Place(-7.76812, 110.37345, "Sekip", "", "")));
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync(Ct));
        return (await r.ReadAsync<TaskItem>()).Id;
    }

    private static async Task PayAsync(HttpClient c, int id)
    {
        var s = await (await c.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(PayMethod.Qris, null))).ReadAsync<CheckoutSession>();
        await OkAsync(c.PostAsync($"/api/pay/{s.Id}", null, Ct));
    }

    [Fact]
    public async Task New_people_can_do_every_step_without_filling_anything_in()
    {
        var (a, b) = (await factory.SignInAsync("new.requester@mail.ugm.ac.id"), await factory.SignInAsync("new.tasker@mail.ugm.ac.id"));
        Assert.True((await a.GetJsonAsync<AppState>("/api/updates")).TestMode);
        var id = await PostAsync(a);
        await OkAsync(ClaimAsync(b, id));
        await OkAsync(ActAsync(b, id, FlowAction.GiveBack));
        await OkAsync(ClaimAsync(b, id)); // Again.
        await PayAsync(a, id);
        await OkAsync(ActAsync(b, id, FlowAction.Arrive)); // Without the code.
        await OkAsync(ActAsync(b, id, FlowAction.Done)); // Without a photo or a note.
        await OkAsync(ActAsync(a, id, FlowAction.AskFix));
        await OkAsync(ActAsync(b, id, FlowAction.Done));
        await OkAsync(ActAsync(a, id, FlowAction.Confirm));
        Assert.Equal(JobStatus.Completed, (await a.GetJsonAsync<TaskItem>($"/api/tasks/{id}")).Status);

        for (var i = 0; i < TaskFlow.MaxUnpaidClaims + 2; i++) await OkAsync(ClaimAsync(b, await PostAsync(a)));
    }

    [Fact]
    public async Task Who_may_do_what_stays_the_same()
    {
        var (a, b, stranger) = (await factory.SignInAsync("owner@mail.ugm.ac.id"), await factory.SignInAsync("worker@mail.ugm.ac.id"), await factory.SignInAsync("stranger@mail.ugm.ac.id"));
        var id = await PostAsync(a);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ClaimAsync(factory.CreateClient(), id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ClaimAsync(a, id)).StatusCode);
        await OkAsync(ClaimAsync(b, id));
        await PayAsync(a, id);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/tasks/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ActAsync(stranger, id, FlowAction.Confirm)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(b, id, FlowAction.Confirm)).StatusCode); // Only the requester releases the money.
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync("/api/support", Ct)).StatusCode);
    }
}
