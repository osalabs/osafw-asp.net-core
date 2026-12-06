# Yes/No list labels in the Dynamic demo

## Outcome

- The Dynamic demo uses its existing custom cell template to show the Boolean field as Yes or No.
- The Dynamic guide distinguishes default visible columns from custom rendered cells and points to the demo as an example.

## Verification

- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~FwDynamicControllerTests|FullyQualifiedName~FwDynamicControllerColumnFilterTests|FullyQualifiedName~DemoComputedFieldTests'` passed 39 tests.
- The focused rendering test checks the shipped config and the actual cell template for string representations of SQL Server Boolean and SQLite numeric values. It uses a disposable framework test context with no live provider database.
- Local review traced the existing custom cell selector and checked the doc link. The demo-only change leaves stored, sorted, and exported data on their existing paths.
