using System.Net;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.Hosting;

namespace GAMABANTU.Api.Tests;

public sealed class MarketplaceReadTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient client = factory.CreateClient();

    [Fact]
    public async Task Health_is_up()
    {
        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Feed_lists_only_open_tasks_newest_first()
    {
        var feed = await client.GetJsonAsync<List<TaskItem>>("/api/tasks");
        Assert.NotEmpty(feed);
        Assert.All(feed, t => Assert.Equal(JobStatus.Open, t.Status));
        Assert.Equal(feed.OrderByDescending(t => t.CreatedAt).Select(t => t.Id), feed.Select(t => t.Id));
    }

    [Fact]
    public async Task Feed_filters_by_category_price_and_text()
    {
        var delivery = await client.GetJsonAsync<List<TaskItem>>("/api/tasks?category=Delivery");
        Assert.All(delivery, t => Assert.Equal(Category.Delivery, t.Category));

        var cheap = await client.GetJsonAsync<List<TaskItem>>("/api/tasks?maxPrice=50000");
        Assert.All(cheap, t => Assert.True(t.Price <= 50_000));

        var laundry = await client.GetJsonAsync<List<TaskItem>>("/api/tasks?q=laundry");
        Assert.Empty(laundry); // the only laundry task is already in progress

        var dog = await client.GetJsonAsync<List<TaskItem>>("/api/tasks?q=DOG");
        Assert.Single(dog);
    }

    [Fact]
    public async Task Feed_sorts_by_pay()
    {
        var high = await client.GetJsonAsync<List<TaskItem>>("/api/tasks?sort=high");
        Assert.Equal(high.OrderByDescending(t => t.Price).Select(t => t.Price), high.Select(t => t.Price));
    }

    [Fact]
    public async Task Task_detail_returns_404_for_unknown_id()
    {
        var response = await client.GetAsync("/api/tasks/999999", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Profile_has_rating_and_reviews_and_needs_sign_in()
    {
        var signedOut = await client.GetAsync("/api/people/raka", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);

        var member = await factory.SignInAsync("dimas.pratama@mail.ugm.ac.id");
        var profile = await member.GetJsonAsync<PersonProfile>("/api/people/raka");
        Assert.Equal("Raka Aditya", profile.Person.Name);
        Assert.Equal(3, profile.Rating.Count);
        Assert.InRange(profile.Rating.Average, 4.6, 4.7);
        Assert.Equal("4.7", profile.Rating.Label);
        Assert.True(profile.Person.CardChecked);
        Assert.All(profile.Reviews, r => Assert.False(string.IsNullOrEmpty(r.FromName)));
    }

    [Fact]
    public async Task Catalog_comes_from_shared_reference_data()
    {
        var spots = await client.GetJsonAsync<List<string>>("/api/catalog/spots");
        Assert.Equal(Catalog.Spots.Count, spots.Count);
    }

    [Fact]
    public async Task Unknown_addresses_answer_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/nothing", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Test_tools_never_exist_in_production()
    {
        await using var production = factory.WithWebHostBuilder(b => b.UseEnvironment("Production").UseSetting("Supabase:Url", "https://example.supabase.co").UseSetting("Supabase:ServiceKey", "test-key"));
        var response = await production.CreateClient().PostJsonAsync("/api/auth/dev", new DevSignInRequest("Nadia Putri", "nadia.putri@mail.ugm.ac.id"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_website_gets_the_Google_client_id_before_anyone_signs_in()
    {
        Assert.Null((await factory.CreateClient().GetJsonAsync<AppState>("/api/updates")).GoogleClientId);
        await using var online = factory.WithWebHostBuilder(b => b.UseSetting("Auth:Google:ClientId", "test.apps.googleusercontent.com"));
        Assert.Equal("test.apps.googleusercontent.com", (await online.CreateClient().GetJsonAsync<AppState>("/api/updates")).GoogleClientId);
    }

    [Fact]
    public async Task Signing_in_without_end_is_stopped_for_that_address_only()
    {
        var busy = factory.CreateClient();
        for (var i = 0; i < 60; i++) Assert.NotEqual(HttpStatusCode.TooManyRequests, (await busy.PostJsonAsync("/api/auth/ugm", new UgmSignInRequest("nothing"))).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await busy.PostJsonAsync("/api/auth/ugm", new UgmSignInRequest("nothing"))).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await factory.CreateClient().PostJsonAsync("/api/auth/ugm", new UgmSignInRequest("nothing"))).StatusCode);
    }

    [Fact]
    public async Task Production_does_not_start_without_a_lasting_place_for_photos()
    {
        await using var production = factory.WithWebHostBuilder(b => b.UseEnvironment("Production"));
        Assert.Contains("Supabase:Url", Assert.Throws<InvalidOperationException>(() => production.CreateClient()).Message);
    }
}
