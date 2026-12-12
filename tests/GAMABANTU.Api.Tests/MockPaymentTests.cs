using System.Net;
using GAMABANTU.Api.Payments;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GAMABANTU.Api.Tests;

public sealed class MockPaymentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(HttpClient Requester, HttpClient Tasker, int Id, CheckoutSession Payment)> WaitingAsync(PayMethod method = PayMethod.Qris)
    {
        var (a, b) = (await factory.StudentAsync(), await factory.StudentAsync());
        var draft = new TaskDraft("Carry a desk to Sekip", "One small desk from my kos to a friend's place.", Category.Custom, "", 35_000, new Place(-7.76812, 110.37345, "Sekip", "", ""));
        var id = (await (await a.PostJsonAsync("/api/tasks", draft)).ReadAsync<TaskItem>()).Id;
        Assert.True((await b.PostAsync($"/api/tasks/{id}/claim", null, Ct)).IsSuccessStatusCode);
        return (a, b, id, await (await a.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(method, null))).ReadAsync<CheckoutSession>());
    }

    [Fact]
    public async Task Scanning_shows_the_payment_and_pressing_pay_records_it_once()
    {
        var (a, b, id, payment) = await WaitingAsync();
        Assert.False(payment.ByMidtrans);
        Assert.True((await a.GetJsonAsync<AppState>("/api/updates")).MockPayments);
        Assert.DoesNotContain((await b.GetJsonAsync<AppState>("/api/updates")).Checkouts, c => c.Id == payment.Id); // The Tasker can't pay it.

        var phone = factory.CreateClient(); // Not signed in.
        var seen = await phone.GetJsonAsync<MockPayment>($"/api/pay/{payment.Id}");
        Assert.Equal((35_000, "Carry a desk to Sekip", CheckoutStatus.Pending), (seen.Amount, seen.Title, seen.Status));
        Assert.Equal(JobStatus.AwaitingPayment, (await a.GetJsonAsync<TaskItem>($"/api/tasks/{id}")).Status); // Looking isn't paying.

        var both = await Task.WhenAll(phone.PostAsync($"/api/pay/{payment.Id}", null, Ct), a.PostAsync($"/api/pay/{payment.Id}", null, Ct));
        Assert.All(both, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
        Assert.Equal(JobStatus.InProgress, (await b.GetJsonAsync<TaskItem>($"/api/tasks/{id}")).Status);
        Assert.Equal(CheckoutStatus.Paid, (await a.GetJsonAsync<CheckoutSession>($"/api/tasks/{id}/checkout/{payment.Id}")).Status);
        await factory.WithDbAsync(async db =>
        {
            Assert.False(await db.Refunds.AnyAsync(r => r.TaskId == id, Ct));
            Assert.Equal(1, await db.Notices.CountAsync(n => n.Href == $"tasks/{id}" && n.Text.StartsWith("Payment verified"), Ct));
        });
    }

    [Fact]
    public async Task Stopped_old_and_unknown_codes_do_not_pay()
    {
        var (a, _, id, stopped) = await WaitingAsync();
        Assert.True((await a.PostAsync($"/api/tasks/{id}/checkout/stop", null, Ct)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsync($"/api/pay/{stopped.Id}", null, Ct)).StatusCode);

        var old = await (await a.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(PayMethod.Qris, null))).ReadAsync<CheckoutSession>();
        var past = DateTime.UtcNow.AddMinutes(-1);
        await factory.WithDbAsync(db => db.Checkouts.Where(c => c.Id == old.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAt, past), Ct));
        Assert.Equal(CheckoutStatus.Expired, (await a.GetJsonAsync<MockPayment>($"/api/pay/{old.Id}")).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsync($"/api/pay/{old.Id}", null, Ct)).StatusCode);
        await factory.WithDbAsync(async db => Assert.Equal(JobStatus.AwaitingPayment, (await db.Tasks.AsNoTracking().SingleAsync(t => t.Id == id, Ct)).Status));

        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync("/api/pay/GB-1-NOPE", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsync("/api/pay/GB-1-NOPE", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_mock_refund_arrives_by_itself()
    {
        var (a, b, id, payment) = await WaitingAsync();
        await a.PostAsync($"/api/pay/{payment.Id}", null, Ct);
        Assert.True((await b.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(FlowAction.GiveUp, null))).IsSuccessStatusCode);
        await using (var scope = factory.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<PaymentService>().RunDueAsync(Ct);
        Assert.Equal(RefundState.Sent, Assert.Single((await a.GetJsonAsync<AppState>("/api/updates")).Refunds).State);
    }
}

public sealed class MockPaymentOffTests(PaymentApiFactory factory) : IClassFixture<PaymentApiFactory>
{
    [Fact]
    public async Task With_a_midtrans_key_nobody_can_confirm_a_payment_themselves()
    {
        var a = await factory.StudentAsync();
        Assert.False((await a.GetJsonAsync<AppState>("/api/updates")).MockPayments);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PostAsync("/api/pay/GB-1-ABC", null, TestContext.Current.CancellationToken)).StatusCode);
    }
}
