# Classic inline select and radio options

## Outcome

- Restored configured inline options and saved selections in classic select and radio controls.
- The classic Dynamic controller passes the existing option list and current value to the standard templates. Existing model and selector-file sources keep their precedence. The controls keep their existing field names, escaping and submission path.

## Verification

- The regression prepared a form from a configuration dictionary and rendered the normal classic field template for select and radio. Both cases failed on the base revision. The fixed output rendered both options, escaped the label ampersand, and marked only the saved choice selected or checked.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~FwDynamicControllerTests|FullyQualifiedName~ParsePageTests'` passed all 48 tests. The build had no errors or warnings.
- The checks exercised server-side rendering with the stock templates. A browser and configured database were unnecessary for the missing server-side markup.
