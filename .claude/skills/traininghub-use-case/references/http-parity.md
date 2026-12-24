# HTTP parity between the two hosts

What both hosts must answer identically for the same request. The decisions live in the ADRs named
on each line, and the controllers in `src/DDD/<Context>/TrainingHub.DDD.<Context>.Api/` and
`src/DDDWithCqrs/<Context>/TrainingHub.DDDWithCqrs.<Context>.Api/` are the neighbors to copy.

## Contents

1. Contracts
2. Statuses
3. Ownership
4. Versions
5. Failures
6. Proof

## 1. Contracts

- A client sends a `*HttpRequest` and receives a `*HttpResponse`, declared under `Contracts/` in the
  API library that owns them. No controller names a command, a query or an application DTO, and no
  inner layer names an HTTP contract (`NoInnerLayer_NamesAnHttpContract`).
- The layered application accepts its own request types, such as `TrainerEditionRequest`. The
  qualifier says which boundary a type belongs to (ADR 0048).
- Every controller derives from one of the shared bases. An anonymous one derives from
  `AnonymousControllerBase`, and the BFF forwards exactly those paths without a token (ADR 0062).

## 2. Statuses

- Every action declares the statuses it can answer, and every route identifier is constrained, such
  as `{trainingId:guid}` (ADR 0011).
- A creation answers 201 with the address of what was created in the Location header.
- Opening an attendance sheet is idempotent by occurrence and answers 204 on every call. The domain
  generates the sheet ID when it is needed.
- Every list answers one page of a total order, never a bare collection.

## 3. Ownership

- A use case decides whose session it is before changing it and answers somebody else's as not found
  (ADR 0122, `NoUseCase_LoadsASessionPastTheOwnershipGuard`).
- A training's ownership is decided at the boundary by `TrainingOwnerPolicy`, whose refusal is also
  answered as not found (ADR 0152).
- A read scoped to its caller puts that clause in the query, so a foreign row is simply not found.

## 4. Versions

- A GET returns the aggregate's version as an `ETag` (ADR 0010).
- A conditional edit sends it back as `If-Match`. A missing or invalid `If-Match` answers 428, a stale
  one answers 412, and a successful edit answers 200 with the updated resource and its new `ETag`.
- A write without a precondition that loses a race answers 409 (ADR 0164). Nothing is saved again, except
  a withdrawal that lost only to the invitation to confirm (ADR 0209).

## 5. Failures

- Every failure leaves as RFC 7807 Problem Details, with the domain codes under `domainErrors`
  (ADR 0004, ADR 0012).
- The BFF resolves the culture once, and the problem funnel answers each refusal's sentence in that
  culture, its values included (ADR 0088, ADR 0089, ADR 0218).

## 6. Proof

- Write the scenario once in `tests/Catalog/TrainingHub.Shared.Catalog.Api.TestKit`. Both
  `TrainingHub.DDD.Catalog.Api.IntegrationTests` and `TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests`
  run it, and both need Docker.
- Assert Scheduling payloads as JSON in the TestKit, because the kit belongs to the Catalog and one
  context never references another.
- Check status, body, Location or ETag, problem code, and that a refusal left the stored state
  unchanged.
