# 0128 — Offer a training's sessions to anybody, and show a member what they enrolled in

- **Status:** Accepted — amended by [0138](0138-give-each-participant-the-way-in-from-their-own-seat.md): whoever holds a confirmed seat reads how to get in from it, in their enrollment; amended by [0141](0141-give-only-the-room-a-capacity.md): the offer publishes the seats left in the room alone, a remote room having no capacity; amended by [0185](0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md): the title a participant enrolled under is now copied onto the enrollment and read beside the present one, and a member's read says whether the training is on offer
- **Date:** 2026-12-15
- **Amends:** [0062](0062-let-the-proxy-forward-one-family-of-paths-without-a-token.md)

## Context

A member could enroll since ADR 0127, through the API alone, and only if they already knew a
session's identifier: nothing told anybody which sessions a training is offered in. The catalog
shows a training without a date, and a session was read by nobody but its trainer.

A member's own list said no more. `GET /Enrollment/mine` answered a session identifier, a seat and a
price, and nothing a person recognizes: no training, no day, no place. The title is the Catalog's,
and Scheduling names a training only by its identifier.

Both reads had to exist before a screen could, and each crosses a line drawn by an earlier record:
the first is a visitor's read, which only the catalog served; the second needs a fact another
context owns.

## Decision

**Anybody reads the sessions a training is offered in; a member reads, on each of their enrollments,
the session it is for and the training's title.**

- **Anybody reads when, how, where and at what price a session is offered, and how many seats are
  left — never how to get in.** `GET /OfferedSession/trainings/{trainingId}` answers one page of
  the training's offered sessions to anybody, signed in or not: each with its occurrences, its
  mode, the venue's name and city, its price, when enrollment opens and closes, and the seats left
  on site and remotely. The street, the access instructions, the remote room's address, the
  minimum and the history of moves stay out: they are for whoever holds a seat, or for the
  trainer. An unknown training answers an empty page; whether a training exists is the catalog's
  to say.
- **Which sessions are offered, and in which order, is defined once for both stacks: published,
  open to newcomers, the enrollment not closed, closing soonest first.** `OfferedSessions.OfferedFor`
  in Scheduling's infrastructure is that definition, called by the layered stack's repository and
  by the CQRS stack's query handler alike. A session kept for its participants (ADR 0118) is not
  offered; one whose enrollment has not opened yet is, with the instant it opens. The order is the
  second one an aggregate is paged in, argued rather than borrowed: newest first answers "what was
  added lately", while a visitor choosing a session asks which one they must decide on first. The
  close is a column of the session's own row, and the identifier settles ties (ADR 0001).
- **The open door is the layer no context owns.** `AnonymousControllerBase` in `Shared.Api` declares
  what made the catalog's base anonymous — `[AllowAnonymous]`, no 401, no 403 — and
  `CatalogControllerBase` now narrows it with the catalog's own rules (ADR 0070). Scheduling's open
  controller derives from it directly, because one context never references another (ADR 0109).
- **This amends ADR 0062: the proxy forwards without a token exactly the families of paths served
  from `AnonymousControllerBase`** — `/api/Catalog/**` and now `/api/OfferedSession/**` — and the
  rule that compares the two reads the shared base instead of the catalog's.
- **A member's enrollment carries the session it is for.** `EnrollmentHttpResponse.Session` names the
  training and its title, the session's status and, once canceled, the cause participants are told
  — never the trainer's note — with its mode, its city and its occurrences. The enrollment and its
  session are read from Scheduling, in one query for a page, and the titles from the Catalog in one
  question, through `ITrainingTitleQuery`, a port no context owns and the Catalog's infrastructure
  answers (ADR 0116). Nothing is copied onto the enrollment, so a session moved or canceled since,
  or a training renamed, is read as it is now.
- **The screens are MudBlazor 9.15's, in three languages from the first commit** (ADR 0089):
  - the catalog's training page lists the offered sessions under its sheet, asked once the
    interactive runtime attaches, because seats move faster than a prerendered count stays true;
  - a member enrolls from a dialog that asks which seat when the session offers both, recalls the
    price they agree to, and reads a refusal where another seat can still be chosen; a visitor is
    sent to sign in and brought back;
  - "My enrollments", from the account menu, lists a member's enrollments with their training,
    days, seat, price and standing, and withdraws from a session to come after a confirmation;
  - the refusals a member can meet are translated per code (`Enrollment.*` and the session's seat
    refusals).

## Consequences

- **A second context answers visitors.** The open base is one, so the proxy, the rule that compares
  it with the API, and the controller bases rule each read one type, whatever context serves it.
- **Seats left are public.** A visitor learns how full a session is, which is what deciding needs;
  who holds the seats stays the trainer's read.
- **The participant's read costs three queries per page**: the enrollments, their sessions, the
  titles. Each is one round trip whatever the page's length.
- **The trainer's roster still has no screen.** It comes with the screens that manage a session,
  which do not exist yet either.

## Alternatives considered

- **The sessions under the catalog's own route, `/Catalog/trainings/{id}/sessions`.** Rejected: the
  catalog would have to read Scheduling's tables or reference its project, which ADR 0109 refuses,
  or Scheduling would serve a route named for another context.
- **The sessions for signed-in members only.** Rejected: a visitor decides whether to sign up partly
  on when and where a training is given.
- **Only "seats available" or "full", without a count.** Considered; a count was preferred, as it is
  what lets a visitor judge whether to wait.
- **The title copied onto the enrollment when it is taken.** Rejected: a copy ages, and a renamed
  training would be read under its old title on every list.
- **The list composing titles itself, one catalog call per row.** Rejected: N calls a page, and a
  training withdrawn from the catalog has no public page to read a title from.
- **Prerendering the offered sessions.** Rejected for now: the count would be frozen at the moment
  the page was rendered, and the button under it wakes later.

## Verification

- `OfferedSessionApplicationServiceTests` (layered) and `OfferedSessionHandlerTests` (CQRS), against a
  database: a published session offered with its seats left, a seat taken being a seat less, a
  draft and a closed enrollment not offered, and the enrollments read with their session and title.
- `OfferedSessionsTests` over SQLite: the selection and the order, closing soonest first;
  `TrainingTitleQueryTests`: the titles asked for, in one answer.
- `EnrollmentTest`, run by both hosts: a visitor reads the offer without signing in and never the
  street nor the room's address, and a member reads what they enrolled in.
- The Blazor suite covers the offered sessions for a visitor and a member, a full session, the
  dialog's seat choice and refusal, and the member's list with its withdrawal.
- `NoOpenSessionContract_CarriesWhatOnlyAParticipantReads` was made to fail by adding `Street` to
  `OfferedSessionHttpResponse`; `TheOffer_IsDefinedOnce_ForBothStacks` by filtering the CQRS
  handler's sessions without `OfferedFor`.
