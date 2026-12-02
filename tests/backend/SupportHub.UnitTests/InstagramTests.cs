using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;
using SupportHub.Integrations.Instagram;
using SupportHub.Integrations.Meta;

namespace SupportHub.UnitTests;

public sealed class InstagramTests
{
    private const string AccountId = "17841400000000000";
    private const string Igsid = "1234567890123456";

    private static JsonElement Webhook(string messagingJson) => JsonDocument.Parse($$"""
        { "object": "instagram", "entry": [{ "id": "{{AccountId}}", "time": 1795600000000, "messaging": {{messagingJson}} }] }
        """).RootElement;

    private static string Event(string message) =>
        $$"""[{ "sender": { "id": "{{Igsid}}" }, "recipient": { "id": "{{AccountId}}" }, "timestamp": 1795600000000, "message": {{message}} }]""";

    [Fact]
    [Trait("Req", "CHN-040")]
    public void Echoes_and_deleted_messages_are_ignored()
    {
        Assert.Empty(InstagramWebhookMapper.Map(Webhook(Event("""{ "mid": "m1", "text": "hi", "is_echo": true }""")), AccountId));
        Assert.Empty(InstagramWebhookMapper.Map(Webhook(Event("""{ "mid": "m2", "is_deleted": true }""")), AccountId));
    }

    [Fact]
    [Trait("Req", "CHN-041")]
    public void Message_uses_mid_igsid_and_millisecond_timestamp()
    {
        var message = Assert.Single(InstagramWebhookMapper.Map(Webhook(Event("""{ "mid": "aWdfZ", "text": "Do you ship to Lviv?" }""")), AccountId));

        Assert.Equal(ChannelType.Instagram, message.Channel);
        Assert.Equal("aWdfZ", message.ExternalMessageId);
        Assert.Equal(Igsid, message.ExternalChatId);
        Assert.Equal(new DateTime(2026, 11, 25, 9, 46, 40, DateTimeKind.Utc), message.SentAt);
    }

    [Fact]
    [Trait("Req", "CHN-042")]
    public async Task Failed_profile_lookup_keeps_the_igsid_as_name()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.BadRequest, """{ "error": { "code": 100, "message": "Unsupported get request" } }"""));
        using var http = new HttpClient(handler);
        var tenantContext = new TenantContext();
        using var tenant = tenantContext.Enter(new TenantInfo("test", "Test shop", "", "supporthub_unit", "rules"));
        var profiles = new InstagramProfiles(
            new InstagramClient(http, Options.Create(new InstagramOptions { AccountId = AccountId }), Options.Create(new MetaOptions())),
            tenantContext, TimeProvider.System, NullLogger<InstagramProfiles>.Instance);
        var message = Assert.Single(InstagramWebhookMapper.Map(Webhook(Event("""{ "mid": "m1", "text": "hi" }""")), AccountId));

        var profile = await profiles.GetAsync(Igsid, TestContext.Current.CancellationToken);
        var withProfile = InstagramWebhookMapper.WithProfile(message, profile);

        Assert.Null(profile);
        Assert.Equal(Igsid, withProfile.Sender.DisplayName);
        Assert.Equal(Igsid, withProfile.ChatTitle);
    }

    [Fact]
    [Trait("Req", "CHN-042")]
    public void Name_falls_back_to_username()
    {
        var message = Assert.Single(InstagramWebhookMapper.Map(Webhook(Event("""{ "mid": "m1", "text": "hi" }""")), AccountId));

        var named = InstagramWebhookMapper.WithProfile(message, new InstagramProfile(null, "olena.k"));

        Assert.Equal("@olena.k", named.ChatTitle);
        Assert.Equal("olena.k", named.Sender.Username);
    }

    [Fact]
    [Trait("Req", "CHN-043")]
    public void Attachment_without_text_is_recorded_with_its_url()
    {
        var payload = Webhook(Event("""{ "mid": "m1", "attachments": [{ "type": "image", "payload": { "url": "https://cdn.example/1.jpg" } }] }"""));

        var message = Assert.Single(InstagramWebhookMapper.Map(payload, AccountId));

        Assert.Equal("", message.Text);
        Assert.Equal(new Attachment("image", "https://cdn.example/1.jpg", null, null), Assert.Single(message.Attachments));
    }

    [Fact]
    [Trait("Req", "CHN-044")]
    public void Human_agent_window_adds_the_tag()
    {
        var body = JsonSerializer.SerializeToElement(
            Assert.Single(InstagramChannelAdapter.Requests(new OutboundMessage(Igsid, "Sorry for the wait", ReplyWindowState.HumanAgent))));

        Assert.Equal("MESSAGE_TAG", body.GetProperty("messaging_type").GetString());
        Assert.Equal("HUMAN_AGENT", body.GetProperty("tag").GetString());
        Assert.Equal(Igsid, body.GetProperty("recipient").GetProperty("id").GetString());
    }

    [Fact]
    [Trait("Req", "CHN-044")]
    public void Open_window_has_no_tag_and_long_texts_are_split()
    {
        var requests = InstagramChannelAdapter.Requests(new OutboundMessage(Igsid, new string('a', 600) + " " + new string('b', 600))).ToList();

        Assert.Equal(2, requests.Count);
        Assert.False(JsonSerializer.SerializeToElement(requests[0]).TryGetProperty("tag", out _));
    }

    [Theory]
    [Trait("Req", "CHN-045")]
    [InlineData(10L, 2018278L, true)]
    [InlineData(551L, null, true)]
    [InlineData(2L, null, false)]
    public void Window_and_unavailable_errors_are_permanent(long code, long? subcode, bool permanent)
    {
        Assert.Equal(permanent, InstagramClient.IsPermanent(code, subcode));
    }
}
