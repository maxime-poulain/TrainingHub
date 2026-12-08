# 0103 — Census the analyzers again, on .NET 11

- **Status:** Accepted
- **Amends:** [0020](0020-declare-every-rule-this-codebase-already-satisfies.md)
- **Date:** 2026-12-08

**What this changes in 0020.** That record enumerated every IDE rule `.editorconfig` did not name,
measured each against the tree, and named them all — at warning, or below it with the count and the
argument. It left nothing holding the file to that state, and two SDKs later it had drifted back:
twenty-four IDE rules the analyzers ship were named nowhere. This record runs the same census on
.NET 11, settles each rule the same way, and adds the rule that was missing — the file is now held to
naming every style rule the SDK ships. The CA side stays as 0020 decided it: by category, not by
`AnalysisMode=All`.

## Context

A new rule arrives at its default severity, and for nearly every IDE rule the default is hidden. So
an SDK upgrade can bring rules this repository has never decided about without a single line of
output, and that is what happened between ADR 0020 and ADR 0098: the analyzers grew, nobody was told,
and the census's promise — *no rule this file has never mentioned* — quietly stopped being true.

The census, run on SDK 11.0.100 against a purged Release build, with every IDE rule `.editorconfig`
did not name switched to warning:

| Rule | Sites | Decision |
|---|---:|---|
| IDE0370 — remove unnecessary suppression | 19 | adopted, fixed |
| IDE0221 — add explicit cast | 4 | declined |
| IDE0061 — expression body for a local function | 2 | declined, with IDE0053 |
| IDE0053 — block body for a lambda | 0 | declined, with IDE0061 |
| IDE0064, IDE0070, IDE0076, IDE0077, IDE0121, IDE0360, IDE0380, IDE0390, IDE0391, IDE0410 | 0 | free |
| IDE0008, IDE0073, IDE0160, IDE0211, IDE2001–IDE2006 | 0 | free, and inert |

On the CA side, .NET 11 added seven rules (CA1517, CA1876, CA1877, CA2026, CA2027, CA2028, CA2267).
They sit in categories this repository does not turn on whole, so without a name they report at
`info` and fail nothing. Six report nothing against the tree. CA2026 — prefer `JsonElement.Parse`
over `JsonDocument.Parse(...).RootElement` — reports eleven, all in the integration test kit, each a
`JsonDocument` whose pooled buffer was never returned because only its root element was kept.

## Decision

**Every rule the census found is named in `.editorconfig`, in a section of its own that carries
each count, and a rule keeps the IDE side named from now on.**

- **Twenty-six rules are free and declared at warning.** Ten IDE rules and the six silent CA rules
  guard shapes the tree does not write today. Ten more IDE rules report nothing because a preference
  declared elsewhere in the file already chose the other side — `var` over IDE0008's explicit type,
  file-scoped namespaces over IDE0160, top-level statements over IDE0211, no header template for
  IDE0073, the experimental blank-line options of IDE2001–IDE2006 left at their defaults. They are
  inert and named anyway, so that no rule the SDK ships is one this file never mentions; the comment
  says why they cannot fire.
- **Thirty occurrences are paid for.** The eleven CA2026 sites parse with `JsonElement.Parse`; the
  parses that hold their document in a `using`, and the one that reads a stream, stay as they are.
  The nineteen IDE0370 sites lose a `!` the compiler no longer needs — nearly all on the line after
  an assertion whose annotation already told the flow analysis the value is not null.
- **Three are declined, with their counts.** IDE0221's four sites are the tests of
  `(TrainerId)guid` and `(TrainingId)guid`, the spelling the codebase writes; the intermediate cast
  the rule asks for would test another spelling. IDE0053 and IDE0061 are the lambda and
  local-function members of the expression-bodied family 0020 declined as IDE0021–IDE0024, declined
  together for the same reason, the way IDE0045 and IDE0046 already are.
- **`EveryStyleRuleTheSdkShips_IsNamedInTheConfiguration`.** The SDK ships its own list of style
  rules — the `globalconfig` its code-style analyzer applies under `AnalysisLevelStyle=All` — and the
  rule reads it from the SDK beside the runtime running the suite. Any IDE rule on it that
  `.editorconfig` does not name fails the build, naming the rule. The next SDK that adds one says so
  the day it is installed.

## Consequences

- **The severity count grows from a hundred and sixty-three to a hundred and ninety-four**, and the
  README and `CLAUDE.md` say so; `EveryCountedClaim_AgreesWithTheCode` holds them to it.
- **An SDK upgrade can now fail the architecture suite on its own**, before any code changes, when it
  brings an undecided style rule. That is the point: the decision is cheap the day the rule arrives
  and expensive once the tree has drifted from it.
- **The CA side is still held by category.** A rule .NET 12 adds to a category this repository turns
  on whole is enforced at once; one added elsewhere waits for the next census. Holding every CA rule
  by name is the `AnalysisMode=All` route 0020 measured and turned down.
- **The rule depends on the SDK's layout**, `{dotnet}/sdk/{version}/Sdks/Microsoft.NET.Sdk/codestyle`.
  If it cannot find the list it fails and says where it looked, rather than passing on nothing.

## Alternatives considered

**Leave the new rules at their defaults.** What happened by accident for two SDKs. A rule nobody
decided about is the state 0020 was written to end.

**Turn on `AnalysisLevelStyle=All`.** It raises every style rule at once, including the ones 0020
and this record decline, and would need each of those undone by name — the same file, reached the
long way round.

**Keep the list of style rules in the architecture suite.** A second copy of something the SDK
already publishes, and the one copy guaranteed to be out of date the day it matters.

## Verification

- **The census itself**: a scratch worktree with every unnamed IDE rule at warning, a purged
  Release build, the counts above; then the same build of the real tree at zero warnings with the
  declarations in place.
- **`EveryStyleRuleTheSdkShips_IsNamedInTheConfiguration`, watched failing** with the declarations
  of IDE0410 and IDE2006 removed: it named both.
- **Every suite that runs without Docker, and both integration suites**, after the CA2026 and IDE0370
  rewrites — every one of the thirty sites is in a test, and every one of those tests still passes.
