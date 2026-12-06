# Preserve all configured control attributes in Dev Tools scaffolding

- Developer Tools keeps the pattern and all configured data attributes in `attrs_control`, in the existing order. The generated Classic input receives the full set, including `data-noautosave` when configured.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~UpdateControllerConfig_PreservesAllControlAttributes'` reproduced dropped attributes for mixed and data-only configuration (run `538545b5c7c44cfb8e8bd990cbba94e2`, 0/2). The same generator and Classic rendering tests passed for both cases (run `fe475bebd47e4888a2a685e2b0290216`).
- The Fast selection for `DevCodeGenTests` and `DevEntityBuilderTests` passed all 26 tests (run `e895958effed4c0181f8a75ee9728d11`). Tests used generated configuration and actual ParsePage templates without a configured database or writes to an app.
