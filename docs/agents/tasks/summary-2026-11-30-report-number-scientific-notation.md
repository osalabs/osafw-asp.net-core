# Accept scientific notation in custom report number filters

- Custom report `number` parameters accept native number input such as `1e-2` and bind it as a decimal. The existing invariant and localized decimal formats remain accepted. Group separators in an exponent input remain invalid.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~CustomReportSqlParams_AcceptsScientificNotationForNumber'` reproduced the decimal parse error before the fix (run `ff6d615839924851a5d6fb102a92e11d`) and then passed (run `5f6c42b873654ed49320ea8fd7595f31`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~FwReportsTests'` passed all 50 tests (run `8260b38493624eed9bff9b8742ca25bb`). Verification covered `buildSqlParams` without a live database.
