using GAMABANTU.Shared;

namespace GAMABANTU.Api.Data;

/// <summary>What leaves the API. Everything private is taken out here, in one place.</summary>
public static class Mapping
{
    public static bool IsParticipant(this TaskItem t, string? userId) =>
        userId is not null && (t.RequesterId == userId || t.TaskerId == userId);

    /// <summary>Open tasks are public. Once claimed, only the requester and the Tasker can see one.</summary>
    public static bool CanSee(this TaskItem t, string? userId) => t.Status == JobStatus.Open || t.IsParticipant(userId);

    /// <summary>The task as this person may see it.</summary>
    /// <param name="viewer">Null for visitors. They get no name and no photos.</param>
    public static TaskItem ToDto(this TaskEntity t, string? viewer)
    {
        var d = t.Copy();
        if (d.Place is { } place && !PlaceRules.CanSeeExact(d, viewer ?? ""))
        {
            var area = PlaceRules.Blur(place.Point);
            d.Place = new Place(area.Lat, area.Lng, place.Area);
        }
        if (viewer != d.RequesterId) d.ArrivalCode = "";
        d.PastTaskers = [.. d.PastTaskers.Where(p => p == viewer)];
        if (viewer is null) (d.RequesterId, d.Photos) = ("", []);
        return d;
    }

    /// <summary>The signed-in user's own account.</summary>
    public static UserAccount ToAccount(this UserEntity u) => new()
    {
        Id = u.Id, Name = u.Name, Email = u.Email, Faculty = u.Faculty, Mode = u.Mode, Onboarded = u.Onboarded, SetupStep = u.SetupStep,
        Jobs = [.. u.Jobs], Areas = [.. u.Areas], JoinedAt = u.JoinedAt,
        Prefs = new NotificationPrefs { Payments = u.NotifyPayments, Claims = u.NotifyClaims, Payouts = u.NotifyPayouts, NearbyJobs = u.NotifyNearbyJobs },
        Payout = u.PayoutBank is null ? null : new PayoutAccount { Bank = u.PayoutBank, AccountNumber = u.PayoutAccountNumber ?? "", AccountName = u.PayoutAccountName ?? "" },
        Card = new StudentCard { State = u.CardState, Kind = u.CardKind, Name = u.CardName, Nim = u.CardNim, Reason = u.CardReason, SentAt = u.CardSentAt, CheckedAt = u.CardCheckedAt },
    };

    public static Review ToDto(this ReviewEntity r) => new()
    {
        Id = r.Id, TaskId = r.TaskId ?? 0, FromId = r.FromId, ToId = r.ToId, Stars = r.Stars, Comment = r.Comment, At = r.At,
    };

    /// <summary>Public view of a person. Never the email or the NIM.</summary>
    public static Person ToPerson(this UserEntity u, int tasksDone) => new()
    {
        Id = u.Id, Name = u.Name, Faculty = u.Faculty, JoinedAt = u.JoinedAt, TasksDone = tasksDone,
        CardChecked = u.CardState == CardState.Checked, Year = StudentCards.Year(u.Nim),
    };
}
