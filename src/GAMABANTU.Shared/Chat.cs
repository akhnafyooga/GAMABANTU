using System.Text.RegularExpressions;

namespace GAMABANTU.Shared;

/// <summary>One message in the chat of a task. A chat belongs to the task and one Tasker, so a new Tasker never sees the old one.</summary>
public sealed class ChatMessage
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string TaskerId { get; set; } = "";
    public string SenderId { get; set; } = "";
    /// <summary>Can be empty when there is a photo.</summary>
    public string Text { get; set; } = "";
    public string? Photo { get; set; }
    public DateTime At { get; set; }
    public bool Read { get; set; }
}

public static partial class ChatRules
{
    public const int MaxLength = 500;
    public const string HiddenNumber = "(phone number hidden)";

    /// <summary>People can write from the claim until the job is done or cancelled.</summary>
    public static bool CanWrite(TaskItem t) => t.TaskerId is not null && t.Status is JobStatus.AwaitingPayment or JobStatus.InProgress or JobStatus.Checking or JobStatus.OnHold;

    /// <summary>One photo per message, once the task is paid. Before that, a photo could show the phone number we hide in the text.</summary>
    public static bool CanSendPhoto(TaskItem t, bool testMode = false) => CanWrite(t) && (testMode || t.Status != JobStatus.AwaitingPayment);

    /// <summary>Only the requester and the current Tasker can open the chat.</summary>
    public static bool CanRead(TaskItem t, string personId) => t.TaskerId is not null && (t.RequesterId == personId || t.TaskerId == personId);

    /// <summary>Trims the text and, before payment, hides phone numbers so the deal stays in the app. Null when there is nothing to send.</summary>
    public static string? Clean(string? text, JobStatus status, bool hasPhoto = false)
    {
        var value = text?.Trim() ?? "";
        if (value.Length > MaxLength || value.Length == 0 && !hasPhoto) return null;
        return status == JobStatus.AwaitingPayment ? PhoneNumber().Replace(value, HiddenNumber) : value;
    }

    // 08…, 8… or +62 8… with spaces, dots or dashes between the digits.
    [GeneratedRegex(@"(?<!\d)(?:\+?62|0)?[\s.-]*8(?:[\s.-]*\d){8,11}(?!\d)")]
    private static partial Regex PhoneNumber();
}
