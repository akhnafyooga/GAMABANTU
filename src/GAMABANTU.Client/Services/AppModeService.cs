using GAMABANTU.Shared;

namespace GAMABANTU.Client.Services;

/// <summary>The two app modes from the Figma Role Switcher.</summary>
public enum AppMode { Requester, Tasker }

/// <summary>
/// UI-only state for the signed-in app chrome (header Role Switcher and mobile bottom nav).
/// The mode follows the route: Requester screens set Requester, Tasker screens set Tasker,
/// shared screens (notifications, account, help) keep the last mode.
/// </summary>
public sealed class AppModeService
{
    private static readonly string[] RequesterRoutes = ["dashboard", "post-task", "my-posts", "tasks/"];
    private static readonly string[] TaskerRoutes = ["find-jobs", "jobs/", "my-jobs", "earnings"];

    /// <summary>Routes that keep the public landing navbar even when signed in.</summary>
    private static readonly string[] PublicRoutes = ["", "login", "signup", "onboarding", "about", "privacy", "terms", "not-found"];

    public AppMode Mode { get; private set; } = AppMode.Requester;

    public event Action? Changed;

    public static string HomeOf(AppMode mode) => mode == AppMode.Requester ? "dashboard" : "find-jobs";

    public string Home => HomeOf(Mode);

    /// <summary>Start in the mode the user picked during onboarding.</summary>
    public void Seed(StartMode start)
    {
        if (start == StartMode.Tasker && Mode != AppMode.Tasker) Set(AppMode.Tasker);
    }

    public void Set(AppMode mode)
    {
        if (Mode == mode) return;
        Mode = mode;
        Changed?.Invoke();
    }

    /// <param name="path">Base-relative path without query, e.g. "tasks/3".</param>
    public void SyncWithPath(string path)
    {
        if (RequesterRoutes.Any(r => Matches(path, r))) Set(AppMode.Requester);
        else if (TaskerRoutes.Any(r => Matches(path, r))) Set(AppMode.Tasker);
    }

    public static bool IsPublic(string path) => PublicRoutes.Contains(path.TrimEnd('/'));

    public static string PathOf(string baseRelative)
    {
        var p = baseRelative;
        var cut = p.IndexOfAny(['?', '#']);
        return cut >= 0 ? p[..cut] : p;
    }

    private static bool Matches(string path, string route) =>
        route.EndsWith('/') ? path.StartsWith(route) : path == route || path.StartsWith(route + "/");
}
