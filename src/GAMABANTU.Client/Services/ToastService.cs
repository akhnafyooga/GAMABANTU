namespace GAMABANTU.Client.Services;

public sealed record Toast(int Id, string Text, bool IsError);

/// <summary>Short confirmations shown at the bottom of the screen (e.g. "Payment released to Bayu.").</summary>
public sealed class ToastService
{
    private int nextId;
    private readonly List<Toast> toasts = [];

    public IReadOnlyList<Toast> Items => toasts;
    public event Action? Changed;

    public void Show(string text, bool isError = false)
    {
        var toast = new Toast(++nextId, text, isError);
        toasts.Add(toast);
        Changed?.Invoke();
        _ = DismissLater(toast);
    }

    public void Dismiss(int id)
    {
        toasts.RemoveAll(t => t.Id == id);
        Changed?.Invoke();
    }

    private async Task DismissLater(Toast toast)
    {
        await Task.Delay(4200);
        Dismiss(toast.Id);
    }
}
