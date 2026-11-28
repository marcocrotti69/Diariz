using System.Text;
using Diariz.Api.Contracts;
using Diariz.Domain.Entities;

namespace Diariz.Api.Services;

/// <summary>The pieces of a recording a <see cref="FormulaContextBuilder"/> can draw from, already loaded
/// by the caller (<see cref="FormulaRunner"/>). Pure data - no EF, no I/O.</summary>
public sealed record FormulaContextData(
    IReadOnlyList<SegmentDto> Segments,
    string? Summary,
    string? Minutes,
    IReadOnlyList<string> NoteLines,
    IReadOnlyList<RecordingActionDto> Actions,
    IReadOnlyList<FormulaAttachment>? Attachments = null);

/// <summary>One of the recording's attachments, already turned into text (see <see cref="IAttachmentTextResolver"/>).</summary>
public sealed record FormulaAttachment(string Name, string Text);

/// <summary>Pure (EF-free) assembly of a Formula's run context: picks the sections named by the formula's
/// <see cref="FormulaContext"/> flags out of <see cref="FormulaContextData"/>, each under a short Markdown
/// header, and caps the whole thing to a char budget so requests stay bounded.</summary>
public static class FormulaContextBuilder
{
    /// <summary>Upper bound on context characters embedded in the user message (mirrors
    /// <see cref="ChatContextBuilder.DefaultCharBudget"/>).</summary>
    public const int DefaultCharBudget = 48_000;

    /// <summary>Returned when the selected sections yield no content (nothing flagged, or every flagged
    /// section is empty). Mirrors <see cref="ChatContextBuilder"/>'s "No transcript context was provided..."
    /// guard so the model never receives an empty user message.</summary>
    public const string EmptyContextFallback = "No context was available for this recording.";

    public static string Build(FormulaContext flags, FormulaContextData data, int charBudget = DefaultCharBudget)
    {
        var sb = new StringBuilder();

        if (flags.HasFlag(FormulaContext.Transcript))
        {
            var text = TranscriptFormatter.ToPlainText(data.Segments);
            if (!string.IsNullOrWhiteSpace(text)) AppendSection(sb, "Transcript", text);
        }

        if (flags.HasFlag(FormulaContext.Summary) && !string.IsNullOrWhiteSpace(data.Summary))
            AppendSection(sb, "Summary", data.Summary!);

        if (flags.HasFlag(FormulaContext.Minutes) && !string.IsNullOrWhiteSpace(data.Minutes))
            AppendSection(sb, "Minutes", data.Minutes!);

        if (flags.HasFlag(FormulaContext.Notes) && data.NoteLines.Count > 0)
            AppendSection(sb, "Notes", string.Join('\n', data.NoteLines.Select(l => "- " + l.Trim())));

        if (flags.HasFlag(FormulaContext.Actions) && data.Actions.Count > 0)
        {
            // ActionsForChat leads with its own "Actions:\n" line; our section header already says that.
            var text = TranscriptFormatter.ActionsForChat(data.Actions);
            const string prefix = "Actions:\n";
            if (text.StartsWith(prefix, StringComparison.Ordinal)) text = text[prefix.Length..];
            if (text.Length > 0) AppendSection(sb, "Actions", text);
        }

        // Attachments (notes, PDFs, Office documents...) are budgeted separately and kept whole where possible:
        // minutes are written FROM them, so a long transcript must not push them out. They get at most half the
        // budget, so a huge document cannot push the transcript out either; the other sections share the rest
        // and are the part truncated.
        var attachments = flags.HasFlag(FormulaContext.Attachments)
            ? BuildAttachments(data.Attachments ?? [], charBudget / 2)
            : "";

        var body = sb.ToString().Trim();
        if (body.Length == 0 && attachments.Length == 0) return EmptyContextFallback;
        var room = Math.Max(0, charBudget - attachments.Length);
        if (body.Length > room) body = body[..room] + "\n[context truncated]";
        return (body + (body.Length > 0 && attachments.Length > 0 ? "\n\n" : "") + attachments).Trim();
    }

    private const string AttachmentTruncated = "\n[attachment truncated]";

    private static string BuildAttachments(IReadOnlyList<FormulaAttachment> attachments, int budget)
    {
        var sb = new StringBuilder();
        foreach (var a in attachments)
        {
            if (string.IsNullOrWhiteSpace(a.Text)) continue;
            var header = $"## Attachment: {a.Name}\n";
            var left = budget - sb.Length - header.Length - AttachmentTruncated.Length - 2;
            if (left <= 0) break;
            var text = a.Text.Trim();
            sb.Append(header).Append(text.Length > left ? text[..left] + AttachmentTruncated : text).Append("\n\n");
        }
        return sb.ToString().Trim();
    }

    private static void AppendSection(StringBuilder sb, string title, string text) =>
        sb.Append("## ").Append(title).Append('\n').Append(text.Trim()).Append("\n\n");
}
