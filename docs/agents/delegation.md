# Delegation reference

[Workflow](workflow.md#execute-directly-delegate-selectively) decides whether to delegate. Use an available role only when the live instructions allow it. The [review router](review-routing.md) separately decides whether independent review is required.

| Work to hand off | Role | Boundary |
| --- | --- | --- |
| Trace an existing contract or locate evidence | `discovery_fast` | Read-only. Return sources and uncertainty. The result should replace a search by the primary. |
| Small, specified edit | `implementation_fast` | Low risk, exclusive files and a deterministic check that could fail before the fix. |
| Ordinary independent implementation | `implementation_standard` | Default worker for a defined outcome, exclusive files and observable verification. |
| Difficult implementation or recovery | `implementation_high` | Interacting contracts, a costly failure mode or a substantive failed attempt. Identify the specific risk. |
| Consequential design or recovery choice | `architect_high` | Read-only. Compare viable options only when the answer changes the next action. |
| In-progress feedback, independent acceptance or PR review | [Review routing](review-routing.md#capability-conditional-execution) | Read-only. Keep the purposes separate. |

## Select and hand off

- Respect explicit model, effort, cost and permission constraints. Leave the primary model unchanged. Choose by the work and consequences. Checking [dated model advice](model-selection.md) or adding another worker is unnecessary for routine work.
- Check the roles actually available. A profile's model and effort override spawn arguments. Session permissions are inherited. Read-only scope is an instruction, so verify actual isolation separately when required. If a role is missing, use a suitable available substitute within constraints and disclose it, or keep optional work local. A mandatory unavailable model blocks that step. Follow the router for required review.
- Give the objective, acceptance, brief selection reason, context, exclusions, allowed paths, checks and expected evidence. Stop on ambiguity, expanding authority, unsafe state, overlap or repeated failure. The [orchestrator template](../prompts/orchestrator.md) is optional.
- Track writable paths until the worker returns or ownership is explicitly withdrawn. Readers may overlap. Writers preserve others' changes and report every touched path. Reuse current evidence and explain any necessary repeat work. The primary owns contract decisions, integration, communication, verification, final diff inspection and cleanup.
