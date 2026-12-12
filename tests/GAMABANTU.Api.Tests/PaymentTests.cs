using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GAMABANTU.Api.Payments;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GAMABANTU.Api.Tests;

/// <summary>The API with payments on, against a stand-in for Midtrans.</summary>
public sealed class PaymentApiFactory : ApiFactory
{
    public override FakeMidtrans Midtrans { get; } = new();
}

public sealed class PaymentTests(PaymentApiFactory factory) : IClassFixture<PaymentApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private FakeMidtrans Midtrans => factory.Midtrans;

    private static async Task OkAsync(Task<HttpResponseMessage> call)
    {
        var r = await call;
        Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync(Ct)}");
    }

    private static Task<HttpResponseMessage> ActAsync(HttpClient c, int id, FlowAction action, FlowInput? input = null) => c.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(action, input));
    private static async Task<AppState> StateAsync(HttpClient c) => await c.GetJsonAsync<AppState>("/api/updates");
    private static async Task<TaskItem> TaskAsync(HttpClient c, int id) => (await StateAsync(c)).Tasks.Single(t => t.Id == id);

    private async Task<(HttpClient Requester, HttpClient Tasker, int Id)> ClaimedAsync()
    {
        var (requester, tasker) = (await factory.StudentAsync(), await factory.StudentAsync());
        var draft = new TaskDraft("Carry a desk to Sekip", "One small desk from my kos to a friend's place.", Category.Custom, "", 35_000, new Place(-7.76812, 110.37345, "Sekip", "Jl. Sekip 12", ""));
        var id = (await (await requester.PostJsonAsync("/api/tasks", draft)).ReadAsync<TaskItem>()).Id;
        await OkAsync(tasker.PostAsync($"/api/tasks/{id}/claim", null, Ct));
        return (requester, tasker, id);
    }

    private static async Task<CheckoutSession> StartAsync(HttpClient c, int id, PayMethod method = PayMethod.Qris, string? bank = null)
    {
        var r = await c.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(method, bank));
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync(Ct));
        return await r.ReadAsync<CheckoutSession>();
    }

    /// <summary>What the worker does. The waiting times are moved out of the way first.</summary>
    private async Task WorkAsync()
    {
        await factory.WithDbAsync(async db =>
        {
            await db.Checkouts.ExecuteUpdateAsync(s => s.SetProperty(c => c.CheckedAt, (DateTime?)null), Ct);
            await db.Refunds.ExecuteUpdateAsync(s => s.SetProperty(r => r.NextTry, (DateTime?)null), Ct);
        });
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentService>().RunDueAsync(Ct);
    }

    private async Task<(HttpClient Requester, HttpClient Tasker, int Id, string Order)> PaidAsync(PayMethod method = PayMethod.Qris)
    {
        var (requester, tasker, id) = await ClaimedAsync();
        var order = (await StartAsync(requester, id, method)).Id;
        Midtrans.Pay(order);
        await OkAsync(factory.CreateClient().PostAsJsonAsync("/api/payments/webhook", Midtrans.Message(order), Ct));
        Assert.Equal(JobStatus.InProgress, (await TaskAsync(requester, id)).Status);
        return (requester, tasker, id, order);
    }

    [Theory]
    [InlineData(PayMethod.Qris, null)]
    [InlineData(PayMethod.VirtualAccount, "BNI")]
    [InlineData(PayMethod.VirtualAccount, "Mandiri")]
    public async Task Starting_shows_what_to_pay_and_opening_again_shows_the_same(PayMethod method, string? bank)
    {
        var (requester, _, id) = await ClaimedAsync();
        var s = await StartAsync(requester, id, method, bank);
        Assert.True(s.ByMidtrans);
        Assert.Equal(method == PayMethod.Qris, s.QrUrl is not null);
        Assert.Equal(method == PayMethod.VirtualAccount, s.VaNumber is not null);
        Assert.Equal(bank == "Mandiri", s.BillerCode is not null);
        Assert.Equal(s.Id, (await StartAsync(requester, id, method, bank)).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostAsync($"/api/dev/checkouts/{s.Id}/paid", null, Ct)).StatusCode); // No pretending here.
        Assert.Equal(JobStatus.AwaitingPayment, (await TaskAsync(requester, id)).Status);
    }

    [Fact]
    public async Task A_message_from_Midtrans_starts_the_job_once()
    {
        var (requester, tasker, id, order) = await PaidAsync();
        await OkAsync(factory.CreateClient().PostAsJsonAsync("/api/payments/webhook", Midtrans.Message(order), Ct));
        var state = await StateAsync(requester);
        Assert.Empty(state.Refunds);
        Assert.Single(state.Notices, n => n.Text.StartsWith("Payment verified"));
        Assert.Equal(Money.Held, (await TaskAsync(tasker, id)).Money);
    }

    [Fact]
    public async Task A_message_that_lies_changes_nothing()
    {
        var (requester, _, id) = await ClaimedAsync();
        var order = (await StartAsync(requester, id)).Id;
        var visitor = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.PostAsJsonAsync("/api/payments/webhook", Midtrans.Message(order, key: "wrong"), Ct)).StatusCode);
        await OkAsync(visitor.PostAsJsonAsync("/api/payments/webhook", Midtrans.Message(order, status: "settlement"), Ct)); // Signed, but Midtrans itself says "pending".
        Assert.Equal(JobStatus.AwaitingPayment, (await TaskAsync(requester, id)).Status);

        Midtrans.Pay(order, amount: 1_000);
        await OkAsync(visitor.PostAsJsonAsync("/api/payments/webhook", Midtrans.Message(order), Ct));
        Assert.Equal(JobStatus.AwaitingPayment, (await TaskAsync(requester, id)).Status);
    }

    [Fact]
    public async Task Without_a_message_asking_finds_the_payment_and_only_the_payer_can_ask()
    {
        var (requester, tasker, id) = await ClaimedAsync();
        var order = (await StartAsync(requester, id)).Id;
        var url = $"/api/tasks/{id}/checkout/{order}";
        Assert.Equal(CheckoutStatus.Pending, (await requester.GetJsonAsync<CheckoutSession>(url)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await tasker.GetAsync(url, Ct)).StatusCode);

        Midtrans.Pay(order);
        Assert.Equal(CheckoutStatus.Pending, (await requester.GetJsonAsync<CheckoutSession>(url)).Status); // We asked a moment ago.
        await WorkAsync();
        Assert.Equal(CheckoutStatus.Paid, (await requester.GetJsonAsync<CheckoutSession>(url)).Status);
        Assert.Equal(JobStatus.InProgress, (await TaskAsync(requester, id)).Status);
    }

    [Fact]
    public async Task When_Midtrans_is_down_the_task_stays_claimed()
    {
        var (requester, _, id) = await ClaimedAsync();
        Midtrans.Down = true;
        try
        {
            var r = await requester.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(PayMethod.Qris, null));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
            Assert.Contains("Payments are down", await r.Content.ReadAsStringAsync(Ct));
        }
        finally
        {
            Midtrans.Down = false;
        }
        Assert.Equal(JobStatus.AwaitingPayment, (await TaskAsync(requester, id)).Status);
        await StartAsync(requester, id);
    }

    [Fact]
    public async Task Paying_another_way_stops_the_first_code()
    {
        var (requester, _, id) = await ClaimedAsync();
        var first = await StartAsync(requester, id);
        await OkAsync(requester.PostAsync($"/api/tasks/{id}/checkout/stop", null, Ct));
        Assert.Equal("expire", Midtrans.Orders[first.Id].Status);
        Assert.NotEqual(first.Id, (await StartAsync(requester, id, PayMethod.VirtualAccount, "BCA")).Id);
    }

    [Fact]
    public async Task Cancelling_a_task_that_was_just_paid_is_too_late()
    {
        var (requester, _, id) = await ClaimedAsync();
        var order = (await StartAsync(requester, id)).Id;
        Midtrans.Pay(order);
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(requester, id, FlowAction.Cancel, new("I found help elsewhere"))).StatusCode);
        Assert.Equal(JobStatus.InProgress, (await TaskAsync(requester, id)).Status);
    }

    [Fact]
    public async Task Money_that_comes_in_after_a_cancel_goes_back_once()
    {
        var (requester, _, id) = await ClaimedAsync();
        var order = (await StartAsync(requester, id)).Id;
        Midtrans.Down = true; // We can't stop the code, so someone can still pay.
        await OkAsync(ActAsync(requester, id, FlowAction.Cancel, new("I found help elsewhere")));
        Midtrans.Down = false;
        Midtrans.Pay(order);

        var messages = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => factory.CreateClient().PostAsJsonAsync("/api/payments/webhook", Midtrans.Message(order), Ct)));
        Assert.Contains(messages, m => m.IsSuccessStatusCode);
        Assert.Equal(35_000, Assert.Single((await StateAsync(requester)).Refunds).Amount);
        await WorkAsync();
        Assert.Equal(RefundState.Sent, Assert.Single((await StateAsync(requester)).Refunds).State);
        Assert.Equal(1, Midtrans.Orders[order].TimesRefunded);
    }

    [Fact]
    public async Task A_late_answer_still_counts_before_the_task_closes()
    {
        var (requester, _, id) = await ClaimedAsync();
        var order = (await StartAsync(requester, id)).Id;
        Midtrans.Pay(order);
        var past = DateTime.UtcNow.AddMinutes(-5);
        await factory.WithDbAsync(async db =>
        {
            await db.Tasks.Where(t => t.Id == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.ClaimedAt, DateTime.UtcNow.AddDays(-2)).SetProperty(t => t.CheckoutUntil, past).SetProperty(t => t.DueAt, past), Ct);
            await db.Checkouts.Where(c => c.Id == order).ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAt, past), Ct);
        });
        Assert.Equal(JobStatus.AwaitingPayment, (await TaskAsync(requester, id)).Status); // Due, but it waits for Midtrans.
        await WorkAsync();
        Assert.Equal(JobStatus.InProgress, (await TaskAsync(requester, id)).Status);
    }

    [Fact]
    public async Task A_QRIS_refund_goes_out_by_itself_and_waits_while_Midtrans_is_down()
    {
        var (requester, tasker, id, order) = await PaidAsync();
        await OkAsync(ActAsync(tasker, id, FlowAction.GiveUp));
        Midtrans.Down = true;
        await WorkAsync();
        Midtrans.Down = false;
        Assert.Equal(RefundState.OnItsWay, (await TaskAsync(requester, id)).Refund);

        Midtrans.Orders[order].LoseRefundAnswer = true; // It works, but we never hear back.
        await WorkAsync();
        Assert.Equal(RefundState.OnItsWay, (await TaskAsync(requester, id)).Refund);
        await WorkAsync();
        Assert.Equal(RefundState.Sent, (await TaskAsync(requester, id)).Refund);
        await WorkAsync();
        Assert.Equal(1, Midtrans.Orders[order].TimesRefunded);
        Assert.Single((await StateAsync(requester)).Notices, n => n.Text.Contains("back the way you paid"));
    }

    [Fact]
    public async Task A_refused_refund_ends_at_support()
    {
        var (requester, tasker, id, order) = await PaidAsync();
        Midtrans.Orders[order].RefuseRefund = true;
        await OkAsync(ActAsync(tasker, id, FlowAction.GiveUp));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(RefundState.OnItsWay, (await TaskAsync(requester, id)).Refund);
            await WorkAsync();
        }
        Assert.Equal(RefundState.NeedsAccount, (await TaskAsync(requester, id)).Refund);

        await OkAsync(requester.PutJsonAsync("/api/me/payout-account", new PayoutAccount { Bank = "BCA", AccountNumber = "1234567890", AccountName = "Test Student" }));
        var support = await factory.SignInAsync("support@ugm.ac.id", "Sari Support");
        Assert.Contains((await support.GetJsonAsync<SupportInbox>("/api/support")).Refunds, r => r.TaskId == id);
    }

    [Fact]
    public async Task A_bank_transfer_is_never_sent_back_through_Midtrans()
    {
        var (requester, tasker, id, order) = await PaidAsync(PayMethod.VirtualAccount);
        await OkAsync(ActAsync(tasker, id, FlowAction.GiveUp));
        await WorkAsync();
        Assert.Equal(RefundState.NeedsAccount, (await TaskAsync(requester, id)).Refund);
        Assert.Equal(0, Midtrans.Orders[order].TimesRefunded);
    }
}

/// <summary>Behaves like the Midtrans sandbox as far as we use it.</summary>
public sealed class FakeMidtrans : HttpMessageHandler
{
    public const string ServerKey = "test-server", SignatureKey = "test-signature";

    public sealed class Order
    {
        public required string Id { get; init; }
        public int Amount { get; set; }
        public string Status { get; set; } = "pending";
        public bool RefuseRefund { get; set; }
        public bool LoseRefundAnswer { get; set; }
        public int TimesRefunded { get; set; }
    }

    public System.Collections.Concurrent.ConcurrentDictionary<string, Order> Orders { get; } = [];
    public bool Down { get; set; }

    public void Pay(string id, int? amount = null)
    {
        Orders[id].Status = "settlement";
        Orders[id].Amount = amount ?? Orders[id].Amount;
    }

    public Dictionary<string, string> Message(string id, string key = SignatureKey, string? status = null)
    {
        var o = Orders[id];
        var (code, amount) = ((status ?? o.Status) == "settlement" ? "200" : "201", $"{o.Amount}.00");
        return new()
        {
            ["order_id"] = id, ["status_code"] = code, ["gross_amount"] = amount, ["transaction_status"] = status ?? o.Status,
            ["signature_key"] = Convert.ToHexStringLower(SHA512.HashData(Encoding.UTF8.GetBytes(id + code + amount + key))),
        };
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("down");
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(ServerKey + ":")), request.Headers.Authorization!.ToString());
        Assert.Equal("api.sandbox.midtrans.com", request.RequestUri!.Host);
        var path = request.RequestUri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries); // v2, order, what
        var body = request.Content is null ? default : JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct)).RootElement;
        if (path[1] == "charge") return Start(body);
        if (!Orders.TryGetValue(path[2 - 1], out var o)) return Answer(new() { ["status_code"] = "404", ["status_message"] = "Transaction doesn't exist." });
        lock (o)
        {
            switch (path[2])
            {
                case "expire":
                    if (o.Status != "pending") return Answer(Facts(o, "412"));
                    o.Status = "expire";
                    return Answer(Facts(o, "407"));
                case "refund":
                    Assert.Equal($"refund-{o.Id}", body.GetProperty("refund_key").GetString());
                    if (o.Status == "refund") return Answer(Facts(o, "406"));
                    if (o.RefuseRefund || o.Status != "settlement") return Answer(Facts(o, "412"));
                    (o.Status, o.TimesRefunded) = ("refund", o.TimesRefunded + 1);
                    return o.LoseRefundAnswer ? throw new HttpRequestException("lost") : Answer(Facts(o, "200"));
                default:
                    return Answer(Facts(o, o.Status == "pending" ? "201" : o.Status == "expire" ? "407" : "200"));
            }
        }
    }

    private HttpResponseMessage Start(JsonElement body)
    {
        var details = body.GetProperty("transaction_details");
        var o = new Order { Id = details.GetProperty("order_id").GetString()!, Amount = details.GetProperty("gross_amount").GetInt32() };
        Assert.True(o.Id.Length <= 50);
        Assert.Equal(15, body.GetProperty("custom_expiry").GetProperty("expiry_duration").GetInt32());
        Orders[o.Id] = o;
        var facts = Facts(o, "201");
        switch (body.GetProperty("payment_type").GetString())
        {
            case "qris":
                facts["actions"] = new[] { new { name = "generate-qr-code", method = "GET", url = "https://api.sandbox.midtrans.com/v2/qris/x/qr-code" } };
                break;
            case "echannel":
                (facts["biller_code"], facts["bill_key"]) = ("70012", "990000000260");
                break;
            default:
                facts["va_numbers"] = new[] { new { bank = body.GetProperty("bank_transfer").GetProperty("bank").GetString(), va_number = "8578000000111111" } };
                break;
        }
        return Answer(facts);
    }

    private static Dictionary<string, object> Facts(Order o, string code) =>
        new() { ["status_code"] = code, ["order_id"] = o.Id, ["gross_amount"] = $"{o.Amount}.00", ["transaction_status"] = o.Status, ["fraud_status"] = "accept" };

    private static HttpResponseMessage Answer(Dictionary<string, object> facts) => new(HttpStatusCode.OK) { Content = JsonContent.Create(facts) };
}
