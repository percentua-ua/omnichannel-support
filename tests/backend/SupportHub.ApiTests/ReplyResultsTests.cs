using Microsoft.AspNetCore.Http.HttpResults;
using SupportHub.Api.Controllers;
using SupportHub.Common.Enums;
using SupportHub.Core.Inbox;

namespace SupportHub.ApiTests;

public sealed class ReplyResultsTests
{
    [Fact]
    [Trait("Req", "CHN-062")]
    public void Closed_window_is_a_conflict_with_the_spec_message()
    {
        var problem = Assert.IsType<ProblemHttpResult>(new ReplyResult(ReplyOutcome.WindowClosed).ToHttp().Result);

        Assert.Equal(409, problem.StatusCode);
        Assert.Equal("The messaging window for this conversation is closed.", problem.ProblemDetails.Detail);
    }

    [Fact]
    [Trait("Req", "CHN-066")]
    public void Invalid_template_is_a_bad_request_with_the_reason()
    {
        var problem = Assert.IsType<ProblemHttpResult>(
            new ReplyResult(ReplyOutcome.InvalidTemplate, Error: "Template 'x' (uk) is not an approved template.").ToHttp().Result);

        Assert.Equal(400, problem.StatusCode);
        Assert.Equal("Template 'x' (uk) is not an approved template.", problem.ProblemDetails.Detail);
    }
}
