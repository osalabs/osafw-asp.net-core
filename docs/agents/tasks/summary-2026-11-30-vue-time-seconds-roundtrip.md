# Vue Dynamic native time seconds

- Preserved seconds through Vue Dynamic time fields with a seconds-capable native step.
- The Vue Demo Details tab enables a one-second step for its stored time values. The native control displays stored seconds with compatible steps and sends edited times in whole seconds. Existing minute displays and one-argument AppUtils calls keep their behavior.
- The Chromium regression uses the real Vue edit form, the checked-in Demo field definition, and the Pinia save path. Four of six cases failed on the base revision in the rendered seconds or edited save payload. All six passed with the fix. The test checks unrelated edits, native time and fractional input, numeric save values, rerendering, and minute-only defaults.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 90 tests with a clean SQLite-enabled build. The focused Browser filter was `FullyQualifiedName~NativeTimeForm_RendersAndSavesAtTheConfiguredPrecision`. `node --check osafw-app/wwwroot/assets/js/apputils.js` passed.
- Verification used offline Chromium and a stubbed API. A live database and other browsers were outside the scope.
