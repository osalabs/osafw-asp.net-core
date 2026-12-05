# Require paired area-code parentheses in phone validation

- The Dynamic `isphone` validator accepts area codes with paired parentheses or bare digits. The existing ten-digit and separator rules still apply.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~osafw.Tests.FromUtilsTests.IsPhoneTest'` reproduced accepting an unmatched parenthesis (run `103ee9776e524fab986be8164ae40e0c`). The same validation test then passed, including both unmatched forms and the established valid formats (run `e97f011f9b2d405d9239f98007c91698`).
- The Fast selection for the form utility and `FwDynamicControllerTests` passed all 28 tests (run `0b65558efe684d488061a3ffb8c70df3`). The integrator reviewed the localized syntax change and retained results.
