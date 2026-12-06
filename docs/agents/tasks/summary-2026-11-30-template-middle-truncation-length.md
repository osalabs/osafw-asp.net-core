# Keep the requested length in ParsePage middle truncation

- The `trend="0"` mode keeps the requested number of source characters from the two ends and inserts the configured marker. The suffix receives the extra character for an odd length. A value already at the requested length passes through.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~ParseString_MiddleTruncationRetainsBothEnds'` reproduced four incorrect outputs (run `7ae95a908b05447aa7e02c4f9392d9e0`, 2/6). All six template cases passed after the fix (run `a82adf9cd2034e1383c9394c1df61d5a`).
- The Fast selection for `ParsePageTests` and `UtilsTests` passed all 122 tests (run `ba71a73fcbbb4540ac3105dce15266bb`), including the existing end and word behavior.
