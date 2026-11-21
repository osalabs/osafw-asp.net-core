# Inactive account sessions and development table recreation

## Outcome

- Web startup loads only IDs of inactive accounts updated in the last 24 hours into FwCache. If that read fails, startup continues quietly. Account status saves and deletion maintain the same flags, which expire in 24 hours and survive ordinary cache compaction. A flagged request clears its session and remembered login. Existing session format and lifetime stay in use, and the ordinary signed-in check adds no database query.
- Existing DevManage and Entity Builder flows still call the original CodeGen table recreation method. The only change to the generator is the Development and Site Admin guard before any schema work. The CLI retains its empty-database check. The generator's original non-SQLite branch uses SQL Server foreign-key metadata. MySQL table recreation was not exercised.
- The requested inactive-account check covers recent updates and in-process flag changes. Older inactive accounts at startup and access-level-only changes are outside this cache's scope.

## Verification

- `./scripts/test.ps1 -Profile Fast` passed 1,136 tests with zero build warnings or errors. Tests cover the startup filter, existing active sessions, cookie and token removal, cache clearing, reactivation, and rejection outside Development or below Site Admin.
- The SqlServer profile passed `DevelopmentSiteAdminCanRecreateSelectedSqlServerTable` and `StartupFlagsRecentInactiveSqlServerAccount` on disposable LocalDB 17 instances in separate runs. The instances were removed after the tests. The independent reviewer reported no blocking findings in scope.
- The post-review app build passed with zero warnings or errors using a separate output directory while IIS Express held the Visual Studio output open. The startup warning and changelog entry were removed after review.
- Browser smoke test passed on the rebuilt local IIS Express app. Home and Login returned HTTP 200, and an anonymous request for `/Dev/Manage` redirected to Login. The browser console reported a 404 for Visual Studio Browser Link.
- A separate two-session browser test used a disposable SQLite app. A remembered member login reached My Settings with HTTP 200. The Site Admin saved the member as Inactive in a separate browser context. The member’s first protected request redirected to Login with HTTP 302, and the remember-me cookie was removed. The disposable app and database were removed.
