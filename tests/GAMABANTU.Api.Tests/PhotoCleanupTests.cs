using System.Net;
using System.Text;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GAMABANTU.Api.Tests;

public sealed class PhotoCleanupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Secret = "GPS -7.7712 110.3776";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(p => p)];
    private static byte[] Text(string s) => Encoding.ASCII.GetBytes(s);
    private static byte[] JpegPart(byte kind, byte[] data) => Join([0xFF, kind, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2)], data);
    private static byte[] PngPart(string kind, byte[] data) => Join([0, 0, 0, (byte)data.Length], Text(kind), data, [1, 2, 3, 4]);
    private static byte[] WebPPart(string kind, byte[] data) => Join(Text(kind), [(byte)data.Length, 0, 0, 0], data, data.Length % 2 == 1 ? [0] : []);
    private static byte[] WebP(params byte[][] parts) => Join(Text("RIFF"), BitConverter.GetBytes(parts.Sum(p => p.Length) + 4), Text("WEBP"), Join(parts));

    private static readonly byte[] Start = [0xFF, 0xD8], End = [0xFF, 0xD9];
    private static readonly byte[] Scan = Join(JpegPart(0xDA, [1, 1, 0]), [0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD0, 0x56]);

    [Fact]
    public void Hidden_data_leaves_and_the_picture_stays()
    {
        byte[] jfif = JpegPart(0xE0, Text("JFIF\0")), colours = JpegPart(0xE2, Text("ICC_PROFILE\0x")), table = JpegPart(0xDB, [1, 2, 3]);
        var jpeg = Join(Start, jfif, JpegPart(0xE1, Text("Exif\0\0" + Secret)), colours, JpegPart(0xE2, Text("MPF\0" + Secret)), JpegPart(0xFE, Text(Secret)),
            table, Scan, JpegPart(0xE1, Text(Secret)), Scan, End, Start, JpegPart(0xE1, Text(Secret)), End);
        Assert.Equal(Join(Start, jfif, colours, table, Scan, Scan, End), PhotoCleaner.Clean(jpeg, "jpg"));

        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], header = PngPart("IHDR", new byte[13]), data = PngPart("IDAT", [1, 2]), end = PngPart("IEND", []);
        var png = Join(signature, header, PngPart("eXIf", Text(Secret)), PngPart("tEXt", Text(Secret)), data, end, Text(Secret));
        Assert.Equal(Join(signature, header, data, end), PhotoCleaner.Clean(png, "png"));

        byte[] picture = WebPPart("VP8 ", [1, 2, 3]), flags = new byte[10], noFlags = new byte[10];
        (flags[0], noFlags[0]) = (0x2C, 0x20);
        var webp = WebP(WebPPart("VP8X", flags), picture, WebPPart("EXIF", Text(Secret)), WebPPart("XMP ", Text(Secret)));
        Assert.Equal(WebP(WebPPart("VP8X", noFlags), picture), PhotoCleaner.Clean(webp, "webp"));
    }

    [Fact]
    public void Broken_files_are_refused_wherever_they_stop()
    {
        var jpeg = Join(Start, JpegPart(0xE0, Text("JFIF\0")), Scan, End);
        byte[] png = Join([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], PngPart("IHDR", new byte[13]), PngPart("IEND", []));
        var webp = WebP(WebPPart("VP8X", new byte[10]), WebPPart("VP8 ", [1, 2]));
        for (var n = 2; n < jpeg.Length; n++) Assert.Null(PhotoCleaner.Clean(jpeg[..n], "jpg"));
        for (var n = 8; n < png.Length; n++) Assert.Null(PhotoCleaner.Clean(png[..n], "png"));
        for (var n = 12; n < webp.Length; n++) Assert.Null(PhotoCleaner.Clean(webp[..n], "webp"));
    }

    // ------------------------------------------------------------------ 90 days

    private static readonly string Photo = "data:image/jpeg;base64," + Convert.ToBase64String(Join(Start, JpegPart(0xE1, Text(Secret)), Scan, End));
    private static readonly TaskDraft Draft = new("Carry a desk to Sekip", "One small desk from my kos to a friend's place.", Category.Custom, "", 35_000, new Place(-7.76812, 110.37345, "Sekip", "", "")) { Photos = [Photo] };

    private static async Task OkAsync(Task<HttpResponseMessage> call)
    {
        var r = await call;
        Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync(Ct)}");
    }

    private static Task<HttpResponseMessage> ActAsync(HttpClient c, int id, FlowAction action, FlowInput? input = null) => c.PostJsonAsync($"/api/tasks/{id}/actions", new ActionRequest(action, input));

    private async Task<(HttpClient Requester, HttpClient Tasker, int Id)> FinishedAsync()
    {
        var (a, b) = (await factory.StudentAsync(), await factory.StudentAsync());
        var id = (await (await a.PostJsonAsync("/api/tasks", Draft)).ReadAsync<TaskItem>()).Id;
        await OkAsync(b.PostAsync($"/api/tasks/{id}/claim", null, Ct));
        var s = await (await a.PostJsonAsync($"/api/tasks/{id}/checkout", new CheckoutRequest(PayMethod.Qris, null))).ReadAsync<CheckoutSession>();
        await OkAsync(a.PostAsync($"/api/dev/checkouts/{s.Id}/paid", null, Ct));
        await OkAsync(b.PostJsonAsync($"/api/tasks/{id}/messages", new MessageRequest("", Photo)));
        await OkAsync(ActAsync(b, id, FlowAction.Done, new(Photos: [Photo])));
        await OkAsync(ActAsync(a, id, FlowAction.Confirm));
        return (a, b, id);
    }

    private Task EndedAsync(int id, int daysAgo)
    {
        DateTime? at = DateTime.UtcNow.AddDays(-daysAgo);
        return factory.WithDbAsync(db => db.Tasks.Where(t => t.Id == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.EndedAt, at), Ct));
    }

    private async Task CleanAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OldPhotos>().DeleteAsync(Ct);
    }

    private int Files(int id) => Directory.GetFiles(Path.Combine(factory.PhotosPath, id.ToString())).Length;

    [Fact]
    public async Task Photos_go_90_days_after_the_end_and_the_rest_stays()
    {
        var (a, _, id) = await FinishedAsync();
        var task = await a.GetJsonAsync<TaskItem>($"/api/tasks/{id}");
        Assert.DoesNotContain("GPS", Encoding.ASCII.GetString(await a.GetByteArrayAsync(task.ProofPhotos[0], Ct)));

        await EndedAsync(id, 89);
        await CleanAsync();
        Assert.Equal(3, Files(id));

        await EndedAsync(id, 91);
        await CleanAsync();
        Assert.Equal(0, Files(id));
        var after = await a.GetJsonAsync<TaskItem>($"/api/tasks/{id}");
        Assert.Equal((0, 0, true, JobStatus.Completed), (after.Photos.Count, after.ProofPhotos.Count, after.PhotosDeletedAt is not null, after.Status));
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync(task.ProofPhotos[0], Ct)).StatusCode);
        await factory.WithDbAsync(async db =>
        {
            var m = await db.Messages.AsNoTracking().SingleAsync(m => m.TaskId == id, Ct);
            Assert.Equal((null, "Photo deleted"), (m.Photo, m.Text));
        });
        await CleanAsync(); // Nothing left to do.
    }

    [Fact]
    public async Task Photos_stay_while_a_report_or_refund_is_open()
    {
        var (a, _, reported) = await FinishedAsync();
        await OkAsync(ActAsync(a, reported, FlowAction.Report, new("Something else", "The desk is broken", [Photo])));
        var (_, _, refunded) = await FinishedAsync();
        await factory.WithDbAsync(async db =>
        {
            var owner = (await db.Tasks.AsNoTracking().SingleAsync(t => t.Id == refunded, Ct)).RequesterId;
            db.Refunds.Add(new() { TaskId = refunded, UserId = owner, Title = "Desk", Amount = 35_000, State = RefundState.OnItsWay, At = DateTime.UtcNow });
            await db.SaveChangesAsync(Ct);
        });
        await EndedAsync(reported, 200);
        await EndedAsync(refunded, 200);
        await CleanAsync();
        Assert.Equal((4, 3), (Files(reported), Files(refunded)));

        await factory.WithDbAsync(async db =>
        {
            DateTime? now = DateTime.UtcNow;
            await db.Reports.Where(r => r.TaskId == reported).ExecuteUpdateAsync(s => s.SetProperty(r => r.HandledAt, now), Ct);
            await db.Refunds.Where(r => r.TaskId == refunded).ExecuteUpdateAsync(s => s.SetProperty(r => r.State, RefundState.Sent), Ct);
        });
        await CleanAsync();
        Assert.Equal((0, 0), (Files(reported), Files(refunded)));
    }

    [Fact]
    public async Task A_refund_receipt_goes_90_days_after_the_money_was_sent()
    {
        var store = factory.Services.GetRequiredService<IPhotoStore>();
        var file = await store.SaveAsync("receipts", [1], "jpg", Ct);
        var id = 0;
        await factory.WithDbAsync(async db =>
        {
            var r = new Data.RefundEntity { UserId = "nadia", State = RefundState.Sent, SentAt = DateTime.UtcNow.AddDays(-89), ReceiptFile = file, Receipt = "x", At = DateTime.UtcNow };
            db.Refunds.Add(r);
            await db.SaveChangesAsync(Ct);
            id = r.Id;
        });
        await CleanAsync();
        Assert.True(File.Exists(Path.Combine(factory.PhotosPath, "receipts", file)));
        DateTime? old = DateTime.UtcNow.AddDays(-91);
        await factory.WithDbAsync(db => db.Refunds.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.SentAt, old), Ct));
        await CleanAsync();
        Assert.False(File.Exists(Path.Combine(factory.PhotosPath, "receipts", file)));
        await factory.WithDbAsync(async db => Assert.Null((await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == id, Ct)).Receipt));
    }

    [Fact]
    public async Task Photos_taken_off_an_open_task_are_deleted()
    {
        var a = await factory.StudentAsync();
        var task = await (await a.PostJsonAsync("/api/tasks", Draft with { Photos = [Photo, Photo] })).ReadAsync<TaskItem>();
        Assert.Equal(2, Files(task.Id));
        await OkAsync(a.PutJsonAsync($"/api/tasks/{task.Id}", Draft with { Photos = [task.Photos[1]] }));
        Assert.Equal(1, Files(task.Id));
        await OkAsync(a.GetAsync(task.Photos[1], Ct));
    }
}
