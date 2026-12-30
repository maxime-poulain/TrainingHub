# Business rules

Resolve the [current source](README.md#find-the-authoritative-source) first. Write each
rule once in chapter 05 or the still-authoritative functional page. State the actor, trigger,
permission or obligation, observable outcome and exceptions. For time and money specify the
unit, boundary, rounding or clock when the owner has decided them. Mark gaps as open questions.

Give a new permanent rule an [ID such as `CAT-BR-0001`](artifact-identification.md#permanent-business-rule-ids).
Keep existing IDs on migrated entries. A rule entry records its wording,
business rationale, approval state, delivery status, legacy aliases where applicable, sources,
related scenarios and tests. Link a use case, invariant or architectural choice to the rule
instead of restating it.

## Approval and delivery

- Business approval can progress from Draft to Proposed to Approved. Mark retired material
  Deprecated, Superseded or Withdrawn as appropriate and retain the history.
- Use the [functional status vocabulary](../functional/README.md#how-to-read-a-rule) for
  delivery. An approved rule can be Decided with no implementation. Check the actual code
  and reachable use case before claiming Implemented. Identify gaps and stack differences.
- Keep the existing table layout on functional pages. In chapter 05 preserve an exact
  `Tests` column for checked citations. Use comma-separated, backticked `ClassName.MethodName`
  entries or an em dash (—) when no test is cited. Keep explanatory prose outside that cell.
- Read the assertions before claiming coverage. A passing citation check only establishes
  that the named evidence exists. Update status, sources, tests and affected scenarios together.

For example, Catalog's TRG-02 describes title uniqueness per Trainer. A database index can
help enforce that decision. Keep the condition in the rule and explain the choice of enforcement
in the relevant [architectural decision](architecture-decision-records.md).
