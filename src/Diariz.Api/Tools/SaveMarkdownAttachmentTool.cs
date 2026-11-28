using System.Text.Json;
using Diariz.Api.Services;
using Diariz.Domain;
using Microsoft.EntityFrameworkCore;

namespace Diariz.Api.Tools;

/// <summary>Tool (MCP only): save a Markdown document the client has written - typically meeting minutes produced
/// by the user's own Claude Code from <c>get_transcript</c> + <c>get_attachments</c> - onto one recording as a
/// <c>.md</c> attachment, where it can be opened, edited and downloaded. It writes directly through
/// <see cref="IMarkdownAttachmentWriter"/> (same size and quota rules as the UI), so the target must resolve to
/// exactly one of the user's recordings: an ambiguous name is refused with the matches listed, never guessed.
/// Not offered to the in-app chat, which has <c>add_as_attachment</c> (the user picks the target there).</summary>
public sealed class SaveMarkdownAttachmentTool : IChatTool
{
    private readonly DiarizDbContext _db;
    private readonly IMarkdownAttachmentWriter _writer;

    public SaveMarkdownAttachmentTool(DiarizDbContext db, IMarkdownAttachmentWriter writer)
    {
        _db = db;
        _writer = writer;
    }

    public string Name => "save_markdown_attachment";
    public string Title => "Save Markdown attachment";
    public string Description =>
        "Save a Markdown document you have written (e.g. meeting minutes or a recap) onto one recording as a " +
        ".md attachment, so the user can open and download it in Diariz. Identify the recording by " +
        "'recording_id' (preferred) or a 'recording' name that matches exactly one recording. Give a short " +
        "'name' (a .md extension is added) and the full 'content' as Markdown. Each call adds a new attachment.";

    public bool ReadOnly => false;
    public bool McpOnly => true;

    public object ParametersSchema => new
    {
        type = "object",
        properties = new
        {
            recording = RecordingArg.RecordingProperty(),
            recording_id = RecordingArg.RecordingIdProperty(),
            name = new { type = "string", description = "A short name for the document (a .md extension is added)." },
            content = new { type = "string", description = "The document content, as Markdown." },
        },
        required = new[] { "name", "content" },
    };

    public async Task<string> ExecuteAsync(JsonElement args, ChatToolContext ctx, CancellationToken ct)
    {
        var content = ToolFormat.ReadString(args, "content");
        if (string.IsNullOrWhiteSpace(content)) return "Cannot save: some content is required.";

        var (query, error) = RecordingArg.Resolve(_db, ctx, args);
        if (query is null) return error!;

        var matches = await query.OrderByDescending(r => r.CreatedAt)
            .Select(r => new { r.Id, Name = r.Name ?? r.Title }).Take(6).ToListAsync(ct);
        if (matches.Count == 0) return "No matching recording was found.";
        if (matches.Count > 1)
            return "Several recordings match; call again with 'recording_id' set to one of: " +
                   string.Join("; ", matches.Take(5).Select(m => $"{m.Name} ({m.Id})")) +
                   (matches.Count > 5 ? "; ..." : "") + ".";

        var target = matches[0];
        var result = await _writer.AddAsync(ctx.UserId, target.Id, ToolFormat.ReadString(args, "name"), content, ct);
        return result.Failure == MarkdownAttachmentFailure.None
            ? $"Saved \"{result.Attachment!.Name}\" as an attachment on {ToolFormat.RecordingLink(target.Id, target.Name)}."
            : $"Could not save the attachment: {result.Message}";
    }
}
