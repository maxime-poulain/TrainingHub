@AGENTS.md

Follow the [shared documentation conventions](conventions/README.md) before editing a guide.

## Skills for work here

Load each one whose line names what your task does here, when the work reaches it, as the root
`CLAUDE.md` says. Keep this order:

- **traininghub-adr** for a record, an amendment, the index or a counted sentence.
- **traininghub-architecture-rule** for the rule that defends a new decision.
- **traininghub-invariants** when a functional rule changes how a business rule holds over time.

A documentation-only change still runs `dotnet test tests/TrainingHub.Architecture.Tests -c Release`:
the suite reads these files for spelling, the ADR index, functional citations and guarded sentences.
