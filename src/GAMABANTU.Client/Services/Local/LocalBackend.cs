using System.Text.Json;
using GAMABANTU.Shared;
using Microsoft.JSInterop;

namespace GAMABANTU.Client.Services.Local;

/// <summary>
/// The demo without a server, for design work. One snapshot in localStorage, and <see cref="ISandbox"/> plays the other student.
/// </summary>
public sealed class LocalBackend(IJSRuntime js) :
    IAppEvents, IConnection, IAccountService, IMarketplaceService, IChatService, IPaymentService, INotificationService, IEarningsService, ISupportService, ISandbox
{
    private const string StorageKey = "gamabantu.state.v5";
    internal const string Me = "me";

    private Snapshot data = SeedData.Create();
    private bool clockRuns;

    public event Action? Changed;

    // ------------------------------------------------------------------ lifecycle

    public bool Ready { get; private set; }
    public bool Online => true;
    public Task RetryAsync() => Task.CompletedTask;

    public async Task LoadAsync()
    {
        try
        {
            var json = await js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            if (!string.IsNullOrEmpty(json) && JsonSerializer.Deserialize<Snapshot>(json) is { } saved) data = saved;
            // Data saved before the map existed has only a place name.
            foreach (var t in data.Tasks)
            {
                SeedData.AddPlace(t);
                SeedData.AddFlow(t);
            }
        }
        catch (Exception ex) when (ex is JSException or JsonException)
        {
            data = SeedData.Create();
        }
        Ready = true;
        await RunClocksAsync();
        if (!clockRuns) _ = KeepClocksRunningAsync();
    }

    private async Task KeepClocksRunningAsync()
    {
        clockRuns = true;
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(30));
            await RunClocksAsync();
        }
    }

    /// <summary>Runs every clock that is due and sends the reminders. Any visit does this for all tasks, like the API will.</summary>
    private async Task RunClocksAsync()
    {
        var changed = false;
        foreach (var t in data.Tasks.ToList())
        {
            var requester = t.RequesterId == Me;
            if (TaskFlow.RunClock(t, DateTime.Now) is { } action)
            {
                AfterMove(t, action, t.TaskerId);
                changed = true;
            }
            else if (TaskFlow.ReminderDue(t, DateTime.Now))
            {
                t.RemindedAt = DateTime.Now;
                if (requester && FlowNotices.Reminder(t, PersonOf(t.TaskerId).FirstName) is { } n) AddNotice(n.Text, $"tasks/{t.Id}", n.Kind);
                changed = true;
            }
        }
        if (changed) await CommitAsync();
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

    private async Task<bool> SavedAsync()
    {
        await CommitAsync();
        return true;
    }

    private int NextId() => ++data.LastId;

    private void AddNotice(string text, string href, NoticeKind kind) =>
        data.Notices.Add(new Notice { Id = NextId(), Text = text, Href = href, Kind = kind, At = DateTime.Now });

    private Task NotifyAsync(string text, string href, NoticeKind kind)
    {
        AddNotice(text, href, kind);
        return CommitAsync();
    }

    // ------------------------------------------------------------------ the flow

    /// <summary>Moves a task and does everything that follows from it. Returns the reason when it isn't allowed.</summary>
    private string? Move(TaskItem t, FlowAction action, string by, FlowInput? input = null)
    {
        var tasker = t.TaskerId; // Giving a job back clears it.
        if (TaskFlow.Do(t, action, by, DateTime.Now, input, TestMode) is { } problem) return problem;
        if (action is FlowAction.Report or FlowAction.Answer && input is not null)
        {
            data.Reports.Add(new ProblemReport { Id = NextId(), TaskId = t.Id, FromId = by, Reason = action == FlowAction.Answer ? "Answer" : input.Reason, Details = input.Text.Trim(), Photos = input.PhotoList, At = DateTime.Now });
        }
        if (by != Me) AfterMove(t, action, tasker ?? t.TaskerId);
        else MoveMoney(t, action);
        return null;
    }

    /// <summary>Someone else, support or a clock moved the task: move the money and tell me.</summary>
    private void AfterMove(TaskItem t, FlowAction action, string? tasker)
    {
        MoveMoney(t, action);
        var requester = t.RequesterId == Me;
        if (!requester && tasker != Me) return;
        var other = requester ? tasker is null ? "The Tasker" : PersonOf(tasker).FirstName : PersonOf(t.RequesterId).FirstName;
        if (FlowNotices.For(action, t, requester, other) is not { } n) return;
        var href = requester ? $"tasks/{t.Id}" : t.TaskerId != Me ? "find-jobs" : action == FlowAction.Confirm ? "earnings" : $"jobs/{t.Id}";
        AddNotice(n.Text, href, n.Kind);
    }

    private void MoveMoney(TaskItem t, FlowAction action)
    {
        if (t.Status == JobStatus.Completed && t.TaskerId == Me && action != FlowAction.Report)
        {
            data.Payouts.Add(new Payout { Id = NextId(), Title = t.Title, Amount = t.Price, At = DateTime.Now });
        }
        if (t.Status == JobStatus.Cancelled && t.Money == Money.Refunded && t.RequesterId == Me) AddRefund(t, t.Refund!.Value);
    }

    private void AddRefund(TaskItem t, RefundState state)
    {
        data.Refunds.Add(new Refund { Id = NextId(), TaskId = t.Id, Title = t.Title, Amount = t.Price, State = state, At = DateTime.Now });
        if (state == RefundState.NeedsAccount && data.User?.Payout is not null) SendRefunds();
    }

    /// <summary>Refunds that waited for a bank account can go out now.</summary>
    private void SendRefunds()
    {
        foreach (var r in data.Refunds.Where(r => r.State == RefundState.NeedsAccount)) SetRefund(r, RefundState.OnItsWay);
    }

    private void SetRefund(Refund r, RefundState state)
    {
        r.State = state;
        if (Find(r.TaskId) is { Refund: not null } t) t.Refund = state;
    }

    public async Task<string?> ActAsync(int id, FlowAction action, FlowInput? input = null)
    {
        await RunClocksAsync();
        if (Find(id) is not { } t) return "We can’t find this task.";
        if (Move(t, action, Me, input) is { } problem) return problem;
        await CommitAsync();
        if (action == FlowAction.AskOther) _ = AutoClaimLaterAsync(id);
        return null;
    }

    // ------------------------------------------------------------------ IAccountService

    public UserAccount? User => data.User;
    public bool SignedIn => data.User is not null;

    public string? GoogleClientId => null;
    public bool TestSignIn => true;
    public bool TestMode => true;
    /// <summary>Here the sandbox plays the other person.</summary>
    public string? DemoOther => null;
    public Task<bool> StartDemoAsync() => SignInWithUgmAsync();
    public Task<bool> SwitchDemoAsync() => Task.FromResult(false);
    public Task<bool> SignInWithGoogleAsync(string idToken) => Task.FromResult(false);
    public Task<bool> SignInWithUgmAsync() => SignInAsync("Dimas Pratama", "dimas.pratama@mail.ugm.ac.id");

    public Task<bool> SignInAsync(string name, string email)
    {
        // Demo accounts start with three months of seeded history.
        data.User ??= new UserAccount { JoinedAt = DateTime.Today.AddMonths(-3), Faculty = "UGM student" };
        if (!StudentCards.CanUse(data.User)) data.User.Name = name; // A checked name stays the name on the card.
        data.User.Email = email;
        return SavedAsync();
    }

    public Task GoToSetupAsync(int step)
    {
        if (data.User is null) return Task.CompletedTask;
        data.User.SetupStep = step;
        return CommitAsync();
    }

    public Task<bool> SaveAboutAsync(StartMode mode, IReadOnlyCollection<Category> jobs, IReadOnlyCollection<string> areas)
    {
        if (data.User is null) return Task.FromResult(false);
        (data.User.Mode, data.User.Jobs, data.User.Areas) = (mode, [.. jobs], [.. areas]);
        return SavedAsync();
    }

    public Task<bool> CompleteOnboardingAsync()
    {
        if (data.User is null) return Task.FromResult(false);
        data.User.Onboarded = true;
        return SavedAsync();
    }

    public async Task<CardState> SendCardAsync(CardForm form)
    {
        if (data.User is not { } user || user.Card.State is CardState.Checked or CardState.Waiting || StudentCards.Problem(form, DateTime.Now) is not null) return data.User?.Card.State ?? CardState.None;
        var nim = form.Kind == CardKind.Student ? StudentCards.CleanNim(form.Nim)! : "";
        var why = StudentCards.NeedsSupport(form, user.Name, nim == SeedData.UsedNim);
        user.Card = new() { State = CardState.Waiting, Kind = form.Kind, Name = form.Name.Trim(), Nim = nim, Photo = why is null ? null : form.Photo, Reason = why ?? "", SentAt = DateTime.Now };
        if (why is null) AcceptCard(user);
        await CommitAsync();
        return user.Card.State;
    }

    private static void AcceptCard(UserAccount user)
    {
        var card = user.Card;
        (card.State, card.CheckedAt, card.Photo, card.Reason) = (CardState.Checked, DateTime.Now, null, "");
        user.Faculty = card.Kind == CardKind.Staff ? "UGM staff" : StudentCards.Faculty(card.Nim) ?? "UGM student";
    }

    public IReadOnlyList<SandboxMove> CardMoves => data.User?.Card.State != CardState.Waiting ? [] :
    [
        new("Support: card is fine", () =>
        {
            AcceptCard(data.User!);
            return NotifyAsync("Your student card is checked. You can post and claim now.", "account", NoticeKind.Info);
        }),
        new("Support: say no", () =>
        {
            var card = data.User!.Card;
            (card.State, card.Photo, card.Reason) = (CardState.Refused, null, "The photo is too blurry to read.");
            return NotifyAsync("We couldn’t check your student card. See why and try again.", "student-card", NoticeKind.Info);
        }),
    ];

    public Task<bool> UpdateProfileAsync(string name, StartMode mode, NotificationPrefs prefs)
    {
        if (data.User is null) return Task.FromResult(false);
        data.User.Name = name;
        data.User.Mode = mode;
        data.User.Prefs = prefs;
        return SavedAsync();
    }

    public Task<bool> SavePayoutAccountAsync(PayoutAccount account)
    {
        if (data.User is null) return Task.FromResult(false);
        data.User.Payout = account;
        SendRefunds();
        return SavedAsync();
    }

    public Task<bool> SignOutAsync()
    {
        data.User = null;
        return SavedAsync();
    }

    public async Task<string?> DeleteAccountAsync()
    {
        if (AccountRules.CannotDelete(
            data.Tasks.Any(t => (t.RequesterId == Me || t.TaskerId == Me) && !AccountRules.IsOver(t.Status)),
            data.Refunds.Any(r => r.State != RefundState.Sent), data.Payouts.Any(p => !p.Withdrawn)) is { } problem) return problem;
        data = SeedData.Create(); // Without a user.
        await CommitAsync();
        return null;
    }

    // ------------------------------------------------------------------ IMarketplaceService

    string IMarketplaceService.Me => Me;
    public Task EnsureAsync(int? task = null, string? person = null) => Task.CompletedTask;

    public TaskItem? Find(int id) => data.Tasks.FirstOrDefault(t => t.Id == id);

    public Person PersonOf(string? id)
    {
        if (id is null) return new Person { Name = "Unknown" };
        if (id == Me)
        {
            return new Person
            {
                Id = Me, Name = data.User?.Name ?? "You", Faculty = data.User?.Faculty ?? "UGM student", CardChecked = StudentCards.CanUse(data.User), Year = StudentCards.CanUse(data.User) ? StudentCards.Year(data.User!.Card.Nim) : null,
                JoinedAt = data.User?.JoinedAt ?? DateTime.Today, TasksDone = data.Tasks.Count(t => t.TaskerId == Me && t.Status == JobStatus.Completed),
            };
        }
        return SeedData.People.TryGetValue(id, out var p) ? p : new Person { Id = id, Name = id };
    }

    public bool Knows(string personId) => personId == Me || SeedData.People.ContainsKey(personId);

    public IEnumerable<TaskItem> MyRequests => data.Tasks.Where(t => t.RequesterId == Me).OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt);
    public IEnumerable<TaskItem> MyJobs => data.Tasks.Where(t => t.TaskerId == Me).OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt);
    public IReadOnlyList<string> Blocked => data.Blocked;
    public Task<bool> BlockAsync(string personId, bool block)
    {
        data.Blocked.Remove(personId);
        if (block) data.Blocked.Add(personId);
        return SavedAsync();
    }

    public IEnumerable<TaskItem> OpenJobs => data.Tasks.Where(t => t.Status == JobStatus.Open && t.RequesterId != Me && !data.Blocked.Contains(t.RequesterId)).OrderByDescending(t => t.CreatedAt);

    public IEnumerable<Review> ReviewsOf(string personId) => data.Reviews.Where(r => r.ToId == personId).OrderByDescending(r => r.At);

    public RatingSummary RatingOf(string personId)
    {
        var list = data.Reviews.Where(r => r.ToId == personId).ToList();
        return new RatingSummary(list.Count == 0 ? 0 : list.Average(r => r.Stars), list.Count);
    }

    public Review? MyReviewFor(int taskId) => data.Reviews.FirstOrDefault(r => r.TaskId == taskId && r.FromId == Me);

    public Place? LastPlace => data.LastPlace;

    public async Task<TaskItem?> PostTaskAsync(TaskDraft draft)
    {
        if (!TestMode && !StudentCards.CanUse(data.User)) return null;
        var task = new TaskItem { Id = NextId(), Status = JobStatus.Open, CreatedAt = DateTime.Now, RequesterId = Me };
        Apply(task, draft);
        data.Tasks.Add(task);
        await CommitAsync();
        _ = AutoClaimLaterAsync(task.Id);
        return task;
    }

    public Task<bool> UpdateTaskAsync(int id, TaskDraft draft)
    {
        if (Find(id) is not { } t || t.RequesterId != Me || !TaskRules.CanEdit(t)) return Task.FromResult(false);
        Apply(t, draft);
        t.UpdatedAt = DateTime.Now;
        return SavedAsync();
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
        t.NeededBy = d.NeededBy ?? TaskFlow.Today(DateTime.Now).AddDays(3);
        t.Photos = [.. d.Photos ?? []];
    }

    public async Task<ClaimResult> ClaimAsync(int id)
    {
        if (!TestMode && !StudentCards.CanUse(data.User)) return ClaimResult.NeedsCard;
        await RunClocksAsync();
        if (Find(id) is not { } t) return ClaimResult.NotAvailable;
        if (t.Status == JobStatus.AwaitingPayment) return ClaimResult.Taken;
        if (TestMode) t.PastTaskers.Remove(Me);
        if (t.PastTaskers.Contains(Me)) return ClaimResult.LeftBefore;
        if (!TestMode && data.Tasks.Count(x => x.TaskerId == Me && x.Status == JobStatus.AwaitingPayment) >= TaskFlow.MaxUnpaidClaims) return ClaimResult.TooMany;
        if (t.LosesClaimRace)
        {
            Move(t, FlowAction.Claim, "other");
            await CommitAsync();
            return ClaimResult.Taken;
        }
        if (Move(t, FlowAction.Claim, Me) is not null) return ClaimResult.NotAvailable;
        await CommitAsync();
        return ClaimResult.Claimed;
    }

    public Task<bool> ReviewAsync(int taskId, int stars, string comment)
    {
        if (Find(taskId) is not { } t || !TaskRules.CanReview(t) || MyReviewFor(taskId) is not null) return Task.FromResult(false);
        var to = t.RequesterId == Me ? t.TaskerId : t.TaskerId == Me ? t.RequesterId : null;
        if (to is null) return Task.FromResult(false);
        data.Reviews.Add(new Review { Id = NextId(), TaskId = taskId, FromId = Me, ToId = to, Stars = Math.Clamp(stars, 1, 5), Comment = comment.Trim(), At = DateTime.Now });
        return SavedAsync();
    }

    // ------------------------------------------------------------------ IChatService

    public Task RefreshAsync(int taskId) => Task.CompletedTask;
    public int CountIn(int taskId) => Thread(taskId).Count;

    public IReadOnlyList<ChatMessage> Thread(int taskId) =>
        Find(taskId) is { } t && ChatRules.CanRead(t, Me) ? [.. data.Messages.Where(m => m.TaskId == taskId && m.TaskerId == t.TaskerId).OrderBy(m => m.At)] : [];

    public int UnreadIn(int taskId) => Thread(taskId).Count(m => !m.Read && m.SenderId != Me);

    public async Task<bool> SendAsync(int taskId, string text, string? photo = null)
    {
        if (Find(taskId) is not { } t || !ChatRules.CanRead(t, Me) || !ChatRules.CanWrite(t) || ChatRules.Clean(text, t.Status, photo is not null) is not { } clean) return false;
        if (photo is not null && !ChatRules.CanSendPhoto(t, TestMode)) return false;
        data.Messages.Add(new ChatMessage { Id = NextId(), TaskId = taskId, TaskerId = t.TaskerId!, SenderId = Me, Text = clean, Photo = photo, At = DateTime.Now });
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

    public bool IsMock => true;

    public Task<MockPayment?> FindMockAsync(string id) =>
        Task.FromResult(Session(id) is { } s && Find(s.TaskId) is { } t ? new MockPayment(s.Id, t.Title, s.Amount, s.ExpiresAt, s.Status) : null);

    public async Task<string?> ConfirmMockAsync(string id) =>
        Session(id) is { Status: not CheckoutStatus.Expired } && await SettleCheckoutAsync(id) ? null : "This code doesn’t work any more. Get a new one on the task.";

    public async Task<CheckoutSession?> StartCheckoutAsync(int taskId, PayMethod method, string? bank)
    {
        await RunClocksAsync();
        if (Find(taskId) is not { } t || !TaskFlow.CanStartCheckout(t, Me, DateTime.Now)) return null;
        if (OpenSession(taskId) is { } open) return open;
        var session = new CheckoutSession
        {
            Id = $"GB-{taskId}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            TaskId = taskId, TaskerId = t.TaskerId, Method = method, Bank = method == PayMethod.VirtualAccount ? bank ?? "BCA" : null,
            Amount = t.Price, ExpiresAt = DateTime.Now + Catalog.CheckoutWindow, Status = CheckoutStatus.Pending,
        };
        if (method == PayMethod.VirtualAccount)
        {
            var prefix = session.Bank switch { "BCA" => "3935", "BNI" => "8808", "BRI" => "2626", _ => "8900" };
            session.VaNumber = $"{prefix} 0812 {taskId:0000} {t.Price / 1000 % 10000:0000}";
        }
        data.Checkouts.Add(session);
        t.CheckoutUntil = session.ExpiresAt;
        await CommitAsync();
        return session;
    }

    public CheckoutSession? Session(string id)
    {
        if (data.Checkouts.FirstOrDefault(s => s.Id == id) is not { } s) return null;
        if (s.Status == CheckoutStatus.Pending && DateTime.Now > s.ExpiresAt) s.Status = CheckoutStatus.Expired;
        return s;
    }

    public CheckoutSession? OpenSession(int taskId) =>
        data.Checkouts.Where(s => s.TaskId == taskId && s.TaskerId == Find(taskId)?.TaskerId).Select(s => Session(s.Id)).FirstOrDefault(s => s!.Status == CheckoutStatus.Pending);

    public Task CheckCheckoutAsync(string id) => Task.CompletedTask;

    public async Task<bool> StopCheckoutAsync(string id)
    {
        if (Session(id) is not { Status: CheckoutStatus.Pending } s) return true;
        s.Status = CheckoutStatus.Expired;
        if (Find(s.TaskId) is { } t) t.CheckoutUntil = null;
        await CommitAsync();
        return true;
    }

    public IReadOnlyList<Refund> RefundsWithoutAccount => [.. data.Refunds.Where(r => r.State == RefundState.NeedsAccount)];
    public string? ReceiptFor(int taskId) => null;

    // The demo has nobody in support. The test buttons play it.
    int? ISupportService.Waiting => null;
    Task<SupportInbox?> ISupportService.InboxAsync() => Task.FromResult<SupportInbox?>(null);
    Task<SupportCase?> ISupportService.CaseAsync(int taskId) => Task.FromResult<SupportCase?>(null);
    Task<string?> ISupportService.DecideAsync(int taskId, FlowAction action, string note) => NoSupport;
    Task<string?> ISupportService.DecideCardAsync(string userId, bool ok, string reason) => NoSupport;
    Task<string?> ISupportService.RefundSentAsync(int refundId, string receipt) => NoSupport;
    Task<bool> ISupportService.MarkReportReadAsync(int taskId) => Task.FromResult(false);
    private static Task<string?> NoSupport => Task.FromResult<string?>("The demo has no support.");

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
    public bool CanReset => true;

    private async Task AutoClaimLaterAsync(int id)
    {
        await Task.Delay(TimeSpan.FromSeconds(12));
        await PlayAsync(id, FlowAction.Claim, SomeTasker(id));
    }

    /// <summary>A student who may still claim the task.</summary>
    private string SomeTasker(int id) => new[] { "raka", "salsa", "bayu", "nadia" }.First(p => Find(id)?.PastTaskers.Contains(p) is not true || p == "nadia");

    public async Task<bool> SettleCheckoutAsync(string sessionId)
    {
        if (Session(sessionId) is not { } s || Find(s.TaskId) is not { } t) return false;
        switch (TaskFlow.PaymentArrived(t, s, DateTime.Now))
        {
            case PaymentResult.Ignored:
                return true;
            case PaymentResult.Started:
                AddNotice($"Payment verified for “{t.Title}”. {PersonOf(t.TaskerId).FirstName} can start.", $"tasks/{t.Id}", NoticeKind.Payment);
                break;
            default:
                AddRefund(t, TaskFlow.FirstRefundState(s.Method));
                AddNotice($"Your payment for “{t.Title}” came in too late. {Fmt.Rp(t.Price)} goes back to you.", $"tasks/{t.Id}", NoticeKind.Payment);
                break;
        }
        return await SavedAsync();
    }

    public IReadOnlyList<SandboxMove> MovesFor(int taskId)
    {
        if (Find(taskId) is not { } t) return [];
        var now = DateTime.Now;
        var requester = t.RequesterId == Me;
        var otherId = requester ? t.TaskerId ?? SomeTasker(taskId) : t.RequesterId;
        var other = PersonOf(otherId).FirstName;
        var moves = new List<SandboxMove>();
        foreach (var action in Enum.GetValues<FlowAction>())
        {
            if (TaskFlow.Can(t, action, otherId, now) && !(requester && action == FlowAction.Pay) && t.Status != JobStatus.Completed) moves.Add(new($"{other}: {MoveName(action, t)}", () => PlayAsync(taskId, action, otherId)));
            else if (TaskFlow.Can(t, action, TaskFlow.Support, now)) moves.Add(new($"Support: {MoveName(action, t)}", () => PlayAsync(taskId, action, TaskFlow.Support)));
        }
        if (t.Status == JobStatus.InProgress && t.DoneAt is null && !TaskFlow.IsLate(t, now)) moves.Add(new("The last day is over", () => MakeLateAsync(t)));
        if (TaskFlow.NextClock(t) is { } clock) moves.Add(new("Nobody answers, time runs out", () => PlayAsync(taskId, clock.Action, TaskFlow.Clock)));
        if (requester && t.Status is not (JobStatus.AwaitingPayment or JobStatus.InProgress) && data.Checkouts.LastOrDefault(s => s.TaskId == taskId && s.Status != CheckoutStatus.Paid) is { } old)
            moves.Add(new("The old payment comes in late", () => SettleCheckoutAsync(old.Id)));
        if (data.Refunds.LastOrDefault(r => r.TaskId == taskId && r.State == RefundState.OnItsWay) is { } refund)
            moves.Add(new("The refund arrives", () => { SetRefund(refund, RefundState.Sent); return CommitAsync(); }));
        return moves;
    }

    private static string MoveName(FlowAction action, TaskItem t) => action switch
    {
        FlowAction.Claim => "claims it",
        FlowAction.Pay => "pays",
        FlowAction.GiveBack => "gives it back",
        FlowAction.AskOther => "wants another Tasker",
        FlowAction.Cancel => "cancels",
        FlowAction.Arrive => "types in the arrival code",
        FlowAction.NobodyHere => "says nobody is there",
        FlowAction.ImHere => "says they’re coming",
        FlowAction.Done => t.FixAskedAt is null ? "is done" : "sends the fix",
        FlowAction.GiveUp => "can’t do it",
        FlowAction.AskCancel => "asks to cancel",
        FlowAction.KeepTask => "wants to keep it",
        FlowAction.AgreeCancel => "agrees to cancel",
        FlowAction.RefundLate => "takes the money back",
        FlowAction.MoreTime => "gives more time",
        FlowAction.Confirm => "confirms",
        FlowAction.AskFix => "asks for a fix",
        FlowAction.Report => "reports a problem",
        FlowAction.Answer => "tells their side",
        FlowAction.Solved => "says it’s solved",
        FlowAction.SupportRefund => "refund",
        FlowAction.SupportPay => "pay the Tasker",
        _ => "continue the job",
    };

    private Task MakeLateAsync(TaskItem t)
    {
        t.NeededBy = TaskFlow.Today(DateTime.Now).AddDays(-1);
        return RunClocksAsync();
    }

    private Task PlayAsync(int taskId, FlowAction action, string by)
    {
        if (Find(taskId) is not { } t) return Task.CompletedTask;
        var text = action switch
        {
            FlowAction.Done when t.FixAskedAt is not null => "I fixed it. Sorry about that.",
            FlowAction.Done => "It’s done. Please check.",
            FlowAction.AskFix => "The floor under the desk is still dirty.",
            _ => "This isn’t what we agreed.",
        };
        var input = new FlowInput("Something came up", text, [SeedData.DemoPhoto(action == FlowAction.Done ? "Finished work" : "Photo")], TaskFlow.Today(DateTime.Now).AddDays(2), t.ArrivalCode);
        if (Move(t, action, by, input) is not null) return Task.CompletedTask;
        if (action == FlowAction.Confirm && t.TaskerId == Me)
        {
            data.Reviews.Add(new Review { Id = NextId(), TaskId = t.Id, FromId = t.RequesterId, ToId = Me, Stars = 5, Comment = "Quick and careful. Thank you!", At = DateTime.Now });
        }
        return CommitAsync();
    }

    public Task SimulateReplyAsync(int taskId)
    {
        if (Find(taskId) is not { } t || !ChatRules.CanRead(t, Me) || !ChatRules.CanWrite(t)) return Task.CompletedTask;
        var sender = t.RequesterId == Me ? t.TaskerId! : t.RequesterId;
        data.Messages.Add(new ChatMessage { Id = NextId(), TaskId = taskId, TaskerId = t.TaskerId!, SenderId = sender, Text = "OK, thank you.", At = DateTime.Now });
        return NotifyAsync($"New message from {PersonOf(sender).FirstName} about “{t.Title}”.", $"messages/{taskId}", NoticeKind.Info);
    }

    public Task ResetAsync()
    {
        var user = data.User;
        data = SeedData.Create();
        data.User = user;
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
        public List<CheckoutSession> Checkouts { get; set; } = [];
        public List<Refund> Refunds { get; set; } = [];
        public List<string> Blocked { get; set; } = [];
        public Place? LastPlace { get; set; }
        public int LastId { get; set; }
    }
}
