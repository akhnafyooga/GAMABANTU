using GAMABANTU.Shared;

namespace GAMABANTU.Api.Data;

/// <summary>Test mode: every visitor can get two people of their own and switch between them, to try both sides of a task.
/// Real people and other visitors never see their tasks. Deleted after two days by <see cref="Storage.OldDemos"/>.</summary>
public static class DemoAccounts
{
    public const string Prefix = "demo-";
    public const int MostAtOnce = 1000;
    public static readonly TimeSpan Kept = TimeSpan.FromDays(2);

    public static bool Is(string? userId) => userId?.StartsWith(Prefix, StringComparison.Ordinal) is true;

    /// <summary>The start of both ids: "demo-1a2b…-". Null for real people.</summary>
    public static string? PairOf(string? userId) => Is(userId) ? userId![..(userId!.LastIndexOf('-') + 1)] : null;

    public static string? OtherOf(string? userId) => PairOf(userId) is { } pair ? pair + (userId!.EndsWith('a') ? 'b' : 'a') : null;

    /// <summary>A demo person only meets the other half of their own pair.</summary>
    public static bool Apart(string? a, string? b) => PairOf(a) != PairOf(b);

    /// <summary>Adds the two people and a few open tasks on both sides. Returns the first person.</summary>
    public static UserEntity Add(AppDbContext db)
    {
        var (pair, now) = ($"{Prefix}{Guid.NewGuid():N}-", DateTime.UtcNow);
        UserEntity Person(char half, string name, string faculty) => new()
        {
            Id = pair + half, Name = name, Faculty = faculty, Email = $"{pair}{half}@demo.invalid", JoinedAt = now, Onboarded = true, SetupStep = 4,
            CardState = CardState.Checked, CardName = name, CardSentAt = now, CardCheckedAt = now,
        };
        var (dimas, nadia) = (Person('a', "Dimas Demo", "Teknik"), Person('b', "Nadia Demo", "Hukum"));
        db.Users.AddRange(dimas, nadia);

        void Task(UserEntity by, string title, string details, Category category, string spot, int price, int minutesAgo)
        {
            var s = Catalog.Spots.First(x => x.Name == spot);
            db.Tasks.Add(new TaskEntity
            {
                Requester = by, RequesterId = by.Id, Title = title, Details = details, Category = category, Location = s.Name, Place = new Place(s.Lat, s.Lng, s.Name, s.Name),
                Price = price, Status = JobStatus.Open, CreatedAt = now.AddMinutes(-minutesAgo), NeededBy = TaskFlow.Today(now).AddDays(3),
            });
        }
        Task(dimas, "Clean my kos room", "Sweep, mop and tidy a 3 × 4 m room. Cleaning supplies are there.", Category.Cleaning, "Pogung Kidul", 75_000, 40);
        Task(dimas, "Buy lunch from the Teknik canteen", "Two portions of nasi ayam geprek. I pay for the food separately.", Category.Delivery, "Fakultas Teknik", 15_000, 12);
        Task(nadia, "Deliver documents to the Faculty of Law", "One sealed envelope from my kos in Sekip to the admin office.", Category.Delivery, "Sekip", 20_000, 25);
        Task(nadia, "Statistics study buddy", "Help with hypothesis testing exercises, 2 hours.", Category.Tutoring, "Balairung", 70_000, 8);
        return dimas;
    }
}
