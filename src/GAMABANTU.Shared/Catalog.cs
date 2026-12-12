namespace GAMABANTU.Shared;

/// <summary>Fixed reference data: categories, campus spots, price presets.</summary>
public static class Catalog
{
    public static readonly IReadOnlyList<CategoryInfo> Categories =
    [
        new(Category.Cleaning, "Room cleaning", "Kos rooms, dorms and small apartments.", "img/icons/cat-cleaning.svg", "#fbe8c3", 40_000),
        new(Category.Pets, "Pet grooming", "Bathing, brushing and pet sitting.", "img/icons/cat-pet.svg", "#dfefe5", 50_000),
        new(Category.Delivery, "Delivery", "Laundry, documents, groceries, food.", "img/icons/cat-delivery.svg", "#f2ead3", 15_000),
        new(Category.Tutoring, "Tutoring", "Help with a course.", "img/icons/cat-tutoring.svg", "#eed398", 50_000),
        new(Category.Custom, "Custom", "Anything else.", "img/icons/cat-custom.svg", "#efe9d8", 0),
    ];

    public static CategoryInfo Of(Category c) => Categories.First(x => x.Key == c);

    /// <summary>Known places around UGM: the list to choose from when the map can't be used.</summary>
    public static readonly IReadOnlyList<Spot> Spots =
    [
        new("Pogung Kidul", -7.7606, 110.3745), new("Jl. Kaliurang", -7.7552, 110.3831), new("Sendowo", -7.7723, 110.3702),
        new("Fakultas Teknik", -7.7659, 110.3738), new("Perpustakaan UGM", -7.7689, 110.3777), new("Balairung", -7.7677, 110.3786),
        new("Karangmalang", -7.7716, 110.3850), new("Sekip", -7.7746, 110.3717), new("Asrama Kinanti", -7.7632, 110.3775), new("Fakultas Hukum", -7.7694, 110.3811),
    ];

    public static readonly int[] PricePresets = [25_000, 50_000, 75_000, 100_000];

    public static readonly string[] Banks = ["BCA", "BNI", "BRI", "Mandiri"];

    public const int MinPrice = 10_000;
    public const int MaxPrice = 5_000_000;
    public static readonly TimeSpan CheckoutWindow = TimeSpan.FromMinutes(15);
}

public sealed record Spot(string Name, double Lat, double Lng)
{
    public GeoPoint Point => new(Lat, Lng);
}
