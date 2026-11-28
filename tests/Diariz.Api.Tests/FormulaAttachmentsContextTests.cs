using System.Text;
using Diariz.Api.Contracts;
using Diariz.Api.Services;
using Diariz.Api.Tests.Infrastructure;
using Diariz.Domain;
using Diariz.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace Diariz.Api.Tests;

/// <summary>A formula with the Attachments context reads the recording's attached files (notes, PDFs, Word
/// documents) through the same <see cref="IAttachmentTextResolver"/> the chat uses - so "minutes = transcript +
/// my notes" can be one formula run. And a recording run is sized to the model's real context window, not a
/// fixed 48k characters, so an hour-long meeting is not cut off before the model sees it.</summary>
public class FormulaAttachmentsContextTests
{
    private static async Task<(Recording rec, Formula formula, FormulaResult result)> Seed(
        DiarizDbContext db, Guid userId, FormulaContext context, string transcript = "Hello there, team.")
    {
        var rec = new Recording { Id = Guid.NewGuid(), UserId = userId, Title = "R", BlobKey = "k" };
        var tr = new Transcription { Id = Guid.NewGuid(), RecordingId = rec.Id, Model = "whisperx", Version = 1 };
        db.Recordings.Add(rec);
        db.Transcriptions.Add(tr);
        db.Segments.Add(new Segment
        {
            Id = Guid.NewGuid(), TranscriptionId = tr.Id, SpeakerLabel = "SPEAKER_00",
            StartMs = 0, EndMs = 1000, Original = transcript, Ordinal = 0,
        });
        var formula = new Formula
        {
            Id = Guid.NewGuid(), Scope = FormulaScope.Personal, OwnerUserId = userId, Name = "Minutes",
            ContentJson = TemplateContent.FromPrompt("Write the minutes.").Serialize(),
            Context = context, Enabled = true,
        };
        var result = new FormulaResult
        {
            Id = Guid.NewGuid(), RecordingId = rec.Id, CreatedByUserId = userId, FormulaId = formula.Id,
            Name = formula.Name, Ordinal = 0, Status = FormulaRunStatus.Generating,
        };
        db.Formulas.Add(formula);
        db.FormulaResults.Add(result);
        await db.SaveChangesAsync();
        return (rec, formula, result);
    }

    private static void Attach(DiarizDbContext db, FakeAudioStorage storage, Guid recordingId, string name,
        string? text, int ordinal)
    {
        var key = "blob-" + name;
        if (text is not null) storage.Objects[key] = Encoding.UTF8.GetBytes(text);
        db.Attachments.Add(new Attachment
        {
            Id = Guid.NewGuid(), RecordingId = recordingId, Kind = AttachmentKind.File, Name = name,
            ContentType = "text/plain", BlobKey = key, SizeBytes = text?.Length ?? 0, Ordinal = ordinal,
        });
    }

    private static Task Run(DiarizDbContext db, FakeChatStreamClient chat, FormulaRunJob job,
        IAttachmentTextResolver? attachments, FakeLlmSettingsResolver? settings = null) =>
        FormulaRunProcessor.ProcessAsync(
            db, chat, settings ?? new FakeLlmSettingsResolver(), new FakeHubContext(), job, NullLogger.Instance,
            new CapturingWebhookPublisher(), "", default, attachments);

    private static AttachmentTextResolver Resolver(FakeAudioStorage storage) =>
        new(new AttachmentExtractor(), storage, new FakeUrlFetcher());

    [Fact]
    public async Task Run_WithAttachmentsContext_SendsTheAttachedNotesToTheModel()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var userId = Guid.NewGuid();
        var (rec, formula, result) = await Seed(db, userId, FormulaContext.Transcript | FormulaContext.Attachments);
        Attach(db, storage, rec.Id, "notes.md", "Decision: go live on 3 March.", 0);
        await db.SaveChangesAsync();
        var chat = new FakeChatStreamClient();

        await Run(db, chat, new FormulaRunJob(rec.Id, null, result.Id, formula.Id, userId), Resolver(storage));

        var user = chat.LastMessages!.Last().Content;
        Assert.Contains("Hello there, team.", user);
        Assert.Contains("## Attachment: notes.md", user);
        Assert.Contains("Decision: go live on 3 March.", user);
        Assert.Equal(FormulaRunStatus.Ready, (await db.FormulaResults.FindAsync(result.Id))!.Status);
    }

    [Fact]
    public async Task Run_WithoutAttachmentsContext_DoesNotReadTheAttachments()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var userId = Guid.NewGuid();
        var (rec, formula, result) = await Seed(db, userId, FormulaContext.Transcript);
        Attach(db, storage, rec.Id, "notes.md", "Decision: go live on 3 March.", 0);
        await db.SaveChangesAsync();
        var chat = new FakeChatStreamClient();

        await Run(db, chat, new FormulaRunJob(rec.Id, null, result.Id, formula.Id, userId), Resolver(storage));

        Assert.DoesNotContain("go live", chat.LastMessages!.Last().Content);
    }

    /// <summary>One unreadable attachment (missing blob, unsupported type) is skipped, never fails the run -
    /// the same rule as the chat's "include attachments".</summary>
    [Fact]
    public async Task Run_SkipsAnUnreadableAttachment_AndStillSucceeds()
    {
        using var db = TestDb.Create();
        var storage = new FakeAudioStorage();
        var userId = Guid.NewGuid();
        var (rec, formula, result) = await Seed(db, userId, FormulaContext.Transcript | FormulaContext.Attachments);
        Attach(db, storage, rec.Id, "missing.txt", text: null, 0);
        Attach(db, storage, rec.Id, "notes.md", "Second file is fine.", 1);
        await db.SaveChangesAsync();
        var chat = new FakeChatStreamClient();

        await Run(db, chat, new FormulaRunJob(rec.Id, null, result.Id, formula.Id, userId), Resolver(storage));

        var user = chat.LastMessages!.Last().Content;
        Assert.Contains("Second file is fine.", user);
        Assert.DoesNotContain("missing.txt", user);
        Assert.Equal(FormulaRunStatus.Ready, (await db.FormulaResults.FindAsync(result.Id))!.Status);
    }

    /// <summary>The recording run used the fixed 48k-character default instead of the model's budget, so on a
    /// large-context model an hour-long meeting was still cut in half before the model saw it.</summary>
    [Fact]
    public async Task Run_SizesTheContextToTheModelBudget_NotTheFixedDefault()
    {
        using var db = TestDb.Create();
        var userId = Guid.NewGuid();
        var transcript = new string('a', 60_000) + " END-OF-MEETING";
        var (rec, formula, result) = await Seed(db, userId, FormulaContext.Transcript, transcript);
        var settings = new FakeLlmSettingsResolver();
        Assert.True(settings.Config.ContextCharBudget > 70_000, "precondition: a large model budget");
        var chat = new FakeChatStreamClient();

        await Run(db, chat, new FormulaRunJob(rec.Id, null, result.Id, formula.Id, userId), null, settings);

        Assert.Contains("END-OF-MEETING", chat.LastMessages!.Last().Content);
    }
}
