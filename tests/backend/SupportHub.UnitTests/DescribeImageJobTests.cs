using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SupportHub.Common.Enums;
using SupportHub.Core.Ai;
using SupportHub.Core.Images;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.UnitTests;

public sealed class DescribeImageJobTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private const string DescriptionJson =
        """{"kind":"damage_photo","description":"Cracked cap of a 30 ml serum bottle","language":"en","visible_text":"Card 4111 1111 1111 1111"}""";

    private readonly FakeMessages _messages = new();
    private readonly FakeImages _images = new();
    private readonly FakeDownloader _downloader = new();
    private readonly StubHttpHandler _claudeHttp;
    private HttpStatusCode _claudeStatus = HttpStatusCode.OK;
    private Action _duringClaudeCall = () => { };

    public DescribeImageJobTests()
    {
        _claudeHttp = new StubHttpHandler(_ =>
        {
            _duringClaudeCall();
            return (_claudeStatus, JsonSerializer.Serialize(new
            {
                content = new object[] { new { type = "thinking", thinking = "" }, new { type = "text", text = DescriptionJson } },
                stop_reason = "end_turn",
                usage = new { input_tokens = 1600, output_tokens = 80 }
            }));
        });
        _messages.Add(new Message
        {
            Id = "m1",
            ConversationId = "c1",
            Channel = ChannelType.Telegram,
            Direction = MessageDirection.Inbound,
            Text = "it came like this",
            SentAt = Now,
            CreatedAt = Now,
            Attachments = [new Attachment("photo", "f1", "image/jpeg", null) { DescribeStatus = ImageDescribeStatus.Pending }]
        });
    }

    private Attachment Stored => _messages.Get("m1").Attachments[0];

    [Fact]
    [Trait("Req", "IMG-010")]
    [Trait("Req", "IMG-013")]
    [Trait("Req", "IMG-015")]
    public async Task Image_is_downloaded_described_and_saved_on_the_attachment()
    {
        await Handler().HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Equal("f1", Assert.Single(_downloader.Requested).ExternalFileId);
        Assert.Equal(ImageDescribeStatus.Done, Stored.DescribeStatus);
        Assert.Equal("Cracked cap of a 30 ml serum bottle", Stored.Description);
        Assert.Equal("damage_photo", Stored.ImageKind);
        Assert.Equal("en", Stored.DescriptionLanguage);
        Assert.Equal(Now, Stored.DescribedAt);

        using var request = JsonDocument.Parse(Assert.Single(_claudeHttp.Requests).Body);
        var root = request.RootElement;
        Assert.Equal("claude-haiku-5-5", root.GetProperty("model").GetString());
        Assert.Equal("low", root.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("json_schema", root.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
        var content = root.GetProperty("messages")[0].GetProperty("content");
        Assert.Equal("image", content[0].GetProperty("type").GetString());
        Assert.Equal("image/jpeg", content[0].GetProperty("source").GetProperty("media_type").GetString());
        Assert.Contains("it came like this", content[1].GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "IMG-014")]
    public async Task Stored_visible_text_is_masked()
    {
        await Handler().HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Equal("Card [card]", Stored.VisibleText);
    }

    [Fact]
    [Trait("Req", "IMG-011")]
    public async Task Too_large_download_is_skipped_without_calling_claude()
    {
        _downloader.TooLarge = true;

        await Handler().HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Equal(ImageDescribeStatus.Skipped, Stored.DescribeStatus);
        Assert.Contains("larger than", Stored.DescribeError, StringComparison.Ordinal);
        Assert.Empty(_claudeHttp.Requests);
    }

    [Fact]
    [Trait("Req", "IMG-011")]
    public async Task File_that_is_no_image_is_skipped()
    {
        _downloader.Bytes = "not an image"u8.ToArray();

        await Handler().HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Equal(ImageDescribeStatus.Skipped, Stored.DescribeStatus);
        Assert.Empty(_claudeHttp.Requests);
        Assert.Empty(_images.Saved);
    }

    [Fact]
    [Trait("Req", "IMG-010")]
    public async Task Channel_without_a_downloader_is_skipped()
    {
        await Handler(downloaders: []).HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Equal(ImageDescribeStatus.Skipped, Stored.DescribeStatus);
    }

    [Fact]
    [Trait("Req", "INB-030")]
    public async Task A_message_deleted_while_its_image_is_stored_keeps_no_image_and_skips_claude()
    {
        _images.OnSave = () => _messages.Remove("m1");

        await Handler().HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Empty(_images.Saved);
        Assert.Empty(_claudeHttp.Requests);
    }

    [Fact]
    [Trait("Req", "INB-030")]
    public async Task A_message_deleted_while_claude_describes_it_keeps_no_image()
    {
        _duringClaudeCall = () => _messages.Remove("m1");

        await Handler().HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Single(_claudeHttp.Requests);
        Assert.Empty(_images.Saved);
    }

    [Fact]
    [Trait("Req", "IMG-017")]
    public async Task Already_described_image_is_left_alone()
    {
        await _messages.SetAttachmentAsync("m1", 0, Stored with { DescribeStatus = ImageDescribeStatus.Done }, TestContext.Current.CancellationToken);

        await Handler().HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Empty(_downloader.Requested);
        Assert.Empty(_claudeHttp.Requests);
    }

    [Fact]
    [Trait("Req", "IMG-016")]
    [Trait("Req", "IMG-041")]
    public async Task Failed_description_is_retried_then_marked_failed_and_the_image_is_still_kept()
    {
        _claudeStatus = (HttpStatusCode)529;
        var handler = Handler();

        await Assert.ThrowsAsync<HttpRequestException>(() => handler.HandleAsync(Job(), TestContext.Current.CancellationToken));
        Assert.Equal(ImageDescribeStatus.Pending, Stored.DescribeStatus);
        Assert.True(Stored.HasImage);
        Assert.Single(_images.Saved);

        await handler.OnDeadAsync(Job(), "Anthropic API returned 529", TestContext.Current.CancellationToken);

        Assert.Equal(ImageDescribeStatus.Failed, Stored.DescribeStatus);
        Assert.Equal("Anthropic API returned 529", Stored.DescribeError);
        Assert.True(Stored.HasImage);
    }

    [Fact]
    [Trait("Req", "IMG-016")]
    public void Description_jobs_get_three_attempts()
    {
        Assert.Equal(3, DescribeImageJobHandler.MaxAttempts);
    }

    [Fact]
    [Trait("Req", "IMG-040")]
    [Trait("Req", "IMG-044")]
    public async Task Prepared_image_is_kept_until_the_retention_ends()
    {
        await Handler(retentionDays: 7).HandleAsync(Job(), TestContext.Current.CancellationToken);

        var saved = Assert.Single(_images.Saved);
        Assert.Equal(("m1", 0), (saved.MessageId, saved.Index));
        Assert.Equal("image/jpeg", saved.Image.MimeType);
        Assert.Equal(Now.AddDays(7), saved.ExpireAt);
        Assert.True(Stored.HasImage);
    }

    [Fact]
    [Trait("Req", "IMG-040")]
    public void Images_are_kept_seven_days_by_default()
    {
        Assert.Equal(7, new ImageOptions().RetentionDays);
    }

    [Fact]
    [Trait("Req", "IMG-001")]
    public void Image_descriptions_are_on_by_default()
    {
        Assert.True(new ImageOptions().Enabled);
    }

    [Fact]
    [Trait("Req", "IMG-040")]
    public async Task Nothing_is_kept_when_storing_is_off()
    {
        await Handler(store: false).HandleAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Empty(_images.Saved);
        Assert.False(Stored.HasImage);
        Assert.Equal(ImageDescribeStatus.Done, Stored.DescribeStatus);
    }

    private DescribeImageJobHandler Handler(IMediaDownloader[]? downloaders = null, bool store = true, int retentionDays = 7)
    {
        var http = new HttpClient(_claudeHttp) { BaseAddress = new Uri("https://api.anthropic.com/") };
        var anthropic = Options.Create(new AnthropicOptions { ApiKey = "test" });
        var claude = new AnthropicClient(http, anthropic, NullLogger<AnthropicClient>.Instance);
        return new DescribeImageJobHandler(
            _messages,
            _images,
            downloaders ?? [_downloader],
            claude,
            TestTenants.DefaultPrompts(),
            Options.Create(new ImageOptions { Enabled = true, StoreForOperators = store, RetentionDays = retentionDays }),
            anthropic,
            new FakeTimeProvider(new DateTimeOffset(Now)),
            NullLogger<DescribeImageJobHandler>.Instance);
    }

    private static Job Job() => new()
    {
        Id = "j1",
        Type = JobTypes.DescribeImage,
        Payload = JsonSerializer.Serialize(new DescribeImagePayload("m1", 0), PayloadJson)
    };

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public void Dispose() => _claudeHttp.Dispose();

    private sealed class FakeDownloader : IMediaDownloader
    {
        public List<Attachment> Requested { get; } = [];
        public bool TooLarge { get; set; }
        public byte[] Bytes { get; set; } = ImageTests.Image(2000, 1500);

        public ChannelType Channel => ChannelType.Telegram;

        public Task<MediaContent> DownloadAsync(Attachment attachment, long maxBytes, CancellationToken cancellationToken)
        {
            Requested.Add(attachment);
            return TooLarge ? throw new MediaTooLargeException(maxBytes) : Task.FromResult(new MediaContent(Bytes, "image/jpeg"));
        }
    }

    private sealed class FakeImages : IAttachmentImageRepository
    {
        public List<(string MessageId, int Index, StoredImage Image, DateTime ExpireAt)> Saved { get; } = [];

        public Action OnSave { get; set; } = () => { };

        public Task SaveAsync(string messageId, int index, StoredImage image, DateTime createdAt, DateTime expireAt, CancellationToken cancellationToken)
        {
            Saved.Add((messageId, index, image, expireAt));
            OnSave();
            return Task.CompletedTask;
        }

        public Task DeleteForMessagesAsync(IReadOnlyCollection<string> messageIds, IDbSession? session, CancellationToken cancellationToken)
        {
            Saved.RemoveAll(s => messageIds.Contains(s.MessageId));
            return Task.CompletedTask;
        }

        public Task<StoredImage?> GetAsync(string messageId, int index, DateTime now, CancellationToken cancellationToken) =>
            Task.FromResult(Saved.Where(s => s.MessageId == messageId && s.Index == index && s.ExpireAt > now).Select(s => s.Image).FirstOrDefault());
    }

    private sealed class FakeMessages : IMessageRepository
    {
        private readonly Dictionary<string, Message> _messages = [];

        public void Add(Message message) => _messages[message.Id] = message;

        public Message Get(string id) => _messages[id];

        public void Remove(string id) => _messages.Remove(id);

        public Task<Message?> GetAsync(string id, CancellationToken cancellationToken) => Task.FromResult(_messages.GetValueOrDefault(id));

        public Task<List<Message>> ListAsync(string conversationId, DateTime? before, int limit, CancellationToken cancellationToken) =>
            Task.FromResult(_messages.Values
                .Where(m => m.ConversationId == conversationId && (before is null || m.SentAt < before))
                .OrderByDescending(m => m.SentAt).Take(limit).ToList());

        public Task<bool> SetAttachmentAsync(string id, int index, Attachment attachment, CancellationToken cancellationToken)
        {
            if (!_messages.TryGetValue(id, out var message))
            {
                return Task.FromResult(false);
            }
            message.Attachments[index] = attachment;
            return Task.FromResult(true);
        }

        public Task<bool> ExistsAsync(ChannelType channel, string externalId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task InsertAsync(Message message, IDbSession session, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasMessagesAfterAsync(string conversationId, DateTime createdAfter, IDbSession? session, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task MarkSentAsync(string id, string externalId, DateTime sentAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task MarkFailedAsync(string id, string error, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<DeletedMessages> DeleteByConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
