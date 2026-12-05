using System.Net;
using System.Net.Http.Headers;
using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Tests;

public sealed class TaskLifecycleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // Seeded, onboarded users (see DevSeed).
    private const string Nadia = "nadia.putri@mail.ugm.ac.id";
    private const string Raka = "raka.aditya@mail.ugm.ac.id";
    private const string Salsa = "salsa.nabila@mail.ugm.ac.id";
    private static readonly string[] Taskers =
        [Raka, Salsa, "bayu.santoso@mail.ugm.ac.id", "putri.kirana@mail.ugm.ac.id", "reza.hakim@mail.ugm.ac.id", "ayu.lestari@mail.ugm.ac.id", "fajar.nugroho@mail.ugm.ac.id"];

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00, 0xFF, 0xD9];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TaskDraft Draft(string title = "Carry a desk to Sekip") =>
        new(title, "One small desk from my kos to a friend's place, about 300 m.", Category.Custom, "Sekip", 35_000);

    private static async Task<TaskItem> PostAsync(HttpClient client, TaskDraft? draft = null)
    {
        var response = await client.PostJsonAsync("/api/tasks", draft ?? Draft());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<TaskItem>();
    }

    /// <summary>Payments aren't built yet, so tests move a claimed task into escrow directly.</summary>
    private Task MarkPaidAsync(int id) => factory.WithDbAsync(db => db.Tasks.Where(t => t.Id == id)
        .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, JobStatus.InProgress).SetProperty(t => t.PaidAt, DateTime.UtcNow).SetProperty(t => t.PaidWith, PayMethod.Qris), Ct));

    private static MultipartFormDataContent Proof(string note, params byte[][] photos)
    {
        var form = new MultipartFormDataContent { { new StringContent(note), "note" } };
        for (var i = 0; i < photos.Length; i++)
        {
            var file = new ByteArrayContent(photos[i]);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(file, "photos", $"photo{i}.jpg");
        }
        return form;
    }

    [Fact]
    public async Task A_task_goes_from_posted_to_reviewed()
    {
        var requester = await factory.SignInAsync(Nadia);
        var tasker = await factory.SignInAsync(Raka);
        var outsider = await factory.SignInAsync(Salsa);

        var task = await PostAsync(requester);
        Assert.Equal(JobStatus.Open, task.Status);
        Assert.Equal("nadia", task.RequesterId);
        Assert.Contains(await tasker.GetJsonAsync<List<TaskItem>>("/api/tasks"), t => t.Id == task.Id);
        Assert.DoesNotContain(await requester.GetJsonAsync<List<TaskItem>>("/api/tasks"), t => t.Id == task.Id);

        var claim = await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);
        Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
        Assert.Equal(JobStatus.AwaitingPayment, (await claim.ReadAsync<TaskItem>()).Status);
        Assert.Contains(await tasker.GetJsonAsync<List<TaskItem>>("/api/me/jobs"), t => t.Id == task.Id);
        Assert.Contains(await requester.GetJsonAsync<List<TaskItem>>("/api/me/tasks"), t => t.Id == task.Id);

        // Claimed tasks are private, and WhatsApp stays hidden until escrow holds the money.
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/tasks/{task.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.GetAsync($"/api/tasks/{task.Id}/contact", Ct)).StatusCode);

        await MarkPaidAsync(task.Id);
        var contact = await requester.GetJsonAsync<ContactView>($"/api/tasks/{task.Id}/contact");
        Assert.Equal(("raka", "81234560001"), (contact.PersonId, contact.WhatsApp));
        Assert.Equal("nadia", (await tasker.GetJsonAsync<ContactView>($"/api/tasks/{task.Id}/contact")).PersonId);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/tasks/{task.Id}/contact", Ct)).StatusCode);

        var proof = await tasker.PostAsync($"/api/tasks/{task.Id}/proof", Proof("Desk is in the hallway.", Jpeg, Jpeg), Ct);
        Assert.Equal(HttpStatusCode.OK, proof.StatusCode);
        var withProof = await proof.ReadAsync<TaskItem>();
        Assert.True(withProof.ProofSubmitted);
        Assert.Equal(2, withProof.ProofPhotos.Count);

        var photo = await requester.GetAsync(withProof.ProofPhotos[0], Ct);
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        Assert.Equal("image/jpeg", photo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Jpeg, await photo.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(withProof.ProofPhotos[0], Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await tasker.PostAsync($"/api/tasks/{task.Id}/proof", Proof("again", Jpeg), Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await tasker.PostAsync($"/api/tasks/{task.Id}/confirm", null, Ct)).StatusCode);
        var confirm = await requester.PostAsync($"/api/tasks/{task.Id}/confirm", null, Ct);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Equal(JobStatus.Completed, (await confirm.ReadAsync<TaskItem>()).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostAsync($"/api/tasks/{task.Id}/confirm", null, Ct)).StatusCode);

        await factory.WithDbAsync(async db =>
        {
            var payout = await db.Payouts.SingleAsync(p => p.TaskId == task.Id, Ct);
            Assert.Equal(("raka", 35_000, false), (payout.UserId, payout.Amount, payout.Withdrawn));
            var notices = await db.Notices.Where(n => n.Href.EndsWith($"/{task.Id}") || n.Href == "earnings").Select(n => new { n.UserId, n.Kind }).ToListAsync(Ct);
            Assert.Contains(new { UserId = "nadia", Kind = NoticeKind.Claim }, notices);
            Assert.Contains(new { UserId = "nadia", Kind = NoticeKind.Proof }, notices);
            Assert.Contains(new { UserId = "raka", Kind = NoticeKind.Payout }, notices);
        });

        Assert.Equal(HttpStatusCode.BadRequest, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(6, ""))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(5, "Careful with the desk."))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(4, ""))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await tasker.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(4, "Clear instructions."))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.PostJsonAsync($"/api/tasks/{task.Id}/reviews", new ReviewRequest(1, ""))).StatusCode);

        var mine = await requester.GetJsonAsync<List<Review>>("/api/me/reviews");
        Assert.Contains(mine, r => r.TaskId == task.Id && r.ToId == "raka" && r.Stars == 5);
        var profile = await outsider.GetJsonAsync<PersonProfile>("/api/people/raka");
        Assert.Contains(profile.Reviews, r => r.Comment == "Careful with the desk.");
    }

    [Fact]
    public async Task Only_one_of_many_simultaneous_claims_wins()
    {
        var task = await PostAsync(await factory.SignInAsync(Nadia), Draft("Race for this task"));
        var clients = await Task.WhenAll(Taskers.Select(email => factory.SignInAsync(email)));

        var responses = await Task.WhenAll(clients.Select(c => c.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(Taskers.Length - 1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        await factory.WithDbAsync(async db =>
        {
            var saved = await db.Tasks.SingleAsync(t => t.Id == task.Id, Ct);
            Assert.Equal(JobStatus.AwaitingPayment, saved.Status);
            Assert.NotNull(saved.TaskerId);
        });
    }

    [Fact]
    public async Task Requesters_cannot_claim_their_own_task()
    {
        var requester = await factory.SignInAsync(Nadia);
        var task = await PostAsync(requester);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await requester.PostAsync("/api/tasks/999999/claim", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Writes_need_a_session_and_a_finished_account()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostJsonAsync("/api/tasks", Draft())).StatusCode);

        var fresh = await factory.SignInAsync("new.student@mail.ugm.ac.id");
        Assert.Equal(HttpStatusCode.Forbidden, (await fresh.PostJsonAsync("/api/tasks", Draft())).StatusCode);

        var open = await PostAsync(await factory.SignInAsync(Nadia));
        Assert.Equal(HttpStatusCode.Forbidden, (await fresh.PostAsync($"/api/tasks/{open.Id}/claim", null, Ct)).StatusCode);
    }

    [Theory]
    [InlineData("Hi", "One small desk from my kos to a friend's place.", "Sekip", 35_000, "title")]
    [InlineData("Carry a desk", "Short", "Sekip", 35_000, "details")]
    [InlineData("Carry a desk", "One small desk from my kos to a friend's place.", "Malioboro", 35_000, "location")]
    [InlineData("Carry a desk", "One small desk from my kos to a friend's place.", "Sekip", 5_000, "price")]
    [InlineData("Carry a desk", "One small desk from my kos to a friend's place.", "Sekip", 6_000_000, "price")]
    public async Task Posting_validates_the_draft(string title, string details, string location, int price, string field)
    {
        var client = await factory.SignInAsync(Nadia);
        var response = await client.PostJsonAsync("/api/tasks", new TaskDraft(title, details, Category.Custom, location, price));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Only_the_requester_can_edit_and_only_while_open()
    {
        var requester = await factory.SignInAsync(Nadia);
        var tasker = await factory.SignInAsync(Raka);
        var task = await PostAsync(requester);

        Assert.Equal(HttpStatusCode.Forbidden, (await tasker.PutJsonAsync($"/api/tasks/{task.Id}", Draft("Hijacked title"))).StatusCode);
        var edit = await requester.PutJsonAsync($"/api/tasks/{task.Id}", Draft("Carry two desks to Sekip") with { Price = 60_000 });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var edited = await edit.ReadAsync<TaskItem>();
        Assert.Equal(("Carry two desks to Sekip", 60_000), (edited.Title, edited.Price));
        Assert.NotNull(edited.UpdatedAt);

        await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PutJsonAsync($"/api/tasks/{task.Id}", Draft("Too late"))).StatusCode);
    }

    [Fact]
    public async Task Releasing_puts_the_job_back_in_the_feed()
    {
        var requester = await factory.SignInAsync(Nadia);
        var tasker = await factory.SignInAsync(Raka);
        var task = await PostAsync(requester);
        await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/release", new ReasonRequest("My schedule changed"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tasker.PostJsonAsync($"/api/tasks/{task.Id}/release", new ReasonRequest(" "))).StatusCode);

        var release = await tasker.PostJsonAsync($"/api/tasks/{task.Id}/release", new ReasonRequest("My schedule changed"));
        Assert.Equal(HttpStatusCode.OK, release.StatusCode);
        var released = await release.ReadAsync<TaskItem>();
        Assert.Equal(JobStatus.Open, released.Status);
        Assert.Null(released.TaskerId);
        Assert.DoesNotContain(await tasker.GetJsonAsync<List<TaskItem>>("/api/me/jobs"), t => t.Id == task.Id);

        // Someone else can now take it.
        var salsa = await factory.SignInAsync(Salsa);
        Assert.Equal(HttpStatusCode.OK, (await salsa.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Release_is_refused_once_the_requester_has_paid()
    {
        var requester = await factory.SignInAsync(Nadia);
        var tasker = await factory.SignInAsync(Raka);
        var task = await PostAsync(requester);
        await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);
        await MarkPaidAsync(task.Id);

        Assert.Equal(HttpStatusCode.Conflict, (await tasker.PostJsonAsync($"/api/tasks/{task.Id}/release", new ReasonRequest("Other"))).StatusCode);
    }

    [Fact]
    public async Task Cancelling_a_claimed_task_tells_the_Tasker_and_paid_tasks_cannot_be_cancelled()
    {
        var requester = await factory.SignInAsync(Nadia);
        var tasker = await factory.SignInAsync(Raka);

        var claimed = await PostAsync(requester);
        await tasker.PostAsync($"/api/tasks/{claimed.Id}/claim", null, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await tasker.PostJsonAsync($"/api/tasks/{claimed.Id}/cancel", new ReasonRequest("Other"))).StatusCode);
        var cancel = await requester.PostJsonAsync($"/api/tasks/{claimed.Id}/cancel", new ReasonRequest("I found help elsewhere"));
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var cancelled = await cancel.ReadAsync<TaskItem>();
        Assert.Equal((JobStatus.Cancelled, "I found help elsewhere"), (cancelled.Status, cancelled.CancelReason));
        await factory.WithDbAsync(async db =>
            Assert.True(await db.Notices.AnyAsync(n => n.UserId == "raka" && n.Href == $"jobs/{claimed.Id}" && n.Text.Contains("cancelled"), Ct)));

        var paid = await PostAsync(requester);
        await tasker.PostAsync($"/api/tasks/{paid.Id}/claim", null, Ct);
        await MarkPaidAsync(paid.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostJsonAsync($"/api/tasks/{paid.Id}/cancel", new ReasonRequest("Other"))).StatusCode);
    }

    [Fact]
    public async Task Proof_must_be_real_images_and_only_after_payment()
    {
        var requester = await factory.SignInAsync(Nadia);
        var tasker = await factory.SignInAsync(Raka);
        var task = await PostAsync(requester);
        await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);

        Assert.Equal(HttpStatusCode.Conflict, (await tasker.PostAsync($"/api/tasks/{task.Id}/proof", Proof("early", Jpeg), Ct)).StatusCode);
        await MarkPaidAsync(task.Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await tasker.PostAsync($"/api/tasks/{task.Id}/proof", Proof("text pretending to be a photo", "hello"u8.ToArray()), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tasker.PostAsync($"/api/tasks/{task.Id}/proof", Proof("no photos"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tasker.PostAsync($"/api/tasks/{task.Id}/proof", Proof("three", Jpeg, Jpeg, Jpeg), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.PostAsync($"/api/tasks/{task.Id}/proof", Proof("not mine", Jpeg), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tasker.PostAsync($"/api/tasks/{task.Id}/proof", Proof("done", Jpeg), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_problem_can_be_reported_once_by_someone_on_the_task()
    {
        var requester = await factory.SignInAsync(Nadia);
        var tasker = await factory.SignInAsync(Raka);
        var outsider = await factory.SignInAsync(Salsa);
        var task = await PostAsync(requester);
        var report = new ReportRequest("The other person didn't show up", "Waited 40 minutes at Sekip.");

        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/reports", report)).StatusCode);
        await tasker.PostAsync($"/api/tasks/{task.Id}/claim", null, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.PostJsonAsync($"/api/tasks/{task.Id}/reports", report)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tasker.PostJsonAsync($"/api/tasks/{task.Id}/reports", report with { Details = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await tasker.PostJsonAsync($"/api/tasks/{task.Id}/reports", report)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostJsonAsync($"/api/tasks/{task.Id}/reports", report)).StatusCode);

        Assert.True((await requester.GetJsonAsync<TaskItem>($"/api/tasks/{task.Id}")).ProblemReported);
        await factory.WithDbAsync(async db =>
        {
            var saved = await db.Reports.SingleAsync(r => r.TaskId == task.Id, Ct);
            Assert.Equal(("raka", false), (saved.ReporterId, saved.Resolved));
        });
    }
}
