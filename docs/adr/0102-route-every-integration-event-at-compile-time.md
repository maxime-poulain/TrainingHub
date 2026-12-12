# 0102 — Route every integration event at compile time

- **Status:** Accepted
- **Amends:** [0024](0024-publish-facts-not-intents-and-version-them-in-the-envelope.md), [0025](0025-deliver-the-outbox-with-a-hosted-service-in-each-host.md)
- **Date:** 2026-12-08

**What this changes in 0024 and 0025.** ADR 0024 made the integration event a marker interface,
`IIntegrationEvent`, empty and free of the messaging library. ADR 0025 routed delivery through a
switch rather than a scan: *"The set of integration events is closed and explicit in the registry;
the dispatcher restating it where the routing happens is the same decision written at its second
seam, and a unit test holds the two lists together."* The set was closed in prose and in a
registry. The compiler did not know it, so the switch ended with a default arm that threw. This
record lets the compiler know it. The marker stays empty and stays clear of the messaging library;
it becomes a closed record named `IntegrationEvent`, and the routing switch loses its default arm.

## Context

`IntegrationEventDispatcher.DispatchAsync` is a seventeen-arm switch over the integration event
the delivery worker just deserialized. Its last arm was:

```csharp
_ => throw new InvalidOperationException(
    $"{integrationEvent.GetType().Name} has no route in {nameof(IntegrationEventDispatcher)}. " +
    "A new integration event is registered, serialized, consumed — and routed here."),
```

That message is a checklist the compiler could not run. Forget the last step and the build stays
green; the first envelope carrying the new fact throws inside the worker, the attempt is counted,
the backoff of ADR 0033 starts, and after `MaxAttempts` the message is poison — a fact the
transaction committed and nobody receives, discovered by an operator. `EveryRegisteredEvent_HasARoute`
caught it in the unit suite, provided its list of instances had been updated too.

An interface cannot be closed in C# 15. A class or a record can, and a closed type's subtypes must
live in its own assembly. All seventeen events already live in `Shared.Catalog.Application`, beside the
marker and the registry, and nothing else implements the marker except one test double that existed
only to prove the default arm threw.

## Decision

**`IntegrationEvent` is a closed record, every integration event derives from it, and the
delivery worker's switch names each one with no default arm.**

- **`IIntegrationEvent` becomes `public closed record IntegrationEvent;`**, in the same folder, with
  the same remarks about the messaging library and one paragraph on why it is closed. A record
  rather than a class because every event is a sealed record and a record can only derive from a
  record. The `I` goes because it is no longer an interface; the rename reaches the publisher, the
  handler contract's constraint, the serializer, the dispatcher, the integration event rules and
  two test files, and no published contract: integration events travel under the registry's wire names, never
  under a CLR type name.
- **The dispatcher's default arm is deleted.** An event added without a route is CS8509 in
  `Shared.Catalog.Infrastructure`, which sees the closed type's full list of subtypes through the metadata
  the compiler emits, across the assembly boundary.
- **IDE0072 is suppressed on `DispatchAsync`**, for the reason ADR 0101 gives: the .NET 11.0.100
  SDK's analyzer does not read closed types and asks for the very discard this record removes.
- **A rule holds both halves.** `TheSetOfIntegrationEvents_IsClosed_AndEveryCaseIsRouted` fails if
  `IntegrationEvent` loses `closed`, and if the dispatcher's source regains a `_ =>` arm — the
  shape the analyzer's own code fix would produce.
- **`AnUnroutedEvent_IsRefusedByName` and its test double are deleted.** A subtype declared in the
  test assembly is CS9382 now: the case it tested cannot be written.

## Consequences

- **A new integration event has four places to go, and the compiler enforces one more of them.**
  The registry (`EveryIntegrationEvent_HasAStableName`), the strategic design
  (`EveryIntegrationEvent_AppearsInTheStrategicDesign`), a consumer (`EveryIntegrationEvent_IsConsumed`)
  and now the route — a red build, before any test runs.
- **Nothing on the wire changes.** The serializer still writes the event's runtime type, so the
  payload holds the event's own properties; the base record declares none. A record's
  `EqualityContract` is protected and not serialized. The serializer's round-trip theory, over every
  registered event, is the proof.
- **No other assembly can declare an integration event.** That was already the intent — the
  registry, the consumers and the outbox all live in the shared layers — and now it is a fact.
- **`EveryRegisteredEvent_HasARoute` stays**, because it still holds something the compiler does
  not: the registry, the instances it builds and the switch name the same events.

## Alternatives considered

**Keep the interface and add a closed record beside it.** Two names for one concept, and the switch
would still have to run over the interface, which can never be exhaustive.

**A `union` of the seventeen events.** Exhaustive as well, but a union is declared by listing its
cases, which would add a third list to maintain beside the registry and the switch — the very
duplication the switch is already accused of. A closed base needs no list: deriving from it is the
declaration.

**Keep the default arm, now unreachable.** It compiles, it can never run, and it answers the next
event that is added without a route by compiling too. A default arm on a closed switch is how the
guarantee is lost without anyone noticing.

**Generate the switch from the registry.** A source generator would remove the restatement
entirely. It would also remove the place where a reader sees, in one screen, which facts this
system delivers to whom — the reason ADR 0025 chose a switch over a scan. It is still the next step
if the set grows large enough that the screen stops being readable.

## Verification

- **CS8509, observed**: a probe event added beside the others, with no arm, failed the build of
  `Shared.Catalog.Infrastructure` naming the missing pattern, and was removed.
- **CS9382, observed**: a probe subtype declared in the infrastructure test project failed to
  compile — *cannot use a closed type 'IntegrationEvent' from another assembly as a base type*.
- **`TheSetOfIntegrationEvents_IsClosed_AndEveryCaseIsRouted`, watched failing** with
  `IntegrationEvent` returned to `abstract` and a default arm restored: it named both.
- **The serializer's round trip and the dispatcher's facts**, every registered event, unchanged.
- **Both integration suites**, whose outbox facts deliver real events end to end against SQL Server.
