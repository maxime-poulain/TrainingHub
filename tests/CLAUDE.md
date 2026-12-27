@AGENTS.md

## Skills for work here

Load each one whose line names what your task does here, when the work reaches it, as the root
`CLAUDE.md` says. Keep this order:

- **traininghub-verification** to choose the evidence and the suites to run.
- The skill of the code under test: traininghub-domain, traininghub-use-case,
  traininghub-persistence or traininghub-ui.
- **traininghub-invariants** for a race, a time boundary or a retry.
- The `dotnet-test` plugin's **test-authoring**, **test-review** or **test-evidence** to write,
  review or prove a test catches the change. The conventions above win where they disagree:
  AwesomeAssertions, the shared HTTP TestKit for both hosts, bUnit for screens.

The architecture suite has its own guide in `TrainingHub.Architecture.Tests/`.
