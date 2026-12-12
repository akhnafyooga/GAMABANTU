using System.Text.Json;
using GAMABANTU.Shared;
using Microsoft.JSInterop;

namespace GAMABANTU.Client.Services.Local;

/// <summary>
/// Browser-only backend for the prototype. Implements every service contract over one snapshot
/// persisted to localStorage, and plays the other side of the marketplace through <see cref="ISandbox"/>.
/// Replace with HTTP implementations of the same interfaces once the API exists.
/// </summary>
public sealed class LocalBackend(IJSRuntime js) :
    IAppEvents, IAccountService, IMarketplaceService, IChatService, IPaymentService, INotificationService, IEarningsService, ISandbox
{
    private const string StorageKey = "gamabantu.state.v5";
    private const string Me = IMarketplaceService.Me;

    private Snapshot data = SeedData.Create();
    private readonly Dictionary<string, CheckoutSession> sessions = [];

    public event Action? Changed;

    // ------------------------------------------------------------------ lifecycle

    public bool Ready { get; private set; }

    public async Task LoadAsync()
    {
        try
        {
            var json = await js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            if (!string.IsNullOrEmpty(json) && JsonSerializer.Deserialize<Snapshot>(json) is { } saved) data = saved;
            // Data saved before the map existed has only a place name.
            foreach (var t in data.Tasks) SeedData.AddPlace(t);
        }
        catch (Exception ex) when (ex is JSException or JsonException)
        {
            data = SeedData.Create();
        }
        Ready = true;
    }

    private async Task CommitAsync()
    {
        Changed?.Invoke();
        try
        {
            await js.InvokeVoidAsync("localStorage.setItem", StorageKey, JsonSerializer.Serialize(data));
        }
        catch (JSException)
        {
            // Storage full or blocked (private mode): keep working in memory.
        }
    }

    private int NextId() => ++data.LastId;

    private Task NotifyAsync(string text, string href, NoticeKind kind)
    {
        data.Notices.Add(new Notice { Id = NextId(), Text = text, Href = href, Kind = kind, At = DateTime.Now });
        return CommitAsync();
    }

    // ------------------------------------------------------------------ IAccountService

    public UserAccount? User => data.User;
    public bool SignedIn => data.User is not null;

    public Task SignInWithUgmAsync() => SignInAsync("Dimas Pratama", "dimas.pratama@mail.ugm.ac.id");

    public Task SignInAsync(string name, string email)
    {
        // Demo accounts start with three months of seeded history.
        data.User ??= new UserAccount { JoinedAt = DateTime.Today.AddMonths(-3), Faculty = "Teknik" };
        data.User.Name = name;
        data.User.Email = email;
        return CommitAsync();
    }

    public Task CompleteOnboardingAsync(StartMode mode)
    {
        if (data.User is null) return Task.CompletedTask;
        data.User.Mode = mode;
        data.User.Onboarded = true;
        return CommitAsync();
    }

    public Task UpdateProfileAsync(string name, StartMode mode, NotificationPrefs prefs)
    {
        if (data.User is null) return Task.CompletedTask;
        data.User.Name = name;
        data.User.Mode = mode;
        data.User.Prefs = prefs;
        return CommitAsync();
    }

    public Task SavePayoutAccountAsync(PayoutAccount account)
    {
        if (data.User is null) return Task.CompletedTask;
        data.User.Payout = account;
        return CommitAsync();
    }

    public Task SignOutAsync()
    {
        data.User = null;
        return CommitAsync();
    }

    // ------------------------------------------------------------------ IMarketplaceService

    public TaskItem? Find(int id) => data.Tasks.FirstOrDefault(t => t.Id == id);

    public Person PersonOf(string? id)
    {
        if (id is null) return new Person { Name = "Unknown" };
        if (id == Me)
        {
            return new Person
            {
                Id = Me, Name = data.User?.Name ?? "You", Faculty = data.User?.Faculty ?? "UGM student",
                JoinedAt = data.User?.JoinedAt ?? DateTime.Today, TasksDone = data.Tasks.Count(t => t.TaskerId == Me && t.Status == JobStatus.Completed),
            };
        }
        return SeedData.People.TryGetValue(id, out var p) ? p : new Person { Id = id, Name = id };
    }

    public IEnumerable<TaskItem> MyRequests => data.Tasks.Where(t => t.RequesterId == Me).OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt);
    public IEnumerable<TaskItem> MyJobs => data.Tasks.Where(t => t.TaskerId == Me).OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt);
    public IEnumerable<TaskItem> OpenJobs => data.Tasks.Where(t => t.Status == JobStatus.Open && t.RequesterId != Me).OrderByDescending(t => t.CreatedAt);

    public IEnumerable<Review> ReviewsOf(string personId) => data.Reviews.Where(r => r.ToId == personId).OrderByDescending(r => r.At);

    public RatingSummary RatingOf(string personId)
    {
        var list = data.Reviews.Where(r => r.ToId == personId).ToList();
        return new RatingSummary(list.Count == 0 ? 0 : list.Average(r => r.Stars), list.Count);
    }

    public Review? MyReviewFor(int taskId) => data.Reviews.FirstOrDefault(r => r.TaskId == taskId && r.FromId == Me);

    public int HeldInEscrow => MyRequests.Where(t => t.Status == JobStatus.InProgress).Sum(t => t.Price);

    public Place? LastPlace => data.LastPlace;

    public async Task<TaskItem> PostTaskAsync(TaskDraft draft)
    {
        var task = new TaskItem { Id = NextId(), Status = JobStatus.Open, CreatedAt = DateTime.Now, RequesterId = Me };
        Apply(task, draft);
        data.Tasks.Add(task);
        await CommitAsync();
        _ = AutoClaimLaterAsync(task.Id);
        return task;
    }

    public Task UpdateTaskAsync(int id, TaskDraft draft)
    {
        if (Find(id) is not { } t || t.RequesterId != Me || !TaskRules.CanEdit(t)) return Task.CompletedTask;
        Apply(t, draft);
        t.UpdatedAt = DateTime.Now;
        return CommitAsync();
    }

    private void Apply(TaskItem t, TaskDraft d)
    {
        t.Title = d.Title.Trim();
        t.Details = d.Details.Trim();
        t.Category = d.Category;
        t.Location = d.Location;
        t.Place = d.Place;
        data.LastPlace = d.Place ?? data.LastPlace;
        t.Price = d.Price;
    }

    public Task CancelAsync(int id, string reason)
    {
        if (Find(id) is not { } t || t.RequesterId != Me || !TaskRules.CanCancel(t)) return Task.CompletedTask;
        t.Status = JobStatus.Cancelled;
        t.CancelReason = reason;
        t.UpdatedAt = DateTime.Now;
        return CommitAsync();
    }

    public async Task<ClaimResult> ClaimAsync(int id)
    {
        if (Find(id) is not { Status: JobStatus.Open } t || t.RequesterId == Me) return ClaimResult.NotAvailable;
        t.UpdatedAt = DateTime.Now;
        t.Status = JobStatus.AwaitingPayment;
        if (t.LosesClaimRace)
        {
            t.TaskerId = "other";
            await CommitAsync();
            return ClaimResult.Taken;
        }
        t.TaskerId = Me;
        await NotifyAsync($"You claimed “{t.Title}”. We’ll tell you when {PersonOf(t.RequesterId).FirstName} has paid.", $"jobs/{t.Id}", NoticeKind.Claim);
        return ClaimResult.Claimed;
    }

    public Task ReleaseAsync(int id, string reason)
    {
        if (Find(id) is not { } t || t.TaskerId != Me || !TaskRules.CanRelease(t)) return Task.CompletedTask;
        // Back to the feed for someone else; the requester hasn't paid anything.
        t.TaskerId = null;
        t.Status = JobStatus.Open;
        t.UpdatedAt = DateTime.Now;
        return CommitAsync();
    }

    public Task SubmitProofAsync(int id, IReadOnlyList<string> photos, string note)
    {
        if (Find(id) is not { } t || t.TaskerId != Me || !TaskRules.CanSubmitProof(t)) return Task.CompletedTask;
        t.ProofPhotos = [.. photos];
        t.ProofNote = note.Trim();
        t.ProofSubmitted = true;
        t.UpdatedAt = DateTime.Now;
        return CommitAsync();
    }

    public Task ConfirmCompletionAsync(int id)
    {
        if (Find(id) is not { } t || t.RequesterId != Me || !TaskRules.CanConfirm(t)) return Task.CompletedTask;
        t.Status = JobStatus.Completed;
        t.CompletedAt = DateTime.Now;
        t.UpdatedAt = DateTime.Now;
        return NotifyAsync($"Payment for “{t.Title}” was released to {PersonOf(t.TaskerId).FirstName}. You can give stars.", $"tasks/{t.Id}", NoticeKind.Payout);
    }

    public Task ReviewAsync(int taskId, int stars, string comment)
    {
        if (Find(taskId) is not { } t || !TaskRules.CanReview(t) || MyReviewFor(taskId) is not null) return Task.CompletedTask;
        var to = t.RequesterId == Me ? t.TaskerId : t.TaskerId == Me ? t.RequesterId : null;
        if (to is null) return Task.CompletedTask;
        data.Reviews.Add(new Review { Id = NextId(), TaskId = taskId, FromId = Me, ToId = to, Stars = Math.Clamp(stars, 1, 5), Comment = comment.Trim(), At = DateTime.Now });
        return CommitAsync();
    }

    public Task ReportProblemAsync(int taskId, string reason, string details)
    {
        if (Find(taskId) is not { } t) return Task.CompletedTask;
        t.ProblemReported = true;
        data.Reports.Add(new ProblemReport { Id = NextId(), TaskId = taskId, Reason = reason, Details = details.Trim(), At = DateTime.Now });
        var href = t.RequesterId == Me ? $"tasks/{t.Id}" : $"jobs/{t.Id}";
        return NotifyAsync($"We saved your report about “{t.Title}”.", href, NoticeKind.Support);
    }

    // ------------------------------------------------------------------ IChatService

    public IReadOnlyList<ChatMessage> Thread(int taskId) =>
        Find(taskId) is { } t && ChatRules.CanRead(t, Me) ? [.. data.Messages.Where(m => m.TaskId == taskId && m.TaskerId == t.TaskerId).OrderBy(m => m.At)] : [];

    public int UnreadIn(int taskId) => Thread(taskId).Count(m => !m.Read && m.SenderId != Me);

    public async Task<bool> SendAsync(int taskId, string text)
    {
        if (Find(taskId) is not { } t || !ChatRules.CanRead(t, Me) || !ChatRules.CanWrite(t) || ChatRules.Clean(text, t.Status) is not { } clean) return false;
        data.Messages.Add(new ChatMessage { Id = NextId(), TaskId = taskId, TaskerId = t.TaskerId!, SenderId = Me, Text = clean, At = DateTime.Now });
        await CommitAsync();
        return true;
    }

    public Task MarkThreadReadAsync(int taskId)
    {
        foreach (var m in Thread(taskId).Where(m => m.SenderId != Me)) m.Read = true;
        foreach (var n in data.Notices.Where(n => n.Href == $"messages/{taskId}")) n.Read = true;
        return CommitAsync();
    }

    // ------------------------------------------------------------------ IPaymentService

    public Task<CheckoutSession> StartCheckoutAsync(int taskId, PayMethod method, string? bank)
    {
        var t = Find(taskId) ?? throw new InvalidOperationException("Task not found.");
        var session = new CheckoutSession
        {
            Id = $"GB-{taskId}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            TaskId = taskId, Method = method, Bank = method == PayMethod.VirtualAccount ? bank ?? "BCA" : null,
            Amount = t.Price, ExpiresAt = DateTime.Now + Catalog.CheckoutWindow, Status = CheckoutStatus.Pending,
        };
        if (method == PayMethod.VirtualAccount)
        {
            var prefix = session.Bank switch { "BCA" => "3935", "BNI" => "8808", "BRI" => "2626", _ => "8900" };
            session.VaNumber = $"{prefix} 0812 {taskId:0000} {t.Price / 1000 % 10000:0000}";
        }
        sessions[session.Id] = session;
        return Task.FromResult(session);
    }

    public CheckoutSession? Session(string id)
    {
        if (!sessions.TryGetValue(id, out var s)) return null;
        if (s.Status == CheckoutStatus.Pending && DateTime.Now > s.ExpiresAt) s.Status = CheckoutStatus.Expired;
        return s;
    }

    // ------------------------------------------------------------------ INotificationService

    public IReadOnlyList<Notice> Notices => data.Notices.OrderByDescending(n => n.At).ToList();
    public int UnreadCount => data.Notices.Count(n => !n.Read);

    public Task MarkReadAsync(int id)
    {
        if (data.Notices.FirstOrDefault(n => n.Id == id) is not { Read: false } n) return Task.CompletedTask;
        n.Read = true;
        return CommitAsync();
    }

    public Task MarkAllReadAsync()
    {
        foreach (var n in data.Notices) n.Read = true;
        return CommitAsync();
    }

    // ------------------------------------------------------------------ IEarningsService

    public IReadOnlyList<Payout> Payouts => data.Payouts.OrderByDescending(p => p.At).ToList();
    public int TotalEarned => data.Payouts.Sum(p => p.Amount);
    public int NotWithdrawn => data.Payouts.Where(p => !p.Withdrawn).Sum(p => p.Amount);

    public async Task<int> WithdrawAllAsync()
    {
        if (data.User?.Payout is null) return 0;
        var amount = NotWithdrawn;
        foreach (var p in data.Payouts) p.Withdrawn = true;
        await CommitAsync();
        return amount;
    }

    // ------------------------------------------------------------------ ISandbox

    public bool Enabled => true;

    private async Task AutoClaimLaterAsync(int id)
    {
        await Task.Delay(TimeSpan.FromSeconds(12));
        await SimulateClaimAsync(id);
    }

    public Task SimulateClaimAsync(int taskId)
    {
        if (Find(taskId) is not { Status: JobStatus.Open } t || t.RequesterId != Me) return Task.CompletedTask;
        t.TaskerId = "raka";
        t.Status = JobStatus.AwaitingPayment;
        t.UpdatedAt = DateTime.Now;
        return NotifyAsync($"Raka claimed “{t.Title}”. Pay {Fmt.Rp(t.Price)} so Raka can start.", $"tasks/{t.Id}", NoticeKind.Claim);
    }

    public Task SettleCheckoutAsync(string sessionId)
    {
        if (Session(sessionId) is not { Status: CheckoutStatus.Pending } s || Find(s.TaskId) is not { Status: JobStatus.AwaitingPayment } t) return Task.CompletedTask;
        s.Status = CheckoutStatus.Paid;
        t.Status = JobStatus.InProgress;
        t.PaidAt = DateTime.Now;
        t.PaidWith = s.Method;
        t.UpdatedAt = DateTime.Now;
        return NotifyAsync($"Payment verified for “{t.Title}”. {PersonOf(t.TaskerId).FirstName} can start.", $"tasks/{t.Id}", NoticeKind.Payment);
    }

    public Task SimulateProofAsync(int taskId)
    {
        if (Find(taskId) is not { Status: JobStatus.InProgress } t || t.ProofSubmitted) return Task.CompletedTask;
        t.ProofSubmitted = true;
        t.ProofNote = "It’s done. Please check the photos.";
        return NotifyAsync($"{PersonOf(t.TaskerId).FirstName} sent photos for “{t.Title}”. Look at them, then confirm the job is done.", $"tasks/{t.Id}", NoticeKind.Proof);
    }

    public Task SimulateReplyAsync(int taskId)
    {
        if (Find(taskId) is not { } t || !ChatRules.CanRead(t, Me) || !ChatRules.CanWrite(t)) return Task.CompletedTask;
        var sender = t.RequesterId == Me ? t.TaskerId! : t.RequesterId;
        data.Messages.Add(new ChatMessage { Id = NextId(), TaskId = taskId, TaskerId = t.TaskerId!, SenderId = sender, Text = "OK, thank you.", At = DateTime.Now });
        return NotifyAsync($"New message from {PersonOf(sender).FirstName} about “{t.Title}”.", $"messages/{taskId}", NoticeKind.Info);
    }

    public Task SimulateRequesterPaidAsync(int taskId)
    {
        if (Find(taskId) is not { Status: JobStatus.AwaitingPayment } t || t.TaskerId != Me) return Task.CompletedTask;
        t.Status = JobStatus.InProgress;
        t.PaidAt = DateTime.Now;
        t.UpdatedAt = DateTime.Now;
        return NotifyAsync($"{PersonOf(t.RequesterId).FirstName} paid {Fmt.Rp(t.Price)} for “{t.Title}”. You can start.", $"jobs/{t.Id}", NoticeKind.Payment);
    }

    public Task SimulateRequesterConfirmedAsync(int taskId)
    {
        if (Find(taskId) is not { Status: JobStatus.InProgress } t || t.TaskerId != Me) return Task.CompletedTask;
        t.Status = JobStatus.Completed;
        t.CompletedAt = DateTime.Now;
        t.UpdatedAt = DateTime.Now;
        data.Payouts.Add(new Payout { Id = NextId(), Title = t.Title, Amount = t.Price, At = DateTime.Now });
        data.Reviews.Add(new Review { Id = NextId(), TaskId = t.Id, FromId = t.RequesterId, ToId = Me, Stars = 5, Comment = "Quick and careful. Thank you!", At = DateTime.Now });
        return NotifyAsync($"{PersonOf(t.RequesterId).FirstName} confirmed “{t.Title}” and left you 5 stars. {Fmt.Rp(t.Price)} is in your earnings.", "earnings", NoticeKind.Payout);
    }

    public Task ResetAsync()
    {
        var user = data.User;
        data = SeedData.Create();
        data.User = user;
        sessions.Clear();
        return CommitAsync();
    }

    // ------------------------------------------------------------------ storage shape

    internal sealed class Snapshot
    {
        public UserAccount? User { get; set; }
        public List<TaskItem> Tasks { get; set; } = [];
        public List<ChatMessage> Messages { get; set; } = [];
        public List<Notice> Notices { get; set; } = [];
        public List<Payout> Payouts { get; set; } = [];
        public List<Review> Reviews { get; set; } = [];
        public List<ProblemReport> Reports { get; set; } = [];
        public Place? LastPlace { get; set; }
        public int LastId { get; set; }
    }
}
