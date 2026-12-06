# Render standalone carriage returns in the ParsePage newline modifier

- `nl2br` turns LF, CRLF, and standalone CR into one `<br>` per line ending. The existing modifier works for multiline text in stock plaintext views and HTML exports.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~parse_string_nl2brTest'` reproduced two failures involving CR-only line endings (run `6d0caad6a44240e0bd9762550185933f`, 2/4). The final Fast selection for `ParsePageTests` and `UtilsTests` passed all 119 tests, including all four newline cases (run `bbd36aeab9d54fcf8297a9edc8aa9bab`).
- The integrator reviewed the localized modifier change and retained test evidence.
- December 4 integration with the date-filter, autocomplete, and zero-bound changes passed 126/126 Fast tests across ParsePageTests, FwDynamicControllerTests, and UtilsTests (run 8116631a24114d58851a630c65e34577). The build had zero warnings or errors. Instruction validation passed on the combined tree.
