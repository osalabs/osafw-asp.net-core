# Model selection and calibration

Reviewed 2026-12-12. The seven project profiles use `gpt-6.3-astra`. The primary model remains the developer's choice. [Delegation](delegation.md) and [review routing](review-routing.md) own eligibility and fallback. The TOML files under `.codex/agents/` own executable settings.

| Reasoning effort | Starting use | Reason |
| --- | --- | --- |
| Low | Discovery and small implementation | A narrow question or a deterministic check makes mistakes cheap to detect. |
| Medium | Standard implementation and focused review | Allow more reasoning for ordinary multi-step work. Focused review is advisory. |
| High | Difficult implementation | Reserve extra effort for interacting behavior or recovery. |
| Extra High | Architecture and independent final or PR review | A missed constraint can redirect the whole task or survive acceptance. |

## Evidence and limits

For the fast roles, compare Intelligence Index score with average minutes per index task, using the settings available to Codex with both measurements. [GPT-6.3 Astra Low](https://artificialanalysis.ai/models/gpt-6-3-astra) scored 43 in 1.0 minute. [GPT-6 Luna Low](https://artificialanalysis.ai/models/gpt-6-luna) was faster at 0.5 minutes but scored 10. [GPT-6.2 Sol Low](https://artificialanalysis.ai/models/gpt-6-2-sol) scored 41 in 1.8 minutes and [GPT-6.2 Astra Low](https://artificialanalysis.ai/models/gpt-6-2-astra) scored 46 in 2.4. Astra 6.3 Low is on this speed–intelligence Pareto frontier. Every measured alternative with a higher score took longer. Use `implementation_standard` for ordinary edits. Reserve `implementation_fast` for a specified result with a decisive check.

Astra 6.3 Medium scored 57 in 2.2 minutes. High scored 61 in 4.1, Extra High 62 in 5.6 and Max 64 in 12.5. Reserve Extra High for consequential decisions. The small additional gain at Max did not justify a standing tier. These [Artificial Analysis results](https://artificialanalysis.ai/models/gpt-6-3-astra) cannot establish repository latency, cost or C# quality. Revisit the choice if actual rework, latency or availability changes.

Check [Codex subagent behavior](https://learn.chatgpt.com/docs/agent-configuration/subagents) and the active runtime when changing profiles. A role name alone cannot establish model, effort or isolation.

## Lightweight calibration

For a model or effort change with unchanged workflow safeguards:

1. Run the instruction validator, strict UTF-8/CRLF checks, manifest/role checks, and fresh-runtime profile discovery. Distinguish file validation from an advertised and correctly configured runtime role.
2. Use three bounded checks: real repository contract tracing at discovery effort, a small isolated implementation with prewritten behavioral checks, and independent review of a prepared diff containing known defects and preserved-valid behavior.
3. Record correctness, rework, elapsed time when available, and any tool/configuration fallback. An explicit-model fallback can check behavior but does not prove named-profile loading. A smoke check establishes bounded behavior, not a model ranking.
4. Compare another model on the same fixture only when a failure or consequential unresolved choice warrants it. Do not repeat a full model-by-effort-by-workflow matrix for profile availability alone.

Keep fixtures and raw results task-owned and ignored. Shared workflow still requires its ordinary independent review and active-summary audit. Revisit this dated recommendation when relevant model/runtime changes or observed regressions justify it; do not browse benchmarks before routine work.
