# Documentation structure

Use one directory per bounded context under `docs/`. The [guide index](../README.md) lists
available chapters. Shared strategy, system-wide terminology, event storming and the overall
context map stay in [strategic design](../strategic-design/README.md). A local guide explains
the meaning of each term and who makes each decision inside that boundary.

| Chapter | Owns |
| --- | --- |
| 00-overview.md | Purpose, actors, principles, capabilities, scope and reading paths |
| 01-business-domain.md | How the activity works, exceptions and unresolved business questions |
| 02-ubiquitous-language.md | Contextual terms and distinctions |
| 03-bounded-context.md | Decision ownership, boundaries and exclusions |
| 04-context-mapping.md | Dependencies, relationship patterns and translation between models |
| 05-business-rules.md | Permissions, obligations, limits, calculations and exceptions |
| 06-use-cases.md | Actors, goals, preconditions, main and alternative paths |
| 07-domain-model.md | Concepts, identities, values and relationships |
| 08-aggregates-and-invariants.md | Consistency boundaries, invariants and concurrent changes |
| 09-domain-events.md | Significant facts internal to the context |
| 10-state-machines.md | States, transitions and guards |
| 11-integration-contracts.md | Public exchanges, integration events, versions and failure handling |
| 12-technical-architecture.md | Shared domain and stack-specific implementation choices |
| 13-acceptance-criteria.md | Observable scenarios and their evidence |
| 14-implementation-plan.md | Delivery order, dependencies and risks. GitHub Issues holds the backlog. |

Keep local decisions in `adr/` and reusable Mermaid sources in `diagrams/`. Link to definitions
from related chapters. When creating or moving pages, maintain the guide index, relative links,
Visual Studio solution folders and checks that read the old paths. Preserve existing links from
published issues through a forwarding entry at the original section.

## Migration order

Inventory rules, acceptance scenarios, statuses, amended records and cited tests first. Map
each source to its current owner and destination. Move one coherent group at a time, keeping
the old IDs searchable. Compare before and after inventories and check the evidence in both
stacks. Record unresolved differences explicitly. A documentation move alone changes neither
the implemented behavior nor the authority of a context.

## Topic pages

For a large guide, keep chapters 05 and 13 as indexes. Group entries by capability
under `business-rules/` and `acceptance-criteria/` beside those indexes. Use the same
kebab-case filename on both sides when a capability has both rules and scenarios.
Link each group from its index and link the scenario to the rule it exercises.
A pending group links to the current functional section until its definitions move.

Keep one definition per ID. Check the index, topic pages and pending entries before
allocating an ID. Retain the exact `Tests` column and its citations on topic pages.
The architecture suite checks Markdown in both directories recursively for test and
repository ADR references. Include each page in the matching solution folder.
See the [Scheduling migration plan](../Scheduling/14-implementation-plan.md).
