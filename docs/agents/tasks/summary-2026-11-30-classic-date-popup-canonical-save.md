# Classic date-popup saves under non-Gregorian calendars

## Outcome

- Preserved the selected SQL date on classic date-popup saves under non-Gregorian server calendars.
- The Dynamic controller normalizes the submitted date using the application date format. For an actual SQL DATE field under a non-Gregorian server calendar, it passes the date to the existing binder as an unspecified DateTime. The scoped conversion applies to valid date-only values in the date-popup branch.

## Verification

- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~ClassicDatePopup_SaveActionPreservesTheSelectedCalendarDate'` reproduced both leap-date cases persisting SQL NULL under ar-SA and th-TH. Three baseline controls passed for Gregorian DATE, blank DATE, and DATETIME saved at midnight with an Eastern user timezone.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~SQLiteFwTests|FullyQualifiedName~FwDynamicControllerTests|FullyQualifiedName~FwModelDateTimeInputTests|FullyQualifiedName~DateUtilsTests'` passed all 39 cases. The regression exercises the stock SaveAction and checks date persistence in a disposable SQLite file.
- `dotnet build osafw-app/osafw-app.csproj --nologo` passed with zero warnings or errors. `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast` passed all 1,141 tests.
- Provider execution used SQLite. SQL Server applicability follows the shared DATE binder and was verified in source.
