# Documentation and decisions

- Follow the [documentation conventions](conventions/README.md) for chapter ownership,
  issue references, lasting IDs and historical aliases. An empty chapter never overrides
  the current functional page. Separate business conditions from architectural rationale.

- Keep functional IDs stable. Update the rule, status, ADR references and test citations together
  when behavior changes. Separate implemented, decided and open work.
- Read the cited test before treating a rule as covered. ADR 0134 checks that the citation
  resolves. Verify that its assertions exercise the actor, timing and outcome promised by the row.
- For each new or changed business rule, check the owning context in
  [bounded contexts](strategic-design/bounded-contexts.md) and the affected commands and policies in
  [event storming](strategic-design/event-storming.md). Update affected invariants and link to the
  functional rule IDs, even when no aggregate, event or service was added.
- Check the [glossary](strategic-design/ubiquitous-language.md) when terminology changes and the
  [context map](strategic-design/context-map.md) when boundaries or interactions change.
  Update the README project graph with project references.
- Record a choice that is expensive to reverse or would otherwise look accidental. For a changed
  decision, add an ADR and link both statuses and the index. Preserve merged bodies. Back each
  decision with an architecture rule or explain why it cannot be checked in UnguardedRecords.cs.
- Check DocumentationRules before editing guarded counts, lists or absence claims. Verify the
  architecture suite from the repository root. Keep workflow instructions in the README.
