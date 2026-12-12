using GAMABANTU.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace GAMABANTU.Client.Components;

/// <summary>Opens and closes a map from js/map.js, and remembers when it couldn't load.</summary>
public abstract class MapBase<T> : ComponentBase, IAsyncDisposable where T : MapBase<T>
{
    [Inject] protected LocationService Location { get; set; } = default!;

    protected ElementReference Box;
    protected IJSObjectReference? Map { get; private set; }
    protected bool Failed { get; private set; }
    private DotNetObjectReference<T>? self;
    private bool closed;

    protected async Task OpenAsync(string kind, params object?[] args)
    {
        try
        {
            self ??= DotNetObjectReference.Create((T)this);
            var module = await Location.MapAsync();
            var map = await module.InvokeAsync<IJSObjectReference>(kind, [Box, .. args, self]);
            if (closed) await CloseAsync(map);
            else Map = map;
        }
        catch (JSException)
        {
            if (!closed) MapFailed();
        }
    }

    [JSInvokable]
    public void MapFailed()
    {
        Failed = true;
        StateHasChanged();
    }

    private static async Task CloseAsync(IJSObjectReference map)
    {
        try
        {
            await map.InvokeVoidAsync("close");
            await map.DisposeAsync();
        }
        catch (JSException) { }
    }

    public virtual async ValueTask DisposeAsync()
    {
        closed = true;
        if (Map is not null) await CloseAsync(Map);
        self?.Dispose();
        GC.SuppressFinalize(this);
    }
}
