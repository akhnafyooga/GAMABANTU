using System.Net;
using GAMABANTU.Api.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GAMABANTU.Api.Tests;

/// <summary>The Supabase store against a stand-in for Supabase, and login keys in the database.</summary>
public sealed class PhotoStorageTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0xE0, 0x00];

    private static SupabasePhotoStore Store(FakeSupabase supabase)
    {
        var http = new HttpClient(supabase);
        SupabasePhotoStore.Configure(http, "https://example.supabase.co/", "test-key");
        return new SupabasePhotoStore(http, NullLogger<SupabasePhotoStore>.Instance);
    }

    [Fact]
    public async Task A_photo_can_be_saved_opened_and_deleted()
    {
        var supabase = new FakeSupabase();
        var store = Store(supabase);
        var name = await store.SaveAsync("12", Image, "jpg", Ct);
        Assert.Equal($"/storage/v1/object/proofs/12/{name}", Assert.Single(supabase.Files).Key);

        await using (var stream = await store.OpenAsync("12", name, Ct))
        {
            using var copy = new MemoryStream();
            await stream!.CopyToAsync(copy, Ct);
            Assert.Equal(Image, copy.ToArray());
        }

        await store.DeleteAsync("12", name, Ct);
        Assert.Empty(supabase.Files);
        Assert.Null(await store.OpenAsync("12", name, Ct));
        await store.DeleteAsync("12", name, Ct); // Already gone is fine.
    }

    [Fact]
    public async Task Student_cards_get_their_own_bucket()
    {
        var supabase = new FakeSupabase();
        await Store(supabase).SaveAsync(Endpoints.AccountEndpoints.Cards, Image, "jpg", Ct);
        Assert.StartsWith("/storage/v1/object/student-cards/cards/", Assert.Single(supabase.Files).Key);
    }

    [Fact]
    public async Task Other_file_names_never_reach_supabase()
    {
        var supabase = new FakeSupabase();
        Assert.Null(await Store(supabase).OpenAsync("12", "../student-cards/cards/x.jpg", Ct));
        await Store(supabase).DeleteAsync("12", "..", Ct);
        Assert.Equal(0, supabase.Calls);
    }

    [Fact]
    public async Task When_supabase_is_down_saving_says_so_and_deleting_tries_again()
    {
        var supabase = new FakeSupabase();
        var store = Store(supabase);
        var name = await store.SaveAsync("cards", Image, "jpg", Ct);

        supabase.FailNext = 1;
        await Assert.ThrowsAsync<PhotoStoreException>(() => store.SaveAsync("12", Image, "jpg", Ct));
        supabase.FailNext = 1;
        await Assert.ThrowsAsync<PhotoStoreException>(() => store.OpenAsync("cards", name, Ct)); // Not the same as "this photo doesn't exist".
        supabase.FailNext = 2;
        await store.DeleteAsync("cards", name, Ct);
        Assert.Empty(supabase.Files);
        supabase.FailNext = 3;
        await store.DeleteAsync("cards", name, Ct); // Gives up without an error for the person.
    }

    [Fact]
    public async Task Login_keys_are_kept_in_the_database()
    {
        await factory.StudentAsync();
        await factory.WithDbAsync(async db => Assert.True(await db.DataProtectionKeys.AnyAsync(Ct)));
    }

    private sealed class FakeSupabase : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        public int FailNext { get; set; }
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (FailNext > 0)
            {
                FailNext--;
                return new(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("down") };
            }
            Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("apikey")));
            Assert.Equal("Bearer test-key", request.Headers.Authorization!.ToString());
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("image/jpeg", request.Content!.Headers.ContentType!.MediaType);
                Files.Add(path, await request.Content.ReadAsByteArrayAsync(ct));
                return new(HttpStatusCode.OK);
            }
            if (!Files.TryGetValue(path, out var bytes))
                return new(HttpStatusCode.BadRequest) { Content = new StringContent("""{"statusCode":"404","error":"not_found","message":"Object not found"}""") };
            if (request.Method == HttpMethod.Delete) Files.Remove(path);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }
    }
}
