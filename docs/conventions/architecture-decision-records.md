# Architecture decision records

A business rule records what must hold. An ADR explains why the team chose a particular
architecture, its alternatives, costs and verification. A change to a deadline alone belongs
in the rule. A decision about how to preserve the deadline when a schedule moves may merit
an ADR. Link the rule IDs in the record and cite the record from the affected documentation.

## Choose the register

- Keep shared decisions and historical records in the [repository register](../adr/README.md).
  Preserve the global `ADR 0001` sequence, filenames, amendment links and architecture checks.
  Index relevant historical records from context guides without copying their bodies.
- For a new context-only decision, use the context's `adr/README.md` and its own sequence.
  Use the context prefix and four-digit local number, for example `CAT-ADR-0001`, with a
  local filename such as `0001-preserve-the-original-terms.md`. This is a naming example.
  Never cite it as a bare global record number.
- Preserve merged bodies. Amend or supersede through a new record with reciprocal status
  links. Keep the index synchronized and state how compliance is verified.

The current architecture registry resolves global numbers. Never register a local number as
a global one to satisfy a check. If a local decision needs automated enforcement, provide the
corresponding registry support and verification before treating it as covered. Follow the
[shared ADR procedure](../../.claude/skills/traininghub-adr/SKILL.md) for global records.
