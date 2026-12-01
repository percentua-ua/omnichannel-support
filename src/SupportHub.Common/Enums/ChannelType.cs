namespace SupportHub.Common.Enums;

public enum ChannelType
{
    Telegram,
    WhatsApp,
    Instagram,
    Viber,

    /// <summary>Development-only channel for trying the flow without a messenger account.</summary>
    Simulator
}
