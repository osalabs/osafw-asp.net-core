# SQL date calendar parsing

- Parsed canonical SQL dates with the Gregorian calendar under non-Gregorian server cultures.
- DateUtils.SQL2Date continues to accept the existing SQL date and datetime formats. It parses with the invariant culture and preserves the wall-clock value with an unspecified time zone. Generic database input parsing and localized date formatting are outside this helper change.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~SQL2Date'` passed the existing case and reproduced both new failures under Arabic and Thai server cultures. `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~DateUtilsTests|FullyQualifiedName~ParsePageTests|FullyQualifiedName~FwModelUserInputTests'` passed all 72 tests after the fix.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast` passed all 1,138 tests. `dotnet build osafw-app/osafw-app.csproj --nologo` passed with zero warnings or errors. Tests checked the canonical formats and their shared consumer group without a live database.
