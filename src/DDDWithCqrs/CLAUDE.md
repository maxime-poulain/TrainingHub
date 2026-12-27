@AGENTS.md

## Skills for work here

Load each one whose line names what your task does here, when the work reaches it, as the root
`CLAUDE.md` says. Keep this order:

- **traininghub-use-case** for any command, query, validator, handler or controller. A use case is
  delivered in both stacks, so open the paired code in `src/DDD` too.
- **traininghub-domain** when the use case needs a new or changed business rule.
- **traininghub-persistence** for a query handler, since it projects straight from the owning context.
- **traininghub-verification** before you deliver a change, to choose the evidence and the suites
  to run.
