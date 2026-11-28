using System.Text;
using Diariz.Api.Configuration;
using Diariz.Domain;
using Diariz.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Diariz.Api.Services;

/// <summary>Why a Markdown attachment was not created.</summary>
public enum MarkdownAttachmentFailure { None, NotFound, EmptyContent, TooLarge, OverQuota }

/// <summary>The created attachment, or the reason there is none (with a message fit to show a person or a model).</summary>
public sealed record MarkdownAttachmentResult(Attachment? Attachment, MarkdownAttachmentFailure Failure, string? Message)
{
    public static MarkdownAttachmentResult Ok(Attachment a) => new(a, MarkdownAttachmentFailure.None, null);
    public static MarkdownAttachmentResult Fail(MarkdownAttachmentFailure f, string message) => new(null, f, message);
}

/// <summary>Creates a Markdown attachment from text on a recording the user owns: stored as a real <c>.md</c> blob,
/// size- and quota-checked like any uploaded file. Shared by <c>POST .../attachments/markdown</c> and the MCP
/// <c>save_markdown_attachment</c> tool, so both paths enforce the same limits.</summary>
public interface IMarkdownAttachmentWriter
{
    Task<MarkdownAttachmentResult> AddAsync(
        Guid userId, Guid recordingId, string? name, string? content, CancellationToken ct = default);
}

public sealed class MarkdownAttachmentWriter(
    DiarizDbContext db, IAudioStorage storage, IStorageUsage usage, IOptions<AttachmentOptions> options)
    : IMarkdownAttachmentWriter
{
    private readonly AttachmentOptions _options = options.Value;

    public async Task<MarkdownAttachmentResult> AddAsync(
        Guid userId, Guid recordingId, string? name, string? content, CancellationToken ct = default)
    {
        if (!await db.Recordings.AnyAsync(r => r.Id == recordingId && r.UserId == userId, ct))
            return MarkdownAttachmentResult.Fail(MarkdownAttachmentFailure.NotFound, "Recording not found.");
        if (string.IsNullOrWhiteSpace(content))
            return MarkdownAttachmentResult.Fail(MarkdownAttachmentFailure.EmptyContent, "Content is required.");

        var bytes = Encoding.UTF8.GetBytes(content);
        if (bytes.Length > _options.MaxBytes)
            return MarkdownAttachmentResult.Fail(MarkdownAttachmentFailure.TooLarge,
                $"Attachment too large. The maximum is {_options.MaxBytes / (1024 * 1024)} MB.");

        var quota = await db.Users.Where(u => u.Id == userId).Select(u => u.QuotaBytes).FirstOrDefaultAsync(ct);
        var used = await usage.UsedBytesAsync(userId, ct);
        if (used + bytes.Length > quota)
            return MarkdownAttachmentResult.Fail(MarkdownAttachmentFailure.OverQuota,
                "Storage quota exceeded. Delete some recordings/attachments or ask an administrator to raise your quota.");

        var id = Guid.NewGuid();
        var blobKey = $"{userId}/attachments/{id}.md";
        await using (var ms = new MemoryStream(bytes))
            await storage.UploadAsync(blobKey, ms, "text/markdown");

        var nextOrdinal = (await db.Attachments.Where(a => a.RecordingId == recordingId)
            .Select(a => (int?)a.Ordinal).MaxAsync(ct) ?? -1) + 1;
        var attachment = new Attachment
        {
            Id = id,
            RecordingId = recordingId,
            Kind = AttachmentKind.File,
            Name = AttachmentNames.Markdown(name),
            BlobKey = blobKey,
            ContentType = "text/markdown",
            SizeBytes = bytes.Length,
            Ordinal = nextOrdinal,
        };
        db.Attachments.Add(attachment);
        await db.SaveChangesAsync(ct);
        return MarkdownAttachmentResult.Ok(attachment);
    }
}
