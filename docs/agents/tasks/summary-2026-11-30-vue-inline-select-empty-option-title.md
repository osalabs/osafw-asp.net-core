# Show configured blank-option labels in Vue inline selects

- Vue inline selects display `option0_title` as plain text for the configured blank option. The zero and empty-string wire values and the default empty label are unchanged.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~InlineSelectUsesConfiguredBlankOptionTitle'` reproduced missing text for the stock Parent and a configured empty option (run `32724a6d2cc74ed09a11a28ed06a485a`, 1/3). All three cases later passed with the exact existing PATCH values (run `00b587fa75044b439884681b2045e8cc`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 87 tests (run `d6d5b89b9c3a4df8943803143838da3d`). The integrator reviewed the localized rendering against the stock Demo metadata and inspected the offline browser evidence.
