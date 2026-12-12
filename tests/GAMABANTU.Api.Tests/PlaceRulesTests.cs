using GAMABANTU.Shared;

namespace GAMABANTU.Api.Tests;

/// <summary>The table "Who sees what" in docs/07-backend-build.md, section 10.</summary>
public sealed class PlaceRulesTests
{
    private static TaskItem Task(JobStatus status) => new() { RequesterId = "dimas", TaskerId = status == JobStatus.Open ? null : "raka", Status = status };

    [Theory]
    [InlineData(JobStatus.Open, false)]
    [InlineData(JobStatus.AwaitingPayment, false)]
    [InlineData(JobStatus.InProgress, true)]
    [InlineData(JobStatus.Checking, true)]
    [InlineData(JobStatus.OnHold, false)]
    [InlineData(JobStatus.Completed, false)]
    [InlineData(JobStatus.Cancelled, false)]
    public void Tasker_sees_the_pin_only_between_payment_and_done(JobStatus status, bool expected)
    {
        Assert.Equal(expected, PlaceRules.CanSeeExact(Task(status), "raka"));
        Assert.True(PlaceRules.CanSeeExact(Task(status), "dimas"));
        Assert.False(PlaceRules.CanSeeExact(Task(status), "salsa"));
        Assert.False(PlaceRules.CanSeeExact(Task(status), ""));
    }

    [Fact]
    public void Public_circle_contains_the_pin_but_does_not_point_at_it()
    {
        var random = new Random(7);
        var offCentre = 0;
        for (var i = 0; i < 2_000; i++)
        {
            var pin = new GeoPoint(-7.80 + random.NextDouble() * 0.08, 110.34 + random.NextDouble() * 0.08);
            var area = PlaceRules.Blur(pin);
            var metres = PlaceRules.Metres(pin, area);
            Assert.True(metres < PlaceRules.AreaMetres, $"{metres} m");
            Assert.Equal(area, PlaceRules.Blur(pin));
            if (metres > 50) offCentre++;
        }
        Assert.True(offCentre > 1_800);
    }

    [Fact]
    public void Only_places_around_Yogyakarta_are_accepted()
    {
        Assert.All(Catalog.Spots, s => Assert.True(PlaceRules.InRange(s.Point)));
        Assert.False(PlaceRules.InRange(new(-6.2, 106.8)));
    }

    [Theory]
    [InlineData(120, "Less than 500 m away")]
    [InlineData(1_240, "About 1.2 km away")]
    public void Distance_is_rough(double metres, string expected) => Assert.Equal(expected, PlaceRules.Distance(metres));

    [Fact]
    public void Area_name_falls_back_to_a_place_we_know()
    {
        Assert.Equal("Sendowo", PlaceRules.NearestArea(new(-7.7712, 110.3702)));
        Assert.Equal("Yogyakarta", PlaceRules.NearestArea(new(-7.90, 110.33)));
    }
}
