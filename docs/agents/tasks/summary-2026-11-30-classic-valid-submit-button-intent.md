# Use the valid Classic submit button’s return action

- The shared Classic submit handler attaches the clicked button's name and value after browser validation succeeds. A blocked Save and Add New click leaves the next plain Save free of its return action. Valid named submissions keep the existing delayed and refresh paths.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~ClassicSave_UsesOnlyTheActionOfTheValidButtonClick'` reproduced the leaked `route_return=New` in the next POST (run `efd792a01c904b3caa6df5940aa5f8f5`). The same stock header and required-field flow passed with ordinary and named submit requests (run `d51e58f332094f37861f1db6c38936ef`).
- The browser selection for Classic usability, cron editor, optional validation, and card layout passed all 15 tests (run `c45aaf3be76a4575b435c7bccc71ee94`). Offline Chromium used local assets and intercepted POSTs.
