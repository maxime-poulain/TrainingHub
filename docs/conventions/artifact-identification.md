# Artifact identification

For new permanent [business rules](#permanent-business-rule-ids), use `XXX-BR-NNNN`.
[Local ADRs](architecture-decision-records.md) also have their own format.
For other new permanent artifacts in context guides, use `CONTEXT-TYPE-NNN` with uppercase codes,
hyphens and a positive sequence starting at 001, padded to at least three digits. Each
context and type has its own sequence. After 999 comes 1000. Keep categories out of IDs.

| Context | Code | Context | Code |
| --- | --- | --- | --- |
| Catalog | CAT | Scheduling | SCH |
| Identity & Access | IAM | Payment | PAY |
| Educational Service Provision | ESP | Educational Content Management | ECM |
| Community | COM | Organization Management | ORG |

| Type | Meaning | Type | Meaning |
| --- | --- | --- | --- |
| GP | Guiding principle | BC | Business capability |
| BR | Business rule | UC | Use case |
| INV | Domain invariant | DE | Domain event |
| IE | Integration event | SM | State machine |
| IC | Integration contract | AC | Acceptance criterion |
| OQ | Open business question | BA | Business assumption |
| ADR | Local architecture decision record | | |

For example, [ESP-BC-011](../EducationalServiceProvision/00-overview.md#8-business-capabilities)
identifies a capability. A rule about that capability receives its own BR number.

## Permanent business rule IDs

Use the first three letters of the owning bounded context’s full English name,
in uppercase, followed by `-BR-` and a four-digit sequence starting at `0001`.
Each context has one sequence across all rule categories. After `0099` comes
`0100`. Never wrap around or reuse a number. Before exceeding `9999`, agree
on a format extension.

| Bounded context | BR prefix | Example |
| --- | --- | --- |
| Catalog | CAT | `CAT-BR-0001` |
| Scheduling | SCH | `SCH-BR-0001` |
| Identity & Access | IDE | `IDE-BR-0001` |
| Payment | PAY | `PAY-BR-0001` |
| Community | COM | `COM-BR-0001` |
| Organization Management | ORG | `ORG-BR-0001` |

These examples reserve no numbers. For other artifact types, keep the context
codes above. For example, Identity & Access uses `IDE` for new rules and `IAM`
for capabilities.

**Prefix collisions.** Compare the candidate against all context names, previously
allocated prefixes and open PRs. Educational Service Provision and Educational
Content Management both yield `EDU`. The candidate `EDU-BR-0001` is unassigned.
Before allocating a disputed prefix, have the product owner decide which context
keeps it and approve a distinct three-letter exception for the other. Record the
resolution in this table and preserve any previously issued IDs. Never derive an
exception silently from an acronym.

Assign the ID in chapter 05 when introducing a new rule. A GitHub issue uses
`BR-01` locally and links the permanent entry when available. Moving an existing
rule such as `TRG-01` keeps its ID. A number in an example is never a reservation.

## Allocate and preserve IDs

- Assign an official ID in the owning document. Check the target branch and concurrent PRs
  for collisions before taking the next number. Recheck before merge. Never guess a future
  number in a backlog item.
- Retain the ID when wording changes but the decision keeps its identity. For a replacement,
  keep the former entry with its status and link both directions. Never recycle retired IDs.
- Existing IDs such as TRG-02, ENR-10 and AC-ENR-01 remain valid. During an approved migration,
  preserve each original ID as a permanent alias on the corresponding entry. Keep the old
  link usable, map it to one canonical destination and retain its status, sources and tests.
  Do not assign new numbers just to change spelling or reorganize a file.
- Issue-local BR-01 and AC-01 belong to one issue. Cite the issue with the local reference.
  A local criterion number and a permanent AC number need not match.
- [ADR numbering](architecture-decision-records.md) keeps the existing repository sequence
  separate from each context's local sequence.
