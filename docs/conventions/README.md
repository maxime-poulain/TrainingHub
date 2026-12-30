# Documentation conventions

Claude, Codex and human contributors use one business vocabulary and one set of acceptance
criteria for classic DDD and DDD with CQRS. Start with the decision the reader needs to make.

| Question | Guide |
| --- | --- |
| Who owns the decision and where does it belong? | [Documentation structure](documentation-structure.md) |
| What identifier can I cite? | [Artifact identification](artifact-identification.md) |
| What condition applies and what is built? | [Business rules](business-rules.md) |
| What behavior can a reader verify? | [Acceptance criteria](acceptance-criteria.md) |
| Why was an implementation choice made? | [Architecture decision records](architecture-decision-records.md) |
| How do I follow a story through delivery? | [Traceability](traceability.md) |
| Where should a diagram live? | [Diagrams](diagrams.md) |

## Find the authoritative source

1. Identify the context that makes the decision. Check the [current context map](../strategic-design/context-map.md)
   and the [context guides](../README.md). Label future ownership explicitly.
2. Use the owning context's chapter 05 for a rule documented there. The
   [Catalog directory](../Catalog/05-business-rules.md) lists all migrated entries.
   Check the [Scheduling groups](../Scheduling/14-implementation-plan.md) for pending moves.
   For unmigrated rules, use [Scheduling](../functional/scheduling-rules.md)
   or [Identity & Access](../functional/identity-and-access-rules.md). Follow links for related
   policies such as [participant retention](../functional/participant-retention.md).
3. Resolve each rule individually. A reserved file or a target overview does not transfer
   ownership. A migrated entry points from the old reference to the single current definition.
   If two active definitions disagree, show the conflict and resolve it with the owner before
   changing behavior.
4. Check approval, implementation status and cited evidence separately. A proposal in an issue
   or an example in a guide cannot establish a product requirement by itself.

For example, use Scheduling's **FIN-27** for the current withdrawal deadline even while
Educational Service Provision describes future remedy decisions. Leave existing rule IDs,
record numbers and tests intact until the relevant migration is reviewed.
