# Classic demo dependent parent lookup

## Outcome

- The classic Demos form now uses a display-only Parent category filter, matching the relationship already demonstrated by its Dynamic counterpart.
- The posted filter refreshes the form through the existing refresh-only action flow. The model's parent lookup limits the displayed choices and keeps the currently selected parent available when the filter changes. The category filter is outside the model save fields.

## Verification

- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~AdminDemosControllerTests|FullyQualifiedName~FwModelLookupTests|FullyQualifiedName~DemoComputedFieldTests'` passed 16 tests.
- The new disposable SQLite check asserted the actual ShowForm page state includes the matching option and the current selection, and excludes an unselected row outside the chosen category. It also checks the rendered filter control and retained option.
- Local review traced the template, existing refresh-only route, save allowlist, and model lookup. Verification covers posted form state and lookup results. A full hosted browser flow was outside the scoped demo check.
