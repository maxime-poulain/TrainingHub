# 0101 — Let the compiler hold what the code already decided

- **Status:** Accepted
- **Amends:** [0014](0014-seal-by-default-and-let-inheritance-be-a-decision.md), [0020](0020-declare-every-rule-this-codebase-already-satisfies.md)
- **Date:** 2026-12-08

**What this changes in 0014 and 0020.** ADR 0014 gave a class two positions, sealed or open, and
asked that an open one be a decision. C# 15 adds a third, `closed`: abstract, its subtypes confined
to its own assembly, every switch over it held to naming each one. A base whose cases the code
already knows now takes that position instead of reaching it by hand. ADR 0020's census declined
two analyzer rules because of what the language could not yet do. The language changed, so the two
declines are reversed here, with the counts that were paid.

## Context

ADR 0098 moved the solution to .NET 11, and with it to C# 15 and the C# 14 features nobody had
picked up on .NET 10. Three of them answer something this repository already wrote down as a
limitation, a workaround or a decline:

- **Two types were closed sets by hand, and one of them was not closed at all.**
  `PasswordResetOutcome` kept its three cases shut with a private constructor, and the switch in
  `AuthControllerBase` still answered the third with `_ => RefusedLink()`, because nothing told the
  compiler that the set was complete. `Result` and `Result<TValue>` declared their success and
  failure as private nested classes and left the base abstract with the implicit protected
  constructor, so any assembly could derive a third case that `Match` was never written for. The
  comment beside them, *"Deliberately no IsSuccess/HasErrors and no Value: Match and Switch are the
  only ways in"*, assumed there were only two.
- **`PageRequest` stored its clamped values in hand-written backing fields**, and the census
  declined IDE0032 for exactly that reason: *"An auto property would be an unclamped one."* C# 14's
  `field` keyword gives an accessor a body over compiler-owned storage.
- **Collection expressions were declined as "a syntax this repository has not adopted anywhere
  yet".** That stopped being true long before this record: the form had been adopted by hand, file
  by file, across the source and the tests, while twenty-eight sites kept the older one. C# 15's
  `with(...)` argument also removed the one reason a constructor was still needed — passing a
  comparer.

A census on .NET 11, with each rule switched on against a purged Release build of this tree:

| Rule | Sites |
|---|---|
| IDE0028, use a collection initializer or expression | 7 |
| IDE0300, collection expression for an array | 12 |
| IDE0301, collection expression for an empty collection | 2 |
| IDE0305, collection expression for a fluent `ToList`/`ToArray` | 6 |
| IDE0306, collection expression for a constructor copy | 1 |
| IDE0032, use auto property | 2 — both `PageRequest` |

One measurement also had to be taken on the analyzers rather than the code. IDE0072, declared at
warning by ADR 0020, does not yet read closed hierarchies in the .NET 11.0.100 SDK: it reports
"populate switch" on a switch expression that already names every case of a closed type, where the
compiler itself says it is exhaustive. Its code fix adds a discard.

## Decision

**Where the code already decided something the language can now state, the language states it, and
the compiler holds it.**

- **`Result`, `Result<TValue>` and `PasswordResetOutcome` are `closed`.** `PasswordResetOutcome`
  loses its private constructor, which did by hand what the keyword does. The reset action's switch
  names `LinkRefused` instead of answering it with a discard, so a fourth outcome is CS8509 until
  the controller decides what it means.
- **The two switches over closed types carry `[SuppressMessage("Style", "IDE0072", …)]`**, with
  the reason in the justification. A discard would satisfy the analyzer and give up the compile-time
  check that is the point of the keyword. IDE0079, already declared, reports a suppression that no
  longer suppresses anything, so the day the analyzer learns closed types this one goes red and is
  removed. The rule stays at warning, because for an enum it is still right.
- **`PageRequest`'s two properties use `field`.** The initializer writes the default straight into
  the compiler's storage, every other write passes through the clamp, and no member of the type can
  reach the value around it — which the hand-written field did not promise.
- **IDE0028, IDE0300, IDE0301, IDE0305 and IDE0306 are warnings, and so is IDE0032.** The
  twenty-eight sites are rewritten and IDE0032 reads zero. The declines leave the census's
  "Declined" block for a section of their own in `.editorconfig`, *taken up once the language
  answered the objection*, each with its old count, its new argument and this record's number.
- **`with(...)` is adopted where the analyzer asks for an expression**, which is the one place it
  changes how the code reads: an empty dictionary handed to a method with its comparer. It is not
  spread further. The other comparer-carrying sets in the architecture suite are fields typed
  `IReadOnlySet<string>`, which a collection expression cannot construct (CS9174), and the
  remaining locals would trade `var` for a spelled-out type to say the same thing.
- **A rule names the third position.** `EverySetTheCodeCloses_IsDeclaredClosed` finds every
  abstract class whose cases are all declared inside it, or whose constructors are all private, and
  fails unless it carries the attribute the compiler emits for `closed`.

## Consequences

- **A case nobody handles is a build error in the two places that switch over one.** The reset
  action and, through ADR 0102, the delivery worker.
- **`Result` cannot be extended outside the kernel.** A test double that derived its own result
  would no longer compile, and none exists: the suites build results with `Result.Success` and
  `Result.Failure`, as production does.
- **The expression form is the only form.** A new `new List<T> { … }` or `.ToList()` at the end of
  a pipeline is a red build, the same treatment ADR 0020 gave every rule the tree already obeyed.
- **One test reads differently.** `ErrorCollectionTests` checks `Add(ErrorCode, string)`; IDE0028
  wants the collection initializer, which calls the same method, so the act moves into the
  initializer rather than into a second statement.
- **One historical comment is gone.** `IntegrationEventSerializerTests` built its theory rows
  through a constructor because *"the spread's lowering allocates an empty array on some SDKs, which
  CA1825 turns into a failed build"*. On .NET 11 the spread compiles clean under CA1825, so the
  workaround and its explanation both leave.

## Alternatives considered

**Use `union` for `Result`.** A union is exhaustive too, and it would have turned the success and
the failure into types a caller can pattern-match. That is precisely the hole the kernel closes:
*Match and Switch are the only ways in*. `closed` keeps the cases private, which no union can.

**Keep the discard in the closed switches to satisfy IDE0072.** It costs nothing today and
everything later: a discard compiles forever, whatever is added to the set, which is the silence the
keyword exists to end.

**Demote IDE0072.** It is right about enums, where this repository still switches. A
suppression at two sites, each carrying its reason and each expiring by itself through IDE0079, is
narrower than a demotion across the tree.

**Convert every comparer construction to `with(...)`.** Measured, not assumed: the interface-typed
fields refuse it, and the locals gain nothing a reader sees.

## Verification

- **The census above**, on a purged Release build with each rule at warning, and the same build at
  zero warnings and zero errors after the rewrite.
- **`EverySetTheCodeCloses_IsDeclaredClosed`, watched failing** with `Result` and
  `PasswordResetOutcome` returned to `abstract` and the private constructor restored: it named
  both.
- **CS8509, observed**: dropping the `LinkRefused` arm from the reset action fails the build with
  the missing pattern named.
- **IDE0072, observed** on a probe outside the repository, on a switch expression that names every
  case of a closed record, and the same probe's compiler raising no CS8509.
- **Every suite that runs without Docker, and both integration suites**, unchanged in what they
  assert: `PageRequest`'s clamping facts, the reset facts in both hosts, and every test the
  collection rewrite touched.
