@AGENTS.md

## Skills for work here

Load each one that matches, with all its references, before you answer a question, review or edit
here. Keep this order:

- **traininghub-use-case** for any command, query, validator, handler or controller. A use case is
  delivered in both stacks, so open the paired code in `src/DDD` too.
- **traininghub-domain** when the use case needs a new or changed business rule.
- **traininghub-persistence** for a query handler, since it projects straight from the owning context.
- **traininghub-verification** for any change, to choose the evidence and the suites to run.
