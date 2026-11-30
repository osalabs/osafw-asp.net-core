# Classic modal autocomplete

## Outcome

- Initialized classic autocomplete after the framework inserts remote modal content. The modal reuses the scoped page initializer after running the content scripts.
- Retained framework-created vendor instances for disposal when the modal replaces or removes its content. The existing preinitialized-widget check lets callers retain ownership of instances they create. Initialization skips inputs detached while the vendor loads.

## Verification

- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~RemoteClassicModal_InitializesAndDisposesStockAutocomplete'` reproduced the missing autocomplete behavior on the baseline and passed with the fix. The test opened a real framework modal, rendered the stock classic field, routed a local response to the vendored plugin, and verified keyboard selection. Closing and reopening selected a second result, sent one lookup each time, and disposed each owned instance on close.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~UsabilityBrowserTests|FullyQualifiedName~CardLayoutBrowserTests'` passed all 12 tests with zero build warnings or errors. Browser verification used offline Chromium fixtures and local frontend assets.
- In a scratch checkout with the published modal attachment initialization applied, `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~RemoteClassicModal'` passed both controls' combined cases.
- `node --check osafw-app/wwwroot/assets/js/fw.js`, `node --check osafw-app/wwwroot/assets/js/fw-modal.js`, and `git diff --check` passed. All five changed files use strict UTF-8 without BOM and CRLF line endings.
