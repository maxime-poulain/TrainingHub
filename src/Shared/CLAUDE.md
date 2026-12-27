@AGENTS.md

## Skills for work here

Load each one whose line names what your task does here, when the work reaches it, as the root
`CLAUDE.md` says. Keep this order:

- **traininghub-domain** for an aggregate, a value object, a typed ID, an event, a port or a domain service.
- **traininghub-invariants** when the rule involves time, capacity, a quota, ownership, a race or a retry.
- **traininghub-persistence** for anything under `*.Infrastructure` or a change that alters what an
  aggregate stores. Add **optimizing-ef-core-queries** only for a performance question.
- **traininghub-verification** before you deliver a change, to choose the evidence and the suites
  to run.

A change here reaches both stacks. Trace its callers in `src/DDD` and `src/DDDWithCqrs` before
changing a signature.
