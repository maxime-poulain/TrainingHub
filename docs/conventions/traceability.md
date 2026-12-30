# Traceability from refinement to review

1. **Refine.** Name the owning bounded context and link existing capability and use case
   entries when available. Describe the actor's goal and observable benefit. Separate what the
   owner approved, what the code does and what remains a proposal.
2. **Specify.** Give each business rule an issue-local BR identifier, linking the official
   source when it exists. Number the criteria and link them to the local rules. A Task uses
   its parent Feature's rule links. Identify the affected documentation and any open decisions.
3. **Implement.** Follow the use case to the rules, invariants, transitions, events and public
   contracts that constrain it. Reconcile the same expectations in both hosts. Update only the
   affected documents and preserve the original decision history.
4. **Review.** In the PR map local rules and lasting criteria to their permanent IDs and links.
   Identify evidence for each behavior and explain any remaining gaps. Keep the published issue
   as the record of the request. Follow the [shared quality checks](../../.claude/references/definition-of-ready-and-done.md).

## Example during migration

An issue about withdrawing before the first Occurrence can use BR-01 to refer to
[ENR-10](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#withdrawal-and-enrollment-history).
A numbered criterion checks the effect on the seat. The PR links the local rule back to
ENR-10 and cites the evidence for the criterion. Keep that reference when its [Scheduling group](../Scheduling/14-implementation-plan.md) moves.
A proposed ESP cancellation policy does not change Scheduling's current rule.

## Before merging

Check that linked sections contain the named IDs, each definition and alias resolves
unambiguously, numbered criteria cover the rules, and citations support the stated status.
Verify relative links and issue anchors. Check documentation discovery and the architecture
suite following the [verification procedure](../../.claude/skills/traininghub-verification/SKILL.md).
