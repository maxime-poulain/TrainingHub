# Evidence for a change

Follow the closest test in the owning project. Use AwesomeAssertions and the existing Result
helpers. Exercise a successful change, a refusal and the exact boundary. Check state, emitted
events and whether a save occurred. Test time using explicit instants.

- Test Application Services and CQRS handlers separately. Put shared HTTP scenarios in
  `tests/Catalog/TrainingHub.Shared.Catalog.Api.TestKit` for both hosts. Assert Scheduling
  payloads as JSON there to preserve context boundaries.
- Use SQL Server integration tests for query translation, constraints and competing commits.
  Use independent contexts for races. Use bUnit for screen behavior.
- For a new architecture rule, prove it rejects a compiling violation in a controlled change,
  then restore only that change and run it again.

Run from the repository root. Start with the test that can disprove the proposed fix.
For code changes run a clean Release build and the suites below.

```bash
dotnet build TrainingHub.slnx -c Release --no-incremental
dotnet test TrainingHub.slnx -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
```

With Docker, run `dotnet test TrainingHub.slnx -c Release --no-build` for the whole suite.
For documentation, run `dotnet test tests/TrainingHub.Architecture.Tests -c Release`.
Verify nonzero executed counts and distinguish filtered, skipped and failed tests. For an HTTP
claim, check the test reports for both `TrainingHub.DDD.Catalog.Api.IntegrationTests` and
`TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests`. The filtered command excludes both.
