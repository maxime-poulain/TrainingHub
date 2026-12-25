@AGENTS.md

## Skills for work here

Load each one that matches, with all its references, before you answer a question, review or edit
here. Keep this order:

- **traininghub-domain** for an aggregate, a value object, a typed ID, an event, a port or a domain service.
- **traininghub-invariants** when the rule involves time, capacity, a quota, ownership, a race or a retry.
- **traininghub-persistence** for anything under `*.Infrastructure` or a change that alters what an
  aggregate stores. Add **optimizing-ef-core-queries** only for a performance question.
- **traininghub-verification** for any change, to choose the evidence and the suites to run.

A change here reaches both stacks. Trace its callers in `src/DDD` and `src/DDDWithCqrs` before
changing a signature.
