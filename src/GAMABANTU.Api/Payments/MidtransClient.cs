using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GAMABANTU.Shared;

namespace GAMABANTU.Api.Payments;

/// <summary>Midtrans doesn't answer, or not in a way we can use. Nothing is known about the payment.</summary>
public sealed class PaymentsDownException(string message, Exception? inner = null) : Exception(message, inner)
{
    public const string Sorry = "Payments are down right now. Your task is still claimed. Try again in a few minutes.";
}

/// <summary>What Midtrans says about one payment.</summary>
public sealed class MidtransAnswer
{
    [JsonPropertyName("status_code")] public string StatusCode { get; set; } = "";
    [JsonPropertyName("status_message")] public string? Message { get; set; }
    [JsonPropertyName("order_id")] public string? OrderId { get; set; }
    [JsonPropertyName("gross_amount")] public string? GrossAmount { get; set; }
    [JsonPropertyName("transaction_status")] public string? Status { get; set; }
    [JsonPropertyName("fraud_status")] public string? Fraud { get; set; }
    [JsonPropertyName("signature_key")] public string? Signature { get; set; }
    [JsonPropertyName("actions")] public List<MidtransAction>? Actions { get; set; }
    [JsonPropertyName("va_numbers")] public List<MidtransAccount>? Accounts { get; set; }
    [JsonPropertyName("biller_code")] public string? BillerCode { get; set; }
    [JsonPropertyName("bill_key")] public string? BillKey { get; set; }

    [JsonIgnore] public bool Paid => StatusCode == "200" && Status is "settlement" && Fraud is null or "" or "accept";
    [JsonIgnore] public bool Refunded => Status == "refund";
    [JsonIgnore] public bool Over => Status is "expire" or "cancel" or "deny" or "failure";
    [JsonIgnore] public bool Unknown => StatusCode == "404";

    public bool Matches(CheckoutSession s) =>
        OrderId == s.Id && decimal.TryParse(GrossAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) && amount == s.Amount;
}

public sealed record MidtransAction([property: JsonPropertyName("name")] string? Name, [property: JsonPropertyName("url")] string? Url);
public sealed record MidtransAccount([property: JsonPropertyName("va_number")] string? Number);

/// <summary>Talks to the Midtrans sandbox. It sends the task number and the price, nothing about the person.</summary>
public sealed class MidtransClient
{
    public const string Sandbox = "https://api.sandbox.midtrans.com";
    private readonly HttpClient http;
    private readonly string signatureKey;

    /// <summary>False until a server key is set.</summary>
    public bool Enabled { get; }

    public MidtransClient(HttpClient http, IConfiguration config)
    {
        this.http = http;
        var serverKey = config["Midtrans:ServerKey"] ?? "";
        Enabled = serverKey.Length > 0;
        signatureKey = config["Midtrans:SignatureKey"] is { Length: > 0 } key ? key : serverKey;
        http.BaseAddress = new Uri(AddressFrom(config) + "/v2/");
        http.Timeout = TimeSpan.FromSeconds(10);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(serverKey + ":")));
        http.DefaultRequestHeaders.Accept.Add(new("application/json"));
    }

    /// <summary>Only the sandbox. Withdrawing is simulated, so the app must never take real money.</summary>
    public static string AddressFrom(IConfiguration config)
    {
        var url = config["Midtrans:BaseUrl"] is { Length: > 0 } set ? set.TrimEnd('/') : Sandbox;
        return url == Sandbox ? url : throw new InvalidOperationException($"Midtrans:BaseUrl must be {Sandbox}. Withdrawing is only simulated, so real payments are off.");
    }

    /// <summary>Starts a payment and fills in what the person needs to pay: a QR image or an account number.</summary>
    public async Task StartAsync(CheckoutSession s, CancellationToken ct)
    {
        var mandiri = s is { Method: PayMethod.VirtualAccount, Bank: "Mandiri" };
        var body = new Dictionary<string, object>
        {
            ["payment_type"] = s.Method == PayMethod.Qris ? "qris" : mandiri ? "echannel" : "bank_transfer",
            ["transaction_details"] = new { order_id = s.Id, gross_amount = s.Amount },
            ["custom_expiry"] = new { expiry_duration = (int)Catalog.CheckoutWindow.TotalMinutes, unit = "minute" },
        };
        if (s.Method == PayMethod.Qris) body["qris"] = new { acquirer = "gopay" };
        else if (mandiri) body["echannel"] = new { bill_info1 = "Payment for:", bill_info2 = $"GAMABANTU task {s.TaskId}" };
        else body["bank_transfer"] = new { bank = s.Bank!.ToLowerInvariant() };

        var answer = await SendAsync(HttpMethod.Post, "charge", body, ct);
        s.QrUrl = answer.Actions?.FirstOrDefault(a => a.Name == "generate-qr-code")?.Url;
        (s.VaNumber, s.BillerCode) = mandiri ? (answer.BillKey, answer.BillerCode) : (answer.Accounts?.FirstOrDefault()?.Number, null);
        var complete = s.Method == PayMethod.Qris ? s.QrUrl?.StartsWith("https://") == true : s.VaNumber is { Length: > 0 } && (!mandiri || s.BillerCode is { Length: > 0 });
        if (answer.StatusCode != "201" || !complete) throw new PaymentsDownException($"Midtrans didn't start the payment: {answer.StatusCode} {answer.Message}");
    }

    public Task<MidtransAnswer> AskAsync(string orderId, CancellationToken ct) => SendAsync(HttpMethod.Get, $"{Uri.EscapeDataString(orderId)}/status", null, ct);

    public Task<MidtransAnswer> ExpireAsync(string orderId, CancellationToken ct) => SendAsync(HttpMethod.Post, $"{Uri.EscapeDataString(orderId)}/expire", null, ct);

    /// <summary>The same key every time, so asking twice can't send the money twice.</summary>
    public Task<MidtransAnswer> RefundAsync(string orderId, int amount, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, $"{Uri.EscapeDataString(orderId)}/refund", new { refund_key = $"refund-{orderId}", amount, reason = "Task cancelled" }, ct);

    /// <summary>Did this message really come from Midtrans?</summary>
    public bool IsSigned(MidtransAnswer m)
    {
        if (!Enabled || m.Signature is not { Length: > 0 } signature) return false;
        var expected = Convert.ToHexStringLower(SHA512.HashData(Encoding.UTF8.GetBytes($"{m.OrderId}{m.StatusCode}{m.GrossAmount}{signatureKey}")));
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature.ToLowerInvariant()));
    }

    private async Task<MidtransAnswer> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
            using var response = await http.SendAsync(request, ct);
            var answer = JsonSerializer.Deserialize<MidtransAnswer>(await response.Content.ReadAsStringAsync(ct));
            // Midtrans often answers 200 and puts the real code in the text.
            if (answer is not { StatusCode.Length: > 0 } || answer.StatusCode[0] == '5' || answer.StatusCode is "401" or "429" || response.StatusCode >= HttpStatusCode.InternalServerError)
                throw new PaymentsDownException($"Midtrans answered {(int)response.StatusCode} {answer?.StatusCode} {answer?.Message}");
            return answer;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new PaymentsDownException("Midtrans didn't answer.", e);
        }
    }
}
