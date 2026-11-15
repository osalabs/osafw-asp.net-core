# Changelog

This changelog records only breaking framework changes and the actions needed to upgrade an existing application. Entries are grouped by the date of the breaking change, not by followup commits. Additive features, internal refactoring, bug fixes, and renames within an unreleased branch belong in the relevant feature documentation or task summary. Coverage starts at 2025-06-01.

## 2026-11-14

- Standard record view/edit headers now use `View [record name]` / `Edit [record name]` when a display name is available. Copied applications that use a specialized `title.html` or page-state `title` with the standard classic headers should set `is_hide_record_identity=true` in the relevant action's page state to retain that title. Vue applications with specialized `view_title` / `edit_title` should set the same flag on the item response. `page_header_custom`, new-record titles and unnamed-record fallbacks retain their existing behavior. See [record title rules](layout.md#crud-page-header) for display-name overrides and examples of application-owned headings.

## 2026-11-07

- Scheduled tasks now require the active provider's `upd2026-11-07-scheduled-tasks.sql` update before the new runner or `/Admin/Cron` UI is used. Stop old workers before rollout; claims and report task codes are not understood by old binaries. Claims use conditional DB updates; SQL Server and SQLite are verified providers. Migrate `TFwCron` references to `FwCron.Row` and preserve copied-app handlers in `FwCron.runJobAction(FwCron.Row)`, now returning optional result details, and expose their codes through `legacyCodes()`. Failed handlers advance the recurrence instead of retrying every minute; uncertain external effects require explicit review. Schedule end bounds are now exclusive. A null next-run value now initializes a future occurrence even if the start date was already set; use **Run now** after migration for an immediate execution. See [Scheduled Tasks](cron.md) for activation, report contracts, and interruption recovery.

- Scheduled task dates now use UTC fields: `start_date` → `start_date_utc`, `end_date` → `end_date_utc`, and `next_run` → `next_run_utc` in the schema, `FwCron.Row`, editable form/config fields, and custom SQL. Execution timestamps already use `_utc`. The update adds nullable UTC columns/index and leaves old values untouched; **application developers (or their upgrade agents) must migrate existing rows before enabling the new UI or restarting any worker**. Convert from the original database timezone with date-specific offsets, preserving nulls; already-UTC data needs no shift. Resolve ambiguous historical local times explicitly rather than guessing, or deliberately recalculate the next future run from the recurrence and bounds. Update copied consumers and raw SQL parameter names to `_utc`; do not change the global DB timezone or merely rename local-valued columns. The database-local DST guards are removed; recurrence-zone DST and local UI display remain supported. No automatic row migration or compatibility layer is provided. See [upgrade steps and verification](cron.md#upgrading-existing-tasks), including stale pending/applied PR update entries and rollback. `FwUpdates.loadUpdates()` does not refresh SQL already registered under the same filename: verify the three UTC columns and index actually exist, and use an application-owned upgrade for any missing schema.

## 2026-11-04

- PDF export now uses installed Microsoft Edge directly, without application Playwright/Node dependencies. Install Edge if absent; the empty `FwConfig` default for `pdf_converter` enables Windows discovery. Set an explicit executable path in `FwHooks.configure` or deployment `appSettings.pdf_converter` if needed. Remove obsolete `PLAYWRIGHT_BROWSERS_PATH` setup and calls to `ensurePlaywrightInstalled` or `/Dev/Manage/InitPlaywright`. JavaScript no longer runs in PDF reports. Move nonempty `pdf_header.html`/`pdf_footer.html` or `header`/`footer` options into CSS `@page` margin boxes. The former restricted `local_assets_root` mode, its layout constant/template, and separate HTML header/footer options have been removed (obsolete options are no longer interpreted): migrate trusted images/CSS/fonts to absolute file URLs or embedded data, and do not treat ordinary CLI rendering as an offline/approved-directory security boundary. Missing assets are no longer individually validated. Check layout after the scale-to-CSS-zoom migration. The standard PDF layout now loads Bootstrap/site CSS directly from `wwwroot/assets` through `PDF_ASSETS_URL`; adapt custom print templates accordingly. Keep `layout/sys_head_print.html` and the single `admin/reports/common/pdf.html` include in sync; the latter now holds PDF rules rather than a full report layout. Pass print options to `parsePagePdf`, which exposes them as `PDF_OPTIONS`. Low-level `html2pdf(fw, html, filename)` now prints HTML unchanged: migrate callers of its former options argument to render their CSS/script policy in templates first. See [PDF options and migration](reports.md#pdf-export-with-microsoft-edge).

## 2026-11-02

- Windows sign-in now matches the complete `DOMAIN\username` principal. Before upgrading an application that stores short Windows logins, migrate `users.login` to the exact trusted full identity. See [sign-in contracts](authentication.md).

## 2026-11-01

- Development initialization: removed the protected DevConfigureController.initDatabase() forwarding hook. Move any copied-app override into DevCli.initializeDatabase(FW); InitDBAction calls it directly after its existing development/POST/token guards.

## 2026-10-18

- Development tooling: instruction pack 1.13.0 changes the optional FPF cache to local publication snapshots. Existing object-only caches require one writable `Sync-Fpf.ps1 -Action Ensure` migration; read-only commands report that prerequisite and do not repair it. Ensure now retains only the shared cache's latest explicitly accepted edition, candidate and one previous edition, reclaiming older files and Git objects. Older task/worktree pins can expire without changing their recorded adoption. Preserve independently needed archives before enabling cleanup, and use explicit reviewed acceptance when an adopted pin is unavailable. See [FPF cache migration and retention](agents/fpf.md#cache-migration-retention-and-recovery).

## 2026-09-27

- C# source change: `FW.FormErrors` is replaced by the request-owned `FW.FormIssues` collection. In controllers, replace dictionary assignments with `addFormError(field, code)` or `addFormError(field, message: text)`; use `addFormWarning` for non-blocking feedback. Replace dictionary reads with `fw.getFormErrors()` and remove manual `REQUIRED`/`INVALID` marker writes. JSON `error.details` and field-map `data-errors` bindings remain supported. Copy the shared `common/form/validation-messages.sel` template with the updated framework files. See the [migration examples](dynamic.md#migrating-c-form-validation).
- Configuration ownership: deployment/bootstrap values remain in `appsettings*.json`; application policy moves to `FwHooks.configure(FwDict)`; framework fallbacks remain in `FwConfig`; operational values and credentials move to the `settings` table. Before deploying this runtime to an existing database, apply the active provider's `upd2026-09-27-settings-foundation.sql`. Fresh installations load the same rows from provider-specific `settings.sql` files. Move copied-app route/XSS/signup/API-origin/timezone customizations into `FwHooks.configure`, and migrate site name, redirects, mail, AWS static keys, API keys, MFA, and UI values to Settings. Before starting the upgraded runtime, complete the [application-specific migration](agents/migrations/settings.md): preserve explicit values and intentional empty strings, classify credentials with `input=90`, and encrypt plaintext through model writes. `Settings.read(code)` defaults to `fw.config(code)` for non-credential values, including dotted keys. Credential rows and `readSecret(code)` never inherit configuration; migrate effective credentials to encrypted `basis=1` rows and remove their old JSON keys. Missing/inherited credentials are unconfigured. SMTP and AWS-mode defaults belong to their consumers. There is no built-in migration CLI/action or special legacy MFA minimum.
- Template globals: `FW.G` deep-copies configuration except `db` and `override`, which may contain database credentials. Custom non-secret config keys remain available. Move integration credentials out of all config providers during upgrade; read them only at their feature consumers. The Settings model applies cached display overrides when rendering.
- Data Protection identity: set `appSettings.DATA_PROTECTION_APPLICATION_NAME` explicitly to the application's previous effective `SITE_NAME` before upgrading, then keep it stable across branding changes and server moves. The framework sample preserves `Site Name`. A different value cannot decrypt Settings credentials protected under the old key identity.
- Authorization migration: `appSettings.access_levels` no longer participates in request authorization. Move those restrictions into controller `access_level` declarations or RBAC rules. The unused `cookieHttpOnly` and `log_sentry` appSettings keys are removed; ASP.NET Core cookie defaults and the top-level `Sentry` section remain authoritative.
- Database credentials: each `appSettings.db.<name>` definition now supports either the existing inline `connection_string` or, with the optional `isSecretsManager` build feature enabled, an AWS Secrets Manager `connection_string_secret` descriptor with `provider`, `secret_id`, and optional `region`. The secret value is one complete connection string, cached for the application process lifetime; restart the IIS application pool after rotation. Existing inline definitions remain valid. `FwConfig.getDatabaseSettings` resolves arbitrary named definitions before they reach the source-agnostic DB class. `FwSecretsManager.read` can also be used explicitly by application integrations; existing Site Settings secrets are not moved.
- Test-email migration: test mode reads `test_email` through Site Settings. Missing/inherited rows use the configuration default; an explicit stored empty value stays empty. Move operational values to the Settings row and use `current_user` when test mail should follow the signed-in user.
- Fresh-database startup: Home and `/Dev/Configure` remain available before the configured database is initialized. Database-backed sessions become usable after initialization; session cookies tolerate unavailable key storage during bootstrap, while Settings credential writes always require durable keys. The optional `database-init` CLI remains limited to `IS_DEV=true` and an empty database.
- SMTP diagnostic authorization: `/Admin/SendEmail` now requires Site Admin access because it can test alternate SMTP hosts while reusing the protected configured password. Remove this tool from ordinary Admin role/navigation customizations; ordinary application mail continues using the configured SMTP profile.

## 2026-09-08

- Breaking: updated saved-view controllers/models require the `user_views.widths` column. Apply the active provider's additive `upd2026-09-08-user-view-widths.sql` before deploying them into an existing application. See [Vue interaction upgrade requirements](dynamic.md#vue-interaction-behavior).
- Breaking: a non-empty `settings.test_email` now takes precedence over `appSettings.test_email` in test mode. Verify the effective recipient after upgrading; blank retains the configuration fallback, and `current_user` routes to the signed-in user. `FW.sendEmail()` now returns false for missing recipients or unusable SMTP host/port settings; callers must handle failure. See [test email settings](settings.md).
- Environment selection: built-in startup uses the host-resolved environment for framework overrides, including offline CLI startup. Standalone callers can set `FwConfig.setDefaultOverrideName`; without it, the fallback is trimmed `ASPNETCORE_ENVIRONMENT`, then `DOTNET_ENVIRONMENT`. Check deployments that previously relied on these disagreeing. See [environment selection](settings.md#environment-selection).
- Typed models: optional audit user IDs in `Att`, `AttCategories`, `DemoDicts` and role-related Rows now use `int?`, preserving database NULL; optional descriptions are annotated `string?`. Adapt callers that assign audit IDs to `int` or dereference descriptions without checking null. New-row zero/empty defaults remain. See [nullable declarations](db.md#nullable-conversion-and-shared-row-fields).

- Source compatibility: `DB.setLogger(LoggerDelegate? logger)` now returns the previous delegate and accepts null for temporary suppression. Ordinary calls can ignore the result. Existing `Action<DB.LoggerDelegate?>` method-group assignments must use `logger => { db.setLogger(logger); }`, or change to a matching `Func` to consume the result. PII redaction is unchanged.
- Lifetime change: `FW.Dispose()` now closes all DB wrappers obtained from `getDB()`, including named and repeated calls, as well as the current `fw.db`. Copied apps that retain one after its FW lifetime must construct and own a separate `DB`. Fresh-wrapper defaults and existing HTTP connection sharing remain unchanged; no wrapper cache or force-new overload was added.

## 2026-09-02

- Breaking for custom sign-in routes: anonymous browser GETs to protected pages now use `/Login?gourl=...` instead of `UNLOGGED_DEFAULT_URL`. Copied apps that used `UNLOGGED_DEFAULT_URL` to select a different sign-in route must adapt the destination in `FW.dispatch()` and carry the validated `gourl` through their login form. Logout and non-page requests still use `UNLOGGED_DEFAULT_URL`.

## 2026-06-23

- Breaking: non-`IS_DEV` deployments now mask framework/server exception details in frontend error responses and no longer enable ASP.NET developer exception pages from `ASPNETCORE_ENVIRONMENT=Development` alone. Apps that intentionally need detailed browser/API errors must run with `appSettings.IS_DEV=true`; production and beta configs should keep it false.

## 2026-06-22

- Breaking: `FwModel.update(id, item)` and typed model `update(id, dto)` now return `false` when the database reports no affected row instead of always returning `true`. Existing callers that ignored the return value are unaffected; callers that checked it should handle missing/not-updated records explicitly.

## 2026-06-12

- Breaking: optional Assistant/LLM/Knowledge Base support now uses Microsoft Agent Framework packages and SQL-backed RAG source/chunk tables instead of the old Semantic Kernel SQL-generation prototype. Apps that enable the feature must apply `osafw-app/App_Data/sql/updates/upd2026-06-12-assistant-rag.sql` or the matching MySQL/SQLite update, configure AI settings in the `settings` table, keep `appSettings.ASSISTANT_WORKER_ENABLED=true` only where the hosted worker should run, and remove any app-specific dependency on generated assistant SQL or redirect payloads. The embedding debug screen route is `/Admin/RagChunks`, and the chunk model/table names are `RagChunks`/`rag_chunks` with first-class `RagSources`/`rag_sources`.
- Breaking: `FwController.setPS()` is obsolete; list-screen page-state customizations should override `setListPS()` instead. Existing `setPS()` overrides still dispatch through the compatibility wrapper, but warning-as-error builds must rename overrides and direct calls.

## 2026-06-09

- Breaking: DevManage generator/schema actions now require POST plus the current XSS token before creating models, controllers, reports, db.json, SQL, database tables, or generated templates. The built-in Developer Tools forms already submit correctly; custom links or automation that invoked these actions with GET must switch to tokened POST.

## 2026-06-08

- Breaking: request hosts must match the configured `appSettings.ROOT_DOMAIN` host or an explicit full-string `appSettings.override.*.hostname_match` pattern before framework dispatch. Arbitrary wildcard host patterns are ignored for trust, unconfigured hosts receive a diagnostic `Bad Host` 400 response, and password/security email origins now come from the configured or matched canonical origin instead of an arbitrary request Host.
- Breaking: passwordless developer login now requires `IS_DEV`, a `Development*` config override, blank or `Development*` runtime environment, localhost/loopback Host, and loopback remote IP. Developer overrides such as `DevelopmentOleg` can continue using different localhost ports, but beta/live IIS deployments cannot enable the shortcut through Host selection alone.
- Breaking: `/Dev/Configure/(InitDB)` now requires POST plus the current XSS token while still allowing anonymous `IS_DEV` bootstrap. Public `/Dev/Configure` diagnostics remain available, but rendered DB connection/table and path guidance no longer includes raw exception text, DB host details, connection strings, or filesystem log paths.
- Breaking: `/Dev/Configure/(ApplyUpdates)` no longer executes pending SQL updates from a browser GET. Dev Home now redirects to read-only `/Dev/Configure/(PendingUpdates)`, and `/Admin/FwUpdates` applies pending updates through POST-only `/Dev/Manage/(ApplyPendingFwUpdates)` with the current XSS token.

## 2026-06-07

- Breaking: AdminUsers privileged mutations now enforce hierarchy; non-Site Admins cannot save, delete, restore, reset, or bulk-delete users with equal/higher access and cannot grant equal/higher `access_level`.
- Breaking: user-submitted activity-log comments now derive `users_id` from the current session and require model-level view access to the target record; forms or API callers that posted another `users_id` can no longer impersonate comment authors. The built-in `demos` sample entity remains commentable through an explicit default allowlist.
- Breaking: Data Protection key XML persisted in `fwkeys` is now protected with Windows DPAPI by default; non-Windows deployments must intentionally enable the source-level local/dev plaintext fallback or add a platform key-protection strategy before startup.
- Breaking: in test mode, non-empty `appSettings.test_email` now takes priority over the logged-in user's session email as the delivery sink; leave `test_email` blank to keep routing test emails to the current session user.
- Breaking: framework route/action authorization now treats URL controller/action casing case-insensitively; apps cannot rely on duplicate controllers, actions, virtual-controller icodes, route rules, or access rules that differ only by case.
- Breaking: sample configuration now uses `appSettings.access_levels`, and framework XSS exclusion now honors `appSettings.no_xss_prefixes`; apps carrying typoed `accesss_levels` or `no_xss_prefixes_prefixes` keys should rename them.
- Breaking: the default member dashboard keeps the same sample panes visible, but lower-access users see conventional current-user scoped page/upload/user/activity counts, charts, and latest events. Existing pane links still rely on normal access checks when clicked, and sample aggregates such as `Users by Type` should be replaced or scoped by production apps with app-specific predicates.
- Breaking: active framework request/session/body/DB logging no longer writes raw form/session/JSON payloads, email bodies, or DB parameter values unless `appSettings.log_pii=true`; production and shared configs should keep the default `false`.
- Breaking: the sample `Development` override now sets `appSettings.log_pii=true`. Apps copying this override should set it to false if local debug logs must continue redacting SQL parameters and other guarded context.
- Breaking: sample Sentry defaults now disable `SendDefaultPii` and request-body capture (`MaxRequestBodySize=None`) so deployments must opt in explicitly if they need richer Sentry request context.
- Breaking: the default attachment Open path now serves trusted PDFs inline. Apps requiring forced PDF downloads should link to `/Att/Download/{icode}`.

## 2026-06-06

- Breaking: S3-backed attachments default to `att.icode` in S3 object keys (`att/{icode}/{icode}[_{size}]`) instead of numeric `att.id`; existing S3 objects stored under id-based keys must be copied/migrated or the app must set `S3.IS_ATT_KEY_BY_ID`.
- Breaking: `Att.getUrl()` now returns the framework `/Att/{icode}` route for S3-backed attachments so signed S3 redirects are issued only after attachment authorization; app code expecting an immediate presigned S3 URL must call through the authorized attachment route or explicitly sign after its own access check.
- Breaking: direct object-bound attachments (`att.fwentities_id > 0`) now require authorization through the parent model's `checkAccess()` before local serving, S3 redirect, preview fallback, or same-target link/use decisions; `att_links` remain reusable references and do not make an otherwise unbound library attachment private.
- Breaking: the default attachment pipeline serves inline only for safe raster image uploads and trusted PDF uploads; text files, browser-active types such as HTML/SVG/JavaScript/XML/CSS/WASM/XHTML, and other non-image uploads are forced to download with inert content metadata unless an app implements a separate trusted-serving path.
- Breaking: image uploads are rejected before thumbnail work when file size, dimensions, pixel count, or image headers exceed safe decode limits; apps that intentionally accepted very large images must resize before upload or adjust the framework limits.
- Breaking: S3 upload and signed redirect metadata now uses server-selected attachment content type and disposition instead of browser-supplied upload MIME for active content.

## 2026-06-05

- Breaking: dynamic `att_links_edit`, dynamic/Vue saves, dynamic `SaveAttFiles`, and existing subtable-edit saves now prove the current parent row and child/link ownership before side effects. Apps with custom dynamic ownership or tenant scopes must make controller `modelOneOrFail`, model `one`, and `checkAccess` predicates reflect that scope.
- Breaking: ParsePage markdown disables raw HTML and arbitrary markdown attributes by default. Use `markdown="trusted"` only for server-controlled or already-sanitized markdown; dynamic markdown fields need `"trusted": true`, Vue custom list renderers need `view_list_custom_trusted`, and markdown editor previews need `data-markdown-trusted="1"` or `markdown-trusted` for trusted raw HTML behavior.
- Breaking: non-Site Admins can no longer save static-page executable fields (`custom_head`, `custom_css`, `custom_js`); upgrades relying on lower-access page editors to change those fields must adjust roles or workflow.

## 2026-06-04

- Breaking: the report runtime/base class was renamed from `FwReports` to `FwReportsBase`; hardcoded reports must inherit `FwReportsBase`, and helper callers must use `FwReportsBase.createInstance()`, `FwReportsBase.createHtml()`, and `FwReportsBase.createFile()`.
- Breaking: `FwReports` is now the framework table model for the `fwreports` table. Existing apps upgrading custom reports must apply `osafw-app/App_Data/sql/updates/upd2026-06-03-custom-reports.sql`, copy the new report templates, and update app-specific hardcoded report classes/callers for the `FwReportsBase` rename.

## 2026-06-03

- Breaking: custom mutating actions hardened with `enforcePost()` now require POST plus a valid XSS token. Affected framework actions include report email sending, admin user login-as/password/MFA/password-hash maintenance, Dev Manage menu deletion, and My Lists toggles/add/remove; app templates/custom JS calling similar routes via GET must switch to POST and include `XSS`.
- Breaking: user-owned preferences (`UserLists`, `UserViews`, `UserFilters`) now enforce owner-or-system predicates in `one`/save/delete paths. Direct-id access to another user's list/view/filter now returns not found/denied, and non-admin users cannot create or modify system views/filters.
- Breaking: redirect targets for login `gourl`, static pages, and Assistant redirects now must pass the app-local URL policy. External redirect workflows need an explicit trusted path/allowlist.

## 2026-05-26

- Breaking: `<~/common/modal>` now loads cacheable `/assets/js/fw-modal.js` and disposes scoped component/plugin state before modal content replacement/removal. Apps overriding `common/modal.html`, using stale assets, or custom modal scripts must include/sync the new asset and account for `fw.disposeComponents(scope)`.

## 2026-05-20

- Breaking: optional feature switches moved to `osafw-app/osafw-app.csproj` `DefineConstants` (`isSQLite`, `isMySQL`, `isWindowsAuth`, `isFwCronService`, `isSentry`, `isExcelDataReader`, etc.) with conditional package references, and `Program.cs` now uses `AddFwSessionCache(connStr, dbType)`. Apps that enabled providers/features by uncommenting package references or code blocks must migrate to compile symbols.
- Breaking: DB paging helpers now validate offset paging arguments. Calls to `DB.limit(sql, limit, offset)` need `ORDER BY` for SQL Server offset paging; `DB.array(...)`/`array<T>(...)` offset paging requires both a deterministic `order_by` and a non-negative `limit`.
- Breaking: DB helper reads/writes treat fields ending in `_utc` and `datetimeoffset` fields as instant values. Apps that used `_utc` column/parameter names for non-UTC local datetimes must rename fields or migrate data.
- Breaking: `libman.json` switched the default provider from `unpkg` to `cdnjs` and changed several library file paths. App forks that restore or merge LibMan assets must keep the new per-library provider overrides and file paths.

## 2026-05-18

- Breaking: raw SQL date/time parameters named with an `_utc` suffix, or passed as `DateTimeOffset`, now skip database-timezone conversion and are handled as UTC/offset-aware instants. Apps relying on raw SQL to store local time under `_utc` parameter names must adjust names or values.
- Breaking: browser-native `datetime-local` strings are now parsed as user-local wall time during model input conversion. Custom Vue/dynamic form code that posted these strings as already-UTC values must remove the extra conversion.

## 2026-05-13

- Breaking: lookup option helpers (`listSelectOptions`, name-valued variants, autocomplete, multicheckboxes) now return active rows by default and include inactive rows only when they are already selected on the edited record. Apps that intentionally showed inactive lookup values broadly must override the lookup model method or adjust status filters.

## 2026-05-12

- Breaking: ParsePage `number_format` and `currency` conversions now use `toDouble()` instead of `toFloat()`. Apps depending on single-precision rounding/overflow behavior should verify formatted numeric output.

## 2026-05-11

- Breaking: typed DB/model single-row helpers (`DB.row<T>`, `DB.rowp<T>`, `FwModel<TRow>.oneT*`) now return `null` for missing records instead of a new/default DTO. Callers must handle nullable rows or use `*OrFail` when the record is required.
- Breaking: ParsePage file-template recursion is capped at 100 nested file includes. Intentionally deep recursive templates now stop rendering beyond the limit and log a warning instead of recursing indefinitely.

## 2026-03-10

- Breaking: `FwCron` no longer runs jobs immediately just because `start_date` is empty; it initializes `start_date`/`next_run` and waits for the next matching CRON occurrence. Apps relying on immediate first execution must trigger the first run manually or seed schedule fields.
- Breaking: `FwCron` now advances `next_run` from the run start time and marks jobs completed when no future occurrence is available within `end_date`. Long-running jobs and finite schedules should be rechecked after upgrade.

## 2026-02-25

- Breaking: RBAC resources for the old lookup manager are migrated to `AdminLookups`. Apps using roles must apply `osafw-app/App_Data/sql/updates/upd2026-02-25.sql` so permissions formerly on `AdminLookupManager`/`AdminLookupManagerTables` continue under `AdminLookups`.

## 2026-01-20

- Breaking: shared Vue app/store setup moved into `common/vue/app_core.js` and `common/vue/store_core.js`, and `AppUtils` moved from `layout/vue/apputils.js` to `/assets/js/apputils.js` loaded by `layout/vue/sys_footer.html`. Apps with copied Vue layout/store templates or direct `fwStore.formatDate*`/`timeToSeconds` calls must sync to `createFwApp`, `buildFwStore`, and `AppUtils.*`.
- Breaking: `layout/vue/apputils.js` was removed. Custom import maps, copied Vue layout templates, or direct references to that path must use `/assets/js/apputils.js`.

## 2026-01-19

- Breaking: `theme1.css` was removed/replaced during theme cleanup/pink-theme work. Apps selecting or overriding the legacy theme 1 stylesheet must move to a supported theme stylesheet.
- Breaking: common JS components such as bootstrap-select and the modal loader moved toward `fw.initComponent`/component-scoped initialization. Apps overriding these common partials or loading plugin controls inside replaced modal content should sync component includes and initialization hooks.

## 2026-01-16

- Breaking: dashboard charts switched from Chart.js to Apache ECharts. Custom dashboard panel templates/scripts that instantiate `Chart`, use `<canvas id="chart_*">`, or override `main/index/theme*.js` Chart defaults must migrate to ECharts helpers (`dashboardChartConfig`, `initDashboardChart`) and the `echarts` asset.

## 2026-01-14

- Breaking: common one-line template partials moved/renamed. Attribute partials moved from `common/*` to `common/attr/*` (`checked`, `disabled`, `display_none`, `multiple`, `required`, `selected`), class partials moved to `common/cl/*` (`active`, `disabled`, `hide`, `selected`, `text_end`, etc.), and `common/clactive.html` / `common/error.html` were removed. Custom templates must update include paths.

## 2026-01-12

- Breaking: list-card styling switched from `.fw-card` to `.fw-list-card`, and shared CSS/theme tokens were reorganized around `data-bs-theme`/framework CSS variables. Apps with custom CSS targeting old list/form/card/sidebar/table utility classes should retest and update selectors.

## 2026-01-07

- Breaking: status-filter table-button partial `common/list/filter_std_status_export.html` was renamed to `common/list/filter_std_status_tbuttons.html`, and filter action/table-button markup moved beside search controls. Custom list/filter overrides that include the old partial or assume the old toolbar placement must sync.

## 2026-01-05

- Breaking: list toolbar/table-control buttons moved from `common/list/th_filter_customize.html`/table header area into filter action partials (`filter_actions`, `filter_table_buttons`, `filter_actions_static`, `filter_table_buttons_static`). Custom list/filter overrides that expected controls in the old table header need to sync partials.

## 2025-12-26

- Breaking: shared page headers replaced per-screen title/button patterns. List/form/show templates now use `common/list/page_header`, `common/form/page_header`, `page_header_edit`, and per-screen `page_header_actions*`; many `btn_std_more.html` override files were removed. Apps with custom templates overriding `nav_title`, `btn_top_save*`, `btn_std_more`, or manually-rendered `<h1><~title> (<~count>)</h1>` should migrate to page-header slots/partials.

## 2025-12-23

- Breaking: `FW.SessionHashtable(...)` was renamed to `FW.SessionDict(...)`. Custom code using the old helper must update.

## 2025-12-16

- Breaking: direct access to `FwConfig.settings` was replaced by `FwConfig.GetCurrentSettings()` / `FwConfig.GetCurrentSetting(name)` as host-scoped settings moved behind a cache. Custom startup/config code reading `FwConfig.settings` must update.

## 2025-12-15

- Breaking: framework public collection signatures migrated from `Hashtable`/`ArrayList` to `FwDict`/`FwList`/`DBRow`/`DBList`/typed list aliases. Legacy conversion helpers exist for compatibility, but overridden controller/model methods with old signatures and code casting framework results to `Hashtable`/`ArrayList` must be updated.

## 2025-12-08

- Breaking: typed model examples and generated typed models now use `FwModel<TRow>` with nested `Row` classes. Custom typed models using the early external DTO pattern such as `TDemos`, or old static typed conversion helper names, must migrate to the nested-row/extension-method pattern.

## 2025-12-03

- Breaking: datetime values are normalized as UTC internally and converted to/from configured DB timezone (`appSettings.db.main.timezone`) on DB helper reads/writes; SQL `date` values stay calendar-stable. Existing apps storing local naive datetimes must set the DB timezone explicitly and verify old data before/after migration.

## 2025-11-17

- Breaking: projects target `net10.0` with nullable enabled and package updates. End-user apps must build with the .NET 10 SDK/runtime and address nullable/API/package changes in custom code.

## 2025-11-12

- Breaking: password reset moved from `/Password/Reset` templates/routes to `PasswordReset` (`App_Data/template/passwordreset/index`). Custom reset links/templates/controllers using `/password/reset` must update to the new route/template folder.
- Breaking: default list export page size changed from `100000` to controller field `list_pagesize_export` defaulting to `10000`. Apps relying on larger single export batches must override `list_pagesize_export`.

## 2025-09-09

- Breaking: `HttpMiddleware.cs`, `MyHandlerMiddleware`, and `UseMyHandler()` were removed; equivalent CORS preflight, Windows auth challenge, and `FW.run` handling now live inline in `Program.cs`. Apps that customized/referenced that middleware must port changes to `Program.cs`.

## 2025-09-08

- Breaking: per-user date/time formats/timezones were added. The `users` table needs `date_format`, `time_format`, and `timezone` from `osafw-app/App_Data/sql/updates/upd2025-09-02.sql`; form save/display code should use `FwModel.convertUserInput` and `fw.formatUserDateTime`. Apps with custom date parsing/formatting must verify display/save behavior.

## 2025-09-02

- Breaking: `.on-refresh` now posts the triggering element's `id`/`name` in hidden `refresh` instead of always `1`; server-side form logic comparing exactly `"1"` should also accept the control id/name or treat the value as truthy.
- Breaking: `toBool()` now treats trimmed `"true"`/`"false"` through `bool.TryParse`, then treats any non-empty string other than `"0"` as true. Apps depending on arbitrary non-empty strings converting to false must update checks.

## 2025-08-27

- Breaking: sidebar/layout templates were refactored during the sidebar cleanup. Apps overriding `layout/sidebar*` or relying on old sidebar DOM/classes need to sync templates and CSS.

## 2025-08-18

- Breaking: Chart.js was upgraded to v4. Custom templates/scripts still using Chart.js v2/v3 APIs may need migration. Later dashboard defaults moved to ECharts on 2026-01-16.

## 2025-07-14

- Breaking: `bootstrap-simple-autocomplete` upgraded from 1.1.0 to 2.0.0. Custom autocomplete integrations relying on old plugin behavior/events/options should be tested/updated.

## 2025-07-09

- Breaking: report PDF export template changed from `/admin/reports/common/pdf.html` to `/layout_print.html`. Custom report PDF layouts/styles that override the old template must move to or adjust `layout_print.html`.

## 2025-06-17

- Breaking: ASP.NET hosting migrated from `Startup.cs` to minimal hosting in `Program.cs`; `Startup.cs` was removed. Apps with custom service/middleware setup in `Startup` must port it to `Program.cs`.
- Breaking: schema update scripts `osafw-app/App_Data/sql/updates/upd2025-03-26.sql`, `upd2025-04-01.sql`, `upd2025-05-20.sql`, and `upd2025-06-16.sql` are required for upgrades from older apps, including framework update tracking, session/data-protection tables, page fields, and user/email schema changes.
- Breaking: lookup manager controllers/models/templates `AdminLookupManager`, `AdminLookupManagerTables`, `LookupManager`, `LookupManagerTables`, and `admin/lookupmanager*` were removed/replaced by `AdminLookups` and `admin/lookups`. Update URLs, RBAC resources, templates, and custom references.
- Breaking: public attachment URLs switched to `icode` identifiers instead of numeric `id`; stored links/custom code using numeric `/Att/{id}` style routes need to regenerate/update URLs.
- Breaking: `DB` no longer stores an `FW` reference and its constructor no longer accepts `FW`; use `fw.getDB(...)` for framework-managed DB contexts or `new DB(conf, dbName)` / `new DB(connStr, type, dbName)` plus `setLogger`/`setContext` when needed.
- Breaking: `ParsePage` construction was decoupled from `FW`; custom code constructing parsers directly must pass `ParsePageOptions` or use `fw.parsePage(...)`/`fw.parsePageInstance()`.
- Breaking: form validation errors moved from template key `ERR[...]` to `error[details][...]`. Custom forms/templates and JSON handlers reading `ERR` must update.
- Breaking: CSV/Excel import helpers were consolidated from `Utils.importCSV`/`Utils.importExcel` into `Utils.ImportSpreadsheet` (requires the ExcelDataReader feature when enabled). Custom import code must call the new helper and row callback shape.
- Breaking: image helpers moved from `Utils` to `ImageUtils`; custom calls such as `Utils.resizeImage`/image rotation helpers must use `ImageUtils`.
- Breaking: file helpers such as `FW.setFileContent` moved to `Utils.setFileContent` and related `Utils` file helpers. Custom utility code using the old static location must update.
- Breaking: report Excel export now emits real `.xlsx` via `ConvUtils.exportNativeExcel`; custom code expecting old `.xls` HTML output/extension should update.
- Breaking: PDF generation switched from wkhtmltopdf configured by `pdf_converter`/`pdf_converter_args` to Playwright/Chromium with Letter defaults. Deployments must allow Playwright browser install or preinstall Chromium, and PDF CSS/layout should be verified.
- Breaking: `FwRoute`, framework exceptions, and logging types were split out of `FW.cs` / logging refactored to `FwLogger`; direct references to nested/old locations or `FW` logger internals need namespace/API updates.
- Breaking: Vue simple store helper `useFwStore` was renamed to `fwStore`. Custom Vue simple templates using `useFwStore` need update.
- Breaking: front-end assets were refreshed, including Bootstrap 5.3.6 and removal of the old `typeahead.js-bootstrap.css`. Custom themes/plugins relying on old Bootstrap or typeahead asset paths/classes should retest/update.
- Breaking: layout CSP now has explicit `script-src` and `connect-src` directives. Custom external scripts, analytics, WebSocket, or API endpoints must be added through the appropriate CSP template variables.
