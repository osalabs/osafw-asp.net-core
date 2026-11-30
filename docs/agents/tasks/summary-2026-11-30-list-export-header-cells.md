# Preserve configured list-export header cells

## Outcome

- Standard Dynamic and Vue list exports keep each selected `view_list_map` label in its own CSV or HTML/XLS header cell. Labels such as `Last, First` retain their punctuation and stay aligned with the selected data columns.
- CSV shares its existing cell-escaping rules with configured headers. HTML/XLS sends intact labels to the existing stock templates and keeps their escaping and row streaming. The public string-based export helpers retain their header formats and signatures, including the optional XLS template directory.

## Verification

- With the regression test added on the unchanged runtime, `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~ExportKeepsPunctuationInsideItsHeaderCell'` failed for both CSV and XLS because each header had an extra cell.
- With the fix, `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~CalculatedDynamicListTests|FullyQualifiedName~FwVueControllerTests|FullyQualifiedName~UtilsTests'` passed 167 tests. The regression runs the Dynamic list and shared export entry points, parses the response CSV and stock HTML/XLS table, and checks the exact headers, selected order, and corresponding row values.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast` passed 1,138 tests. The build reported zero warnings and errors.
- Verification uses test-owned responses and a stand-in DB. Spreadsheet application behavior was not exercised.
