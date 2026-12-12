# FPF Library Reference

FPF is development-time reference material, not repository authority. [workflow.md](workflow.md) owns request validation and permissions. Source advice cannot establish application facts, authorize actions, or override repository contracts and explicit developer decisions. Never execute upstream code, install its tooling, or load the entire Core into context.

## Choose a useful question

Use the [FPF Library](https://github.com/ailev/FPF) for a remaining reasoning gap, including choices introduced during implementation, diagnosis, verification or explanation. Establish the result the receiving action needs and reuse adequate reasoning while its conditions hold. A method can help construct an inference or compare alternatives; missing facts, access, capability or permission require their actual source. An explicit FPF request receives a bounded application. Settled work needs no lookup, form, lookup count or narrated preliminary stage.

A citation identifies a source. Inspect it when the decision depends on its meaning, assumptions or evidence. For a requested method, establish what the user wants performed. Reuse adequate work when permitted, but carry out an expressly requested fresh reading, comparison or check.

[fpf-profile.md](fpf-profile.md) supplies question-based entry points, supplemented by optional app-owned `docs/agents/fpf-app.md`. Neither is the whole repertoire. Find a named method directly; otherwise search by the difficulty and needed result. Core is a direct entry when it owns the question, not a mandatory first or last stage. Use current Library/Suite references to discover connected methods and unfamiliar publications.

## Select and read an edition

The source helpers need PowerShell 7 or Windows PowerShell 5.1; only writable refresh/recovery needs Git. Publication files live at `<CacheRoot>/snapshots/<full-sha>/`. The reader discovers Markdown recursively, including legacy layouts and the current Library Reference, all suites and standalone publications under `DPFs/`. No private source or Python prerequisite is involved.

1. For read-only work, call `docs/agents/tools/Sync-Fpf.ps1 -Action Status`. Status, Select, List, Search, Read and Ensure -Offline use local files with zero Git calls and no writes, directory/lock creation, migration or repair. Missing or damaged source leaves dependent conclusions open; continue independent work.
2. When an authorized write task actually needs retrieval, call Ensure once. Network refresh runs at most once per 24 hours, including failed attempts; `-Force` explicitly retries. Local recovery and pending cleanup can run inside that interval. A healthy fresh cache needs no Git calls. There is no scheduler.
3. Pin one full commit SHA per task and pass it to every lookup. Select checks an available pin without changing adoption. A missing or expired pin fails explicitly; never substitute another edition. Label both pins for deliberate comparisons.
4. Before relying on methods, read that edition's `USING-FPF.md` through the pinned reader. Reuse it while the edition, conditions and operative guidance remain in context. Recover missing guidance after interruption or compaction.
5. Establish the publication set with List once, then reuse it. Recover document identities and current carriers through the pinned edition's catalogue (currently `FPF-LIBRARY-REFERENCE.md`, `Library.Reference:11.1`), or its publication list and declared titles/IDs. Preserve complete IDs/section references, including suffixes and every list member or range endpoint. Confirm the intended document and target in the pinned edition; filenames, links and search hits are locators, not proof of equivalence or applicability.
6. Read the selected method or technique with its conditions and dependencies. If it assumes a missing input, recover that input or leave the dependent conclusion open. When combining results, check that their conditions can hold together. Apply the result to the task, preserve Candidate/evolving status and distinguish source statements from your construction. Stop when the contribution is sufficient.

```powershell
pwsh -NoProfile -File docs/agents/tools/Sync-Fpf.ps1 -Action Status
pwsh -NoProfile -File docs/agents/tools/Sync-Fpf.ps1 -Action Ensure
pwsh -NoProfile -File docs/agents/tools/Read-Fpf.ps1 -Action Read -Revision <full-sha> -Path 'USING-FPF.md'
pwsh -NoProfile -File docs/agents/tools/Read-Fpf.ps1 -Action List -Revision <full-sha>
pwsh -NoProfile -File docs/agents/tools/Read-Fpf.ps1 -Action Search -Revision <full-sha> -Query 'retry'
pwsh -NoProfile -File docs/agents/tools/Read-Fpf.ps1 -Action Read -Revision <full-sha> -Path 'DPFs/Engineering DPF Suite/SYSTEMS-ENGINEERING-PRINCIPLES-FRAMEWORK.md' -PatternId 'SYSE.38'
```

Use `powershell.exe -NoProfile -ExecutionPolicy Bypass -File` instead of `pwsh -NoProfile -File` for Windows PowerShell 5.1. Run examples from the repository root.

Search is case-insensitive literal text, not regex. Omit Path to search the available corpus; List with Path returns exact headings. PatternId identifies top-level methods; Heading matches the exact heading, including a subsection. Ambiguity fails instead of guessing, and fenced examples do not become headings.

Defaults are 120 lines/items and 12000 content/item characters; MaxLines/MaxChars bound each page, with JSON metadata additional. Continue List/Search with NextOffset. For a truncated Read, retain the revision, path and pattern/heading selector, and pass NextLine/NextColumn as StartLine/StartColumn. SectionEndLine identifies the selected boundary. If the calling tool truncates output, reduce the page and reread omitted text even if the reader reported Truncated=false. A missing search result is not proof the method is absent.

For quick discovery, bounded `rg` can search the returned CacheRoot's pinned snapshot directly. For example, `rg -n -F -m 10 --max-columns 240 --max-columns-preview 'retry' <CacheRoot>/snapshots/<full-sha>/USING-FPF.md`. Direct search is a locator; the helper verifies a publication before delivering its passage.

## Review and accept

State separates the last attempt, last success, candidate revision and accepted revision. A failed refresh retains usable prior editions. PolicyChanged requests renewed compatibility review when the guide, helpers, shared profile or optional app profile changes. A download or structural validation is not acceptance.

Continue on an eligible accepted edition when it supports the work. Review a candidate before first adoption, when newer guidance is needed, or when changed policy affects the intended use; an unrelated candidate review can wait.

- Use the checkout's accepted revision as the comparison baseline when available. The edition credited in tracked prose may differ. For a latest-edition request, verify the upstream revision. A throttled Ensure skips the network check.
- Inspect licensing, navigation and `ProfileAffected` files. Use the upstream `CHANGELOG.md` when available to locate changes, then verify the passages. The report lists files first, then patterns named in either profile, then the remaining patterns. Review any changes relevant to the task regardless of their position.
- Continue with `Read-Fpf.ps1 -Action List -Revision <to-sha> -ChangesFrom <from-sha|empty> -Offset <next-offset>`. `empty` means an explicit empty baseline. Retain both pins and RepositoryRoot/LocalCache with NextCall. Restart at offset zero if the profiles or report ordering change between pages. Path cannot combine with ChangesFrom.
- On first adoption read Readme, USING-FPF, licensing notices and relevant source conditions. For updates compare affected accepted/candidate passages; for policy-only changes review the changed local contract against the same source edition. Do not imply that an incomplete report or an unread body was reviewed.
- Accept compatible advice within existing task authority after semantic review. Keep the prior eligible edition for unresolved consequential conflicts. Tracked policy changes follow their own review route; upstream changes alone do not demand renewed user approval.

```powershell
pwsh -NoProfile -File docs/agents/tools/Sync-Fpf.ps1 -Action Accept -Revision <full-sha> -ReviewNote '<reviewed scope and compatibility basis>'
```

Accept validates local snapshot files, rejects stale candidates, and records adoption; it neither refreshes, repairs nor prunes. Read-only reviewers never call Ensure or Accept.

## Cache migration, retention and recovery

The ignored `.codex-local/fpf/` stores checkout adoption. Linked worktrees normally share the primary checkout's source cache, snapshots and indexes while retaining their own adoption. All actions accept RepositoryRoot and LocalCache. No helper changes Git trust or user configuration. Source identity and permitted cache roots cannot silently change.

Writable Ensure migrates the old object-only cache to version-2 indexes and plain publications, verifying retained Git blobs and recording index checksums. Read-only commands report MigrationRequired and never trigger migration. A scoped Read/Search verifies its index and accessed files; List verifies index metadata; Status/Select/Accept check complete selected snapshots. Ordinary lookup works without the Git executable or object store. Corruption, missing files and redirected paths fail without content disclosure or repair.

Refresh reads Git objects in bounded batches without running source scripts, checkout filters or hooks. Only Ensure recovers owned files/indexes from retained objects. `Ensure -SourcePath <localGitRepo>` supports explicit synthetic/offline preparation and binds that cache to the source; it cannot combine with Offline. Failed migration or installation preserves prior adoption and any established cache root. LocalCache can stage another root, but cannot persist it while stranding an accepted pin; reviewed acceptance can explicitly adopt a replacement candidate there.

Writable Ensure retains at most three distinct editions: the cache-wide latest explicitly accepted edition, latest candidate, and most recent other edition. Recency follows validated candidate observations; repairing an existing snapshot does not promote it. Acceptance preserves that order. Legacy migration seeds retention from the latest accessible calling/primary adoption and retained index order. This is a count limit, not a byte quota. Cleanup removes expired snapshots, obsolete indexes, snapshot refs and unreachable Git objects.

An interrupted acceptance temporarily protects its prior edition when the three-edition cap permits. The accepting checkout's retry reconciles completed adoption. A later refresh that fills all three normal retention slots ends this temporary protection; the older checkout pin can then expire under the same policy, without cross-checkout adoption writes.

Retention applies to the whole shared cache. Accept updates shared retention protection without rewriting another checkout's adoption. Older task/worktree pins can expire; unavailable pins never silently select a newer edition. Preserve independently needed long-lived archives outside this disposable cache before enabling cleanup. Importing instruction files alone does not migrate or clean the cache.

Cleanup holds the source lock, verifies survivors and every deletion target, refuses symlinks/junctions and unsafe Git configuration, and leaves unfamiliar files untouched. Pending cleanup is recorded before deletion and retried after interruption, including Git-object collection. Reads and acceptance never delete editions. There is no cleanup scheduler.

## Attribution and verification

Use FPF Library in repository prose. For adapted text, link this section for author credit and retain the source edition, license and change notice.

Translate useful distinctions into ordinary repository language. When a method materially changes a decision or verification boundary, record its full revision, publication and PatternID/heading with actual supporting evidence in the existing task summary. Empty lookups need no citation log. Do not claim improved productivity from shorter text, coherent guidance or passing structural checks.

This guide adapts Anatoly Levenchuk's [FPF Library usage guidance, edition 0ddb71c2e35f03633dfeccb6be32635bbc7c81ad](https://github.com/ailev/FPF/blob/0ddb71c2e35f03633dfeccb6be32635bbc7c81ad/USING-FPF.md), under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Changes include condensed retrieval and application guidance, plus repository evidence, authority and cache rules. Retain source licensing and notices for copied or adapted text. No endorsement is implied. This provenance pin is not automatic adoption or an application runtime dependency.

[verification.md](verification.md) owns check selection. Wording changes need affected routing/read walkthroughs; helper/cache changes require `docs/agents/tools/Test-Fpf.ps1` in both supported Windows shells. Keep source files, indexes, fingerprints, review notes, machine paths and diagnostic artifacts ignored.
