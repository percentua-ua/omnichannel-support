using Mapster;
using SupportHub.Common.Dtos;
using SupportHub.Core.Inbox;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Api.Mapping;

/// <summary>
/// Entity → DTO rules for Mapster. The API never serializes entities directly. Members with the same name map on their
/// own (messages, drafts, jobs, contacts, sync state, uploaded documents, templates); only the rules below are custom.
/// </summary>
public sealed class DtoMappingRegister : IRegister
{
    /// <summary>Mapping parameter: the current UTC time, needed for the reply window of a conversation.</summary>
    public const string Now = "now";

    public void Register(TypeAdapterConfig config)
    {
        // A DTO member nobody fills is a bug; this makes Compile() fail at startup instead of returning defaults.
        config.RequireDestinationMemberSource = true;

        config.NewConfig<Conversation, ConversationDto>()
            .Map(d => d.IsDrafting, s => s.DraftDueAt != null || s.DraftLockedUntil != null)
            .Map(d => d.ReplyWindow, s => ReplyWindow.For(s.Channel, s.LastInboundAt, (DateTime)MapContext.Current!.Parameters[Now]));

        // Same-name mappings, listed so Compile() checks them at startup too.
        config.NewConfig<Contact, ContactDto>();
        config.NewConfig<Message, MessageDto>();
        config.NewConfig<Draft, DraftDto>();
        config.NewConfig<Job, JobDto>();
        config.NewConfig<SyncState, SyncStateDto>();
        config.NewConfig<KnowledgeDocument, KnowledgeDocumentDto>();
        config.NewConfig<AuthSession, SessionDto>();
        config.NewConfig<Core.Integrations.ApprovedTemplate, WhatsAppTemplateDto>();

        config.NewConfig<KnowledgeHit, KnowledgeHitDto>()
            .Map(d => d.ChunkId, s => s.Chunk.Id)
            .Map(d => d.Title, s => s.Chunk.Title)
            .Map(d => d.HeadingPath, s => s.Chunk.HeadingPath)
            .Map(d => d.Url, s => s.Chunk.Url)
            .Map(d => d.Text, s => s.Chunk.Text);
    }
}

public static class DtoMapping
{
    /// <summary>Thread-safe and run once: test hosts start in parallel in one process and share the global settings.</summary>
    private static readonly Lazy<bool> Configured = new(() =>
    {
        TypeAdapterConfig.GlobalSettings.Scan(typeof(DtoMappingRegister).Assembly);
        TypeAdapterConfig.GlobalSettings.Compile();
        return true;
    });

    /// <summary>Registers the rules on <see cref="TypeAdapterConfig.GlobalSettings"/> and compiles them, so a broken rule fails at startup.</summary>
    public static void Configure() => _ = Configured.Value;

    /// <summary>Maps with the current time as the <see cref="DtoMappingRegister.Now"/> parameter (conversations need it).</summary>
    public static TDestination AdaptAt<TDestination>(this object source, DateTime now) =>
        source.BuildAdapter().AddParameters(DtoMappingRegister.Now, now).AdaptToType<TDestination>();
}
