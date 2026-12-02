using GAMABANTU.Shared;

namespace GAMABANTU.Api.Data;

public static class Mapping
{
    public static TaskItem ToDto(this TaskEntity t) => new()
    {
        Id = t.Id, Title = t.Title, Details = t.Details, Category = t.Category, Location = t.Location, Price = t.Price,
        Status = t.Status, CreatedAt = t.CreatedAt, UpdatedAt = t.UpdatedAt, PaidAt = t.PaidAt, CompletedAt = t.CompletedAt,
        RequesterId = t.RequesterId, TaskerId = t.TaskerId, PaidWith = t.PaidWith, ProofPhotos = [.. t.ProofPhotos],
        ProofNote = t.ProofNote, ProofSubmitted = t.ProofSubmitted, CancelReason = t.CancelReason, ProblemReported = t.ProblemReported,
    };

    /// <summary>Public view of a person. The WhatsApp number is never included here; see the contact rule in TaskRules.</summary>
    public static Person ToPerson(this UserEntity u, int tasksDone) => new()
    {
        Id = u.Id, Name = u.Name, Faculty = u.Faculty, JoinedAt = u.JoinedAt, TasksDone = tasksDone,
    };
}
