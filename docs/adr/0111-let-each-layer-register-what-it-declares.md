# 0111 — Let each layer register what it declares

- **Status:** Accepted
- **Date:** 2026-12-13
- **Amends:** [0110](0110-start-each-stack-from-a-host-that-assembles-its-modules.md)

## Context

ADR 0110 gave every bounded context one call a host makes, `Add<Context>Module`, published by the
API library of the context. It also wrote, inside that call, the registrations of the layers
beneath it. `AddCatalogModule` named the four application services of the layered stack; in the
CQRS stack it named the two dispatchers, which the infrastructure declares, and scanned the
application layer for its validators.

So the API library knew what the application layer was made of. Adding an application service
meant editing a file of the API project, and the project that declared the service said nothing
about how it was to be registered. Scheduling is about to receive its model, and each of its
layers will have services of its own: the question of where they are registered had to be answered
before the first one was written.

One rule stood in the way. `NoInnerLayer_RegistersAService` refused any reference to the container
in an application layer, with the argument that wiring is the composition root's job.

## Decision

**A service is registered by the project that declares it. The module's one call registers nothing
of another layer: it calls the registration of each layer.**

- **Each layer of a bounded context that has something to register publishes one method, in the
  `Extensions` folder of its own project**: `Add<Context>Application` in the application layer,
  `Add<Context>Infrastructure` in the infrastructure. In the CQRS stack the infrastructure of the
  stack declares the two dispatchers and publishes `AddCatalogDispatchers` for them; the
  persistence both stacks share keeps `AddCatalogInfrastructure`, in the shared project.
- **The module's one call registers no application service, validator, dispatcher or repository
  itself: it calls the registration of each layer.** `AddCatalogModule` is now the list of the
  Catalog's layers in one stack, followed by what the API layer itself declares: the document of
  its contracts, its two policies and its rate-limiting window.
- **Every registration a layer of a stack publishes is called by the module of that stack, and by
  nothing else.** The host still makes one call per bounded context and still registers no service
  (ADR 0110). The seam a host sees did not move.
- **A layer with nothing to register publishes no method.** The domain projects have none, and the
  layers of Scheduling have none until they declare a service. No empty registration class is
  written for symmetry.
- **An application layer may name the container in one place: its registration class.** The
  existing rules are narrowed to say so. Everything else in an application layer, and the whole of
  the kernel and of the domain, still knows nothing of the container, and no application layer
  knows persistence or HTTP, registration class included.

**What the registration of the CQRS application layer does not do:** register the handlers. The
mediator's source generator runs in the host and registers them from the assemblies its own call
lists (ADR 0110). `AddCatalogApplication` registers the validators, which are the only services of
that layer the container is asked for by hand.

## Consequences

- **Three files gained, none lost**: a registration class in each of the two application layers of
  the Catalog and one in the infrastructure of the CQRS stack.
- **`FluentValidation.DependencyInjectionExtensions` moved** from the API library of the CQRS stack
  to its application layer, with the call that needs it.
- **The API libraries still reference the infrastructure.** The module's call is in the API
  library and calls every layer, so the reference stays. Removing it means moving the module's
  call out of the API library, which ADR 0110 decided against and this record does not reopen.
- **The order of the registrations did not change** where it mattered: the Catalog's persistence is
  still registered before the shared infrastructure.

## Alternatives considered

**Let the host call each layer.** `Program.cs` would call `AddCatalogApplication`,
`AddCatalogInfrastructure` and the API layer's method, and the API library would no longer
reference the infrastructure. Rejected: the host would reference every layer of every context,
which ADR 0110 refuses, and a third bounded context would cost three lines per host and not one.

**Keep the registrations in the module.** No change. Rejected: the API library keeps naming the
services of two other layers, and each new service of Scheduling would be registered away from
where it is declared.

**Register by scanning assemblies.** No registration class at all. Rejected: a service would be
registered by being found, and the lifetime of each would be a convention nobody reads.

## Verification

`NoModule_RegistersAServiceOfAnotherLayer` holds that a module's call makes no direct registration.
`EveryRegistrationALayerPublishes_IsCalledByItsModule` holds the other end: a layer that publishes
a registration the module forgot. `NoInnerLayer_RegistersAService` and
`TheApplicationLayer_KnowsNeitherPersistenceNorHttp` hold that the container is named only in the
registration class of an application layer. The first was made to fail by registering an
application service in `AddCatalogModule`, the second by removing the call to
`AddCatalogDispatchers`, the third by resolving a service from the container in an application
service.

Both hosts publish the same operations as before, and the client generated from the layered host
is byte-identical.
