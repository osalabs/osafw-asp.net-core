# Shared usability refinements - 2026-11-14

## Outcome and scope

Implemented the accepted generated-form labels, record headings and empty-selection bulk-action improvements, with follow-up feedback through 2026-11-15. The user requested no commit. Existing Save/Cancel/autosave behavior is unchanged. No business records were changed by this batch.

- Generated Vue labels target unique control IDs using the pinned Vue 3.5 API. Grouped choices retain individual labels; date parts have distinct names. Static/read-only values avoid dangling native labels, and create-only inputs regain labels on new forms. Custom components and inline list-cell editors remain separate surfaces.
- Standard classic and Vue headers show `View [record name]` / `Edit [record name]` in the existing title. There is no extra identity row or appended internal ID. Names are escaped; `record_title` overrides the display name. Create, unnamed and explicit `is_hide_record_identity` cases retain their authored titles. Vue checks canonical response IDs, with a legacy nested-ID fallback, to avoid stale names and support custom primary keys. Classic names such as `0` and `false` remain valid display text.
- Scheduled Tasks uses the standard heading, including its page-title template. Knowledge Base keeps its article title as an example of opting out. Fully custom headers retain their titles. `docs/CHANGELOG.md` explains the opt-out for copied applications with specialized standard-header titles.
- Classic/Vue bulk action bars appear only for a nonempty selection. Classic history restoration updates the count after the browser restores checked inputs, using a deferred pageshow handler. Deletion guards are unchanged.
- Fixed Vue ignoring saved List Actions on Left: `FwVueController.setScopeInitial` now applies effective display settings before copying globals into the initial response. Previously the later renderer applied settings after this snapshot. Explicit per-screen Boolean overrides still win; reload an open Vue page after changing the setting.
- Asset version is `0.26.1114.3`. No schema, provider, package or persistence changes.
- Architecture intent lives in `architecture.md`; layout rationale and header contracts live in `layout.md`; Vue configuration behavior lives in `dynamic.md`. The docs index links the canonical owners rather than adding a separate design manual.

## Verification

- Both affected Browser classes passed 93/93 with zero build warnings/errors after the compact-heading revision: `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~UsabilityBrowserTests|FullyQualifiedName~VueInteractionBrowserTests'`. Results: `artifacts/test-runs/9f2f9ae12062424b859647ff9bd72e6b/Browser/results.trx`.
- Follow-up literal-name and specialized-heading rendering regression passed 1/1 after review corrections (`ae8edeef1d684765be82c7b74fa0821d`).
- Saved-setting regression reproduced both incorrect directions before the Vue fix (2/2 failed, `5134ec07a9974dedbe5fffb248ab8db8`). The fixture then needed explicit model initialization; raw JSON-conversion tests now isolate the display loader so they retain their original conversion coverage.
- Final server verification: `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~FwVueControllerTests|FullyQualifiedName~SettingsStoreTests'`: 33/33 passed, clean build. Results: `artifacts/test-runs/59e7d5a5b5cd4ce3858f6e1e118725e0/Fast/results.trx`.
- Final focused browser verification: `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~ClassicRecordTitlesEscapeNamesAndPreserveFallbackAndCustomTitles|FullyQualifiedName~RowButtonAlignmentUsesBooleanGlobalsAndPreservesOverrides|FullyQualifiedName~FixedWidthRowActionsRemainInsideTheirCellAndClickable'`: 4/4 passed, clean build. Results: `artifacts/test-runs/0e61cb7fc4904208a1cb187c402430e3/Browser/results.trx`.
- Live checks on 2026-11-14 confirmed asset version .3, compact Users/Vue headings, generated Title-label focus, classic Back restoring selected count/bar, Vue selection counts 0/1/2/0, and new-form Save/Cancel with Cancel returning to the list. No client errors were recorded on the checked Vue screen. The latest server settings fix and final Cron/KB behavior have automated coverage but have not been rechecked in the running development app after a rebuild/restart.
- Earlier interaction review confirmed classic search/page retention when returning through the list breadcrumb; classic/Vue page changes cleared selection. Temporary filtering was reset; column/density preferences were not changed.

## Review and remaining checks

Independent review follows the ordinary reviewer route with the consumer-contract overlay. Earlier reviews resolved canonical/custom-key identity, dangling-label and literal-name cases. The maintainer subsequently chose standard Cron headings while retaining Knowledge Base as the authored-title example. Final delta review and summary audit completed with no blocking findings. Scoped UTF-8/no-BOM/CRLF, tracked/new-file whitespace and local documentation-link checks passed.

Source changes remain uncommitted. To review the latest server fix, rebuild/restart the development app, enable List Actions on Left, then reload Demo Vue and Demo Dynamic; both should place row actions before data columns. Turn the setting off and reload to verify the reverse. Check Scheduled Tasks shows View plus its name and Knowledge Base keeps its article title. Native screen-reader behavior and a full role/module audit remain outside this bounded change. Tests use isolated resources; no SQL Server/schema behavior changed.

## Next interaction-review observations

- Top-toolbar Export follows list filters independently of checked rows and uses the controller export row limit. Wording clarification is a possible next improvement; export behavior was not changed or a downloaded file verified.
- A separate pre-existing Vue select-all indicator issue remains: list-table-header compares stored selection-key count with row count even though unchecked entries remain false-valued keys. This was identified by code inspection and is outside the approved fixes.
