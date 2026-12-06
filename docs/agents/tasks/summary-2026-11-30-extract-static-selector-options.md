# Extracted static selector options

## Outcome / scope

Developer Tools Extract now generates a runtime ParsePage `.sel` select directive for ordinary file-backed select fields instead of the manual placeholder. It reads the configured file and selects the current `i[field]` value when the static form renders. Template-root paths stay rooted; bare and `./` config paths resolve from the controller template directory even though the generated form lives in `showform`. The existing ParsePage `multi` directive and HTML multiple attribute preserve ordinary comma-separated multiple selection.

This is public framework development on the existing .NET 10 runtime. Implementation was delegated as an exclusive packet in a separate worktree; the primary retains shared-contract decisions and independent review. The provided two-stage regression was retained and expanded. No configured database, shared application, branch operation, commit, or external write was used.

## Decisions / compatibility

Raw generated syntax is limited to `.sel` paths whose components contain ASCII letters/digits, underscore, hyphen, and internal dots, plus a simple identifier field name. Input traversal segments, empty path components, backslashes, drive paths, wildcards, percent escapes, whitespace, and template metacharacters retain the manual placeholder. Generated metadata is overwritten before classification. Existing table/model lookup precedence is preserved. The guard validates syntax; it does not add file-existence checks or alter the trusted-template reader.

Inline and model/table-backed extraction remain manual. There is no new runtime abstraction, controller/config signature change, schema/provider change, or migration requirement. The canonical select documentation records the supported forms; this additive bug fix needs no breaking-change changelog entry.

## Verification

- Before implementation: `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~DevCodeGenTests.ExtractedSelectReadsItsConfiguredTemplateAndKeepsTheSelection'` built successfully and failed both supplied path cases (0/2 passed).
- After implementation: the same command passed both supplied cases (2/2).
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~DevCodeGenTests'`: build succeeded with no warnings/errors; 47/47 tests passed. The retained cases use the full extraction template followed by the generated static form, covering root/bare/relative/nested paths, fresh runtime values, multiple selection, blank options, control attributes, escaped labels, unsafe syntax, and preserved manual sources.
- Default application build: `$taskOut = Join-Path (Get-Location) 'artifacts/assistant_extract_static_selector_options/default-build/'; dotnet build osafw-app/osafw-app.csproj "-p:OutDir=$taskOut" --verbosity quiet`: passed with no warnings/errors.
- Broader `pwsh -NoProfile -File scripts/test.ps1`: build succeeded with no warnings/errors; 1,163/1,163 Fast tests passed, with no skips. Browser and SQL Server categories were excluded by the profile.
- Scoped `Normalize-TextFiles.ps1 -Check` and explicit CRLF-aware `git diff --check`: passed for all six touched paths, including the task-owned untracked summary. The untracked-file check returned the expected added-file exit 1 without diagnostics.

No browser or provider integration is required for this pure extraction/rendering change. Two-stage tests use unique temporary template trees and remove them in `finally`; ignored build/test output remains under `artifacts/`.

## Review / residual limits

The implementation owner inspected the complete scoped diff against the consumer-contract and security-boundary criteria, including the established Extract call chain and template reader. Independent review and supplemental summary audit remain with the primary agent. No claim is made that inline/model-backed extraction, unusual field/path syntax, or filesystem-link policy is supported by this change.

- Reconciled extraction with the checkbox binding on master. CodeGen prepares the validated selector path and the existing extraction template emits the directive for the generated form. All 118 CodeGen and ParsePage tests passed, including extraction followed by runtime rendering.
