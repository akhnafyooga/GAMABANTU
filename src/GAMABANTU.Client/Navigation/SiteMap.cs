namespace GAMABANTU.Client.Navigation;

/// <summary>One destination in the web navigation (dropdowns and mobile menu).</summary>
public sealed record NavItem(string Title, string Description, string Href, string Icon);

/// <summary>A dropdown group, shown as a pill in the desktop menu and a section in the mobile menu.</summary>
public sealed record NavGroup(string Key, string Trigger, string Heading, IReadOnlyList<NavItem> Items);

/// <summary>Navigation structure from the "New Design" Figma page (Landing + webnav).</summary>
public static class SiteMap
{
    private static readonly NavItem LogIn = new("Log in", "Use your UGM email.", "login", "img/icons/menu-login.svg");
    private static readonly NavItem Account = new("My Account", "Your name, number and bank account.", "account", "img/icons/menu-login.svg");

    public static IReadOnlyList<NavGroup> For(bool signedIn) =>
    [
        new("requester", "Post a task", "Get help",
        [
            new("Post a task", "Write what you need and what you will pay.", "post-task", "img/icons/menu-request.svg"),
            new("My tasks", "See what is happening with your tasks.", "my-posts", "img/icons/menu-list.svg"),
            new("How paying works", "When you pay and who keeps the money.", "how-payments-work", "img/icons/menu-pay.svg"),
        ]),
        new("tasker", "Find jobs", "Find work",
        [
            new("Find jobs", "See jobs around UGM.", "find-jobs", "img/icons/menu-search.svg"),
            new("My jobs", "See the jobs you claimed.", "my-jobs", "img/icons/menu-jobs.svg"),
            new("Earnings", "See the money you earned.", "earnings", "img/icons/menu-earn.svg"),
        ]),
        new("guide", "Help", "Help",
        [
            new("How it works", "The four steps of a task.", "#how-it-works", "img/icons/menu-guide.svg"),
            new("Help", "Answers to common questions.", "help", "img/icons/menu-help.svg"),
            signedIn ? Account : LogIn,
        ]),
    ];
}
