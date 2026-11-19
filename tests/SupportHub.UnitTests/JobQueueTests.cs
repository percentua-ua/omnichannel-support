using SupportHub.Infrastructure.Jobs;

namespace SupportHub.UnitTests;

[Trait("Req", "JOB-003")]
public sealed class JobQueueTests
{
    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(20, 600)]
    public void Backoff_doubles_and_is_capped(int attempts, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), JobQueue.Backoff(attempts));
}
