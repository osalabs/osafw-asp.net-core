# Derive scaffolded model names consistently across locales

- Entity Builder uses invariant casing for the first character of each table-name segment when deriving a C# model name. Existing underscore handling and localized display capitalization are preserved.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~TableNameToModel_UsesInvariantIdentifierCasing'` reproduced `İnventoryİtems` under `tr-TR` (run `d056217b5f27457fb7140afbd6fee434`). The same fixture passed with `InventoryItems` and the existing empty, ordinary, and repeated-underscore controls (run `37032416e0024830b85fd76cf5c87933`).
- The Fast selection for `DevCodeGenTests`, `DevEntityBuilderTests`, and `DevCliTests` passed all 49 tests (run `dc8360654e9f45138f211964dd9678df`). Verification used offline developer-tool fixtures.
