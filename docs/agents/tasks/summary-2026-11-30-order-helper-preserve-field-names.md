# Preserve field names when reversing a sort expression

- `Utils.orderbyApplySortdir` reverses a final `ASC` or `DESC` token using case-insensitive comparison. A bare field gets descending order, and identifiers such as `description` and `[customer asc name]` keep their text.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~orderbyApplySortdirTest'` reproduced a bare `description` sort failing to reverse (run `a82752f8137c49398fe770c953f2c0df`). The final Fast utility suite passed all 74 tests, including the identifier, mixed direction, and existing forward controls (run `1237ea604a0d4dc4aa90474b7639dc2b`).
