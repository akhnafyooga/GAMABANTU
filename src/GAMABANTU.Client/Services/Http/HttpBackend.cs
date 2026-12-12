using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace GAMABANTU.Client.Services.Http;

/// <summary>
/// The real backend. Keeps one copy of <see cref="AppState"/> in memory, so pages can read without waiting, and asks the
/// API for news every 15 seconds while the tab is visible. A save that is refused shows its reason as a toast.
/// </summary>
public sealed class HttpBackend(HttpClient http, IJSRuntime js, ToastService toasts, NavigationManager nav) :
    IAppEvents, IConnection, IAccountService, IMarketplaceService, IChatService, IPaymentService, INotificationService, IEarningsService, ISupportService, ISandbox
{
    private const string Visitor = "visitor";
    private static readonly TimeSpan Normal = TimeSpan.FromSeconds(15), Soon = TimeSpan.FromSeconds(3);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(), new LocalTime() } };
    private static readonly PropertyInfo[] TaskProperties = [.. typeof(TaskItem).GetProperties().Where(p => p.CanWrite)];

    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<int, TaskItem> tasks = [];
    private Dictionary<string, Person> people = [];
    private AppState state = new(null, [], [], [], [], [], [], [], [], null, false);
    private string? lastAnswer;
    private int? watchedTask;
    private string? watchedPerson;
    private DateTime lastSync;

    public event Action? Changed;

    // ------------------------------------------------------------------ connection

    public bool Ready { get; private set; }
    public bool Online { get; private set; } = true;

    public async Task StartAsync()
    {
        if (!await SyncAsync()) await SyncAsync(); // A sleeping server misses the first call.
        _ = KeepInSyncAsync();
    }

    public Task RetryAsync() => SyncAsync();

    private async Task KeepInSyncAsync()
    {
        while (true)
        {
            await Task.Delay(Soon);
            // Someone who is paying or who lost the connection is waiting for news.
            var every = !Online || state.Checkouts.Any(c => c.Status == CheckoutStatus.Pending && c.ExpiresAt > DateTime.Now) ? Soon : Normal;
            if (DateTime.Now - lastSync < every - TimeSpan.FromMilliseconds(500)) continue;
            try
            {
                if (await js.InvokeAsync<bool>("gbVisible")) await SyncAsync();
            }
            catch (JSException) { }
        }
    }

    /// <summary>Gets everything again. False when the API didn't answer; then the old data stays on screen.</summary>
    private async Task<bool> SyncAsync()
    {
        await gate.WaitAsync();
        try
        {
            var query = string.Join('&', new[] { watchedTask is { } t ? $"task={t}" : null, watchedPerson is { } p ? $"person={Uri.EscapeDataString(p)}" : null }.OfType<string>());
            string answer;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                answer = await http.GetStringAsync($"api/updates?{query}", timeout.Token);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                if (Online) { Online = false; Changed?.Invoke(); }
                return false;
            }
            finally
            {
                lastSync = DateTime.Now;
            }

            var news = !Online || !Ready || answer != lastAnswer;
            Online = true;
            if (!news) return true;
            var next = JsonSerializer.Deserialize<AppState>(answer, Json)!;
            if (state.User is not null && next.User is null && !signingOut)
            {
                nav.NavigateTo($"login?ended=true&returnUrl={Uri.EscapeDataString(nav.ToBaseRelativePath(nav.Uri))}", forceLoad: true);
                return true;
            }
            (lastAnswer, state, Ready) = (answer, next, true);
            people = state.People.ToDictionary(x => x.Id);
            Merge(state.Tasks);
            Changed?.Invoke();
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Pages hold on to a task while it is open on screen, so the same object gets the new values.</summary>
    private void Merge(List<TaskItem> fresh)
    {
        var ids = fresh.Select(t => t.Id).ToHashSet();
        foreach (var old in tasks.Values.Where(t => !ids.Contains(t.Id)).ToList())
        {
            tasks.Remove(old.Id);
            (old.Status, old.TaskerId) = (JobStatus.AwaitingPayment, ""); // Someone else has it now.
        }
        foreach (var t in fresh)
        {
            if (!tasks.TryGetValue(t.Id, out var known)) tasks[t.Id] = t;
            else foreach (var p in TaskProperties) p.SetValue(known, p.GetValue(t));
        }
    }

    // ------------------------------------------------------------------ saving

    private sealed record Refusal(string? Code, string Text);
    private sealed record ProblemBody(string? Title, string? Detail);

    /// <summary>Sends a change and then gets the new state. Null when it worked.</summary>
    private async Task<Refusal?> SendAsync(HttpMethod method, string url, object? body = null, Func<HttpContent, Task>? read = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body, body.GetType(), options: Json) };
            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                if (read is not null) await read(response.Content);
                await SyncAsync();
                return null;
            }
            var reason = await ReasonAsync(response);
            // The other person may have been faster: show the new version next to the reason.
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound) await SyncAsync();
            return new(reason?.Title, reason?.Detail ?? "Something went wrong on our side. Nothing was saved. Try again.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return new(null, "We can’t reach GAMABANTU. Check your internet and try again.");
        }
    }

    private static async Task<ProblemBody?> ReasonAsync(HttpResponseMessage response)
    {
        try
        {
            return JsonSerializer.Deserialize<ProblemBody>(await response.Content.ReadAsStringAsync(), Json);
        }
        catch (JsonException)
        {
            // Without a reason, 401 means the session ended.
            return response.StatusCode == HttpStatusCode.Unauthorized ? new(null, "You were signed out. Log in again.") : null;
        }
    }

    private async Task<bool> SaveAsync(HttpMethod method, string url, object? body = null)
    {
        if (await SendAsync(method, url, body) is not { } no) return true;
        toasts.Show(no.Text, isError: true);
        return false;
    }

    // ------------------------------------------------------------------ IAccountService

    private bool signingOut;

    public UserAccount? User => state.User;
    public bool SignedIn => state.User is not null;

    public string? GoogleClientId => state.GoogleClientId;
    public bool TestSignIn => state.TestTools;
    public bool TestMode => state.TestMode;
    public string? DemoOther => state.DemoOther;
    public Task<bool> StartDemoAsync() => SaveAsync(HttpMethod.Post, "api/auth/demo");
    public Task<bool> SwitchDemoAsync() => SaveAsync(HttpMethod.Post, "api/auth/demo/switch");

    public Task<bool> SignInWithGoogleAsync(string idToken) => SaveAsync(HttpMethod.Post, "api/auth/ugm", new UgmSignInRequest(idToken));

    /// <summary>The test version signs in a demo student.</summary>
    public Task<bool> SignInWithUgmAsync() => SignInAsync("Dimas Pratama", "dimas.pratama@mail.ugm.ac.id");

    public Task<bool> SignInAsync(string name, string email) => SaveAsync(HttpMethod.Post, "api/auth/dev", new DevSignInRequest(name, email));

    public async Task GoToSetupAsync(int step)
    {
        if (User is null) return;
        User.SetupStep = step;
        await SendAsync(HttpMethod.Put, "api/me/setup", new SetupRequest(step)); // Only a bookmark. Nothing is lost without it.
    }

    public Task<bool> SaveAboutAsync(StartMode mode, IReadOnlyCollection<Category> jobs, IReadOnlyCollection<string> areas) =>
        SaveAsync(HttpMethod.Put, "api/me/about", new AboutRequest(mode, [.. jobs], [.. areas]));

    public Task<bool> CompleteOnboardingAsync() => SaveAsync(HttpMethod.Put, "api/me/setup", new SetupRequest(4, Done: true));

    public async Task<CardState> SendCardAsync(CardForm form)
    {
        await SaveAsync(HttpMethod.Post, "api/me/student-card", form);
        return User?.Card.State ?? CardState.None;
    }

    public Task<bool> UpdateProfileAsync(string name, StartMode mode, NotificationPrefs prefs) => SaveAsync(HttpMethod.Put, "api/me", new ProfileRequest(name, mode, prefs));
    public Task<bool> SavePayoutAccountAsync(PayoutAccount account) => SaveAsync(HttpMethod.Put, "api/me/payout-account", account);

    public async Task<bool> SignOutAsync()
    {
        signingOut = true;
        var ok = await SaveAsync(HttpMethod.Post, "api/auth/logout");
        signingOut = false;
        return ok;
    }

    public async Task<string?> DeleteAccountAsync()
    {
        signingOut = true;
        var no = await SendAsync(HttpMethod.Delete, "api/me");
        signingOut = false;
        return no?.Text;
    }

    // ------------------------------------------------------------------ IMarketplaceService

    public string Me => User?.Id ?? Visitor;

    public async Task EnsureAsync(int? task = null, string? person = null)
    {
        if (task is { } id && !tasks.ContainsKey(id)) watchedTask = id;
        else if (person is not null && !people.ContainsKey(person)) watchedPerson = person;
        else return;
        await SyncAsync();
    }

    public TaskItem? Find(int id) => tasks.GetValueOrDefault(id);
    public Person PersonOf(string? id) => id is not null && people.TryGetValue(id, out var p) ? p : new Person { Id = id ?? "", Name = "UGM student", JoinedAt = DateTime.Today };

    public bool Knows(string personId) => people.ContainsKey(personId);

    public IReadOnlyList<string> Blocked => state.Blocked ?? [];
    public Task<bool> BlockAsync(string personId, bool block) =>
        SaveAsync(block ? HttpMethod.Post : HttpMethod.Delete, $"api/people/{Uri.EscapeDataString(personId)}/block");

    public IEnumerable<TaskItem> MyRequests => tasks.Values.Where(t => t.RequesterId == Me).OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt);
    public IEnumerable<TaskItem> MyJobs => tasks.Values.Where(t => t.TaskerId == Me).OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt);
    public IEnumerable<TaskItem> OpenJobs => tasks.Values.Where(t => t.Status == JobStatus.Open && t.RequesterId != Me).OrderByDescending(t => t.CreatedAt);

    public IEnumerable<Review> ReviewsOf(string personId) => state.Reviews.Where(r => r.ToId == personId);

    public RatingSummary RatingOf(string personId)
    {
        var list = ReviewsOf(personId).ToList();
        return new RatingSummary(list.Count == 0 ? 0 : list.Average(r => r.Stars), list.Count);
    }

    public Review? MyReviewFor(int taskId) => state.Reviews.FirstOrDefault(r => r.TaskId == taskId && r.FromId == Me);
    public Place? LastPlace => state.LastPlace;

    public async Task<TaskItem?> PostTaskAsync(TaskDraft draft)
    {
        var id = 0;
        var no = await SendAsync(HttpMethod.Post, "api/tasks", draft, async content => id = (await content.ReadFromJsonAsync<TaskItem>(Json))!.Id);
        if (no is null) return Find(id) ?? new TaskItem { Id = id };
        toasts.Show(no.Text, isError: true);
        return null;
    }

    public Task<bool> UpdateTaskAsync(int id, TaskDraft draft) => SaveAsync(HttpMethod.Put, $"api/tasks/{id}", draft);

    public async Task<ClaimResult> ClaimAsync(int id)
    {
        if (await SendAsync(HttpMethod.Post, $"api/tasks/{id}/claim") is not { } no) return ClaimResult.Claimed;
        if (Enum.TryParse<ClaimResult>(no.Code, out var result)) return result;
        toasts.Show(no.Text, isError: true);
        return ClaimResult.Failed;
    }

    public async Task<string?> ActAsync(int id, FlowAction action, FlowInput? input = null) =>
        (await SendAsync(HttpMethod.Post, $"api/tasks/{id}/actions", new ActionRequest(action, input)))?.Text;

    public Task<bool> ReviewAsync(int taskId, int stars, string comment) => SaveAsync(HttpMethod.Post, $"api/tasks/{taskId}/reviews", new ReviewRequest(stars, comment));

    // ------------------------------------------------------------------ IChatService

    private readonly Dictionary<int, List<ChatMessage>> threads = [];

    /// <summary>Never the messages of an earlier Tasker.</summary>
    public IReadOnlyList<ChatMessage> Thread(int taskId) =>
        Find(taskId)?.TaskerId is { } tasker && threads.GetValueOrDefault(taskId) is { } all ? [.. all.Where(m => m.TaskerId == tasker)] : [];
    public int CountIn(int taskId) => state.Chats.FirstOrDefault(c => c.TaskId == taskId)?.Count ?? 0;

    public int UnreadIn(int taskId) =>
        Math.Max(state.Chats.FirstOrDefault(c => c.TaskId == taskId)?.Unread ?? 0, Thread(taskId).Count(m => !m.Read && m.SenderId != Me));

    public async Task RefreshAsync(int taskId)
    {
        try
        {
            if (!await js.InvokeAsync<bool>("gbVisible")) return;
            var fresh = (await http.GetFromJsonAsync<List<ChatMessage>>($"api/tasks/{taskId}/messages", Json))!;
            var known = Thread(taskId);
            if (threads.ContainsKey(taskId) && fresh.Count == known.Count && fresh.LastOrDefault()?.Id == known.LastOrDefault()?.Id) return;
            threads[taskId] = fresh;
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JSException) { } // The next try is seconds away.
    }

    public async Task<bool> SendAsync(int taskId, string text, string? photo = null)
    {
        var no = await SendAsync(HttpMethod.Post, $"api/tasks/{taskId}/messages", new MessageRequest(text, photo), async content =>
        {
            var sent = (await content.ReadFromJsonAsync<ChatMessage>(Json))!;
            var thread = Thread(taskId);
            if (thread.All(m => m.Id != sent.Id)) threads[taskId] = [.. thread, sent];
            Changed?.Invoke();
        });
        if (no is not null) toasts.Show(no.Text, isError: true);
        return no is null;
    }

    public async Task MarkThreadReadAsync(int taskId)
    {
        foreach (var m in Thread(taskId)) m.Read = true;
        var count = Math.Max(CountIn(taskId), Thread(taskId).Count);
        state.Chats.RemoveAll(c => c.TaskId == taskId);
        state.Chats.Add(new(taskId, count, 0));
        foreach (var n in state.Notices.Where(n => n.Href == $"messages/{taskId}")) n.Read = true;
        Changed?.Invoke();
        await SendAsync(HttpMethod.Post, $"api/tasks/{taskId}/messages/read");
    }

    // ------------------------------------------------------------------ IPaymentService

    public bool IsMock => state.MockPayments;

    public async Task<MockPayment?> FindMockAsync(string id)
    {
        try
        {
            return await http.GetFromJsonAsync<MockPayment>($"api/pay/{Uri.EscapeDataString(id)}", Json);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            return null;
        }
    }

    public async Task<string?> ConfirmMockAsync(string id) => (await SendAsync(HttpMethod.Post, $"api/pay/{Uri.EscapeDataString(id)}"))?.Text;

    public async Task<CheckoutSession?> StartCheckoutAsync(int taskId, PayMethod method, string? bank)
    {
        CheckoutSession? session = null;
        var no = await SendAsync(HttpMethod.Post, $"api/tasks/{taskId}/checkout", new CheckoutRequest(method, bank), async content => session = await content.ReadFromJsonAsync<CheckoutSession>(Json));
        if (no is not null) toasts.Show(no.Text, isError: true);
        return session;
    }

    public CheckoutSession? Session(string id)
    {
        if (state.Checkouts.FirstOrDefault(s => s.Id == id) is not { } s) return null;
        if (s.Status == CheckoutStatus.Pending && DateTime.Now > s.ExpiresAt) s.Status = CheckoutStatus.Expired;
        return s;
    }

    public CheckoutSession? OpenSession(int taskId) =>
        state.Checkouts.Where(s => s.TaskId == taskId && s.TaskerId == Find(taskId)?.TaskerId).Select(s => Session(s.Id)).FirstOrDefault(s => s!.Status == CheckoutStatus.Pending);

    public async Task CheckCheckoutAsync(string id)
    {
        if (state.Checkouts.FirstOrDefault(s => s.Id == id) is not { } s || s.Status == CheckoutStatus.Paid) return;
        try
        {
            var news = await http.GetFromJsonAsync<CheckoutSession>($"api/tasks/{s.TaskId}/checkout/{id}", Json);
            if (news!.Status != s.Status) await SyncAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // It asks again in a few seconds.
        }
    }

    public Task<bool> StopCheckoutAsync(string id) =>
        Session(id) is { Status: CheckoutStatus.Pending } s ? SaveAsync(HttpMethod.Post, $"api/tasks/{s.TaskId}/checkout/stop") : Task.FromResult(true);

    public IReadOnlyList<Refund> RefundsWithoutAccount => [.. state.Refunds.Where(r => r.State == RefundState.NeedsAccount)];
    public string? ReceiptFor(int taskId) => state.Refunds.FirstOrDefault(r => r.TaskId == taskId && r.Receipt is not null)?.Receipt;

    // ------------------------------------------------------------------ INotificationService

    public IReadOnlyList<Notice> Notices => state.Notices;
    public int UnreadCount => state.Notices.Count(n => !n.Read);

    public async Task MarkReadAsync(int id)
    {
        if (state.Notices.FirstOrDefault(n => n.Id == id) is not { Read: false } n) return;
        n.Read = true;
        Changed?.Invoke();
        await SendAsync(HttpMethod.Post, $"api/me/notices/{id}/read");
    }

    public async Task MarkAllReadAsync()
    {
        foreach (var n in state.Notices) n.Read = true;
        Changed?.Invoke();
        await SendAsync(HttpMethod.Post, "api/me/notices/read");
    }

    // ------------------------------------------------------------------ IEarningsService

    public IReadOnlyList<Payout> Payouts => state.Payouts;
    public int TotalEarned => state.Payouts.Sum(p => p.Amount);
    public int NotWithdrawn => state.Payouts.Where(p => !p.Withdrawn).Sum(p => p.Amount);

    public async Task<int> WithdrawAllAsync()
    {
        var amount = 0;
        var no = await SendAsync(HttpMethod.Post, "api/earnings/withdraw", null, async content => amount = (await content.ReadFromJsonAsync<WithdrawReply>(Json))!.Amount);
        if (no is not null) toasts.Show(no.Text, isError: true);
        return amount;
    }

    // ------------------------------------------------------------------ ISupportService

    public int? Waiting => state.SupportWaiting;

    public Task<SupportInbox?> InboxAsync() => GetAsync<SupportInbox>("api/support");
    public Task<SupportCase?> CaseAsync(int taskId) => GetAsync<SupportCase>($"api/support/tasks/{taskId}");

    public async Task<string?> DecideAsync(int taskId, FlowAction action, string note) =>
        (await SendAsync(HttpMethod.Post, $"api/support/tasks/{taskId}/decide", new SupportDecision(action, note)))?.Text;
    public async Task<string?> DecideCardAsync(string userId, bool ok, string reason) =>
        (await SendAsync(HttpMethod.Post, $"api/support/cards/{userId}/decide", new SupportCardDecision(ok, reason)))?.Text;
    public async Task<string?> RefundSentAsync(int refundId, string receipt) =>
        (await SendAsync(HttpMethod.Post, $"api/support/refunds/{refundId}/sent", new RefundSentRequest(receipt)))?.Text;
    public Task<bool> MarkReportReadAsync(int taskId) => SaveAsync(HttpMethod.Post, $"api/support/tasks/{taskId}/read");

    private async Task<T?> GetAsync<T>(string url) where T : class
    {
        try { return await http.GetFromJsonAsync<T>(url, Json); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { return null; }
    }

    // ------------------------------------------------------------------ ISandbox: only what another real person can't do

    public bool Enabled => state.TestTools || state.DemoOther is not null;
    public bool CanReset => false;
    public Task ResetAsync() => Task.CompletedTask;
    public Task SimulateReplyAsync(int taskId) => Task.CompletedTask;
    public Task<bool> SettleCheckoutAsync(string sessionId) => SaveAsync(HttpMethod.Post, $"api/dev/checkouts/{sessionId}/paid");

    public IReadOnlyList<SandboxMove> MovesFor(int taskId)
    {
        if (Find(taskId) is not { } t) return [];
        var moves = new List<SandboxMove>();
        void Add(string label, string move) => moves.Add(new(label, () => SaveAsync(HttpMethod.Post, $"api/dev/tasks/{taskId}/{move}")));
        foreach (var (action, label) in new[] { (FlowAction.SupportRefund, "refund"), (FlowAction.SupportPay, "pay the Tasker"), (FlowAction.SupportContinue, "continue the job") })
            if (TaskFlow.Can(t, action, TaskFlow.Support, DateTime.Now)) Add($"Support: {label}", action.ToString());
        if (t.Status == JobStatus.InProgress && t.DoneAt is null && !TaskFlow.IsLate(t, DateTime.Now)) Add("The last day is over", "late");
        if (TaskFlow.NextClock(t) is not null) Add("Nobody answers, time runs out", "clock");
        if (t.Refund == RefundState.OnItsWay && t.RequesterId == Me) Add("The refund arrives", "refunded");
        return moves;
    }

    public IReadOnlyList<SandboxMove> CardMoves => User?.Card.State != CardState.Waiting ? [] :
    [
        new("Support: card is fine", () => SaveAsync(HttpMethod.Post, "api/dev/card", new CardDecision(true))),
        new("Support: say no", () => SaveAsync(HttpMethod.Post, "api/dev/card", new CardDecision(false))),
    ];

    /// <summary>The API speaks UTC. Pages show the time on this device.</summary>
    private sealed class LocalTime : JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.GetDateTime().ToLocalTime();
        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToUniversalTime());
    }
}
