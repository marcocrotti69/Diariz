using System.Text;
using System.Text.Json;
using Diariz.Api.Services;
using Diariz.Domain;
using Microsoft.EntityFrameworkCore;

namespace Diariz.Api.Tools;

/// <summary>Tool: the text of every attachment on one recording - notes, Markdown, Word/Excel/PowerPoint, PDF,
/// emails, fetched links - each under its name, in display order. Read through the same
/// <see cref="IAttachmentTextResolver"/> as the chat's "include attachments", so an MCP client (a local Claude
/// Code writing the minutes) sees exactly what the in-app assistant would. An attachment that cannot be read is
/// named rather than silently dropped, so the caller knows the notes are incomplete. Owner-scoped.</summary>
public sealed class GetAttachmentsTool : IChatTool
{
    /// <summary>Default cap on returned characters; overridable via <c>max_chars</c>.</summary>
    public const int DefaultMaxChars = 60_000;

    private readonly DiarizDbContext _db;
    private readonly IAttachmentTextResolver _resolver;

    public GetAttachmentsTool(DiarizDbContext db, IAttachmentTextResolver resolver)
    {
        _db = db;
        _resolver = resolver;
    }

    public string Name => "get_attachments";
    public string Title => "Get attachments";
    public string Description =>
        "Return the text of the files attached to one recording (meeting notes, Markdown, Word, PDF, Excel, " +
        "emails, links), each under its file name. Use it together with get_transcript when writing minutes " +
        "or a recap from the transcript plus the notes. Long content is truncated; raise 'max_chars' to get more.";

    public object ParametersSchema => new
    {
        type = "object",
        properties = new
        {
            recording = RecordingArg.RecordingProperty(),
            recording_id = RecordingArg.RecordingIdProperty(),
            max_chars = new { type = "integer", description = $"Max characters to return (default {DefaultMaxChars})." },
        },
    };

    public async Task<string> ExecuteAsync(JsonElement args, ChatToolContext ctx, CancellationToken ct)
    {
        var (query, error) = RecordingArg.Resolve(_db, ctx, args);
        if (query is null) return error!;

        var max = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("max_chars", out var mc)
                  && mc.ValueKind == JsonValueKind.Number
            ? Math.Clamp(mc.GetInt32(), 500, 400_000)
            : DefaultMaxChars;

        var rec = await query.Select(r => new { r.Id, Name = r.Name ?? r.Title }).FirstOrDefaultAsync(ct);
        if (rec is null) return "No matching recording was found.";

        var rows = await _db.Attachments.Where(a => a.RecordingId == rec.Id).OrderBy(a => a.Ordinal).ToListAsync(ct);
        if (rows.Count == 0) return $"{ToolFormat.RecordingLink(rec.Id, rec.Name)} has no attachments.";

        var sb = new StringBuilder();
        sb.Append("Attachments — ").Append(ToolFormat.RecordingLink(rec.Id, rec.Name)).Append('\n');
        var unreadable = new List<string>();
        var truncated = false;
        foreach (var a in rows)
        {
            var text = await _resolver.ResolveAsync(new AttachmentRef(a.Kind, a.Name, a.BlobKey, a.ContentType, a.Url), ct);
            if (text is null) { unreadable.Add(a.Name); continue; }
            if (truncated) continue;
            var block = $"\n### {a.Name}\n{text.Text.Trim()}\n";
            if (sb.Length + block.Length > max)
            {
                sb.Append(block[..Math.Max(0, max - sb.Length)]).Append("\n[truncated - raise max_chars to read more]\n");
                truncated = true;
                continue;
            }
            sb.Append(block);
        }
        if (unreadable.Count > 0)
            sb.Append("\nThese attachments could not be read (unsupported type or unavailable): ")
              .Append(string.Join(", ", unreadable)).Append('\n');
        return sb.ToString().TrimEnd();
    }
}
