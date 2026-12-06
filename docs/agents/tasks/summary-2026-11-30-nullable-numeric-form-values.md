# Blank nullable number inputs

## Outcome

- Clearing an optional floating-point or decimal form field now saves SQL NULL through the same model conversion used by nullable integer fields.
- The conversion requires an exact empty string and nullable column metadata. Explicit zero, nonempty text, whitespace, and nonnullable fields continue through the existing conversion path. Direct DB conversions keep their existing handling.

## Verification

- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~ClassicSave_PreservesBlankNullableNumbersAndExplicitValues'` reproduced the defect in the stock classic SaveAction on a disposable SQLite schema. The blank case stored non-NULL values in both optional columns. The zero, whitespace, and nonempty cases passed on the baseline.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~SQLiteFwTests|FullyQualifiedName~FwModelUserInputTests|FullyQualifiedName~FwModelDateTimeInputTests|FullyQualifiedName~DBPureTests|FullyQualifiedName~FwAdminControllerTests'` passed all 43 tests on the final diff. The fixture checks both persisted numeric types, exact input handling, required columns, and raw DB conversions.
- `dotnet build osafw-app/osafw-app.csproj --nologo` passed with zero warnings and errors. `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast` passed all 1,140 tests before the unchanged SQLite regression moved to a separate insertion point. The scoped tests passed again after that move.
- Verification invoked the classic save action directly with form fields and used SQLite for persistence. SQL Server type mapping was checked in source. No live SQL Server or browser form was used.
