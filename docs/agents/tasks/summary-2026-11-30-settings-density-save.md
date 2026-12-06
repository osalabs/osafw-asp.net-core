# Admin Settings density save (#277)

## Outcome and scope

Admin Settings now saves the selected list density for the current user and renders that preference after reload. The shared static density button carries the current session token; the handler still prefers the list form's token and falls back to the clicked button only when needed. The default remains `table-sm`.

Settings inherits the classic admin controller, which has no density-save action or automatic user-view loading. A narrow Settings-only `SaveUserViewsAction` preserves that inheritance and adds POST/XSS enforcement, exact supported-density validation, and current-user `UserViews.updateByIcode` persistence. Its list page state uses the established `getListUserView` hook and template shape. No schema, provider behavior, column customization, or unrelated controller dispatch changes were made. `SITE_VERSION` is advanced to `0.26.1130.1` so browsers fetch the changed shared asset.

Implementation was delegated as one exclusive worktree packet; the primary approved the Settings-only action after the missing inherited endpoint was established. Integration and independent review remain with the primary.

## Verification

- Passed: `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~AdminSettingsControllerTests|FullyQualifiedName~AdminSettingsRbacTests|FullyQualifiedName~VueInteractionBackendTests.SaveUserViews'` — 63/63, zero skipped. Results: `artifacts/test-runs/abe228328407463abc911b7dfe2bbd18/Fast/results.trx`.
- Passed: `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~UsabilityBrowserTests'` — 10/10 Chromium tests, zero skipped. Results: `artifacts/test-runs/492f338a1b594f5eab80512d97e88785/Browser/results.trx`.
- Passed: focused browser regression alone — 1/1. Results: `artifacts/test-runs/06d4722ac5194219bd71ebbb32027ca8/Browser/results.trx`.
- Passed: `dotnet build osafw-app/osafw-app.csproj -p:OutDir=<absolute task worktree>/artifacts/assistant_density/default-build/ --verbosity quiet` — zero warnings/errors, without the SQLite test symbol.
- Passed: scoped `Normalize-TextFiles.ps1 -Check` on all nine changed/new paths and Git whitespace checks on tracked changes plus the untracked summary; strict UTF-8 without BOM and CRLF were verified.
- Browser prerequisites: restored frontend assets supplied through `FW_BROWSER_ASSETS_ROOT`; official Playwright Chromium headless shell 1248 installed under ignored `artifacts/density-browsers`, selected by `PLAYWRIGHT_BROWSERS_PATH`. The first browser attempt reported the missing required version; it was installed into task-owned output without modifying the existing shared browser cache.
- Initial new backend-test runs exposed fixture setup omissions (JSON Accept, then the disposable `user_views.is_system` field); these were repaired before the final successful run.
- The browser test renders the actual Settings main template, uses the production handler, checks valid POST/token delivery, cycles all three densities, and reloads the rendered preference. It also preserves the standard form-token path and verifies that a toolbar without a list table sends no preference request. All browser HTTP traffic is intercepted within the disposable fixture.
- The backend test exercises the actual action and `UserViews` against a uniquely created disposable SQLite database. GET, missing/wrong token, and unsupported-density controls leave storage unchanged. Accepted densities insert/update only the current user's preference, preserve another user's row, and appear in a fresh Settings controller's index page state. The fixture closes and deletes its exact database on disposal.

## Limits and handoff

The browser fixture's endpoint response and subsequent page state are intercepted; actual persistence and page-state loading are checked separately by the SQLite action test. A configured application, production data, SQL Server integration, IIS, and non-Chromium browsers were not exercised. No shared development database or external resource was mutated. SQL Server behavior uses the unchanged provider-neutral `UserViews` path; this task adds no SQL/schema contract.

The task branch contains only the scoped runtime/templates/config, two existing test fixtures, this summary, and its index entry. Ignored task output is retained for review. No commit, push, or external write was performed by the implementation worker. Independent security/consumer review and final summary audit are pending with the primary.
