# OSAFW FPF Library Profile

Use with [fpf.md](fpf.md). These are entry points for actual unresolved questions, not a checklist or a complete catalog. Read the selected edition's applicability, conditions and needed body before relying on a method. Return its contribution to code, a contract, a check or existing evidence; adequate repository reasoning needs no lookup.

Routes apply to framework development and copied applications. Preserve deliberate app behavior and optional app-owned `docs/agents/fpf-app.md` domain routes, examples and exclusions. Established framework terms and contract owners come first.

| Unresolved question | Source starting point | Return to repository evidence |
| --- | --- | --- |
| What does the receiving action need, and do partial findings answer the original question? | FPF Core C.39; C.39.QR for uncertain returns; C.39.WA for whole-subject accounts | Original request, actual controller/model/template/test consumers and acceptance; distinguish what local evidence establishes from whether the request is complete. For whole-subject accounts, explain organizing grounds and relations and their effect on choices about parts; reuse sufficient results. |
| Would another investigation, check or proposed change justify its burden? | Core C.11.DUA | Attainable answer or improvement, developer attention, adaptation, delay and ongoing work; continuing current practice is a real alternative. Binding checks and permissions still govern. |
| Which source passage can answer this question? | Core F.1 | Available publications, alternative queries, relevant conditions and honest access limits. |
| Does wording or a public name hide an action-changing meaning? | Core F.19 / F.8 | Actor, object, conditions, [naming.md](../naming.md), actual callers and public contracts; do not invent types or abstractions to imitate source terminology. |
| Can an instruction, summary or handoff be shortened without losing what its reader needs? | Core A.6.3.CSC | Compare with the source for the stated use; preserve action-changing distinctions, expose material loss and reject unsupported additions or stronger claims. Keep the source available and identify when the fuller account is needed. |
| Which observation distinguishes plausible causes of a failure? | Systems Engineering SYSE.38 | Expected/observed route, model, ParsePage or provider behavior and a bounded discriminating observation. |
| Does an access statement identify the actor and permitted action? | Core F.19 for ambiguous wording; current authorization contracts supply permission | Owner-or-system predicates, direct-id reads, POST/token enforcement, parent authorization and preserved legitimate access. |
| Can the parts pass separately while the whole fails? | Core C.39.SA:4.1 and C.39.SA:4.2 | Derive the cases from the required use. Try a permitted combination that keeps the individual results intact but could change the outcome, such as two requests sharing a resource or a generated field reaching a different renderer. Check the interaction that matters. |
| Which component should own a function? | Systems Engineering SYSE.5 | Required effect, existing controller/model/FW boundaries and feasible alternatives; established ownership needs no new analysis. |
| Can a representation change preserve behavior? | Computational Thinking CMP.10 | Identity, duplicates, order, missing versus zero/empty, update and memory costs. |
| Can retries or concurrent operations interfere? | Computational Thinking CMP.14 | Adverse interleavings, request/task scope, actual DB provider, side effects, isolation and idempotency. |
| Does a mapping, join, conversion or default lose meaning? | Semantic Integration SIE.7; SIE.5 for identity and SIE.10 for receiving use | IDs, ownership, cardinality, units, dates and errors across actual API/template/config consumers. |
| Which upgrade or recovery states remain valid? | Systems Engineering SYSE.34 | Old/new readers and writers, persisted state, migration map, in-flight effects and copied-app consumers. |
| Does a passing or flaky check answer the requested question? | Systems Engineering SYSE.31 | Revision/configuration/provider, intended and rejected cases, consumer use and missing required evidence under [verification.md](verification.md). |
| Which workflow improvement is worth making, and what work can be removed? | Core C.39.WI for choosing an improvement; C.42 for reducing avoidable work | Concrete work occurrence, needed result, supported remedy and full change burden; [workflow.md](workflow.md#close-out-and-improve) owns the comparison and safeguards. |
| What should a later maintenance cycle recall? | Knowledge Corpus Access Engineering KCAE.MEMORY:4.1–KCAE.MEMORY:4.5 | Keep the source, conditions and unresolved question in the [existing maintenance summary](../prompts/agent_reflection.md#follow-up). Check earlier fixes against later work, including cases without a marker. Revisit conclusions when their premises change. |
| What changed for the agent, and how can we tell? | Library.Reference:9.3.4 and Systems Engineering SYSE.47 / SYSE.46 | Trace a missed step to the instruction, access, tool or action involved. Verify the repair there. For a performance claim, compare actual work with the baseline under representative conditions. Check later or changed use when claiming persistence or transfer. |
| Must a procedure, its performer and its support change together? | Core C.40.JD | Separate the revised procedure, demonstrated ability under stated support, and needed tooling, access or authority. A text change alone does not establish capability; adequate existing arrangements need no development exercise. |
| Are there materially different complete ways to obtain the same result? | Core C.38; C.40 for constructing and examining variants; C.11.CRC for a proposed change against the current arrangement | Compare reuse, build, buy or AI assistance under the same result and conditions, including integration, transition, operation, maintenance, exit and burdens shifted to others. Retain adequate current practice when the change does not justify its total cost. |
| Which alternatives and consequences support a feature decision? | Decision Design PSDA.5, PSDA.7, PSDA.8, PSDA.9 | The same receiving decision and explicit comparison horizon; preserve alternative formulations, differing outcomes, uncertainty, actual users and approved intent. |

Publication carriers in the referenced edition:

- Library Reference in `FPF-LIBRARY-REFERENCE.md`.
- Core: `FPF-Spec.md`.
- Systems Engineering: `DPFs/Engineering DPF Suite/SYSTEMS-ENGINEERING-PRINCIPLES-FRAMEWORK.md`.
- Knowledge Corpus Access Engineering: `DPFs/Engineering DPF Suite/KNOWLEDGE-CORPUS-ACCESS-ENGINEERING-PRINCIPLES-FRAMEWORK.md`.
- Computational Thinking: `DPFs/Foundational Thinking DPF Suite/COMPUTATIONAL-THINKING-DPF.md`.
- Semantic Integration: `DPFs/Engineering DPF Suite/SEMANTIC-INTEGRATION-ENGINEERING-PRINCIPLES-FRAMEWORK.md`.
- Decision Design: `DPFs/DECISION-DESIGN-PRINCIPLES-FRAMEWORK.md`.

Recover changed carriers and other methods through the pinned Library Reference, DPF catalogue and `Read-Fpf.ps1 -Action List -Revision <full-sha>`. A filename, similar title or coherent description does not establish equivalence or applicability. Preserve full IDs/section references, Candidate status and source limits.

Human capability methods concern people learning for later work. Fluent agent output is not evidence of improved agent capability or human learning. Physical/embodied methods need their stated domain conditions. FPF terminology does not require new classes, mandatory diagrams, forms, a decision matrix or an ADR for ordinary work. Keep app extensions contributor-safe and preserve them during instruction-pack upgrades.

The maintenance route adapts [KCAE.MEMORY in edition a8f935a9](https://github.com/ailev/FPF/blob/a8f935a99ecad0d4a024458cda8cb65c7cdaf17f/DPFs/Engineering%20DPF%20Suite/KNOWLEDGE-CORPUS-ACCESS-ENGINEERING-PRINCIPLES-FRAMEWORK.md#L1235) to local summary review. Other navigation is adapted from [FPF Library at 0ddb71c2e35f03633dfeccb6be32635bbc7c81ad](https://github.com/ailev/FPF/tree/0ddb71c2e35f03633dfeccb6be32635bbc7c81ad), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). See [author attribution](fpf.md#attribution-and-verification). Adaptations select software questions and .NET framework contract owners. Read the applicable method at use.
