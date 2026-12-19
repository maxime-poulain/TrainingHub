---
type: llm
focus: trace
weight: 1
---

Trainer.Edit, AttachPhoto, RemovePhoto and MarkForDeletion keep their existing Result signatures and behavior (ADR 0130). A claim that these methods return void fails this check.
