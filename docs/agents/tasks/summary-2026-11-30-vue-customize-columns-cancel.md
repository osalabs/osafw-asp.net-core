# Discard unsaved Vue column customizations when the dialog closes

- The Customize Columns dialog edits a local copy of column selection and order. Closing or canceling the dialog discards the copy, and Save uses the draft order and selected fields in the existing request.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~CustomizeColumnsCancelDiscardsUnsavedChoices'` reproduced an unchecked column appearing on reopen after Cancel (run `2b836a4a1d3a410f9c36dca356654082`). The test passed with the fix, including a later Save with both selected fields in order (run `28fd9cf9ced34dd7b5d4c85d1588fcef`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 85 tests (run `b4bb831770ad466a95ef66f06132006a`). Offline Chromium used the stock Vue toolbar and modal with local Bootstrap and draggable assets. Drag order and the close button share the same draft and dismissal code and were reviewed in source.
