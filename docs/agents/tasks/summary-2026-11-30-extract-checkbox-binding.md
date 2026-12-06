# Extracted read-only checkbox binding

## Outcome

- Static Show extraction now binds a read-only checkbox to its configured field. The ShowForm extraction fallback uses the same binding.
- The generated checkbox stays disabled and uses the existing checked-attribute generation shared with switches.

## Verification

- The render-twice regression failed for Show and ShowForm checkboxes on the baseline. The existing switch passed as a control.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~DevCodeGenTests|FullyQualifiedName~ParsePageTests|FullyQualifiedName~DevCodeGenMarkdown_PreservesTrustedOptionForExtractedViews'` passed 66 tests.
- The regression checks rendered checked and unchecked states with opposing values in the old placeholder field, as well as the disabled attribute.
