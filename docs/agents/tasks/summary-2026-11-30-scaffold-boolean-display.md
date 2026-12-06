# Boolean display in generated Show screens

## Outcome

- New Dynamic and Vue modules use the standard Yes/No Show field for nonnullable bit and Boolean columns. Nullable flags keep their blank plaintext display and the generator still treats ordinary integer and name-only fields as plaintext.
- The Show extraction template emits the Yes/No conditions for generated pages. The existing Vue form component interprets the same Boolean values for Yes/No text and the disabled Show checkbox, so stored string zero and False display unchecked. Editable controls retain their existing generation and rendering.
- Copied applications can adopt the generated default when regenerating or editing a module. List formatting is tracked separately in #54.

## Original branch verification

- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~DevCodeGenTests|FullyQualifiedName~DevCodeGenMarkdown_PreservesTrustedOptionForExtractedViews'` passed 21 tests. The tests exercise the real generator, static extraction, and ordinary, nullable and explicit field options.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~VueInteractionBrowserTests'` passed 85 tests before integration with current master. The new test uses generated definitions and the existing Demo checkbox with the real Vue components. It covers Boolean, numeric, and string values, disabled state, and preserved nullable/ordinary fields.
- Before the fixes, targeted tests reproduced plaintext in generated Show configuration, missing Yes/No output in extraction and Vue, and checked state for stored string zero and False. Independent review identified the missing Vue renderer and confirmed the corrected UI and consumer contracts.
- The default app build with `-p:EnableSqliteTests=false` passed. Disposable SQLite CLI smoke checks generated Dynamic and Vue models, controller configurations, templates, and menu entries. The task databases were removed.
- Scoped encoding and Git whitespace checks passed. SQL Server bit metadata was checked at the generator boundary, with live SQL Server integration left unverified.
## Integrated verification

- After integrating with current master and moving the generated directives into the extract template, all 64 DevCodeGenTests passed (run dfb0ab4dfaa84512bd52b35a582fcdc6). Three Vue Chromium cases passed covering generated Boolean Show fields, existing plaintext label rendering, and the read-only Yes/No list (run 7a3d42fec43e49c98ba73db0c4ee0cf4). Both builds reported zero warnings and errors.
