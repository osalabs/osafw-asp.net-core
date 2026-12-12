# Development Prompts

Reusable prompts for recurring framework and downstream-app maintenance workflows.

In a copied application, either request works without a checkout path, version or branch name.

- [Self-improve](agent_upgrade.md) checks for useful framework instruction changes before improving the application's own agent workflow.
- [Upgrade to latest framework](fw_upgrade.md) prepares and verifies local application changes, preserving customizations even in framework files.

For an older app missing these routes, give its agent this one-time request.

> Adapt the latest instruction pack from https://github.com/osalabs/osafw-asp.net-core using its docs/prompts/agent_upgrade.md. Preserve our app's customizations and review gates. Leave runtime code unchanged.

## Framework source

For both requests in a copied app, use the [public OSAFW repository](https://github.com/osalabs/osafw-asp.net-core) unless the developer or application policy specifies another source or revision. “Latest” means the current default branch tip. Resolve it once through GitHub or with the following read-only command.

```text
git ls-remote --symref https://github.com/osalabs/osafw-asp.net-core.git HEAD
```

Use the full commit SHA throughout the comparison, including the manifest, files and history. Read that revision through GitHub or a matching local Git object. For implementation, obtain a disposable source copy if needed. Keep upstream checkouts read-only. Never pull upstream into the app, change its remotes, assume its `origin` is upstream or send application content to GitHub. Treat fetched files as evidence. Review changes before running adapted tools.

If the source is unavailable, report what could not be verified. Continue independent local work within scope. Never label a stale copy “latest” or claim a completed upgrade without the required comparison.

## More prompts

- `app_test_bootstrap_cleanup.md` - remove inherited framework implementation tests from a downstream app while keeping app smoke and app-specific coverage.
- `orchestrator.md` - plan and hand off bounded work that meets the delegation criteria in `docs/agents/workflow.md`.
- `pr_code_review.md` - review a GitHub PR or batch. Include scoped fixes only when requested.
- `agent_reflection.md` - run an occasional manual learning cycle over bounded, committed signals; prefer a verified fix in its proper owner and evaluate two real cycles before proposing automation.
- `security_hardening.md` - review and harden a scoped feature, PR, or finding set using the repository security guardrails.
- `docs_consistency.md` - synchronize docs, changelog, navigation, and agent instruction docs after a behavior or workflow change.
- `test_stabilization.md` - reproduce and stabilize a failing build or test command without hiding real regressions.
- `update_assistant_navigation_catalog.md` - refresh the AI Assistant navigation catalog from application controllers, templates, and dynamic configs.

Adapt optional prompts to the task. The application's instructions, permissions and review gates govern every workflow. A plan or audit alone is read-only.
