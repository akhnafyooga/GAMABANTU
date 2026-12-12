using GAMABANTU.Shared;

namespace GAMABANTU.Client.Services.Local;

/// <summary>Demo marketplace around UGM: other students, their tasks, and the signed-in user's history.</summary>
internal static class SeedData
{
    private const string Me = IMarketplaceService.Me;

    /// <summary>Raka's NIM, so the "already used" case can be tried.</summary>
    public const string UsedNim = "23/512001/TK/56001";

    public static readonly Dictionary<string, Person> People = new[]
    {
        new Person { Id = "raka", Name = "Raka Aditya", CardChecked = true, Year = 2023, Faculty = "Teknik", TasksDone = 27, JoinedAt = new(2026, 2, 1) },
        new Person { Id = "salsa", Name = "Salsa Nabila", CardChecked = true, Year = 2024, Faculty = "FEB", TasksDone = 27, JoinedAt = new(2026, 3, 1) },
        new Person { Id = "bayu", Name = "Bayu Santoso", CardChecked = true, Year = 2022, Faculty = "Peternakan", TasksDone = 19, JoinedAt = new(2026, 4, 1) },
        new Person { Id = "nadia", Name = "Nadia Putri", CardChecked = true, Year = 2023, Faculty = "Hukum", TasksDone = 23, JoinedAt = new(2026, 1, 1) },
        new Person { Id = "putri", Name = "Putri Kirana", CardChecked = true, Year = 2025, Faculty = "MIPA", TasksDone = 4, JoinedAt = new(2026, 8, 1) },
        new Person { Id = "reza", Name = "Reza Hakim", CardChecked = true, Year = 2024, Faculty = "Psikologi", TasksDone = 9, JoinedAt = new(2026, 6, 1) },
        new Person { Id = "ayu", Name = "Ayu Lestari", CardChecked = true, Year = 2023, Faculty = "Teknik", TasksDone = 12, JoinedAt = new(2026, 5, 1) },
        new Person { Id = "fajar", Name = "Fajar Nugroho", CardChecked = true, Year = 2024, Faculty = "Geografi", TasksDone = 6, JoinedAt = new(2026, 7, 1) },
        new Person { Id = "other", Name = "Another Tasker", CardChecked = true, Year = 2023, TasksDone = 31, JoinedAt = new(2026, 1, 1) },
    }.ToDictionary(p => p.Id);

    public static LocalBackend.Snapshot Create()
    {
        var now = DateTime.Now;
        var id = 100;
        TaskItem T(string title, string details, Category c, string loc, int price, JobStatus s, TimeSpan age, string requester, string? tasker = null) => new()
        {
            Id = ++id, Title = title, Details = details, Category = c, Location = loc, Price = price, Status = s,
            CreatedAt = now - age, RequesterId = requester, TaskerId = tasker,
            PaidAt = s is JobStatus.InProgress or JobStatus.Completed ? now - age + TimeSpan.FromMinutes(20) : null,
            CompletedAt = s == JobStatus.Completed ? now - age + TimeSpan.FromHours(3) : null,
        };

        var tasks = new List<TaskItem>
        {
            // My requests (101–104)
            T("Clean my kos room", "Sweep, mop and tidy a 3 × 4 m kos room, including under the bed and the window. Cleaning supplies are there.", Category.Cleaning, "Pogung Kidul", 75_000, JobStatus.AwaitingPayment, TimeSpan.FromHours(2), Me, "raka"),
            T("Pick up laundry from Kinanti", "Two laundry bags (receipt A-2231). Bring them to my kos in Sendowo before 5 pm.", Category.Delivery, "Sendowo", 25_000, JobStatus.InProgress, TimeSpan.FromHours(5), Me, "salsa"),
            T("Calculus 1 study session, 2 hours", "Looking for a senior to walk me through limits and derivatives before Friday's quiz.", Category.Tutoring, "Perpustakaan UGM", 120_000, JobStatus.Open, TimeSpan.FromHours(20), Me),
            T("Bathe & groom my cat", "Short-haired, calm cat. Shampoo and towels provided.", Category.Pets, "Karangmalang", 60_000, JobStatus.Completed, TimeSpan.FromDays(3), Me, "bayu"),

            // Open jobs from other students (105–111)
            T("Deliver documents to the Faculty of Law", "One sealed envelope from my kos in Sekip to the Law faculty admin office before 3 pm.", Category.Delivery, "Sekip", 20_000, JobStatus.Open, TimeSpan.FromMinutes(5), "nadia"),
            T("Clean kitchen and bathroom", "Shared kitchen and one bathroom in a 3-person house. Supplies provided.", Category.Cleaning, "Pogung Kidul", 50_000, JobStatus.Open, TimeSpan.FromMinutes(18), "fajar"),
            T("Walk and brush my dog", "Friendly golden retriever, 30 minute walk around Karangmalang plus brushing.", Category.Pets, "Karangmalang", 40_000, JobStatus.Open, TimeSpan.FromMinutes(32), "putri"),
            T("English speaking practice, 1 hour", "Conversation practice for an IELTS speaking test next week.", Category.Tutoring, "Perpustakaan UGM", 90_000, JobStatus.Open, TimeSpan.FromHours(1), "ayu"),
            T("Help move boxes to my new kos", "About 8 boxes and a small shelf, from Jl. Kaliurang km 5 to Pogung. I have a pickup truck.", Category.Custom, "Jl. Kaliurang", 100_000, JobStatus.Open, TimeSpan.FromHours(1.2), "reza"),
            T("Buy and bring lunch from the Teknik canteen", "Two portions of nasi ayam geprek. I'll pay for the food separately.", Category.Delivery, "Fakultas Teknik", 15_000, JobStatus.Open, TimeSpan.FromHours(2), "raka"),
            T("Statistics study buddy", "Need help with hypothesis testing exercises, 2 hours.", Category.Tutoring, "Balairung", 70_000, JobStatus.Open, TimeSpan.FromHours(3), "salsa"),

            // Jobs I claimed as a Tasker (112–114)
            T("Clean 2 kos rooms", "Two small rooms next to each other. Sweep, mop and take out the trash.", Category.Cleaning, "Sendowo", 85_000, JobStatus.AwaitingPayment, TimeSpan.FromHours(1), "putri", Me),
            T("Grocery run to Asrama Kinanti", "Pick up a list of groceries from Mirota Kampus and deliver to Asrama Kinanti.", Category.Delivery, "Karangmalang", 30_000, JobStatus.InProgress, TimeSpan.FromHours(4), "reza", Me),
            T("TPB Physics study session", "Kinematics and Newton's laws review before the midterm.", Category.Tutoring, "Fakultas Teknik", 100_000, JobStatus.Completed, TimeSpan.FromDays(1), "ayu", Me),
        };

        tasks.ForEach(AddPlace);

        var laundry = tasks.First(t => t.Id == 102);
        laundry.ProofSubmitted = true;
        laundry.Photos = [DemoPhoto("Laundry receipt")];
        laundry.ProofPhotos = [DemoPhoto("Bags at the door"), DemoPhoto("Receipt in the bag")];
        laundry.ProofNote = "Both bags are at your door. The receipt is inside the first bag.";
        var cat = tasks.First(t => t.Id == 104);
        (cat.ProofSubmitted, cat.ProofPhotos, cat.ProofNote) = (true, [DemoPhoto("Clean cat")], "She was very calm.");
        tasks.First(t => t.Id == 111).LosesClaimRace = true;
        tasks.ForEach(AddFlow);

        var messages = new List<ChatMessage>();
        void M(int taskId, string from, string text, int minutesAgo, bool read = true) =>
            messages.Add(new ChatMessage { Id = ++id, TaskId = taskId, TaskerId = tasks.First(t => t.Id == taskId).TaskerId!, SenderId = from, Text = text, At = now - TimeSpan.FromMinutes(minutesAgo), Read = read });
        M(101, "raka", "Hi, I can clean it tomorrow at 9. Is that OK?", 1, read: false);
        M(102, Me, "The laundry place closes at 4.", 250);
        M(102, "salsa", "OK, I'll be there at 3.", 245);
        M(102, "salsa", "Both bags are at your door.", 21);
        M(113, "reza", "The list is: eggs, rice 5 kg and cooking oil.", 100);
        M(113, Me, "Got it. Should I ask for the receipt?", 98);
        M(113, "reza", "Yes please.", 95, read: false);

        var notices = new List<Notice>
        {
            new() { Id = ++id, Kind = NoticeKind.Claim, Text = "Raka claimed “Clean my kos room”. Pay Rp 75.000 so Raka can start.", Href = "tasks/101", At = now - TimeSpan.FromMinutes(2) },
            new() { Id = ++id, Kind = NoticeKind.Proof, Text = "Salsa sent photos for “Pick up laundry from Kinanti”. Look at them, then confirm the job is done.", Href = "tasks/102", At = now - TimeSpan.FromMinutes(20) },
            new() { Id = ++id, Kind = NoticeKind.Payment, Text = "Payment verified for “Pick up laundry from Kinanti”. Salsa can start.", Href = "tasks/102", At = now - TimeSpan.FromHours(1), Read = true },
            new() { Id = ++id, Kind = NoticeKind.Payout, Text = "Payment for “Bathe & groom my cat” was released to Bayu. You can give stars.", Href = "tasks/104", At = now - TimeSpan.FromDays(2), Read = true },
        };

        var payouts = new List<Payout>
        {
            new() { Id = ++id, Title = "TPB Physics study session", Amount = 100_000, At = now - TimeSpan.FromHours(20) },
            new() { Id = ++id, Title = "Bathe two cats in Pogung", Amount = 70_000, At = now - TimeSpan.FromDays(2), Withdrawn = true },
            new() { Id = ++id, Title = "Calculus 2 study session", Amount = 150_000, At = now - TimeSpan.FromDays(3), Withdrawn = true },
            new() { Id = ++id, Title = "Tidy up a kos room", Amount = 85_000, At = now - TimeSpan.FromDays(4), Withdrawn = true },
            new() { Id = ++id, Title = "Deliver documents to the Law faculty", Amount = 45_000, At = now - TimeSpan.FromDays(5), Withdrawn = true },
            new() { Id = ++id, Title = "Move a desk to Sendowo", Amount = 20_000, At = now - TimeSpan.FromDays(6), Withdrawn = true },
        };

        // Reviews: a few per person so ratings and profile pages have history.
        var reviews = new List<Review>();
        void R(string from, string to, int stars, string comment, int daysAgo, int taskId = 0) =>
            reviews.Add(new Review { Id = ++id, TaskId = taskId, FromId = from, ToId = to, Stars = stars, Comment = comment, At = now - TimeSpan.FromDays(daysAgo) });
        R("nadia", "raka", 5, "Room was spotless and he was on time.", 4);
        R("ayu", "raka", 5, "Fast, friendly, brought his own mop.", 9);
        R("reza", "raka", 4, "Good job, a little late but kept me updated.", 15);
        R("putri", "salsa", 5, "Laundry arrived folded. Lifesaver during finals.", 3);
        R("fajar", "salsa", 5, "Very careful with my documents.", 11);
        R(Me, "bayu", 5, "My cat was calm the whole time. Would book again.", 2, 104);
        R("putri", "bayu", 4, "Gentle with my dog, took a bit longer than planned.", 20);
        R("raka", "nadia", 5, "Clear instructions and paid right away.", 6);
        R("ayu", Me, 5, "Explained kinematics really clearly. Thank you!", 0, 114);
        R("reza", Me, 5, "Reliable and quick with the groceries.", 8);
        R("salsa", Me, 4, "Great tutoring session, ran 10 minutes over.", 14);

        return new LocalBackend.Snapshot { Tasks = tasks, Messages = messages, Notices = notices, Payouts = payouts, Reviews = reviews, LastId = id };
    }

    /// <summary>Fills in what the flow needs. Also moves data that was saved before the flow existed.</summary>
    internal static void AddFlow(TaskItem t)
    {
        if (t.NeededBy is not null) return;
        var now = DateTime.Now;
        t.NeededBy = TaskFlow.Today(now).AddDays(1 + t.Id % 3);
        if (t.TaskerId is not null) t.ClaimedAt = now;
        if (t.Status == JobStatus.InProgress && t.ProofSubmitted) t.Status = JobStatus.Checking;
        if (t.Status is JobStatus.Checking or JobStatus.Completed) t.DoneAt = now;
        t.Money = t.Status switch { JobStatus.InProgress or JobStatus.Checking => Money.Held, JobStatus.Completed => Money.Paid, _ => Money.None };
        if (t.Money == Money.Held) t.ArrivalCode = $"{4000 + t.Id * 7}";
    }

    /// <summary>A drawn stand-in for a photo, clearly marked as one.</summary>
    internal static string DemoPhoto(string label)
    {
        var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='400' height='300'><rect width='400' height='300' fill='#d9d7cf'/><path d='M0 300 140 150 230 235 290 180 400 300z' fill='#b9b6ab'/><circle cx='310' cy='80' r='28' fill='#efeee8'/><text x='200' y='282' font-family='sans-serif' font-size='20' text-anchor='middle' fill='#333'>Demo: {label}</text></svg>";
        return "data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svg));
    }

    /// <summary>Gives a demo task an exact place near its area, so the map has something to show.</summary>
    internal static void AddPlace(TaskItem t)
    {
        if (t.Place is not null || Catalog.Spots.FirstOrDefault(s => s.Name == t.Location) is not { } spot) return;
        var note = t.Id == 113 ? "Leave the bags at the front desk." : "";
        t.Place = new Place(spot.Lat + (t.Id % 5 - 2) * 0.0004, spot.Lng + (t.Id % 7 - 3) * 0.0003, spot.Name, spot.Name, note);
    }
}
