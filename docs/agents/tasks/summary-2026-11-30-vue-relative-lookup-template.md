# Controller-relative lookup templates in Vue

## Outcome

- Vue's lookup scope now passes the current controller path to the shared option reader, matching Dynamic's relative selector convention.
- Root-relative selectors and the config keys used as lookup JSON keys keep their existing behavior.

## Verification

- The regression reached Vue's public JSON index with the lookup scope. It reproduced an empty controller-relative option list on the baseline while the root-relative control passed.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~VueInteractionBackendTests|FullyQualifiedName~SelectTemplateCacheTests|FullyQualifiedName~FwDynamicControllerColumnFilterTests'` passed 47 tests.
- Local review traced the lookup JSON keys and option data through the existing Vue consumers. No provider differences or frontend changes are involved.
