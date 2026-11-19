using SupportHub.Api.Endpoints;
using SupportHub.Core.Channels;
using SupportHub.Core.Domain;

namespace SupportHub.ApiTests;

public sealed class ConversationDtoTests
{
    [Fact]
    [Trait("Req", "CHN-061")]
    public void Conversation_carries_its_reply_window()
    {
        var now = new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc);
        var conversation = new Conversation
        {
            Id = "6740a1b2c3d4e5f601234567",
            ContactId = "6740a1b2c3d4e5f601234568",
            Channel = ChannelType.Instagram,
            LastInboundAt = now.AddDays(-2)
        };

        var dto = ConversationDto.From(conversation, now);

        Assert.Equal(new ReplyWindowDto(ReplyWindowState.HumanAgent, now.AddDays(5)), dto.ReplyWindow);
    }
}
