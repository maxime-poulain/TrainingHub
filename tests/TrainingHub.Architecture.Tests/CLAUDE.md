# Architecture suite

Load **traininghub-architecture-rule** before explaining, adding, changing or diagnosing a rule here,
and **traininghub-adr**, with all its references, when the rule defends a new decision.

Run one class while working, then the whole suite:

```bash
dotnet test tests/TrainingHub.Architecture.Tests -c Release --filter "FullyQualifiedName~DomainClockRules"
dotnet test tests/TrainingHub.Architecture.Tests -c Release
```

A failing rule quotes the decision it defends. Fix the code or the document it names, never the
rule, unless a new record changes the decision.
