using System.Text;
using System.Text.Json;
using Diariz.Api.Configuration;
using Diariz.Api.Mcp;
using Diariz.Api.Services;
using Diariz.Api.Tests.Infrastructure;
using Diariz.Api.Tools;
using Diariz.Domain;
using Diariz.Domain.Entities;
using Microsoft.Extensions.Options;

namespace Diariz.Api.Tests;

/// <summary>The two tools that let a local Claude Code write meeting minutes over MCP: <c>get_attachments</c> reads
/// the notes and documents attached to a recording, and <c>save_markdown_attachment</c> files the finished
/// Markdown back onto it - so "minutes = transcript + my notes" runs on the user's own Claude Code and the result
/// lands in Diariz, ready to download. Both are owner-scoped like every other tool.</summary>
public class McpAttachmentToolsTests
{
    private static JsonElement Args(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static Guid SeedRecording(DiarizDbContext db, Guid userId, string name, long quota = 1_000_000)
    {
        if (!db.Users.Any(u => u.Id == userId))
            db.Users.Add(new ApplicationUser { Id = userId, UserName = $"{userId}@x.test", Email = $"{userId}@x.test", QuotaBytes = quota });
        var id = Guid.NewGuid();
        db.Recordings.Add(new Recording
        {
            Id = id, UserId = userId, Title = name, Name = name, BlobKey = "k", Status = RecordingStatus.Transcribed,
        });
        db.SaveChanges();
        return id;
    }

    private static void Attach(DiarizDbContext db, FakeAudioStorage storage, Guid recordingId, string name,
        string? text, int ordinal)
    {
        var key = $"blob-{recordingId}-{name}";
        if (text is not null) storage.Objects[key] = Encoding.UTF8.GetBytes(text);
        db.Attachments.Add(new Attachment
        {
            Id = Guid.NewGuid(), RecordingId = recordingId, Kind = AttachmentKind.File, Name = name,
            ContentType = "text/plain", BlobKey = key, SizeBytes = text?.Length ?? 0, Ordinal = ordinal,
        });
        db.SaveChanges();
    }

    private static GetAttachmentsTool Reader(DiarizDbContext db, FakeAudioStorage storage) =>
        new(db, new AttachmentTextResolver(new AttachmentExtractor(), storage, new FakeUrlFetcher()));

    private static SaveMarkdownAttachmentTool Writer(DiarizDbContext db, FakeAudioStorage storage) =>
        new(db, new MarkdownAttachmentWriter(db, storage, new StorageUsage(db), Options.Create(new AttachmentOptions())));

    private static ChatToolContext Ctx(Guid userId) => new(userId, []);

    // ---- get_attachments ----

    [Fact]
    public async Task GetAttachments_ReturnsEachAttachmentsText_UnderItsName_InOrder()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var me = Guid.NewGuid();
        var rec = SeedRecording(db, me, "Kickoff");
        Attach(db, storage, rec, "agenda.txt", "1. Scope", 1);
        Attach(db, storage, rec, "notes.md", "Decision: go live in March.", 0);

        var result = await Reader(db, storage).ExecuteAsync(Args($$"""{"recording_id":"{{rec}}"}"""), Ctx(me), default);

        Assert.Contains("notes.md", result);
        Assert.Contains("Decision: go live in March.", result);
        Assert.Contains("agenda.txt", result);
        Assert.True(result.IndexOf("notes.md", StringComparison.Ordinal) < result.IndexOf("agenda.txt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetAttachments_NamesTheOnesItCouldNotRead()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var me = Guid.NewGuid();
        var rec = SeedRecording(db, me, "Kickoff");
        Attach(db, storage, rec, "lost.txt", text: null, 0);

        var result = await Reader(db, storage).ExecuteAsync(Args($$"""{"recording_id":"{{rec}}"}"""), Ctx(me), default);

        Assert.Contains("lost.txt", result);
        Assert.Contains("could not be read", result);
    }

    [Fact]
    public async Task GetAttachments_SaysSo_WhenThereAreNone()
    {
        using var db = TestDb.Create();
        var me = Guid.NewGuid();
        var rec = SeedRecording(db, me, "Kickoff");

        var result = await Reader(db, new FakeAudioStorage()).ExecuteAsync(Args($$"""{"recording_id":"{{rec}}"}"""), Ctx(me), default);

        Assert.Contains("no attachments", result);
    }

    [Fact]
    public async Task GetAttachments_DoesNotReadSomeoneElsesRecording()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var owner = Guid.NewGuid();
        var rec = SeedRecording(db, owner, "Private");
        Attach(db, storage, rec, "secret.md", "SECRET", 0);

        var result = await Reader(db, storage).ExecuteAsync(Args($$"""{"recording_id":"{{rec}}"}"""), Ctx(Guid.NewGuid()), default);

        Assert.DoesNotContain("SECRET", result);
        Assert.Contains("No matching recording", result);
    }

    // ---- save_markdown_attachment ----

    [Fact]
    public async Task Save_StoresTheMarkdown_AsAnAttachmentOnTheRecording()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var me = Guid.NewGuid();
        var rec = SeedRecording(db, me, "Kickoff");

        var result = await Writer(db, storage).ExecuteAsync(
            Args($$"""{"recording_id":"{{rec}}","name":"Verbale kickoff","content":"# Verbale\n\n- punto"}"""), Ctx(me), default);

        var a = Assert.Single(db.Attachments.Where(x => x.RecordingId == rec));
        Assert.Equal("Verbale kickoff.md", a.Name);
        Assert.Equal("text/markdown", a.ContentType);
        Assert.Equal("# Verbale\n\n- punto", Encoding.UTF8.GetString(storage.Objects[a.BlobKey!]));
        Assert.Contains("Verbale kickoff.md", result);
    }

    /// <summary>A recording's default name carries a date with slashes ("Mic 28/11/2026, 18:52:06"), and a client
    /// naming the minutes after it must not lose everything before the last slash: the separators become hyphens,
    /// so the name stays readable and still cannot pose as a path.</summary>
    [Fact]
    public async Task Save_KeepsANameWithSlashes_ReplacingThemWithHyphens()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var me = Guid.NewGuid();
        var rec = SeedRecording(db, me, "Kickoff");

        await Writer(db, storage).ExecuteAsync(
            Args($$"""{"recording_id":"{{rec}}","name":"Verbale kickoff Mic 28/11/2026, 18:52:06","content":"# V"}"""), Ctx(me), default);

        var a = Assert.Single(db.Attachments.Where(x => x.RecordingId == rec));
        Assert.Equal("Verbale kickoff Mic 28-11-2026, 18:52:06.md", a.Name);
    }

    [Fact]
    public async Task Save_FindsTheRecordingByName()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var me = Guid.NewGuid();
        var rec = SeedRecording(db, me, "coro-epipoli");

        await Writer(db, storage).ExecuteAsync(
            Args("""{"recording":"epipoli","name":"Verbale","content":"# V"}"""), Ctx(me), default);

        Assert.Single(db.Attachments.Where(x => x.RecordingId == rec));
    }

    /// <summary>A write must land on exactly one recording: an ambiguous name is refused, listing the matches,
    /// rather than guessing.</summary>
    [Fact]
    public async Task Save_RefusesAnAmbiguousName()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var me = Guid.NewGuid();
        SeedRecording(db, me, "Weekly 1");
        SeedRecording(db, me, "Weekly 2");

        var result = await Writer(db, storage).ExecuteAsync(
            Args("""{"recording":"weekly","name":"V","content":"# V"}"""), Ctx(me), default);

        Assert.Empty(db.Attachments);
        Assert.Contains("Weekly 1", result);
        Assert.Contains("Weekly 2", result);
    }

    [Fact]
    public async Task Save_CannotWriteOntoSomeoneElsesRecording()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var rec = SeedRecording(db, Guid.NewGuid(), "Private");
        var intruder = Guid.NewGuid();
        SeedRecording(db, intruder, "Mine");

        var result = await Writer(db, storage).ExecuteAsync(
            Args($$"""{"recording_id":"{{rec}}","name":"V","content":"# V"}"""), Ctx(intruder), default);

        Assert.Empty(db.Attachments);
        Assert.Contains("No matching recording", result);
    }

    [Fact]
    public async Task Save_RespectsTheStorageQuota()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var me = Guid.NewGuid();
        var rec = SeedRecording(db, me, "Kickoff", quota: 10);

        var result = await Writer(db, storage).ExecuteAsync(
            Args($$"""{"recording_id":"{{rec}}","name":"V","content":"{{new string('x', 100)}}"}"""), Ctx(me), default);

        Assert.Empty(db.Attachments);
        Assert.Contains("quota", result, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Save_RequiresContent()
    {
        using var db = TestDb.Create();
        var me = Guid.NewGuid();
        var rec = SeedRecording(db, me, "Kickoff");

        var result = await Writer(db, new FakeAudioStorage()).ExecuteAsync(
            Args($$"""{"recording_id":"{{rec}}","name":"V","content":"  "}"""), Ctx(me), default);

        Assert.Empty(db.Attachments);
        Assert.Contains("content", result, StringComparison.OrdinalIgnoreCase);
    }

    // ---- where the tools appear ----

    /// <summary>The in-app chat already has add_as_attachment (the user picks the target in the UI), so the
    /// direct writer is offered to MCP clients only: two ways to attach would only confuse the chat model.</summary>
    [Fact]
    public async Task Save_IsExposedOverMcp_ButNotOfferedToTheInAppChat()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var save = Writer(db, storage);
        var read = Reader(db, storage);
        var registry = new ChatToolRegistry([save, read]);
        var resolver = new ChatToolSettingsResolver(db, registry, Options.Create(new ChatOptions { ToolsEnabled = true }));

        var settings = await resolver.ResolveAsync(Guid.NewGuid());

        Assert.DoesNotContain(settings.ActiveTools, t => t.Name == "save_markdown_attachment");
        Assert.Contains(settings.ActiveTools, t => t.Name == "get_attachments");
        Assert.Contains(McpToolProjection.Expose(registry.All), t => t.Name == "save_markdown_attachment");
        Assert.False(save.ReadOnly);
    }
}
