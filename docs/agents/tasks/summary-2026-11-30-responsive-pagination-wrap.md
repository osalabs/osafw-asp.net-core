# Responsive pagination wrapping

## Outcome

- Wrapped the standard classic and Vue pagination lists with Bootstrap's flex utility so an eleven-page window fits narrow viewports.
- The fixture rendered both classic templates and the real Vue component with local Bootstrap and site CSS. It included numbered links, previous and next controls, and the page size selector. All three versions overflowed at 320px on the baseline. After the fix, each wrapped at 320px and 360px and fit on one row at 1280px.

## Verification

- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~PaginationWrapsAtNarrowWidths'` reproduced the overflow in all three cases on the baseline, then passed all three after the fix.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~UsabilityBrowserTests|FullyQualifiedName~VueInteractionBrowserTests'` passed all 96 tests with zero build warnings or errors. Both runs used offline Playwright fixtures and local browser and frontend assets.
- `git diff --check` passed. All seven changed files use strict UTF-8 without BOM and CRLF line endings.
