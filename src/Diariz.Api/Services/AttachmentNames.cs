namespace Diariz.Api.Services;

/// <summary>Display-name rules for recording attachments, shared by the attachments controller and the
/// Markdown writer so a name typed in the UI and one sent by an MCP client are cleaned the same way.</summary>
public static class AttachmentNames
{
    /// <summary>Trim a display name and cap its length (callers path-strip first where it matters).</summary>
    public static string Safe(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length > 256 ? trimmed[..256] : trimmed;
    }

    /// <summary>Strip any smuggled directory path from a user-supplied name, taking everything after the
    /// last <c>/</c> or <c>\</c>. Unlike <see cref="Path.GetFileName(string?)"/> this is OS-independent:
    /// on Linux GetFileName ignores <c>\</c>, so <c>..\..\secret</c> would pass through unstripped (the
    /// API runs in Linux containers). It also never treats <c>:</c> as a volume separator, so names like
    /// <c>"Email: subject"</c> survive intact.</summary>
    public static string StripPath(string name)
    {
        var cut = name.LastIndexOfAny(new[] { '/', '\\' });
        return cut >= 0 ? name[(cut + 1)..] : name;
    }

    /// <summary>A safe display name for a Markdown attachment: replace any <c>/</c> or <c>\</c> with <c>-</c>,
    /// default to "note", ensure it ends in <c>.md</c>.
    /// Unlike an uploaded file's name, this one is a title the user or an MCP client typed - often a recording's
    /// default name with a date in it ("Mic 28/11/2026, 18:52:06") - so cutting at the last separator, as
    /// <see cref="StripPath"/> does, threw away most of it. Replacing the separators is just as safe: the result
    /// cannot pose as a path either, and the blob key never derives from the name anyway.</summary>
    public static string Markdown(string? name)
    {
        var trimmed = Safe((name ?? "").Replace('/', '-').Replace('\\', '-'));
        if (trimmed.Length == 0) trimmed = "note";
        return trimmed.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? trimmed : trimmed + ".md";
    }
}
