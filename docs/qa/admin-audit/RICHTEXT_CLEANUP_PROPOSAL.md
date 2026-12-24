# Rich-text: existing-content audit and cleanup proposal (NEEDS OWNER DECISION — nothing has been changed)

## What is protected now (VERIFIED on local TEST build)
1. **Save**: every rich-text field of AboutSection, Activity, ActivityDetailBlock, Product, ProductCategory, Service, SiteText, StaffProfile is sanitised centrally in `AppDbContext.SaveChanges` (`RichTextStorage`). Plain text / Markdown is stored unchanged. Allowed: p, br, strong, b, em, i, ul, ol, li, h2-h4, a (http/https/mailto/tel, rel=noopener). 
2. **Render**: public pages sanitise again (`IRichContentService.ToSafeHtml`/`ToPlainText`).
3. **Admin editor**: the stored value is sanitised before it is placed in the editor (`_RichTextEditor.cshtml`), so old unsafe content cannot execute inside the Admin screens.
4. Package `HtmlSanitizer` upgraded 9.0.892 → 11.0.103 (NuGet advisory GHSA-464h-4j8h-q5mf; `dotnet list package --vulnerable` is now clean).

## Existing data
Records saved BEFORE this fix may still hold unsafe markup in the database. They are harmless on screen (rendering sanitises) and are **not rewritten automatically**.
* Read-only audit: `RICHTEXT_EXISTING_CONTENT_AUDIT.sql` (SELECT only; run it with `PGOPTIONS='-c default_transaction_read_only=on'`). Output = table, id, column, finding, 80-char excerpt.
* Result on the local TEST database: 12 findings, all `<script>` payloads planted by earlier QA runs (Activities 5-8,10; SiteTexts 1). No production data was read.

## Proposed cleanup (only after Owner approval, on a backup)
1. Run the audit on production **read-only**; Owner reviews the list.
2. Take a database backup.
3. Re-save each flagged record via the Admin screen (the save path now sanitises) — or an approved one-off script that applies the same sanitiser and logs `table,id,column` before/after hashes.
4. Re-run the audit; expected 0 rows. Rollback = restore the backup.
