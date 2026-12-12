using GAMABANTU.Client.Services;
using Microsoft.AspNetCore.Components;

namespace GAMABANTU.Client.Components;

/// <summary>Base for pages and components that render app data: re-renders whenever the backend changes.</summary>
public abstract class AppComponent : ComponentBase, IDisposable
{
    [Inject] protected IAppEvents Events { get; set; } = default!;
    [Inject] protected IAccountService Account { get; set; } = default!;
    [Inject] protected IMarketplaceService Market { get; set; } = default!;
    [Inject] protected IChatService Chat { get; set; } = default!;
    [Inject] protected IPaymentService Payments { get; set; } = default!;
    [Inject] protected INotificationService Notifications { get; set; } = default!;
    [Inject] protected IEarningsService Earnings { get; set; } = default!;
    [Inject] protected ISandbox Sandbox { get; set; } = default!;
    [Inject] protected ToastService Toasts { get; set; } = default!;
    [Inject] protected NavigationManager Nav { get; set; } = default!;

    protected const string Me = IMarketplaceService.Me;

    protected override void OnInitialized() => Events.Changed += OnChanged;

    private void OnChanged() => InvokeAsync(StateHasChanged);

    /// <summary>Sends signed-out visitors to log in (or unfinished accounts to onboarding) and back here afterwards. True when redirected.</summary>
    protected bool RequireSignIn()
    {
        if (Account.User is { Onboarded: true }) return false;
        var here = Uri.EscapeDataString(Nav.ToBaseRelativePath(Nav.Uri));
        Nav.NavigateTo(Account.SignedIn ? $"onboarding?returnUrl={here}" : $"login?returnUrl={here}", replace: true);
        return true;
    }

    public virtual void Dispose()
    {
        Events.Changed -= OnChanged;
        GC.SuppressFinalize(this);
    }
}
