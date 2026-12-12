using GAMABANTU.Shared;

namespace GAMABANTU.Client.Services;

/// <summary>What the dialog of one action says and asks for.</summary>
public sealed record FlowForm(string Title, string Subtitle, string Button, string Toast)
{
    public string Back { get; init; } = "Not now";
    public bool Danger { get; init; }
    public IReadOnlyList<string> Reasons { get; init; } = [];
    public string? TextLabel { get; init; }
    public string? Placeholder { get; init; }
    public string? PhotoLabel { get; init; }
    public bool AsksDay { get; init; }
    public bool AsksCode { get; init; }
}

public static class FlowForms
{
    private static readonly string[] cancelReasons = ["I don’t need it any more", "I found help somewhere else", "I posted the wrong details", "Something else"];
    private static readonly string[] giveBackReasons = ["My schedule changed", "The job is different from the description", "I can’t reach the requester", "Something else"];
    private static readonly string[] reportReasons = ["The other person didn’t come", "The job isn’t done the way we agreed", "A problem with the money", "I feel unsafe, or they behaved badly", "Something else"];

    /// <summary>Null for small actions that happen right away.</summary>
    public static FlowForm? For(FlowAction action, TaskItem t, string other)
    {
        var price = Fmt.Rp(t.Price);
        return action switch
        {
            FlowAction.Cancel => new("Cancel this task?", t.Status == JobStatus.Open ? "Nobody can claim it after this. You don’t pay anything." : $"{other} won’t do it. You don’t pay anything.", "Yes, cancel", "Task cancelled. You didn’t pay anything.")
            {
                Danger = true, Reasons = cancelReasons, Back = "Keep it",
            },
            FlowAction.AskOther => new("Ask for another Tasker?", $"{other} won’t do it, and other Taskers can claim it. You don’t pay anything.", "Yes, find someone else", "Your task is open again.") { Back = $"Keep {other}" },
            FlowAction.GiveBack => new("Give this job back?", "Other Taskers can claim it. You can’t claim it again.", "Give it back", "You gave the job back.") { Danger = true, Reasons = giveBackReasons, Back = "Keep it" },
            FlowAction.Arrive => new("Type the arrival code", $"Ask {other} for the 4 digits. They show that the right person came.", "Check the code", $"That’s right. We told {other} you’re here.") { AsksCode = true },
            FlowAction.NobodyHere => new("Is nobody there?", $"Add a photo of the place. {other} gets 30 minutes to answer, then support steps in.", $"Tell {other}", $"We told {other} you’re there.") { PhotoLabel = "Add a photo of the place" },
            FlowAction.Done when t.FixAskedAt is not null => new("Is it fixed?", $"Add a photo or write a short note. {other} looks at it next.", "Send the fix", $"Sent. We’ll tell you when {other} confirms.")
            {
                PhotoLabel = "Add a photo of the fix", TextLabel = "Note", Placeholder = "e.g. I cleaned the window again.",
            },
            FlowAction.Done => new("Is the job done?", $"Add a photo or write a short note. {other} looks at it next.", "I’m done", $"Sent. We’ll tell you when {other} confirms.")
            {
                PhotoLabel = "Add a photo of the work", TextLabel = "Note", Placeholder = "e.g. The key is on the desk.",
            },
            FlowAction.GiveUp => new("You can’t do this job?", $"{other} gets all the money back, and you don’t get paid.", "Cancel the job", $"The job is cancelled. {other} gets the money back.") { Danger = true, Back = "I’ll do it" },
            FlowAction.AskCancel => new($"Ask {other} to cancel?", $"If {other} agrees, or doesn’t answer within 24 hours, you get {price} back. If the job is already done, {other} can send the work.", "Ask to cancel", $"We asked {other}.")
            {
                Reasons = cancelReasons, Back = "Keep the task",
            },
            FlowAction.AgreeCancel => new("Agree to cancel?", $"{other} gets all the money back, and you don’t get paid.", "Agree to cancel", "The job is cancelled.") { Danger = true },
            FlowAction.RefundLate => new("Take your money back?", $"The job stops, and {price} goes back to you.", "Refund me", $"The job is cancelled. {price} goes back to you.") { Danger = true },
            FlowAction.MoreTime => new("Give more time", "Choose the new last day.", "Give more time", $"We told {other} about the new day.") { AsksDay = true },
            FlowAction.Confirm => new("Is the job done?", $"{other} gets the money. You can’t undo this.", "Yes, it’s done", $"{price} went to {other}. You can give stars below.") { Back = "Not yet" },
            FlowAction.AskFix => new("What isn’t right?", $"You can ask for a fix once. {other} gets 2 days to answer.", "Ask for a fix", $"We asked {other} to fix it.")
            {
                TextLabel = "What should be fixed", Placeholder = "e.g. The window is still dirty.", PhotoLabel = "Add a photo (optional)",
            },
            FlowAction.Report => new("Report a problem", t.Money == Money.Held ? "The job stops and we keep the money until this is solved." : "Support reads your report. This doesn’t move any money.", "Send report", "Your report is sent.")
            {
                Danger = true, Reasons = reportReasons, TextLabel = "What happened", Placeholder = "e.g. We agreed on 3 pm and nobody came.", PhotoLabel = "Add a photo (optional)",
            },
            FlowAction.Answer => new("Tell your side", "Only support reads this.", "Send", "Support can read your side now.") { TextLabel = "What happened", Placeholder = "e.g. I was there at 3 pm. The door was closed.", PhotoLabel = "Add a photo (optional)" },
            FlowAction.Solved => new("Is it solved?", "The job continues from where it stopped.", "Yes, it’s solved", "The job continues."),
            _ => null,
        };
    }

    public static string DirectToast(FlowAction action, string other) => action switch
    {
        FlowAction.KeepTask => $"We told {other} you want to keep the task.",
        FlowAction.ImHere => $"We told {other} you’re coming.",
        _ => "Done.",
    };
}
