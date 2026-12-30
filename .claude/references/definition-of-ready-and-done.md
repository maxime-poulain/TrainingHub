# Definition of Ready and Definition of Done

The two checks shared by the issues. A Feature links to both, a Task to the second. An issue never
copies them, so that a change here reaches every open one. Say why when a line does not apply.

## Definition of Ready

**Can the work start without a developer inventing a business decision?** When the list holds and the
owner says that the Feature is ready, its need, its rules and its criteria are frozen.

- [ ] The problem, the actors, the benefit and the limits make sense to somebody who was not in the
      conversation.
- [ ] What happens today is established, or said to be uncertain. The remaining uncertainty prevents
      nobody from starting.
- [ ] The bounded context that owns the behavior is named, with who reacts elsewhere. Existing
      capabilities and use cases are linked when available. The documentation impact is clear.
- [ ] It delivers one benefit. If some of its rules already help somebody alone, they are another
      Feature.
- [ ] The business terms are consistent. Each rule has an identifier, a link to its source when one
      exists, and (P) when it is only proposed.
- [ ] The criteria cover the rules, the limits and the refusals that matter. Each link opens the right
      element.
- [ ] The decisions and dependencies that block the start are settled. Every other question says what
      it holds back.
- [ ] For a Feature with Tasks: the Tasks that can start first are named, their prerequisites and
      shared contracts are ready, and each shared file and the integration have one owner.

A ready Feature may still hold Tasks that wait for another Task: it says what frees them.

## Definition of Done

**What evidence shows that the expected result is delivered?**

For every Feature and every Task, since each Task is merged on its own:

- [ ] Every applicable criterion is verified. The evidence can be opened, and it covers the refusals,
      the limits and the regressions that matter.
- [ ] The builds, the tests and the architecture rules that apply have passed. The classic DDD and the
      CQRS stacks answer the same way from both hosts.
- [ ] The documents concerned changed in the same pull request: the functional rules, the glossary, the
      decision records, the bounded contexts, the event storming, the context map, the README and the
      translations.
- [ ] The PR maps issue-local rules and lasting scenarios to their official IDs and evidence
      in the [owning documents](../../docs/conventions/traceability.md). Existing IDs and
      links still resolve. The issue remains the record of the request.
- [ ] Each link of the issue still opens the right element.
- [ ] Every check that did not run is named. A missing required proof keeps the issue open.

Also, for a Feature with Tasks:

- [ ] Each commitment is delivered, or withdrawn by a decision of the owner.
- [ ] The parts are merged, and the whole path is verified with the real components.

The number of closed Tasks never proves that a Feature is done.
