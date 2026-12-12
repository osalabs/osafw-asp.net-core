# Procedural instructions and test coverage

Instruction pack 1.16.1 adds [writing guidance for instruction maintenance](../../prompts/agent_upgrade.md#improve-and-validate). The [test guide](../verification.md#retained-tests-and-everyday-execution) separates copied-app prerequisites, profile selection, setup and coverage. The runner, permissions and acceptance rules are unchanged.

[ASD-STE100 Issue 9, sections 1 and 5](https://www.asd-ste100.org/assets/files/ASD-STE100_ISSUE9.pdf#page=87) informed the use of consistent terms and direct, separate steps. [FPF Core](https://github.com/ailev/FPF/blob/a8f935a99ecad0d4a024458cda8cb65c7cdaf17f/FPF-Spec.md) `F.19:4.3` and `F.19:4.4` guided the check for lost conditions and misleading examples. `C.11.DUA:4.2.1` informed the choice to keep this in maintenance, with no routine style check, vocabulary list or word limit. See [FPF attribution](../fpf.md#attribution-and-verification).

## Verification

- Compared the guidance at `05f2ae0b` and the candidate against [the runner](../../../scripts/test.ps1). A routine fix can use `Fast`. A filtered `Full` run with only `Fast` matches leaves required SQL Server checks outstanding. Zero matches overall fail. An unfiltered `Full` run requires tests in every stage. A copied app without runner support keeps its own test commands.
- Independent review identified an overstatement about prerequisites. [CardLayoutBrowserTests](../../../osafw-tests/App_Code/fw/CardLayoutBrowserTests.cs) launches the browser inside the test. A stage with no matching tests cannot confirm browser availability.
- On Windows with PowerShell 7.6.9, `pwsh -NoProfile -File docs/agents/tools/Test-AgentInstructions.ps1` and `pwsh -NoProfile -File docs/agents/tools/Normalize-TextFiles.ps1 -Check` on the five changed files passed. Checked the links, index entry and Git whitespace including the new summary.
- These were source and routing walkthroughs. No runtime or fixture changes required an application build or database run. Agent performance was not measured.
