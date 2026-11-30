# Validate completed classic date combinations

- Blocked saves for completed classic date combinations that cannot represent a calendar date.
- When all three parts are present, the existing calendar conversion must produce a valid result. An invalid combination adds the standard field error before model writes. The configured form keeps the same names and handling for valid dates, optional blank or partial selections, and submissions that use a scalar date.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~ClassicDateCombo_BlocksSaveForAnImpossibleCompletedDate'` reproduced acceptance of a non-leap-year February 29 on the base revision. The three ordinary controls passed.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~OptionalValidationIssuesTests|FullyQualifiedName~FwDynamicControllerTests|FullyQualifiedName~FromUtilsTests'` passed all 46 tests. `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast` passed all 1,140 tests, and `dotnet build osafw-app/osafw-app.csproj --nologo` built without warnings or errors.
- The regression exercised the stock Dynamic SaveAction and checked that the invalid form raises its field error before any writes to the existing memory model fixture. Browser and live database execution were outside verification.
