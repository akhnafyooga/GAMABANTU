namespace GAMABANTU.Client.Navigation;

/// <summary>One destination in the web navigation (dropdowns and mobile menu).</summary>
public sealed record NavItem(string Title, string Description, string Href, string Icon);

/// <summary>A dropdown group, shown as a pill in the desktop menu and a section in the mobile menu.</summary>
public sealed record NavGroup(string Key, string Trigger, string Heading, IReadOnlyList<NavItem> Items);

/// <summary>Navigation structure from the "New Design" Figma page (Landing + webnav).</summary>
public static class SiteMap
{
    private static readonly NavItem LogIn = new("Log In", "Continue with your UGM account.", "login", "img/icons/menu-login.svg");
    private static readonly NavItem Account = new("My Account", "Profile, WhatsApp number and notifications.", "account", "img/icons/menu-login.svg");

    public static IReadOnlyList<NavGroup> For(bool signedIn) =>
    [
        new("requester", "Post a Task", "Get help",
        [
            new("Post a Task", "Describe what you need and set a price.", "post-task", "img/icons/menu-request.svg"),
            new("My Posts", "See which tasks are claimed or complete.", "my-posts", "img/icons/menu-list.svg"),
            new("How Payments Work", "Pay once a Tasker claims your job.", "how-payments-work", "img/icons/menu-pay.svg"),
        ]),
        new("tasker", "Find Jobs", "Find work",
        [
            new("Find Jobs", "Browse jobs around campus.", "find-jobs", "img/icons/menu-search.svg"),
            new("My Active Jobs", "Track the jobs you have claimed.", "my-jobs", "img/icons/menu-jobs.svg"),
            new("Earnings", "Track your earnings and payouts.", "earnings", "img/icons/menu-earn.svg"),
        ]),
        new("guide", "Guide", "Explore GAMABANTU",
        [
            new("How It Works", "See how a task goes from posted to paid.", "#how-it-works", "img/icons/menu-guide.svg"),
            new("Help / FAQ", "Get help with payments and chat.", "help", "img/icons/menu-help.svg"),
            signedIn ? Account : LogIn,
        ]),
    ];
}
