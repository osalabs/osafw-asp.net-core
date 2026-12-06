# Malformed selector rows in ParsePage

## Outcome

- Native ParsePage select, radio, and selected-value tags skip file rows that have no pipe separator. Valid rows retain their order, label text, and selection behavior.

## Verification

- All three file-rendering cases raised an index exception on the baseline when a malformed row preceded the selected option.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~ParsePageTests|FullyQualifiedName~FwParserIsolationTests|FullyQualifiedName~SelectTemplateCacheTests'` passed 69 tests. The direct rendering cases cover select and radio selection and the selected label with a later pipe.
- Local review checked that each existing renderer retains its own trimming, escaping, and label handling for valid rows.
