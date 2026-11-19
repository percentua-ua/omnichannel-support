namespace SupportHub.Infrastructure.Channels.Meta;

/// <summary>The Meta app that delivers WhatsApp and Instagram webhooks.</summary>
public sealed class MetaOptions
{
    public const string SectionName = "Meta";

    /// <summary>Signs webhook payloads (<c>X-Hub-Signature-256</c>).</summary>
    public string AppSecret { get; set; } = "";

    /// <summary>Echoed back by the webhook verification handshake.</summary>
    public string VerifyToken { get; set; } = "";

    public string GraphApiVersion { get; set; } = "v24.0";
}
