# Classic Dynamic autocomplete label

## Outcome and scope

The shared classic ShowForm label now targets the visible `<field>_iname` textbox for `type: autocomplete`. Ordinary field labels still target `<field>`. Both existing inputs retain their IDs, request names, values, and autocomplete source; the autocomplete fragment and JavaScript selectors are unchanged. This is a public framework template repair, with no migration, schema, configured database, or copied-application handover change.

The implementation packet was delegated with exclusive ownership of this template, one focused browser fixture, and this summary/index. The integration owner retains shared-contract and final review decisions. Work remains on the authorized local branch without worker commits or external writes.

## Verification

- Command for both runs: `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~ClassicFormBrowserTests'`, with `PLAYWRIGHT_BROWSERS_PATH` set externally to the supplied pinned Chromium installation. The fixture requires no frontend libraries, blocks all network requests, and uses no application server or database.
- Red before the production edit: build passed with zero warnings/errors; both cases failed specifically because the visible textbox lacked the accessible name and clicking the label did not focus it. Retained ignored results: `artifacts/test-runs/6f3579fe2a38433fba0dc71d3f72f6e3/Browser/results.trx`.
- Green after the production edit: build passed with zero warnings/errors; 2 executed, 2 passed, 0 skipped. Retained ignored results: `artifacts/test-runs/9b79cbe6101d44bbb675d1ca65fa1f31/Browser/results.trx`.
- The fixture renders actual ParsePage `common/form/showform/one_field.html`, including the shared field-group and autocomplete templates, and checks Chromium's accessible textbox lookup and native label-click focus for both ID and value lookup definitions. Preserved controls cover an ordinary input label, both input IDs/names, initial hidden empty value, display value/source selector, required/HTML-readonly attributes, validation errors, and framework read-only rendering without editable inputs.
- Consumer inspection covered the classic shared field dispatch, Demo Dynamic's real autocomplete definition and ShowForm include, other shared-field callers, and the existing framework autocomplete initialization selectors. The separate extract layout is unchanged and has no explicit `for` association.
- Scoped strict UTF-8 without BOM/CRLF and Git whitespace checks passed for all four changed/new paths. Local outcome-first second pass used `code_reviewer.md` and the consumer-contract overlay; no blocking findings identified. Final integration review remains with the primary agent.

## Limits

Chromium evidence covers the parsed shared templates and native label behavior, not a running database-backed Demo Dynamic request, autocomplete suggestion selection, copied-app template overrides, or another browser. Those flows were not changed. No JavaScript, provider, schema, storage, request, or controller behavior was edited.
