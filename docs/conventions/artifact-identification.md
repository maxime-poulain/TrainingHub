# Artifact identification

Use `CONTEXT-TYPE-NNN` for new permanent artifacts in context guides. Use uppercase codes,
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
