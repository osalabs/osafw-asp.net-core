# Honor the configured placeholder in Classic autocomplete

- The stock Classic autocomplete input renders one placeholder. It uses configured text with ordinary ParsePage escaping and retains the existing generic hint when the setting is missing or empty.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~ClassicAutocomplete_RendersOneConfiguredOrDefaultPlaceholder'` reproduced the duplicate configured attribute (run `3ef05c48dfbd45c8a3bb263b6320a967`, 2/3). All three cases passed after the change (run `878fa585e72b41e782a98a8a1e018880`).
- The Fast selection for `FwDynamicControllerTests` and `ParsePageTests` passed all 49 tests (run `5d3d3090ea934d1e922de1bd1d19da17`). The integrator reviewed the localized rendering change against the active form path and retained ParsePage results.
- December 4 follow-up reduced the retained regression to configured and omitted placeholder cases. It checks for one nonempty attribute and for the configured value when supplied. General escaping and default behavior remain in ParsePage tests. The final focused Fast selection passed 2/2 (run c05ce4631d064dec9973d3f5cca5cbc5).
