namespace GAMABANTU.Api.Endpoints;

/// <summary>Every refusal has one sentence the person can read.</summary>
public static class Replies
{
    /// <param name="code">A word the website can act on.</param>
    public static IResult Forbidden(string message, string? code = null) => Results.Problem(message, statusCode: StatusCodes.Status403Forbidden, title: code);
    public static IResult Conflict(string message, string? code = null) => Results.Problem(message, statusCode: StatusCodes.Status409Conflict, title: code);
    public static IResult Unavailable(string message) => Results.Problem(message, statusCode: StatusCodes.Status503ServiceUnavailable);
    public static IResult Invalid(string message) => Results.Problem(message, statusCode: StatusCodes.Status400BadRequest);
    public static IResult NotFound(string message = "We can’t find this task.") => Results.Problem(message, statusCode: StatusCodes.Status404NotFound);
}
