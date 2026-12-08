# 0106 — Keep the ASP.NET Core instrumentation over the native source

- **Status:** Accepted
- **Amends:** [0095](0095-observe-every-host-with-opentelemetry-through-one-seam.md)
- **Date:** 2026-12-08

**What this changes in 0095.** That record traced every host's HTTP server through
`OpenTelemetry.Instrumentation.AspNetCore`, with a filter that keeps the health probes out and
exceptions recorded on the span. ASP.NET Core 11 now writes the OpenTelemetry semantic conventions
onto its own request activity, and its release notes present `AddSource("Microsoft.AspNetCore")` as
the way to collect them with *no instrumentation library*. This record measures what that would
change, keeps the package, and adds the rule that stops the substitution from being made by
accident.

## Context

Two readings, one of the release notes and one of the package itself:

- **The framework.** On .NET 11 the `Microsoft.AspNetCore` activity source carries
  `http.request.method`, `url.path`, `http.response.status_code` and the rest of the required
  attributes, and a failed request gets `error.type` — the exception's type name — and an error
  status. Subscribing to it yields a complete server span. It carries no hook to leave a request
  out, and no exception event: the type survives, the message and the stack trace do not.
- **The package**, `OpenTelemetry.Instrumentation.AspNetCore` 1.21.0, decompiled: on any runtime
  from .NET 7 on it subscribes to that same `Microsoft.AspNetCore` source, and on .NET 10 and later
  also to the Razor components sources. What it adds is a listener over those activities: the
  `Filter` this repository uses to drop `/health` and `/healthchecks-ui`, `RecordException`, and
  enrichment hooks.

So the choice is not between the package's spans and the framework's. The spans are already the
framework's. It is between those spans with the filter and the recorded exception, and those spans
without them.

`AddTracing` from `Microsoft.Extensions.Diagnostics`, also new in .NET 11, can enable or disable a
source and an operation by name. It cannot express "except the requests to these paths": every
request has the same operation name.

## Decision

**The package stays, in both API hosts and in the BFF, and no host subscribes to
`Microsoft.AspNetCore` directly.**

- **Nothing in the telemetry seam changes.** `AddAspNetCoreInstrumentation` keeps its filter and
  `RecordException`; the BFF keeps its own call.
- **`NoHost_SubscribesToTheFrameworksHttpSourceAroundTheInstrumentation`** fails on any
  `AddSource("Microsoft.AspNetCore…")` under `src/`. The substitution looks like a simplification
  in a diff, one package and one option fewer, while it brings the probes back into every trace and
  drops the exception event from the spans that failed. It is the change a reader of the .NET 11 release
  notes would make first.
- **`TheHealthProbes_AreNotRecorded`**, which already pins the filter, is what this decision rests
  on, and is unchanged.

## Consequences

- **One package more than the release notes say is needed**, kept for two behaviors the framework
  does not offer. When it offers them — a request filter on the hosting activity, an exception
  recorded on it — this record is the one to revisit, and the rule is the one to delete with it.
- **The trace a reader sees is the framework's own activity**, named and tagged by ASP.NET Core;
  the package decides only which of them are kept and what is added to a failure.

## Alternatives considered

**Subscribe to the native source and drop the package.** Measured above: the probes, polled every
few seconds by orchestrators and by the Development dashboard, become a root trace each time, and
the span that ended in a 500 keeps the exception's type name and loses its message and stack.

**Subscribe to the native source and filter in a custom processor.** A processor that drops spans by
`url.path` would restore the filter, in code this repository would own in place of a maintained
option, and could not restore `RecordException`.

**Filter with `AddTracing` rules.** It filters by source and operation name, and every request has
the same one.

## Verification

- **The package, decompiled** at the version `Directory.Packages.props` pins: its source
  registration on .NET 7 and later, and the listener that applies `Filter` and `RecordException`.
- **The framework, decompiled**: `Microsoft.AspNetCore.Hosting` 11.0.0 sets `error.type` and an
  error status on a failed request's activity, and adds no exception event.
- **`TheHealthProbes_AreNotRecorded`**, passing on .NET 11.
- **`NoHost_SubscribesToTheFrameworksHttpSourceAroundTheInstrumentation`, watched failing** with
  `AddSource("Microsoft.AspNetCore")` added to `AddApiTelemetry`: it named the file and the line.
