using System.Text.Json;
using SupportHub.Integrations.Meta;

namespace SupportHub.UnitTests;

public sealed class MetaWebhookRouterTests
{
    [Fact]
    [Trait("Req", "CHN-029")]
    public void Instagram_entries_are_split_by_account()
    {
        using var payload = JsonDocument.Parse("""
            {"object":"instagram","entry":[
              {"id":"17841400000000001","messaging":[{"mid":"a"}]},
              {"id":"17841400000000002","messaging":[{"mid":"b"}]},
              {"id":"17841400000000001","messaging":[{"mid":"c"}]}]}
            """);

        var parts = MetaWebhookRouter.SplitInstagram(payload.RootElement);

        Assert.Equal(["17841400000000001", "17841400000000002"], parts.Select(p => p.RecipientId));
        using var first = JsonDocument.Parse(parts[0].Json);
        Assert.Equal("instagram", first.RootElement.GetProperty("object").GetString());
        Assert.Equal(2, first.RootElement.GetProperty("entry").GetArrayLength());
        Assert.DoesNotContain("\"b\"", parts[0].Json, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "CHN-029")]
    public void WhatsApp_changes_are_split_by_phone_number_and_keep_their_entry()
    {
        using var payload = JsonDocument.Parse("""
            {"object":"whatsapp_business_account","entry":[{"id":"WABA","changes":[
              {"field":"messages","value":{"metadata":{"phone_number_id":"111"},"messages":[{"id":"m1"}]}},
              {"field":"messages","value":{"metadata":{"phone_number_id":"222"},"messages":[{"id":"m2"}]}}]}]}
            """);

        var parts = MetaWebhookRouter.SplitWhatsApp(payload.RootElement);

        Assert.Equal(["111", "222"], parts.Select(p => p.RecipientId));
        using var second = JsonDocument.Parse(parts[1].Json);
        var entry = Assert.Single(second.RootElement.GetProperty("entry").EnumerateArray());
        Assert.Equal("WABA", entry.GetProperty("id").GetString());
        Assert.Equal("m2", Assert.Single(entry.GetProperty("changes").EnumerateArray()).GetProperty("value").GetProperty("messages")[0].GetProperty("id").GetString());
    }

    [Fact]
    [Trait("Req", "CHN-024")]
    public void Recipient_ids_are_masked_to_their_last_four_characters() =>
        Assert.Equal("*************9999", MetaWebhookRouter.Mask("17841499999999999"));
}
