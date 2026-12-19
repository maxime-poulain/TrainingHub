# Documentation and decisions

- Keep functional IDs stable. Update the rule, status, ADR references and test citations together
  when behavior changes. Separate implemented, decided and open work.
- Read the cited test before treating a rule as covered. ADR 0134 checks that the citation
  resolves. Verify that its assertions exercise the actor, timing and outcome promised by the row.
- Check the context map, ubiquitous language and event storming when an aggregate, event, service
  or context boundary changes. Update the README project graph with project references.
- Record a choice that is expensive to reverse or would otherwise look accidental. For a changed
  decision, add an ADR and link both statuses and the index. Preserve merged bodies. Back each
  decision with an architecture rule or explain why it cannot be checked in UnguardedRecords.cs.
- Check DocumentationRules before editing guarded counts, lists or absence claims. Verify the
  architecture suite from the repository root. Keep workflow instructions in the README.
