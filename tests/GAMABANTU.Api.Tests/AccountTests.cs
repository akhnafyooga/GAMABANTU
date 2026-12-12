using System.Net;
using GAMABANTU.Shared;

namespace GAMABANTU.Api.Tests;

public sealed class AccountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(HttpClient Client, UserAccount User)> SignInAsync(string email, string? name = null)
    {
        var client = factory.CreateClient();
        var response = await client.PostJsonAsync("/api/auth/ugm", new UgmSignInRequest(factory.Google.Issue(email, name: name)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (client, await response.ReadAsync<UserAccount>());
    }

    [Fact]
    public async Task Me_requires_a_session()
    {
        var response = await factory.CreateClient().GetAsync("/api/me", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task First_Google_sign_in_creates_an_account_that_needs_onboarding()
    {
        var (client, user) = await SignInAsync("Rani.Wulandari@mail.ugm.ac.id", name: "Rani Wulandari");
        Assert.Equal("rani.wulandari@mail.ugm.ac.id", user.Email);
        Assert.Equal("Rani Wulandari", user.Name);
        Assert.False(user.Onboarded);

        var me = await client.GetJsonAsync<UserAccount>("/api/me");
        Assert.Equal(user.Email, me.Email);
    }

    [Fact]
    public async Task Name_falls_back_to_the_email_address()
    {
        var (_, user) = await SignInAsync("budi_santoso@ugm.ac.id");
        Assert.Equal("Budi Santoso", user.Name);
    }

    [Theory]
    [InlineData("someone@gmail.com")]
    [InlineData("someone@notugm.ac.id")]
    [InlineData("someone@mail.ugm.ac.id.evil.com")]
    public async Task Non_UGM_Google_accounts_are_refused(string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostJsonAsync("/api/auth/ugm", new UgmSignInRequest(factory.Google.Issue(email)));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Unverified_UGM_email_is_refused()
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/ugm", new UgmSignInRequest(factory.Google.Issue("x.y@mail.ugm.ac.id", verified: false)));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("gmail.com")]
    public async Task Ugm_address_without_googles_own_proof_is_rejected(string? hosted)
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/ugm", new UgmSignInRequest(factory.Google.Issue("x.y@mail.ugm.ac.id", hosted: hosted)));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_token_is_refused()
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/ugm", new UgmSignInRequest("not-a-token"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Existing_user_is_matched_by_email_then_bound_to_their_Google_account()
    {
        var (_, user) = await SignInAsync("dimas.pratama@mail.ugm.ac.id");
        Assert.Equal("Dimas Pratama", user.Name);
        Assert.True(user.Onboarded);

        var other = await factory.CreateClient().PostJsonAsync("/api/auth/ugm",
            new UgmSignInRequest(factory.Google.Issue("dimas.pratama@mail.ugm.ac.id", subject: "someone-else")));
        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
    }

    [Fact]
    public async Task Setup_continues_where_it_stopped()
    {
        var (client, _) = await SignInAsync("onboard.me@mail.ugm.ac.id");
        await client.PutJsonAsync("/api/me/setup", new SetupRequest(3));
        var about = await client.PutJsonAsync("/api/me/about", new AboutRequest(StartMode.Tasker, [Category.Pets, Category.Pets], ["Sekip", "Nowhere"]));
        Assert.Equal(HttpStatusCode.OK, about.StatusCode);

        var me = await client.GetJsonAsync<UserAccount>("/api/me");
        Assert.Equal((false, 3, StartMode.Tasker), (me.Onboarded, me.SetupStep, me.Mode));
        Assert.Equal([Category.Pets], me.Jobs);
        Assert.Equal(["Sekip"], me.Areas);

        await client.PutJsonAsync("/api/me/setup", new SetupRequest(4, Done: true));
        Assert.True((await client.GetJsonAsync<UserAccount>("/api/me")).Onboarded);
    }

    [Fact]
    public async Task Profile_update_saves_name_mode_and_notification_prefs()
    {
        var (client, _) = await SignInAsync("profile.edit@mail.ugm.ac.id");
        var prefs = new NotificationPrefs { Payments = false, Claims = true, Payouts = false, NearbyJobs = true };

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutJsonAsync("/api/me", new ProfileRequest(" ", StartMode.Both, prefs))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutJsonAsync("/api/me", new ProfileRequest("  Profile Edit ", StartMode.Requester, prefs))).StatusCode);
        var me = await client.GetJsonAsync<UserAccount>("/api/me");
        Assert.Equal(("Profile Edit", StartMode.Requester, false, true), (me.Name, me.Mode, me.Prefs.Payments, me.Prefs.NearbyJobs));
    }

    [Fact]
    public async Task A_card_is_checked_and_locks_the_name()
    {
        var (client, _) = await SignInAsync("card.ok@mail.ugm.ac.id", "Sinta Dewi");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJsonAsync("/api/me/student-card", ApiFactory.Card("nonsense", "Sinta Dewi"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJsonAsync("/api/me/student-card", ApiFactory.Card("24/600001/TK/60001", "Sinta Dewi") with { Agreed = false })).StatusCode);

        var me = await (await client.PostJsonAsync("/api/me/student-card", ApiFactory.Card("24/600001/TK/60001", "Sinta Dewi"))).ReadAsync<UserAccount>();
        Assert.Equal((CardState.Checked, "Teknik", null), (me.Card.State, me.Faculty, me.Card.Photo));
        await client.PutJsonAsync("/api/me", new ProfileRequest("Somebody Else", StartMode.Both, null));
        Assert.Equal("Sinta Dewi", (await client.GetJsonAsync<UserAccount>("/api/me")).Name);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostJsonAsync("/api/me/student-card", ApiFactory.Card("24/600001/TK/60001", "Sinta Dewi"))).StatusCode);

        var person = (await client.GetJsonAsync<AppState>("/api/updates")).People.Single(p => p.Id == me.Id);
        Assert.Equal((true, 2024), (person.CardChecked, person.Year));
    }

    [Fact]
    public async Task One_NIM_belongs_to_one_account()
    {
        var (client, _) = await SignInAsync("card.copy@mail.ugm.ac.id", "Raka Aditya");
        var me = await (await client.PostJsonAsync("/api/me/student-card", ApiFactory.Card("23/512001/TK/56001", "Raka Aditya"))).ReadAsync<UserAccount>();
        Assert.Equal(CardState.Waiting, me.Card.State);
        Assert.Contains("already uses this NIM", me.Card.Reason);
        Assert.Single(Directory.GetFiles(Path.Combine(factory.PhotosPath, "cards")));

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostJsonAsync("/api/dev/card", new CardDecision(true))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostJsonAsync("/api/dev/card", new CardDecision(false))).StatusCode);
        Assert.Empty(Directory.GetFiles(Path.Combine(factory.PhotosPath, "cards"))); // Deleted as soon as there is an answer.

        Assert.Equal(CardState.Refused, (await client.GetJsonAsync<UserAccount>("/api/me")).Card.State);
    }

    [Fact]
    public async Task Payout_account_is_validated_and_saved()
    {
        var (client, _) = await SignInAsync("payout.me@mail.ugm.ac.id");

        var bad = await client.PutJsonAsync("/api/me/payout-account", new PayoutAccount { Bank = "Unknown", AccountNumber = "12", AccountName = "" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var ok = await client.PutJsonAsync("/api/me/payout-account", new PayoutAccount { Bank = "BCA", AccountNumber = "1234-5678-90", AccountName = "Payout Me" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var payout = (await client.GetJsonAsync<UserAccount>("/api/me")).Payout!;
        Assert.Equal("BCA", payout.Bank);
        Assert.Equal("1234567890", payout.AccountNumber);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var (client, _) = await SignInAsync("logout.me@mail.ugm.ac.id");
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me", ct)).StatusCode);
    }

    [Fact]
    public async Task Dev_sign_in_still_requires_a_UGM_address()
    {
        var client = factory.CreateClient();
        var bad = await client.PostJsonAsync("/api/auth/dev", new DevSignInRequest("X", "x@notugm.ac.id"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var ok = await client.PostJsonAsync("/api/auth/dev", new DevSignInRequest("Dev User", "dev.user@mail.ugm.ac.id"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("Dev User", (await client.GetJsonAsync<UserAccount>("/api/me")).Name);
    }

    [Theory]
    [InlineData("a@mail.ugm.ac.id", true)]
    [InlineData("a@UGM.AC.ID", true)]
    [InlineData("a@notugm.ac.id", false)]
    [InlineData("a@fakemail.ugm.ac.id", false)]
    [InlineData("@ugm.ac.id", false)]
    [InlineData("a@ugm.ac.id.com", false)]
    public void UGM_domain_check_is_exact(string email, bool expected) =>
        Assert.Equal(expected, Validation.IsUgmAddress(email));
}
