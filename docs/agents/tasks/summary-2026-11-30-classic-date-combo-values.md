# Classic Dynamic date-combo selections

- Restored saved and submitted selections for each classic Dynamic date-combo field.
- On edit, the selector starts with the saved date. On form redisplay, submitted day, month, and year fields take precedence as a group, including blank or omitted parts. Each field supplies its selection through a local copy of the existing template item state. The shared item and the stock template's existing selector input stay intact.
- The initial stock ShowForm and ParsePage regressions exercised a saved leap day and a separate date, a partial submission, and cleared values. All three cases failed on the base revision. Direct rendering with caller-provided selector state failed on the initial implementation and passed after the compatibility repair. The final controller tests also assert that existing shared item selections retain their values.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~FwDynamicControllerTests|FullyQualifiedName~FwVueControllerTests|FullyQualifiedName~FormUtilsTests|FullyQualifiedName~ParsePageTests'` passed all 70 tests. Build completed with zero warnings and errors.
- Verification used a stubbed model row at the controller boundary and the stock templates. It checked rendered forms without exercising live databases, copied-app template overrides, or browser submission.
