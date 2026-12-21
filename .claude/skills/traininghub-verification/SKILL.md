---
name: traininghub-verification
description: Choose and run verification for TrainingHub changes, review test coverage, check documentation traceability and report evidence before delivery or pull request review.
---

# Verify the change from the repository root

Inspect the diff and the CI workflows first. Read the Commands, Traps, Tests and Documentation
sections of `.claude/references/engineering.md`, which spell out every command named below.
Choose checks by the behavior at risk.

| Change | Evidence |
|---|---|
| Domain | Valid and refused construction, boundary values, transitions, state and events after refusal |
| Use case | Both stacks, refusal prevents saving, observable success and error parity |
| HTTP | Shared TestKit executed by both hosts, ownership and relevant conditional requests |
| EF Core | Owning migration, database round trip through separate contexts, relevant constraints |
| UI | bUnit, loading and error states, matching English, French and Russian keys |
| Architecture | New rule fails on a controlled compiling violation and passes after restoration |
| Documentation | Functional IDs and citations resolve, index and statuses agree, graph and lists match |

## Run

- **During development**, run the smallest relevant test.
- **For a code change**, finish with the clean Release build and the test run that filters out
  `IntegrationTests`. Preserve user files and use an isolated build when needed.
- **With Docker available**, run the full suite. If an image cannot be pulled, identify the
  unavailable dependency and keep running independent checks.
- **After changing the API**, regenerate the clients before the final build and inspect the
  generated diff.
- **For documentation alone**, run `dotnet test tests/TrainingHub.Architecture.Tests -c Release`.
- **For a regression**, run the focused test against the old behavior first when possible.
  Confirm that its assertion detects the defect. A missing dependency or compilation failure
  gives no evidence about the business rule. Repeat with the fix and record the outcome.
- **For HTTP parity**, verify that the same shared TestKit scenario executed in both Catalog API
  integration suites listed in `tests/AGENTS.md`. A successful filtered run excludes both.

## Report

Report the commands, exit status, executed counts, skipped checks and reasons. A filter
matching no tests proves nothing. Only report coverage or duplication measured by the tool.
For a review of supplied results, distinguish reported evidence from your own runs.
