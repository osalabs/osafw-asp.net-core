# Keep totals for nullable numeric custom report results

- A custom report keeps a numeric column right-aligned and includes its total when a SQL `NULL` arrives as an empty value. At least one numeric result is required. All-blank columns and columns with nonempty text retain their existing presentation.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~CustomReportResultTable_KeepsNullableMetricsNumeric'` reproduced the missing numeric formatting with the ordinary `12`, SQL `NULL`, `3` result (run `4dd0ec1f722c46b1bbfb6127c9391d65`). The same stored report test passed with a total of `15` and confirmed the all-blank and nonnumeric controls (run `5dedf0ba9fd4461c9d2f9715bf2990af`).
- The Fast selection for `FwReportsTests` and `FwReportScheduleSqliteTests` passed all 57 tests (run `b741c8a1137b45b688935279f95d5c76`). Verification used a disposable SQLite database.
