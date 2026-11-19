using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Channels.Telegram;

namespace SupportHub.UnitTests;

public sealed class TelegramTests
{
    [Fact]
    [Trait("Req", "CHN-001")]
    [Trait("Req", "CHN-011")]
    public void Maps_private_text_message()
    {
        var update = TelegramUpdateProcessor.Parse(
            """
            {
              "update_id": 10,
              "message": {
                "message_id": 77,
                "date": 1763546400,
                "chat": { "id": 123456, "type": "private", "first_name": "Olena" },
                "from": { "id": 123456, "is_bot": false, "first_name": "Olena", "last_name": "K", "username": "olena_k" },
                "text": "Where is my order?"
              }
            }
            """)!;

        var inbound = TelegramUpdateMapper.Map(update);

        Assert.NotNull(inbound);
        Assert.Equal(ChannelType.Telegram, inbound.Channel);
        Assert.Equal("123456", inbound.ExternalChatId);
        Assert.Equal("123456:77", inbound.ExternalMessageId);
        Assert.Equal("Olena K", inbound.ChatTitle);
        Assert.Equal("olena_k", inbound.Sender.Username);
        Assert.Equal("Where is my order?", inbound.Text);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1763546400).UtcDateTime, inbound.SentAt);
        Assert.Equal(DateTimeKind.Utc, inbound.SentAt.Kind);
    }

    [Fact]
    [Trait("Req", "CHN-012")]
    public void Maps_photo_caption_and_largest_photo()
    {
        var update = TelegramUpdateProcessor.Parse(
            """
            {
              "update_id": 11,
              "message": {
                "message_id": 78,
                "date": 1763546400,
                "chat": { "id": 1, "type": "private" },
                "from": { "id": 1, "is_bot": false, "first_name": "A" },
                "caption": "Broken box",
                "photo": [
                  { "file_id": "small", "file_unique_id": "s", "width": 90, "height": 90 },
                  { "file_id": "large", "file_unique_id": "l", "width": 1280, "height": 960 }
                ]
              }
            }
            """)!;

        var inbound = TelegramUpdateMapper.Map(update)!;

        Assert.Equal("Broken box", inbound.Text);
        var photo = Assert.Single(inbound.Attachments);
        Assert.Equal("photo", photo.Type);
        Assert.Equal("large", photo.ExternalFileId);
    }

    [Fact]
    [Trait("Req", "CHN-010")]
    public void Ignores_updates_without_customer_message()
    {
        var edited = TelegramUpdateProcessor.Parse(
            """
            { "update_id": 12, "edited_message": { "message_id": 1, "date": 1, "chat": { "id": 1, "type": "private" }, "text": "x" } }
            """)!;
        var fromBot = TelegramUpdateProcessor.Parse(
            """
            { "update_id": 13, "message": { "message_id": 1, "date": 1, "chat": { "id": 1, "type": "group" },
              "from": { "id": 9, "is_bot": true, "first_name": "Bot" }, "text": "x" } }
            """)!;

        Assert.Null(TelegramUpdateMapper.Map(edited));
        Assert.Null(TelegramUpdateMapper.Map(fromBot));
    }

    [Theory]
    [Trait("Req", "CHN-016")]
    [InlineData("not json")]
    [InlineData("{\"update_id\": \"abc\"}")]
    public void Invalid_update_json_parses_to_null(string json) =>
        Assert.Null(TelegramUpdateProcessor.Parse(json));

    [Fact]
    [Trait("Req", "CHN-017")]
    public void Splits_long_replies_under_telegram_limit()
    {
        var paragraph = new string('a', 3000);
        var text = $"{paragraph}\n{paragraph}\n{paragraph}";

        var parts = TelegramChannelAdapter.SplitForTelegram(text).ToList();

        Assert.Equal(3, parts.Count);
        Assert.All(parts, p => Assert.True(p.Length <= TelegramChannelAdapter.MaxMessageLength));
        Assert.Equal(text.Replace("\n", ""), string.Concat(parts));
    }

    [Fact]
    [Trait("Req", "CHN-017")]
    public void Keeps_short_reply_as_single_message() =>
        Assert.Equal(["Hello"], TelegramChannelAdapter.SplitForTelegram("Hello"));
}
