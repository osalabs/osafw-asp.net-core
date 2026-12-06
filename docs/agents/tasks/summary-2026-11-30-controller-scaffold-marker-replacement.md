# Controller scaffold name replacement

## Outcome

- Controller scaffolding replaces source template names in one pass. A valid destination such as ProductDemos retains the requested class, model reference, and route.

## Verification

- Both Dynamic and Vue generator cases failed with names containing Demos on the baseline. The two ordinary-name controls passed.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~DevCodeGenTests|FullyQualifiedName~DevCliTests|FullyQualifiedName~DemoComputedFieldTests'` passed 49 tests on the fixed generator.
- The generator test uses the actual demo controllers and checks emitted source names, routes, and model references alongside the existing generated configuration and menu checks.
