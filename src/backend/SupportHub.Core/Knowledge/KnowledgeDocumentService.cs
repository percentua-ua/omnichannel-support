using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.Core.Knowledge;

/// <summary>An uploaded file as received.</summary>
public sealed record KnowledgeUpload(string FileName, byte[] Content);

/// <param name="Error">Why nothing was stored; null when every file was stored.</param>
public sealed record KnowledgeUploadResult(IReadOnlyList<KnowledgeDocument> Documents, string? Error = null);

/// <summary>Markdown files uploaded through the API or admin UI. Every change queues a knowledge sync.</summary>
public sealed class KnowledgeDocumentService(
    IKnowledgeDocumentRepository documents,
    IUnitOfWork unitOfWork,
    KnowledgeSyncTrigger trigger,
    IEmbeddingClient embedder,
    TimeProvider clock,
    ILogger<KnowledgeDocumentService> logger)
{
    public Task<List<KnowledgeDocument>> ListAsync(CancellationToken cancellationToken) => documents.ListAsync(cancellationToken);

    public Task<KnowledgeDocument?> GetAsync(string id, CancellationToken cancellationToken) => documents.GetAsync(id, cancellationToken);

    /// <summary>Stores all files, or none when any of them is invalid or a write fails. A file with an existing name replaces it.</summary>
    public async Task<KnowledgeUploadResult> UploadAsync(IReadOnlyList<KnowledgeUpload> uploads, CancellationToken cancellationToken)
    {
        if (KnowledgeUploadRules.Validate(uploads) is { } error)
        {
            return new KnowledgeUploadResult([], error);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var stored = await unitOfWork.InTransactionAsync(async (session, ct) =>
        {
            var written = new List<KnowledgeDocument>();
            foreach (var upload in uploads)
            {
                var fileName = KnowledgeUploadRules.NormalizeFileName(upload.FileName);
                var content = KnowledgeUploadRules.Decode(upload.Content);
                var title = MarkdownSectionParser.Parse(content).Title ?? Path.GetFileNameWithoutExtension(fileName);
                var hash = Convert.ToHexStringLower(SHA256.HashData(upload.Content))[..16];
                written.Add(await documents.UpsertAsync(fileName, title, content, upload.Content.Length, hash, now, session, ct));
            }
            return written;
        }, cancellationToken);

        logger.LogInformation("Uploaded {Count} knowledge documents: {FileNames}", stored.Count, string.Join(", ", stored.Select(d => d.FileName)));
        await QueueSyncAsync(cancellationToken);
        return new KnowledgeUploadResult(stored);
    }

    /// <returns>False when the document does not exist.</returns>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        if (!await documents.DeleteAsync(id, cancellationToken))
        {
            return false;
        }

        logger.LogInformation("Deleted knowledge document {DocumentId}", id);
        // The sync removes the chunks of documents that are no longer listed (KNW-011).
        await QueueSyncAsync(cancellationToken);
        return true;
    }

    private async Task QueueSyncAsync(CancellationToken cancellationToken)
    {
        if (embedder.IsEnabled)
        {
            await trigger.TriggerAsync(full: false, cancellationToken);
        }
    }
}

public static class KnowledgeUploadRules
{
    public const int MaxFileBytes = 1024 * 1024;
    public const int MaxFileNameLength = 200;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The name without any folder part, as sent by browsers and curl.</summary>
    public static string NormalizeFileName(string fileName) => Path.GetFileName(fileName.Replace('\\', '/')).Trim();

    /// <returns>Why the upload is rejected, or null when every file is acceptable.</returns>
    public static string? Validate(IReadOnlyList<KnowledgeUpload> uploads)
    {
        if (uploads.Count == 0)
        {
            return "No files were uploaded.";
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var upload in uploads)
        {
            var name = NormalizeFileName(upload.FileName);
            if (name.Length == 0 || name.Length > MaxFileNameLength || name.Any(char.IsControl))
            {
                return $"'{upload.FileName}' is not a valid file name.";
            }
            if (!name.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            {
                return $"'{name}' is not a Markdown file; only .md files can be uploaded.";
            }
            if (!seen.Add(name))
            {
                return $"'{name}' was uploaded twice.";
            }
            if (upload.Content.Length > MaxFileBytes)
            {
                return $"'{name}' is larger than {MaxFileBytes / 1024} KB.";
            }

            string content;
            try
            {
                content = Decode(upload.Content);
            }
            catch (DecoderFallbackException)
            {
                return $"'{name}' is not UTF-8 text.";
            }
            if (string.IsNullOrWhiteSpace(content))
            {
                return $"'{name}' is empty.";
            }
        }
        return null;
    }

    /// <summary>UTF-8 text without a byte order mark.</summary>
    /// <exception cref="DecoderFallbackException">The bytes are not valid UTF-8.</exception>
    public static string Decode(byte[] content)
    {
        var span = content.AsSpan();
        if (span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            span = span[3..];
        }
        return StrictUtf8.GetString(span);
    }
}
