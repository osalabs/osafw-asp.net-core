# Sidebar icons - 2026-11-15

## Outcome

Updated Knowledge Base to book, Lookup Manager to table, and DB Updates to database-up. Pages, Developer Tools and all Demo icons retain their existing icons. Reused the installed Bootstrap Icons 1.13.1 font and the shared icon-partial convention; added two small partials. No dependency, route, permission, behavior, or layout changes.

## Verification and review

- Live authenticated browser check confirmed all three new icons render with their labels and that Pages, Developer Tools and Demo icons remain unchanged. No application restart was needed.
- Verified the installed CSS defines all three icon classes and each sidebar include resolves to an existing partial.
- Scoped strict UTF-8/no-BOM/CRLF and Git whitespace checks passed. Inspected the complete diff, including new partials.
- Local second-pass review: no blocking findings. Build, database and automated interaction tests are not required for this static icon substitution. No canonical contract or breaking-upgrade documentation changes apply.
- User authorized commit/push. Unrelated untracked work was preserved.

## Next review

The earlier Vue select-all indicator observation still matches current code: the header counts stored keys while unchecked rows retain false-valued entries. It remains outside this icon change. Export-scope wording, decorative-icon accessibility and broader role/task/layout review are follow-ups, not implemented fixes in this batch.
