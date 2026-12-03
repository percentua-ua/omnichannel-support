using Mapster;
using SupportHub.Api.Mapping;
using SupportHub.Common.Dtos;
using SupportHub.Common.Enums;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Entities;

namespace SupportHub.ApiTests;

[Trait("Req", "API-005")]
public sealed class DtoMappingTests
{
    public DtoMappingTests() => DtoMapping.Configure();

    [Fact]
    public void Every_rule_compiles_and_fills_every_dto_member()
    {
        // Compile() validates every registered mapping (RequireDestinationMemberSource); a gap would throw here.
        TypeAdapterConfig.GlobalSettings.Compile();
    }

    [Fact]
    public void Message_keeps_nested_attachments_and_template()
    {
        var message = new Message
        {
            Id = "m1",
            ConversationId = "c1",
            Channel = ChannelType.WhatsApp,
            Direction = MessageDirection.Outbound,
            AuthorType = AuthorType.Operator,
            Text = "Hi Olena",
            Attachments = [new Attachment("photo", "f1", "image/jpeg", null)],
            Template = new MessageTemplate("order_update", "uk", ["Olena", "#1042"]),
            DeliveryStatus = DeliveryStatus.Pending
        };

        var dto = message.Adapt<MessageDto>();

        Assert.Equal("m1", dto.Id);
        Assert.Equal(AuthorType.Operator, dto.AuthorType);
        Assert.Equal(new AttachmentDto("photo", "f1", "image/jpeg", null), Assert.Single(dto.Attachments));
        Assert.Equal(["Olena", "#1042"], dto.Template!.Parameters);
    }

    [Fact]
    public void Draft_keeps_citations_and_token_usage()
    {
        var draft = new Draft
        {
            Id = "d1",
            ConversationId = "c1",
            Citations = [new Citation("k1", "Shipping", "/kb/shipping")],
            Usage = new TokenUsage(100, 20, 80, 0)
        };

        var dto = draft.Adapt<DraftDto>();

        Assert.Equal(new CitationDto("k1", "Shipping", "/kb/shipping"), Assert.Single(dto.Citations));
        Assert.Equal(new TokenUsageDto(100, 20, 80, 0), dto.Usage);
    }

    [Fact]
    [Trait("Req", "DRF-011")]
    public void Draft_keeps_what_the_sources_do_not_cover()
    {
        var draft = new Draft { Id = "d1", ConversationId = "c1", Uncovered = "Where the leather comes from" };

        var dto = draft.Adapt<DraftDto>();

        Assert.Equal("Where the leather comes from", dto.Uncovered);
    }

    [Fact]
    public void Knowledge_hit_is_flattened_from_its_chunk()
    {
        var hit = new KnowledgeHit(
            new KnowledgeChunk { Id = "k1", Title = "Refunds", HeadingPath = ["Orders"], Url = "https://kb/refunds", Text = "5 days." }, 0.9);

        var dto = hit.Adapt<KnowledgeHitDto>();

        Assert.Equal(("k1", "Refunds", "https://kb/refunds", "5 days.", 0.9), (dto.ChunkId, dto.Title, dto.Url, dto.Text, dto.Score));
        Assert.Equal(["Orders"], dto.HeadingPath);
    }
}
