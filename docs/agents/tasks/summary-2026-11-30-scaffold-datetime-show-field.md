# Show timestamps in scaffolded Dynamic and Vue modules

- Scaffolded true datetime fields now use the framework's existing `date_long` renderer on Show screens. This renders the date and time for `DATETIME2` and `DATETIMEOFFSET`. Date-only fields and the existing edit controls keep their configured types.
- Both baseline cases produced an empty Show field in the stock Classic renderer for generated Dynamic and Vue configs (run `37b04a3984bd497ba188dbb0a395ae97`). Both cases passed after the generator change (run `5cda658d5e7f4caa81cc22ca54e228c9`) with timestamp, date-only, and edit controls checked.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~DevCodeGenTests|FullyQualifiedName~DevEntityBuilderTests'` passed all 26 tests with zero build warnings or errors (run `b1f2d490830f45dbad6294587ecd853a`). Verification used synthetic schema metadata and the stock Classic ParsePage renderer. The Vue renderer was traced in source.
