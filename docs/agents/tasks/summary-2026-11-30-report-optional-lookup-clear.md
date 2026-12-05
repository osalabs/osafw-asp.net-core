# Let optional report lookups clear to All

- A submitted empty choice in an optional custom report lookup stays selected and binds SQL `NULL`. An omitted lookup still uses its configured default. Required inputs, other filter types, and frozen schedules retain their existing handling.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~CustomReport_OptionalLookupUsesDefaultOnlyWhenOmitted'` reproduced the explicit empty choice being replaced with the configured default (run `aeba638c57b44fd5a2b94441ab37351b`, 2/3). All three cases then passed through the stored report, covering missing, empty, and nonempty values in both the filter state and SQL binding (run `e11d60731c774cd78ba79501a9c1634e`).
- The Fast selection for `FwReportsTests`, `FwEmailTests`, and `FwReportScheduleSqliteTests` passed all 99 tests (run `9d94fb355efe41b490a0e3aaae64d910`). Verification used fixture database/SMTP implementations and disposable SQLite.
