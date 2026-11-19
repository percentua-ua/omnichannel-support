using SupportHub.Core.Channels;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Channels.WhatsApp;

namespace SupportHub.UnitTests;

[Trait("Req", "CHN-060")]
public sealed class ReplyWindowTests
{
    private static readonly DateTime Now = new(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void WhatsApp_after_24_hours_allows_only_templates()
    {
        var window = ReplyWindow.For(ChannelType.WhatsApp, Now.AddHours(-25), Now);

        Assert.Equal(new ReplyWindow(ReplyWindowState.TemplateOnly, null), window);
        Assert.False(window.AllowsFreeForm);
    }

    [Fact]
    public void WhatsApp_within_24_hours_is_open_until_24_hours_after_the_last_message()
    {
        Assert.Equal(new ReplyWindow(ReplyWindowState.Open, Now.AddHours(20)), ReplyWindow.For(ChannelType.WhatsApp, Now.AddHours(-4), Now));
    }

    [Fact]
    public void Instagram_between_24_hours_and_7_days_needs_the_human_agent_tag()
    {
        var lastMessage = Now.AddDays(-2);

        var window = ReplyWindow.For(ChannelType.Instagram, lastMessage, Now);

        Assert.Equal(new ReplyWindow(ReplyWindowState.HumanAgent, lastMessage.AddDays(7)), window);
        Assert.True(window.AllowsFreeForm);
    }

    [Fact]
    public void Instagram_after_7_days_or_without_customer_messages_is_closed()
    {
        Assert.Equal(ReplyWindowState.Closed, ReplyWindow.For(ChannelType.Instagram, Now.AddDays(-8), Now).State);
        Assert.Equal(ReplyWindowState.Closed, ReplyWindow.For(ChannelType.Instagram, null, Now).State);
    }

    [Theory]
    [InlineData(ChannelType.Telegram)]
    [InlineData(ChannelType.Viber)]
    [InlineData(ChannelType.Simulator)]
    public void Other_channels_are_always_open(ChannelType channel)
    {
        Assert.Equal(new ReplyWindow(ReplyWindowState.Open, null), ReplyWindow.For(channel, Now.AddDays(-30), Now));
    }

    [Fact]
    [Trait("Req", "CHN-065")]
    public void Template_body_is_rendered_with_parameters_in_order()
    {
        var template = new WhatsAppTemplate("order_update", "uk", "Hi {{1}}, order {{2}} is on its way");

        Assert.Equal(2, template.ParameterCount);
        Assert.Equal("Hi Olena, order #1042 is on its way", template.Render(["Olena", "#1042"]));
    }
}
