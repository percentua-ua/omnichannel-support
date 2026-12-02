using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;
using SupportHub.Integrations.WhatsApp;

namespace SupportHub.UnitTests;

public sealed class WhatsAppTests
{
    private const string PhoneNumberId = "106540352242922";

    private static JsonElement Webhook(string messagesJson, string statusesJson = "[]", string phoneNumberId = PhoneNumberId) =>
        JsonDocument.Parse($$"""
        {
          "object": "whatsapp_business_account",
          "entry": [{
            "id": "WABA",
            "changes": [{
              "field": "messages",
              "value": {
                "messaging_product": "whatsapp",
                "metadata": { "display_phone_number": "15550001111", "phone_number_id": "{{phoneNumberId}}" },
                "contacts": [{ "profile": { "name": "Olena" }, "wa_id": "380501112233" }],
                "messages": {{messagesJson}},
                "statuses": {{statusesJson}}
              }
            }]
          }]
        }
        """).RootElement;

    [Fact]
    [Trait("Req", "CHN-030")]
    public void Status_updates_and_other_phone_numbers_are_ignored()
    {
        var statusesOnly = Webhook("[]", """[{ "id": "wamid.S", "status": "delivered", "recipient_id": "380501112233" }]""");
        var otherNumber = Webhook("""[{ "from": "380501112233", "id": "wamid.X", "timestamp": "1795600000", "type": "text", "text": { "body": "hi" } }]""",
            phoneNumberId: "999");

        Assert.Empty(WhatsAppWebhookMapper.Map(statusesOnly, PhoneNumberId));
        Assert.Empty(WhatsAppWebhookMapper.Map(otherNumber, PhoneNumberId));
    }

    [Fact]
    [Trait("Req", "CHN-031")]
    public void Text_message_uses_wamid_wa_id_and_profile_name()
    {
        var payload = Webhook("""[{ "from": "380501112233", "id": "wamid.X", "timestamp": "1795600000", "type": "text", "text": { "body": "Where is my order?" } }]""");

        var message = Assert.Single(WhatsAppWebhookMapper.Map(payload, PhoneNumberId));

        Assert.Equal(ChannelType.WhatsApp, message.Channel);
        Assert.Equal("wamid.X", message.ExternalMessageId);
        Assert.Equal("380501112233", message.ExternalChatId);
        Assert.Equal("Olena", message.ChatTitle);
        Assert.Equal("Where is my order?", message.Text);
        Assert.Equal(new DateTime(2026, 11, 25, 9, 46, 40, DateTimeKind.Utc), message.SentAt);
    }

    [Fact]
    [Trait("Req", "CHN-032")]
    public void Image_caption_becomes_text_and_unknown_types_become_attachments()
    {
        var payload = Webhook("""
        [
          { "from": "380501112233", "id": "wamid.1", "timestamp": "1795600000", "type": "image",
            "image": { "id": "MEDIA1", "mime_type": "image/jpeg", "caption": "broken bottle" } },
          { "from": "380501112233", "id": "wamid.2", "timestamp": "1795600001", "type": "location",
            "location": { "latitude": 50.45, "longitude": 30.52 } },
          { "from": "380501112233", "id": "wamid.3", "timestamp": "1795600002", "type": "reaction",
            "reaction": { "message_id": "wamid.1", "emoji": "👍" } }
        ]
        """);

        var messages = WhatsAppWebhookMapper.Map(payload, PhoneNumberId);

        Assert.Equal(2, messages.Count);
        Assert.Equal("broken bottle", messages[0].Text);
        Assert.Equal(new Attachment("image", "MEDIA1", "image/jpeg", null), Assert.Single(messages[0].Attachments));
        Assert.Equal(new Attachment("location", null, null, null), Assert.Single(messages[1].Attachments));
    }

    [Fact]
    [Trait("Req", "CHN-033")]
    public void Long_replies_are_split_into_text_messages()
    {
        var requests = WhatsAppChannelAdapter.Requests(new OutboundMessage("380501112233", new string('a', 2500) + " " + new string('b', 2499))).ToList();

        Assert.Equal(2, requests.Count);
        var first = JsonSerializer.SerializeToElement(requests[0]);
        Assert.Equal("text", first.GetProperty("type").GetString());
        Assert.False(first.GetProperty("text").GetProperty("preview_url").GetBoolean());
    }

    [Fact]
    [Trait("Req", "CHN-035")]
    public void Template_request_has_name_language_and_body_parameters_in_order()
    {
        var template = new MessageTemplate("order_update", "uk", ["Olena", "#1042"]);

        var body = JsonSerializer.SerializeToElement(
            Assert.Single(WhatsAppChannelAdapter.Requests(new OutboundMessage("380501112233", "Hi Olena", Template: template))));

        Assert.Equal("template", body.GetProperty("type").GetString());
        var t = body.GetProperty("template");
        Assert.Equal("order_update", t.GetProperty("name").GetString());
        Assert.Equal("uk", t.GetProperty("language").GetProperty("code").GetString());
        var parameters = t.GetProperty("components")[0].GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("text").GetString());
        Assert.Equal(["Olena", "#1042"], parameters);
    }

    [Fact]
    [Trait("Req", "CHN-036")]
    public async Task Re_engagement_error_is_a_permanent_failure()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.BadRequest, """{ "error": { "code": 131047, "message": "Re-engagement message" } }"""));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/v24.0/") };
        var client = new WhatsAppClient(http, Options.Create(new WhatsAppOptions { PhoneNumberId = PhoneNumberId }));

        var error = await Assert.ThrowsAsync<PermanentDeliveryException>(() => client.SendAsync(new { }, TestContext.Current.CancellationToken));

        Assert.Contains("131047", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "CHN-036")]
    public async Task Other_errors_are_retried()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.InternalServerError, """{ "error": { "code": 131000, "message": "Something went wrong" } }"""));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/v24.0/") };
        var client = new WhatsAppClient(http, Options.Create(new WhatsAppOptions { PhoneNumberId = PhoneNumberId }));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(new { }, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Req", "IMG-010")]
    public async Task Media_is_looked_up_then_downloaded_with_the_access_token()
    {
        var handler = new StubHttpHandler(request => request.RequestUri!.Host == "graph.facebook.com"
            ? (HttpStatusCode.OK, """{ "url": "https://lookaside.fbsbx.com/whatsapp_business/attachments/?mid=MEDIA1", "mime_type": "image/jpeg", "file_size": 12 }""")
            : (HttpStatusCode.OK, "jpeg-bytes"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/v24.0/") };
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "token");
        var client = new WhatsAppClient(http, Options.Create(new WhatsAppOptions { PhoneNumberId = PhoneNumberId }));

        var media = await client.DownloadMediaAsync("MEDIA1", maxBytes: 1000, TestContext.Current.CancellationToken);

        Assert.Equal("jpeg-bytes"u8.ToArray(), media.Bytes);
        Assert.Equal("image/jpeg", media.MimeType);
        Assert.Equal(
            ["https://graph.facebook.com/v24.0/MEDIA1", "https://lookaside.fbsbx.com/whatsapp_business/attachments/?mid=MEDIA1"],
            handler.Requests.Select(r => r.Request.RequestUri!.ToString()));
        Assert.All(handler.Requests, r => Assert.Equal("Bearer token", r.Request.Headers.Authorization?.ToString()));
    }

    [Fact]
    [Trait("Req", "IMG-011")]
    public async Task Media_over_the_limit_is_not_downloaded()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, """{ "url": "https://lookaside.fbsbx.com/x", "file_size": 26214400 }"""));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/v24.0/") };
        var client = new WhatsAppClient(http, Options.Create(new WhatsAppOptions { PhoneNumberId = PhoneNumberId }));

        await Assert.ThrowsAsync<MediaTooLargeException>(() => client.DownloadMediaAsync("MEDIA1", maxBytes: 20 * 1024 * 1024, TestContext.Current.CancellationToken));
        Assert.Single(handler.Requests);
    }
}
