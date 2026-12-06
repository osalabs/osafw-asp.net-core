# Allow ordinary apostrophes in account email addresses

- `FormUtils.isEmail` accepts ordinary apostrophes before the `@`, as in `o'connor@example.com`. The existing checks for whitespace, domains, and malformed `@` syntax remain in place.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~osafw.Tests.FromUtilsTests.IsEmailTest'` reproduced the apostrophe rejection (run `c6d0a6266dc34e278bfc9f883a9a81b4`) and then passed with the usual acceptance and rejection cases (run `7bd81320bb1448ee96a264735cfd4310`).
- The Fast selection for the form utility and `MySettingsControllerTests` passed all 26 tests (run `cdaafeb8500748cb99e64dd780345329`). Verification used existing controller fixtures. The reviewer traced the stock input and mail-address consumers in source.
