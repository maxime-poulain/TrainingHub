---
name: traininghub-verification
description: Chooses, runs and honestly reports the evidence for a TrainingHub change, meaning a clean Release build with zero warnings, the relevant unit, bUnit and architecture suites, the Docker-backed integration suites, HTTP parity on both hosts, a regression test seen failing before the fix, client regeneration and documentation traceability. Use before committing, pushing or opening a pull request, when asked whether a change is tested or ready, when reviewing test coverage or reported results, and when writing the Verification section of a pull request.
---

# Verify the change and report only what ran

Evidence is a command that ran, with its exit status and executed counts. A filter that matched no
test, a suite that never started and a compilation failure prove nothing about the business rule.
Never report a suite, a coverage figure or a duplication figure that no tool produced.

## Verify business rule IDs

For new permanent rules check `^[A-Z]{3}-BR-(?!0000)[0-9]{4}$`, then verify
the first three letters of the full English context name against the
[BR prefix registry](../../../docs/conventions/artifact-identification.md#permanent-business-rule-ids).
Check for ambiguous prefixes and duplicate numbers on the target branch and in
open PRs. A collision needs a recorded owner decision. For example, `CAT-BR-0001`
has the right format for Catalog. Reject `CAT-BR-001` for a new permanent rule.
Keep migrated IDs and issue-local identifiers outside this check.

## Workflow

For documentation, use the [traceability checklist](../../../docs/conventions/traceability.md).
Check chapter and issue links, unique IDs, legacy aliases, rule-to-scenario coverage and the
actual assertions behind citations. Compare approval with delivery in both stacks. Check
Mermaid rendering when diagrams change. For Codex entry changes run `python3 scripts/check-codex.py`
and report CLI or trust limitations separately from static checks.

Copy this checklist and tick it as you go:

```
Verification:
- [ ] 1. Diff, CI workflows and engineering reference read, behaviors at risk listed
- [ ] 2. Evidence chosen per kind of change
- [ ] 3. Regression test seen failing before the fix
- [ ] 4. Focused loop green
- [ ] 5. Final clean Release build and suites run
- [ ] 6. Report written with what ran and what did not
```

1. **Read the diff and `.github/workflows/` in full**, with the Tests, Documentation and "Traps that
   cost a CI round-trip" sections of `.claude/references/engineering.md`. List the behaviors at
   risk.
2. **Choose the evidence** by what changed:

   | Change | Evidence |
   |---|---|
   | Domain | Valid and refused construction, boundary values, transitions, state and events after refusal |
   | Use case | Both stacks, a refusal prevents the save, same success and error outcomes |
   | HTTP | One TestKit scenario executed by both hosts, ownership and conditional requests where relevant |
   | EF Core | Owning migration, round trip through separate contexts, relevant constraints |
   | UI | bUnit, loading and error states, matching English, French and Russian keys |
   | Architecture | The new rule fails on a controlled compiling violation and passes after restoration |
   | Documentation | Functional IDs and citations resolve, index and statuses agree, graph and lists match |

3. **For a regression, run the focused test against the old behavior first** when possible, and
   confirm that its assertion detects the defect. Then apply the fix and run it again.
4. **Loop on the smallest relevant test** during development. When something fails, fix it and rerun
   only what failed until it passes.
5. **Run the final checks** from the repository root on a clean build. Use an isolated worktree if
   another build is running, and never discard the user's changes.

   ```bash
   dotnet build TrainingHub.slnx -c Release --no-incremental
   dotnet test TrainingHub.slnx -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
   # With Docker, the whole suite, integration suites included:
   dotnet test TrainingHub.slnx -c Release --no-build
   # Documentation only:
   dotnet test tests/TrainingHub.Architecture.Tests -c Release
   ```

   After an API change, run `./scripts/generate-clients.sh` before the final build and inspect the
   generated diff.
6. **Write the report** with the template below, and name the content it verified. Once every change is
   staged, `git write-tree` prints it, and `git rev-parse HEAD^{tree}` prints the same value after the
   commit. The commit number changes each time the one commit of a pull request is rewritten, so it
   cannot say whether a result still holds.

## Rules for honest evidence

- **The filtered command excludes every integration suite**, including
  `TrainingHub.DDD.Catalog.Api.IntegrationTests`, `TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests`
  and `TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests`. Name them as not run when
  Docker is unavailable.
- **HTTP parity needs both hosts.** Check that the same TestKit scenario executed in both Catalog API
  integration suites.
- **Check executed counts** and distinguish passed, failed, skipped and filtered tests.
- **If a dependency or an image is unavailable**, name it and keep running the checks that do not
  need it.
- **When reviewing results someone else supplied**, separate their reported evidence from your own
  runs.
- **SonarQube gates new code** at 80% coverage and 3% duplication over every suite. Report a figure
  only when the tool measured it.

## Report template

A pull request description condenses this report, as `references/pull-request.md` of the
`traininghub-issue` skill says.

```markdown
## Verification

- Verified content: tree `<hash>`
- Build: `dotnet build TrainingHub.slnx -c Release --no-incremental`, exit 0, 0 warnings
- Unit and architecture: `<command>`, <passed> passed, <failed> failed, <skipped> skipped
- Integration: <suite> ran with <counts> | not run: <reason>
- Regression: `<test>` failed before the fix with <message> and passes after it
- New architecture rule: made to fail by <compiling violation>, passes after restoration
- Not verified: <behavior>, because <reason>
```
