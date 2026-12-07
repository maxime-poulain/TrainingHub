# 0098 — Move the solution to .NET 11

- **Status:** Accepted
- **Amends:** [0076](0076-target-one-framework-across-the-solution.md)
- **Date:** 2026-12-07

## Context

.NET 11 was released on 10 November 2026. Every project of this solution targeted `net10.0`, with
the Microsoft package family pinned at `10.0.11`, and had since
[ADR 0076](0076-target-one-framework-across-the-solution.md) made it one framework rather than
two. That record's own consequence was *"one framework version to move at the next release rather
than two"*, and this is that move.

It was asked for as two changes, and this record is the first of them: the framework and the
packages now, and whatever the new framework makes possible in a change of its own.

**What `master` looked like on the day, measured rather than assumed.** A purged Release build
under the .NET 10 SDK (`10.0.404`) ended with no error and thirty-two warnings, every one of them
a NuGet audit finding and none of them caused by a push:

| Package | How it arrives | Advisories |
|---|---|---|
| `System.Security.Cryptography.Pkcs` 10.0.0 | transitively | GHSA-2fmv-rv2c-59x7 (moderate), GHSA-846f-f764-76mx (high) |
| `Microsoft.AspNetCore.Components.WebAssembly.Server` 10.0.11 | referenced by the BFF | GHSA-g27p-qf6j-c96c (high), GHSA-qjpx-jqm5-h2c4 (high) |

`Directory.Build.props` keeps audit findings from failing the build on purpose, so the pipeline
stayed green — and the sentence *"zero warnings, or it is a failure"* had quietly stopped being
true of the default branch. The eight suites that need no Docker were green on that same tree, one
thousand six hundred and four tests, which is the baseline everything below is compared with.

**What the two lines are worth.** .NET 10 is the long-term release and .NET 11 the standard-term
one, and Microsoft's release index gives both the same last day of support: 14 November 2028. The
label that usually decides this question buys no additional time here.

## Decision

**Every project of this solution targets `net11.0`. The one framework of ADR 0076 stands, and it
moves.** What that takes is five decisions, and the fourth is the one most likely to be reversed
by somebody who was not told.

**1. The version is written in the images, the workflows and the client generator as well, and
all of them move with the projects.** A project file is not the only place it lives:

| Where | What is written | How many |
|---|---|---|
| every `.csproj` | `<TargetFramework>net11.0</TargetFramework>` | twenty-eight |
| every `Dockerfile` | `dotnet/sdk:11.0` to build, `dotnet/aspnet:11.0` to run | three, twice each |
| every workflow | `dotnet-version: '11.0.x'` | three |
| `generator.nswag` | `"runtime": "Net110"` | one |

MSBuild reads the first row only, so `EveryProject_TargetsTheSameFramework` could not see the other
three — and each one left behind fails somewhere else: at a restore, inside an image build, or when
a container starts. `EveryPlaceThatNamesTheFramework_NamesTheOneTheProjectsTarget` derives all
three from the constant the first rule pins, so the next move is one line and a list of the lines
it owes.

**2. Every pin moves to the latest stable release, and the ones that do not say why.** The
Microsoft family goes to `11.0.0` together. Three libraries cross a major version — MailKit 5,
Scalar.AspNetCore 3, Serilog.AspNetCore 11 — as does one tool, the SonarScanner, to 12.1; the rest
move within theirs. The ones that stay where they are:

- **`KubernetesClient` 17.0.14** — pinned at the *lowest* version closing its advisory, for the
  reason written beside it, which a framework move does not change.
- **`xunit` 2.9.3** — already the last of its line. NuGet marks it legacy in favor of `xunit.v3`,
  which is a different package with a different runner: a migration, and a change of its own.
- **`Mediator` 3.0.2** — its successor exists only as a release candidate.
- **`AspNetCore.HealthChecks.UI` 9.0.0**, and four others with nothing newer to move to.

**3. What the framework changed is taken; what it offers is not.** Every edit below is one the
build demanded — an error, a warning this repository treats as one, or a test that stopped
proving anything. No language feature and no new API is adopted because it became available:
that is the second change, and mixing the two would leave no way to read which lines the framework
required.

**4. The three analyzers .NET 11 adds to Blazor are enforced, not demoted.** `BL0012`, `BL0013`
and `BL0016` arrive as warnings, which here means errors. The alternative was three entries in
`.editorconfig`, each owing the argument that file demands of a demotion — and the census below is
why none could be written: each rule found something, and two of them found a defect.

**5. A pin on a package no graph holds is removed.** .NET 11 ships nine `Microsoft.Extensions`
abstractions inside the base framework, which takes them out of every restore graph. Two
references and three central versions were left pinning nothing.

### What the move found

| Came from | Finding | Count | What was done |
|---|---|---|---|
| the base framework | `NU1510` — `Hosting.Abstractions` and `Logging.Abstractions` are part of `Microsoft.NETCore.App` | 2 references, 3 central versions | removed |
| the SDK | `IDE0005` — `System.Net.Http.Json` is an implicit using | 35 | removed |
| the base library | `CA1307` — the `char` searches of `string` gained a `StringComparison` overload | 16 | `StringComparison.Ordinal` |
| EF Core 11 | `CS0618` — `FromSqlInterpolated` is obsolete | 1 | `FromSql`, same interpolated string |
| ASP.NET Core 11 | `ASPDEPR011` — `UseWebAssemblyDebugging` is obsolete | 1 | removed, with its `inspectUri` |
| Blazor's analyzers | `BL0012` — `StateHasChanged` after the last `await` of `OnInitializedAsync` | 4 | removed |
| Blazor's analyzers | `BL0013` — an identity read without a subscription to its changes | 2 | one fixed, one justified |
| Blazor's analyzers | `BL0016` — a JavaScript call no `try` guards | 5 | guarded |
| MailKit 5 | the `MimeMessage` overloads of `SendAsync` are extensions in the `MailKit` namespace | 1 | one `using` |
| Testcontainers 4.17 | `CS0618` — a container path given as a `string` | 1 | `FilePath.Of` |
| Microsoft.OpenApi 3 | a request body's content is keyed to `IOpenApiMediaType` | 1 test | the interface |
| MudBlazor 9.14 | `OnEnterPressed` is answered when the key is released | 27 tests | one shared gesture |

Three of those rows are more than a rename.

**`BL0013` found a defect.** `TrainerStandingSource` reads the caller's profile once and shares
it, and it lives as long as the application does. Signing out and in happen inside the running
application — no page is reloaded — so the trainer who signed in after a suspended one was
answered that one's standing: the banner, the administrator's reason, and their own controls
disabled for it. The source now subscribes to `AuthenticationStateChanged`, forgets what it read
and announces the change. The second finding is the sign-in page choosing where to land, a read
spent on the line after the sign-in that produced it; it carries a `SuppressMessage` saying so.

**`BL0016` found another.** The theme toggle wrote `localStorage` first and the document's
attribute second, unguarded. A browser that blocks site data throws on that write — the head's
script already guards the matching *read* — so the visitor who cannot keep a preference could not
have one for the page in front of them either, and met the framework's error bar for asking. The
attribute goes first now, and the storage is allowed to fail. The contact dialog's
`turnstile.getResponse` is the same shape with somebody else's script behind it: a widget that
throws has no token to give, which is the refusal the dialog already words. The remaining three
are reads of the document element, guarded with the fallback their own comments already named.

**MudBlazor 9.14 changed what a test has to dispatch.**
[ADR 0093](0093-let-the-keyboard-finish-what-the-form-starts.md) quotes `MudForm`'s whole
implementation of `OnEnterPressed` as one `keydown` handler. It is now two: the form notes the key
going down and answers on its release, so a key held down submits once rather than once per
repeat. That record's argument is untouched — the callback still names no target, so it still
cannot tell a paragraph break from a submission — but the snippet is dated, and its status says
so. The twenty-seven facts that pressed Enter dispatched a `keydown` alone and went red, which is
the right failure: against the new component they would otherwise have asserted on a form that was
never sent. The gesture is written once now, `ComponentTest.PressEnterAsync`, as both events.

## Consequences

- **The default branch builds without a warning again.** Restore reports no advisory, and the
  thirty-two findings are gone with the versions that carried them.
- **One prerequisite changes for everybody: the .NET 11 SDK.** The README says so, and the three
  workflows install it.
- **The runtime images change distribution with the tag.** `dotnet/aspnet:11.0` is Ubuntu 26.04
  where `10.0` was Ubuntu 24.04 — read off the image, not off a changelog. What the Dockerfiles
  rely on is still there: `apt-get` for the health check's `curl`, and the non-root `APP_UID`.
- **`Microsoft.Extensions.*.Abstractions` are not packages of this solution anymore.** A project
  that needs `IHostEnvironment` or `ILogger` has it from the framework, and a `PackageReference` to
  either is a restore error.
- **The front end behaves differently in two places**, both described above: the standing follows
  the caller across a sign-out, and a refused storage write no longer breaks the theme toggle.
- **Three more rules are enforced by the build**, with no entry in `.editorconfig` to maintain:
  like the eleven Blazor rules before them, they are warnings by default, and a warning is an
  error here.
- **The generated client changed in comments alone.** The .NET 11 document generator attaches each
  parameter's own description where the previous one repeated the cancellation token's; no
  signature moved.
- **The next move has a date.** Both lines leave support on 14 November 2028, so this solution is
  on .NET 12 or later before then, by the same two rules and the same one constant.
- **`xunit` is now the one dependency marked legacy by its own authors.** Moving to `xunit.v3` is
  not decided here; it is named so that the next reader finds it written down rather than
  discovers it.

## Alternatives considered

**Stay on .NET 10 and move its packages to the current patch.** It closes the same four
advisories and keeps the long-term label. It was not what was asked for, and the label is worth
less than it reads: both lines end on the same day, so staying defers a move this solution makes
before November 2028 either way, while the second change waits for a framework it cannot use.

**Target both, `net10.0;net11.0`.** A second framework is exactly what ADR 0076 removed, with the
bill itemized: diverging package pins, a second runtime to install, and a build matrix for a
solution that ships three hosts and no library anybody else consumes.

**Move the framework and leave the third-party packages.** Smaller on the day and larger in total.
The Microsoft family has to follow the framework regardless, and each library left behind keeps
its breaking change for a later commit that will be about something else — MailKit's moved
overloads surfacing in the middle of a feature is a worse place to meet them than here, where a
compile error is the expected kind of event.

**Demote the three Blazor rules and fix their findings in the second change.** A demotion in this
repository carries its argument, and *"later"* is not one. Two of the three found a defect a
person could meet, and a rule switched off on the day it first reports one is rarely the rule
somebody remembers to switch back on.

**Adopt the new features in the same change.** Refused for readability rather than for risk: every
line of this diff answers to a diagnostic or a red test, and that property is what lets a reviewer
check the move without re-deriving it. A feature adopted alongside would be the one line with no
such reason.

## Verification

- **`EveryPlaceThatNamesTheFramework_NamesTheOneTheProjectsTarget` was watched failing** on one
  image tag, one workflow and the generator's runtime put back to their previous value — three
  violations, each naming the file, what it says and what it should — and green once restored.
  `EveryProject_TargetsTheSameFramework` answers to this record as well as to ADR 0076.
- **A purged Release build under SDK `11.0.100`**: every `bin/` and `obj/` deleted first, no
  warning, no error, twenty-eight projects.
- **The eight suites that need no Docker**: one thousand six hundred and eleven tests, green. The
  seven more than the baseline are the new rule and the six facts below.
- **Both integration suites, against a real SQL Server 2022, SeaweedFS 4.40 and Mailpit 1.30.6**:
  two hundred and twenty-one and two hundred and twenty-two tests, green — which is where EF Core
  11, MailKit 5 and Testcontainers 4.17 are proved rather than compiled.
- **Six new facts, each watched failing with its fix removed**: the standing read again for a new
  caller, a sign-out announced without a call, the subscription released on disposal; the toggle
  repainting when storage is refused, the layout starting from light when the document cannot be
  asked; the contact dialog refusing when the widget throws.
- **A browser pass over the running stack**, Chromium against the BFF with both hosts on .NET 11,
  for what bUnit cannot press: Enter in the password field signs in; Enter on the registration
  form creates the account; Enter in a training's description inserts a line and saves nothing;
  the administrator lands in the administration; the theme toggle repaints and remembers.
- **A host started in Development**: all five readiness probes healthy, the OpenAPI document, the
  Scalar reference and the health dashboard's page each answering. The dashboard's collector logs
  an assembly it cannot load, `IdentityModel`, on every poll — on the untouched default branch
  under .NET 10 exactly as here, so it is recorded as found rather than as caused.
- **The three images, as far as their publish.** Each `Dockerfile`'s restore and publish stage
  was built on `dotnet/sdk:11.0`. The final stage was not: it installs `curl` from a package
  mirror the machine this ran on could not reach, so that half is the pipeline's to prove.
- **The Sonar workflow did not run here.** The scanner at 12.1 started on the .NET 11 runtime and
  accepted the workflow's arguments, then stopped at a server it had no route to. Its first real
  run is the pull request's.
