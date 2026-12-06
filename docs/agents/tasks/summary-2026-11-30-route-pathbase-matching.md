# Routing for applications mounted under a path

## Outcome

- Route matching uses the application-relative ASP.NET request path directly. An explicit path can include a leading mount segment, which FW removes once.
- Controller names and record IDs can match the mount segment. Vue's initial page state uses the current request matcher to preserve the intended screen and ID.

## Verification

- Five mounted-path cases failed on the baseline, and the ordinary explicit mounted path passed as a control.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~FwParserIsolationTests|FullyQualifiedName~VueInteractionBackendTests|FullyQualifiedName~FwLoginRedirectTests|FullyQualifiedName~ErrorPageGuidanceTests'` passed 59 tests. The new cases cover the public matcher and the Vue page entry point with simulated ASP.NET PathBase and Path values.
