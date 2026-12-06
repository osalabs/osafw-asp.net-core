# Require a title when saving a new Classic column view

- The Save New View dialog uses native required-field validation and accepts Enter. Submitting a title still uses the existing outer view form and its request fields. An empty name stays in the dialog without submitting the current-view form.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~ClassicSaveNewViewRequiresATitleAndAcceptsEnter'` showed the empty title triggered a current-view submission before the fix (run `780211b523b14129b6c3533a73363a9e`). The focused test then showed that an empty title does not submit and a title entered by keyboard does (run `429be4c5332348439e441f847751a15b`).
- The `UsabilityBrowserTests` selection passed all 10 tests (run `8fc115d1486746b0825ef0db5d089b84`). Offline Chromium used the rendered ParsePage modal, stock local jQuery and Bootstrap, and observed the outer form submission.
