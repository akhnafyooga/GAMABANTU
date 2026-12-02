namespace GAMABANTU.Shared;

/// <summary>Fixed reference data: categories, campus spots, price presets.</summary>
public static class Catalog
{
    public static readonly IReadOnlyList<CategoryInfo> Categories =
    [
        new(Category.Cleaning, "Room Cleaning", "Kos rooms, dorms, and small apartments.", "img/icons/cat-cleaning.svg", "#fbe8c3", 40_000),
        new(Category.Pets, "Pet Grooming", "Bathing, brushing, and pet sitting.", "img/icons/cat-pet.svg", "#dfefe5", 50_000),
        new(Category.Delivery, "Delivery", "Laundry, documents, groceries, food.", "img/icons/cat-delivery.svg", "#f2ead3", 15_000),
        new(Category.Tutoring, "Tutoring", "Course help from senior students.", "img/icons/cat-tutoring.svg", "#eed398", 50_000),
        new(Category.Custom, "Custom", "Anything else you need a hand with.", "img/icons/cat-custom.svg", "#efe9d8", 0),
    ];

    public static CategoryInfo Of(Category c) => Categories.First(x => x.Key == c);

    /// <summary>Pinnable spots on the campus map (x/y in a 600×320 viewBox).</summary>
    public static readonly IReadOnlyList<(string Name, int X, int Y)> Spots =
    [
        ("Pogung Kidul", 92, 52), ("Jl. Kaliurang", 300, 34), ("Sendowo", 520, 62),
        ("Fakultas Teknik", 170, 132), ("Perpustakaan UGM", 360, 120), ("Balairung", 268, 196),
        ("Karangmalang", 488, 214), ("Sekip", 96, 262), ("Asrama Kinanti", 520, 286), ("Fakultas Hukum", 262, 288),
    ];

    public static readonly int[] PricePresets = [25_000, 50_000, 75_000, 100_000];

    public static readonly string[] Banks = ["BCA", "BNI", "BRI", "Mandiri"];

    public const int MinPrice = 10_000;
    public const int MaxPrice = 5_000_000;
    public static readonly TimeSpan CheckoutWindow = TimeSpan.FromMinutes(15);
}
