# TrainingHub in Codex Cloud

Apply these instructions only to work on the TrainingHub checkout in this workspace.
Start in `TrainingHub/` and read `TrainingHub/AGENTS.md` before planning or editing.
Read the nearest AGENTS.md for every affected area, including tests and documentation.
Use the equivalent files in the selected checkout when working on another branch.

A shell directory change does not refresh the active session's tools. For a new Codex
CLI session use `codex -C /workspace/TrainingHub`. In an existing session, use the
following paths relative to the checkout.

- Read the applicable `.agents/skills/<name>/SKILL.md` and follow its linked procedure.
  Use traininghub-issue for issues and pull requests, traininghub-architecture-rule for
  architecture tests, traininghub-domain for modeling, traininghub-invariants for transitions and races,
  traininghub-use-case for classic DDD and CQRS, traininghub-persistence for EF Core,
  traininghub-ui for Blazor, traininghub-adr for decisions and traininghub-verification
  for tests. Additional skills are csharp-refactoring, optimizing-ef-core-queries and
  frontend-design.
- When the user requests delegation, use a matching role if available. The profiles in
  `.codex/agents/` are ddd-reviewer, architecture-reviewer, persistence-reviewer,
  business-rules-reviewer, test-reviewer and frontend-developer. If the host lacks a
  named role, give the requested agent the matching TOML instructions and checkout
  path. Keep reviews read-only. Report unavailable capabilities accurately.
