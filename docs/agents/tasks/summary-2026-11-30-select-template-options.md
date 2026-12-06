# Select-template options and malformed rows

## Outcome

- The shared options reader now skips lines with no pipe separator. Valid rows still keep their file order, language marker handling, blank labels, and any additional pipes in a label.
- This preserves options for Dynamic/Vue fields and list filters that use the same reader.

## Verification

- The existing options regression, extended with a malformed row before valid entries, failed on the unchanged reader with IndexOutOfRangeException.
- The focused Fast run with `FullyQualifiedName~SelectTemplatesResolveNamesAndOptions` reproduced the failure. The final Fast run with `FullyQualifiedName~FormUtilsTests|FullyQualifiedName~SelectTemplateCacheTests|FullyQualifiedName~FwDynamicControllerColumnFilterTests` passed 30 tests.
- Local review traced the callers in Dynamic field options, Vue field options, and list column filters. The change is limited to malformed option rows, so browser and provider-specific tests were outside the touched behavior.
