namespace GAMABANTU.Client.Services;

public sealed record Toast(int Id, string Text, bool IsError, bool Leaving = false);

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
        var i = toasts.FindIndex(t => t.Id == id);
        if (i < 0 || toasts[i].Leaving) return;
        toasts[i] = toasts[i] with { Leaving = true };
        Changed?.Invoke();
        _ = RemoveAfterAnimation(id);
    }

    private async Task RemoveAfterAnimation(int id)
    {
        await Task.Delay(160);
        toasts.RemoveAll(t => t.Id == id);
        Changed?.Invoke();
    }

    private async Task DismissLater(Toast toast)
    {
        await Task.Delay(4200);
        Dismiss(toast.Id);
    }
}
