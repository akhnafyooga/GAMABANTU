using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Data;

/// <summary>Demo marketplace for local development, the same data the client sandbox shows.</summary>
public static class DevSeed
{
    public const string DemoUserId = "dimas";

    public static async Task RunAsync(AppDbContext db)
    {
        if (await db.Users.AnyAsync()) return;

        var now = DateTime.UtcNow;
        UserEntity U(string id, string name, string faculty, string nim, DateTime joined) => new()
        {
            Id = id, Name = name, Faculty = faculty, JoinedAt = joined, Onboarded = true,
            CardState = CardState.Checked, CardName = name, CardNim = nim, Nim = nim, CardSentAt = joined, CardCheckedAt = joined,
            Email = $"{name.ToLowerInvariant().Replace(' ', '.')}@mail.ugm.ac.id",
        };

        db.Users.AddRange(
            U(DemoUserId, "Dimas Pratama", "Teknik", "24/510001/TK/55001", now.AddMonths(-3)),
            U("raka", "Raka Aditya", "Teknik", "23/512001/TK/56001", new(2026, 2, 1)),
            U("salsa", "Salsa Nabila", "FEB", "24/512002/EK/56002", new(2026, 3, 1)),
            U("bayu", "Bayu Santoso", "Peternakan", "22/512003/PT/56003", new(2026, 4, 1)),
            U("nadia", "Nadia Putri", "Hukum", "23/512004/HK/56004", new(2026, 1, 1)),
            U("putri", "Putri Kirana", "MIPA", "25/512005/PA/56005", new(2026, 8, 1)),
            U("reza", "Reza Hakim", "Psikologi", "24/512006/PS/56006", new(2026, 6, 1)),
            U("ayu", "Ayu Lestari", "Teknik", "23/512007/TK/56007", new(2026, 5, 1)),
            U("fajar", "Fajar Nugroho", "Geografi", "24/512008/GE/56008", new(2026, 7, 1)));

        TaskEntity T(string title, string details, Category c, string loc, int price, JobStatus s, TimeSpan age, string requester, string? tasker = null) => new()
        {
            Title = title, Details = details, Category = c, Location = loc, Price = price, Status = s,
            CreatedAt = now - age, RequesterId = requester, TaskerId = tasker,
            PaidAt = s is JobStatus.InProgress or JobStatus.Completed ? now - age + TimeSpan.FromMinutes(20) : null,
            CompletedAt = s == JobStatus.Completed ? now - age + TimeSpan.FromHours(3) : null,
        };

        const string me = DemoUserId;
        var tasks = new[]
        {
            T("Clean my kos room", "Sweep, mop and tidy a 3 × 4 m kos room, including under the bed and the window. Cleaning supplies are there.", Category.Cleaning, "Pogung Kidul", 75_000, JobStatus.AwaitingPayment, TimeSpan.FromHours(2), me, "raka"),
            T("Pick up laundry from Kinanti", "Two laundry bags (receipt A-2231). Bring them to my kos in Sendowo before 5 pm.", Category.Delivery, "Sendowo", 25_000, JobStatus.InProgress, TimeSpan.FromHours(5), me, "salsa"),
            T("Calculus 1 study session, 2 hours", "Looking for a senior to walk me through limits and derivatives before Friday's quiz.", Category.Tutoring, "Perpustakaan UGM", 120_000, JobStatus.Open, TimeSpan.FromHours(20), me),
            T("Bathe & groom my cat", "Short-haired, calm cat. Shampoo and towels provided.", Category.Pets, "Karangmalang", 60_000, JobStatus.Completed, TimeSpan.FromDays(3), me, "bayu"),
            T("Deliver documents to the Faculty of Law", "One sealed envelope from my kos in Sekip to the Law faculty admin office before 3 pm.", Category.Delivery, "Sekip", 20_000, JobStatus.Open, TimeSpan.FromMinutes(5), "nadia"),
            T("Clean kitchen and bathroom", "Shared kitchen and one bathroom in a 3-person house. Supplies provided.", Category.Cleaning, "Pogung Kidul", 50_000, JobStatus.Open, TimeSpan.FromMinutes(18), "fajar"),
            T("Walk and brush my dog", "Friendly golden retriever, 30 minute walk around Karangmalang plus brushing.", Category.Pets, "Karangmalang", 40_000, JobStatus.Open, TimeSpan.FromMinutes(32), "putri"),
            T("English speaking practice, 1 hour", "Conversation practice for an IELTS speaking test next week.", Category.Tutoring, "Perpustakaan UGM", 90_000, JobStatus.Open, TimeSpan.FromHours(1), "ayu"),
            T("Help move boxes to my new kos", "About 8 boxes and a small shelf, from Jl. Kaliurang km 5 to Pogung. I have a pickup truck.", Category.Custom, "Jl. Kaliurang", 100_000, JobStatus.Open, TimeSpan.FromHours(1.2), "reza"),
            T("Buy and bring lunch from the Teknik canteen", "Two portions of nasi ayam geprek. I'll pay for the food separately.", Category.Delivery, "Fakultas Teknik", 15_000, JobStatus.Open, TimeSpan.FromHours(2), "raka"),
            T("Statistics study buddy", "Need help with hypothesis testing exercises, 2 hours.", Category.Tutoring, "Balairung", 70_000, JobStatus.Open, TimeSpan.FromHours(3), "salsa"),
            T("Clean 2 kos rooms", "Two small rooms next to each other. Sweep, mop and take out the trash.", Category.Cleaning, "Sendowo", 85_000, JobStatus.AwaitingPayment, TimeSpan.FromHours(1), "putri", me),
            T("Grocery run to Asrama Kinanti", "Pick up a list of groceries from Mirota Kampus and deliver to Asrama Kinanti.", Category.Delivery, "Karangmalang", 30_000, JobStatus.InProgress, TimeSpan.FromHours(4), "reza", me),
            T("TPB Physics study session", "Kinematics and Newton's laws review before the midterm.", Category.Tutoring, "Fakultas Teknik", 100_000, JobStatus.Completed, TimeSpan.FromDays(1), "ayu", me),
        };
        (tasks[1].Status, tasks[1].ProofSubmitted) = (JobStatus.Checking, true);
        tasks[1].ProofNote = "Both bags are at your door. The receipt is inside the first bag.";
        tasks[3].ProofSubmitted = true;
        for (var i = 0; i < tasks.Length; i++)
        {
            var t = tasks[i];
            var spot = Catalog.Spots.First(s => s.Name == t.Location);
            t.Place = new Place(spot.Lat + (i % 5 - 2) * 0.0004, spot.Lng + (i % 7 - 3) * 0.0003, spot.Name, spot.Name);
            t.NeededBy = TaskFlow.Today(now).AddDays(1 + i % 3);
            if (t.TaskerId is not null) t.ClaimedAt = now;
            if (t.Status is JobStatus.Checking or JobStatus.Completed) t.DoneAt = now;
            t.Money = t.Status switch { JobStatus.InProgress or JobStatus.Checking => Money.Held, JobStatus.Completed => Money.Paid, _ => Money.None };
            if (t.Money == Money.Held) t.ArrivalCode = $"{4000 + i * 7}";
        }
        db.Tasks.AddRange(tasks);
        await db.SaveChangesAsync();

        void R(string from, string to, int stars, string comment, int daysAgo, int? taskId = null) =>
            db.Reviews.Add(new ReviewEntity { TaskId = taskId, FromId = from, ToId = to, Stars = stars, Comment = comment, At = now.AddDays(-daysAgo) });
        R("nadia", "raka", 5, "Room was spotless and he was on time.", 4);
        R("ayu", "raka", 5, "Fast, friendly, brought his own mop.", 9);
        R("reza", "raka", 4, "Good job, a little late but kept me updated.", 15);
        R("putri", "salsa", 5, "Laundry arrived folded. Lifesaver during finals.", 3);
        R("fajar", "salsa", 5, "Very careful with my documents.", 11);
        R(me, "bayu", 5, "My cat was calm the whole time. Would book again.", 2, tasks[3].Id);
        R("putri", "bayu", 4, "Gentle with my dog, took a bit longer than planned.", 20);
        R("raka", "nadia", 5, "Clear instructions and paid right away.", 6);
        R("ayu", me, 5, "Explained kinematics really clearly. Thank you!", 0, tasks[13].Id);
        R("reza", me, 5, "Reliable and quick with the groceries.", 8);
        R("salsa", me, 4, "Great tutoring session, ran 10 minutes over.", 14);

        void P(string title, int amount, double daysAgo, bool withdrawn, int? taskId = null) =>
            db.Payouts.Add(new PayoutEntity { UserId = me, TaskId = taskId, Title = title, Amount = amount, At = now.AddDays(-daysAgo), Withdrawn = withdrawn });
        P("TPB Physics study session", 100_000, 0.8, false, tasks[13].Id);
        P("Bathe two cats in Pogung", 70_000, 2, true);
        P("Calculus 2 study session", 150_000, 3, true);
        P("Tidy up a kos room", 85_000, 4, true);
        P("Deliver documents to the Law faculty", 45_000, 5, true);
        P("Move a desk to Sendowo", 20_000, 6, true);

        await db.SaveChangesAsync();
    }
}
