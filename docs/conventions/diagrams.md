# Diagrams

Write GitHub Mermaid source in the Markdown chapter or ADR that explains the diagram.
Keep diagrams used by several chapters in the context's `diagrams/` directory and link
each reader to the same file. Use relative links and meaningful node labels.

```mermaid
flowchart LR
    A["Issue and local rule"] --> B["Authoritative business rule"]
    B --> C["Acceptance criterion"]
    C --> D["Test evidence"]
```

Explain the direction of arrows and distinguish target relationships from implemented ones.
Check rendering and keep labels consistent with the owning vocabulary. The rule text remains
authoritative when a diagram summarizes a decision.
