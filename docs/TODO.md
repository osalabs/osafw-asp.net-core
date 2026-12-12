# Framework cleanup backlog

Start with the optional AWS packages. Then inventory downstream usage once for the provider and API decisions below. The initial framework search did not establish how copied applications use these features.

## 1. Align AWS packages with enabled features

- [ ] Review unconditional `AWSSDK.S3` and `AWSSDK.Core` references in the [app project](../osafw-app/osafw-app.csproj). [S3.cs](../osafw-app/App_Code/models/S3.cs) gates SDK use behind `isS3`. [Secrets Manager](../osafw-app/App_Code/fw/FwSecretsManager.cs) has a separate switch and also needs AWS Core. Check whether applications depend on the existing package references directly.
- [ ] Compare restore graphs and published dependencies for the default build, S3 only, Secrets Manager only and both enabled. Verify both enabled and disabled behavior. Keep the change only if it removes dependencies without introducing disproportionate build complexity.

Update [deployment guidance](deploy.md) if the default dependencies change.

## 2. Decide which database providers to maintain

Keep SQL Server as the primary schema authority and SQLite for embedded use and disposable tests. Review the remaining providers separately against [provider support](db.md#provider-status-fresh-schemas-and-updates) and [DB.cs](../osafw-app/App_Code/fw/DB.cs).

- [ ] **ODBC** is the first retirement candidate. `createConnection` can open ODBC, but the standard `query` and `exec` paths have no ODBC branch. Check for consumers using raw connections or overrides. If none remain, evaluate retiring the adapter and package. Otherwise document the exact supported use.
- [ ] **OLE DB and Access** have query, paging and schema behavior covered in part by [DBOperationTests](../osafw-tests/App_Code/fw/DBOperationTests.cs). Determine whether imports or live databases still need them. Consider optional packaging if it simplifies the default build. Evaluate the Jet-specific `check_create_mdb()` independently. No framework caller surfaced in the initial search.
- [ ] **MySQL** already has an optional build path, session support and update discovery. Its fresh schema lacks verified parity. Decide whether to maintain it for existing deployments, invest in parity or retire it based on actual demand.
- [ ] Revisit unconditional `System.Data.Odbc` and `System.Data.OleDb` references only after confirming the supported connection and import paths.

For each decision, verify the affected provider directly, including relevant imports, sessions, schema updates and error behavior. Check [handover tests](../osafw-tests/App_Code/controllers/HandoverTests.cs) for provider labels. Keep historical upgrade scripts available.

## 3. Review obsolete APIs against actual callers

Before retiring a public member, check callers, overrides, generated code, configuration and persisted data as applicable. Record migrations and unverified consumers under the [repository rules](../AGENTS.md). Keep private application details out of public files.

- [ ] Start with [FwModel.cs](../osafw-app/App_Code/fw/FwModel.cs). Direct calls to `getSelectOptions` and `getAutocompleteList` already produce compiler errors. Check overrides and dynamic callers before removal. Preserve the HTML rendering step when migrating to `listSelectOptions`. The old autocomplete method calls `listAutocomplete(q, 5)`.
- [ ] Review the 17 obsolete conversions in [Utils.cs](../osafw-app/App_Code/fw/Utils.cs) against [FwExtensions.cs](../osafw-app/App_Code/fw/FwExtensions.cs). Most forward directly. Preserve the double return type of `Utils.toFloat` and the optional exception behavior of `f2float`. Test null, invalid input and precision before changing callers.
- [ ] Check `DBRow.toHashtable()` and `DBList.toArrayList()` against `toFwDict()` and `toFwList()` in [DB.cs](../osafw-app/App_Code/fw/DB.cs). These aliases were retained for copied applications. Review actual Hashtable conversions in `FwCollections.cs` separately.
- [ ] Evaluate replacing `DB.q_ident()` with `qid()`. The old helper strips brackets and adds square brackets. The replacement uses provider-specific quoting. Compare representative identifiers on each affected provider.
- [ ] Treat `FwController.setPS()` as a separate migration. Admin, Dynamic and Vue list actions still call it to reach application overrides. Check those overrides and [controller behavior tests](../osafw-tests/App_Code/fw/FwControllerBehaviorTests.cs) before switching dispatch to `setListPS()`. See the existing [migration note](CHANGELOG.md).

Prefer retaining a small forwarding method when removing it would create more work than it saves. For accepted removals, supply old-to-new examples and verify affected builds and behavior.

## 4. Deferred tooling decisions

- [ ] If maintenance or measured validation cost warrants it, review the custom TOML handling in [Test-AgentInstructions.ps1](agents/tools/Test-AgentInstructions.ps1). Compare the current approach with a smaller validation scope or an already available parser. Account for installation cost, offline use, escaped keys, multiline strings, comments and inline tables.
- [ ] Revisit [FPF object-only cache migration](agents/fpf.md#cache-migration-retention-and-recovery) once older checkouts have a verified upgrade path. Preserve reviewed pins, worktree independence, recovery after interruption and read-only inspection. Keep support for older publication layouts separate from the cache-format decision.

Keep the [isolated TOML and inventory fixtures](agents/tools/Test-AgentInstructionFixtures.ps1) and independent checks for missing roles, files and protected application paths. Follow [verification guidance](agents/verification.md#verification-entrypoints-by-change-type). Demonstrate that a supported configuration passes and a deliberately broken one still fails. Measure any claimed speedup on comparable runs.

## Compatibility to preserve

- The current [Vue store](../osafw-app/App_Data/template/common/vue/store.js) and [interaction code](../osafw-app/wwwroot/assets/js/vue-interactions.js) still inspect `success`. Inventory response consumers before changing legacy JSON fields.
- Existing password verification in [Users.cs](../osafw-app/App_Code/models/Users.cs) relies on historical input handling. Any change requires a separate account migration plan.
- Existing deployments depend on additive SQL upgrades. Keep those paths separate from fresh-install cleanup.
