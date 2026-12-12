using System.Text.Json;
using System.Text.Json.Serialization;
using GAMABANTU.Shared;
using Microsoft.JSInterop;

namespace GAMABANTU.Client.Services;

public sealed record LocateResult(string Status, double Lat, double Lng, double Accuracy)
{
    public bool Found => Status == "ok";
    public GeoPoint Point => new(Lat, Lng);
}

public sealed record AddressResult(string? Area, string Address);

/// <summary>The phone's location, the map script and address lookup.</summary>
public sealed class LocationService(IJSRuntime js, HttpClient http)
{
    private Task<IJSObjectReference>? module;

    /// <summary>Where the Tasker is, for distances. Kept in memory only: never saved and never sent.</summary>
    public GeoPoint? Here { get; set; }

    public async Task<IJSObjectReference> MapAsync()
    {
        try
        {
            return await (module ??= js.InvokeAsync<IJSObjectReference>("import", "./js/map.js").AsTask());
        }
        catch (JSException)
        {
            module = null; // Try again next time instead of remembering the failure.
            throw;
        }
    }

    /// <summary>Asks for the location once. Call it only when someone presses a button.</summary>
    public async Task<LocateResult> LocateAsync()
    {
        try
        {
            return await (await MapAsync()).InvokeAsync<LocateResult>("locate");
        }
        catch (JSException)
        {
            return new LocateResult("unavailable", 0, 0, 0);
        }
    }

    /// <summary>The address of a pin from OpenStreetMap, or null when it can't be found.</summary>
    public async Task<AddressResult?> AddressAsync(GeoPoint p, CancellationToken ct)
    {
        try
        {
            var url = FormattableString.Invariant($"https://nominatim.openstreetmap.org/reverse?format=jsonv2&zoom=18&accept-language=id&lat={p.Lat:0.000000}&lon={p.Lng:0.000000}");
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(8));
            var json = await http.GetStringAsync(url, limit.Token);
            return Read(JsonSerializer.Deserialize<Reply>(json)?.Address);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            return null;
        }
    }

    private static AddressResult? Read(Dictionary<string, string>? a)
    {
        if (a is null) return null;
        string? Get(params string[] keys) => keys.Select(k => a.GetValueOrDefault(k)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var road = Get("road", "pedestrian", "footway");
        var street = road is not null && Get("house_number") is { } no ? $"{road} {no}" : road;
        var area = Get("suburb", "hamlet", "neighbourhood", "village");
        var parts = new[] { Get("building", "amenity", "shop"), street, area, Get("county", "city") }.Where(x => x is not null && x != "yes").Distinct();
        var address = string.Join(", ", parts);
        return address.Length == 0 ? null : new AddressResult(Cut(area, PlaceRules.AreaMax), Cut(address, PlaceRules.AddressMax)!);
    }

    private static string? Cut(string? s, int max) => s?.Length > max ? s[..max] : s;

    private sealed record Reply([property: JsonPropertyName("address")] Dictionary<string, string>? Address);
}
