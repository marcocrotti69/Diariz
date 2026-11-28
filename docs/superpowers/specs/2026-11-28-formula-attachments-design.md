# Formulas read the recording's attachments

Date: 2026-11-28 · Fork PR #10 · Release 0.282.0

## Problem
Minutes are often written from two sources: the transcript and notes taken during the meeting (a Markdown file,
a Word document, a PDF handed out). Diariz stores those as recording attachments, and the chat can already read
them ("include attachments"), but a formula could not: `FormulaContext.Attachments` existed as a flag, the editor
hid it, and `FormulaContextBuilder` ignored it ("Phase 1 - not implemented"). So "minutes = transcript + my
notes" could not be a formula.

A second, related limit: a recording-scoped run built its context with the fixed 48,000-character default, while
the folder run already used the model's budget (`LlmRequestConfig.ContextCharBudget`). On a large-context model
an hour-long meeting was cut in half before the model saw it.

## Decision
- The formula editor shows **Attachments** among the context checkboxes (bit 4, unchanged).
- `FormulaRunProcessor.BuildRecordingContextAsync` loads the recording's attachments in display order and turns
  each into text with `IAttachmentTextResolver` - the same service the chat uses: files extracted (PDF, Office,
  text/Markdown, email, calendar), URLs fetched behind the SSRF guards. One that cannot be read is skipped; the
  run never fails over it.
- `FormulaContextBuilder` puts each attachment under `## Attachment: <name>`, after the other sections.
- **Budget:** attachments get at most half of the budget (a huge PDF is cut with `[attachment truncated]`), and the
  other sections share what is left and are the part truncated (`[context truncated]`). Notes are what minutes are
  written from, so a long transcript must not push them out; a huge document must not push the transcript out.
- A recording run uses the model's context budget, as the folder run already did.
- The resolver is optional in the static processor signatures (`attachments = null`), resolved from DI in
  `FormulaRunWorker` and injected into `FormulaRunner`. Folder runs read each meeting's own attachments.

## Not in scope
Folder-level attachments (`SectionAttachments`) in folder runs; images (no OCR in this path).

## Tests
`FormulaContextBuilderTests`: section per attachment, flag off excludes them, no attachments gives the fallback,
over budget the transcript is truncated and attachments kept, a huge attachment is capped to half.
`FormulaAttachmentsContextTests`: an end-to-end run sends the attached notes to the model, does not read them
without the flag, skips an unreadable attachment and still succeeds, and sizes a recording run to the model budget.
Web: the editor shows the checkbox and saves bit 4.
