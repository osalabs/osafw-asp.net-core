# Approximate numbers in scaffolded forms

## Outcome

- Scaffolded classic and Vue number inputs for approximate SQL numeric columns now use the native `step="any"`, so values such as `1.25` are valid without a manually configured increment.
- An explicit `ui.step` still controls the generated increment. Both live-schema fixed-point fields and the Entity Builder's legacy decimal and currency definitions retain their previous generated behavior.

## Verification

- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~UpdateControllerConfig_AllowsFractionalReadingsFromRealColumns'` reproduced the issue in both generator cases on the base revision. The first candidate also reproduced the fixed-point compatibility issue before the legacy subtype check was added.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~DevCodeGenTests|FullyQualifiedName~DevEntityBuilderTests|FullyQualifiedName~SQLiteDBTests'` passed all 37 tests. The regression reads a disposable SQLite schema, checks generated field metadata and renders the stock ParsePage number control.
- `dotnet build osafw-app/osafw-app.csproj --nologo` passed with zero warnings and errors. `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast` passed all 1,138 tests.
- An offline Playwright probe piped to `node -` verified Chromium rejects `1.25` with `step="0.1"`, accepts it with `step="any"`, and rejects `1.23` with explicit `step="0.25"`. The probe used isolated number inputs. SQL Server's shared `FLOAT` and `REAL` mapping was checked in source. No live SQL Server or deployed browser form was used.
