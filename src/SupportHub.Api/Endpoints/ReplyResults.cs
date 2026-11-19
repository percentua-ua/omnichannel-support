using Microsoft.AspNetCore.Http.HttpResults;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Inbox;

namespace SupportHub.Api.Endpoints;

internal static class ReplyResults
{
    public static Results<Accepted<Message>, NotFound, ProblemHttpResult> ToHttp(this ReplyResult result) => result.Outcome switch
    {
        ReplyOutcome.Queued => TypedResults.Accepted((string?)null, result.Message!),
        ReplyOutcome.NotFound => TypedResults.NotFound(),
        ReplyOutcome.InvalidTemplate => TypedResults.Problem(result.Error, statusCode: StatusCodes.Status400BadRequest),
        _ => Problem(result.Outcome)
    };

    public static Results<NoContent, NotFound, ProblemHttpResult> ToHttp(this ReplyOutcome outcome) => outcome switch
    {
        ReplyOutcome.Queued => TypedResults.NoContent(),
        ReplyOutcome.NotFound => TypedResults.NotFound(),
        _ => Problem(outcome)
    };

    private static ProblemHttpResult Problem(ReplyOutcome outcome) => outcome switch
    {
        ReplyOutcome.NotPending => TypedResults.Problem("The draft was already reviewed or superseded.", statusCode: StatusCodes.Status409Conflict),
        ReplyOutcome.EmptyText => TypedResults.Problem("Reply text must not be empty.", statusCode: StatusCodes.Status400BadRequest),
        ReplyOutcome.WindowClosed => TypedResults.Problem("The messaging window for this conversation is closed.", statusCode: StatusCodes.Status409Conflict),
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null)
    };
}
