# 0145 — Prove a day by the attendance sheet its trainer closes

- **Status:** Accepted — amended by [0149](0149-build-the-attendance-sheet-on-three-ways-to-open-it.md): the sheet is built on three ways to open it, the causes of a day not given are closed, and a cancellation opens the sheet of each day its session held; the trainer takes attendance from Planning (#243). Administrator corrections follow [0169](0169-correct-recorded-attendance-from-administration.md). Evaluations use the sheet under [0167](0167-evaluate-each-attendee-per-occurrence.md). [0162](0162-remember-a-sitting-that-began-before-a-move-or-cancellation.md) records an interruption when a cancellation cuts a day short. [0180](0180-thank-participants-when-a-session-completes.md) adds an email to participants on completion. [0183](0183-confirm-temporary-teaching-per-occurrence.md) assigns each occurrence to its teacher; amended by [0199](0199-keep-the-seat-of-a-participant-on-break.md): a participant on break is not among the ones a sheet expects, and is named beside them; amended by [0200](0200-make-up-a-missed-class-as-a-guest-of-another-session.md): a sheet also lists the guests who make up a class, named as such and never graded
- **Date:** 2026-12-18

## Context

Scheduling has no proof that a day of a session was given. The only "over" the code knows is
`TrainingSession.IsOver`: every occurrence's `EndsAt` is behind the present instant. It refuses a
cancellation and an unpublication of such a session (`TrainingSession.AlreadyOver`) and does
nothing else. `TrainingSessionStatus` holds `Draft`, `Published`, `Canceled` and `Discarded`, and
its remarks say why there is no `Completed`: what proves that a session was delivered is not
decided (OPEN-12, ATT-07, LIF-10 of the functional rules).

Three facts make the choice due.

- **A session can already end half-given.** A trainer may cancel a published session whose first
  day is over (LIF-06), and nothing says which days were given before. FIN-12 will need exactly
  that, "the part not delivered", and a day that is not recorded when it happens cannot be
  reconstructed later.
- **Attendance is decided and not built.** ATT-01 to ATT-07 say that presence is recorded for each
  participant and each occurrence, by the responsible trainer. They do not say what a record
  proves, and ATT-06 says that an absence refunds nothing, so a day nobody attended is still a day
  the trainer gave.
- **The business takes presence at the start of the day, and the trainer does.** Nothing in the
  model reads the remote room beyond its address, and a trainer may teach where there is no front
  desk.

`Enrollment` already keeps, for each day, the seat its participant holds (ADR 0142, ENR-30), so
the people a day concerns are known.

## Decision

**A day of a session is proven by the attendance sheet its trainer closes, a day nobody attests is
presumed given seven days after it ends, and a session is `Completed` once every one of its days
has an outcome.**

- **One `AttendanceSheet` per occurrence, an aggregate of its own.** It lists the enrollments that
  hold a seat on that day, in the room or remote, each with one `AttendanceMark`: `NotRecorded`,
  where every mark begins, `Present`, `Late` or `Absent`. It names its occurrence, its session and
  the session's trainer, and its participants by `EnrollmentId`, which outlives an erased account
  (ENR-20).
- **The sheet is taken from the start of the occurrence and closed after its end.** No mark is
  taken before the occurrence starts. Closing the sheet, which the trainer may do once the
  occurrence has ended, records the outcome `Given`: it attests the day. A trainer who did not give
  the day records `NotGiven` instead, with a cause and an optional note that stays confidential
  like a cancellation's (ADR 0132). An outcome never changes once it is recorded.
- **A day nobody attests is presumed given.** A worker that every host runs, on the model of the
  settlement (ADR 0121), records `PresumedGiven` on each occurrence that ended seven days ago and
  has no outcome, whatever the status of its session, and leaves its marks as they are. The
  outcome says it was presumed, never attested, so that a refund policy can tell the two apart.
  The delay is a constant of the domain, which is handed the instant like any other rule
  (ADR 0113).
- **`Completed` joins the statuses, and a worker enters it.** A `Published` session whose every
  occurrence has an outcome becomes `Completed`, once, raising `TrainingSessionCompletedDomainEvent`.
  It is final. A `Canceled` session never becomes `Completed`: the days that ended before it was
  canceled keep an outcome of their own, attested in the same seven days or presumed after them,
  and that outcome is what FIN-12 reads. No integration event leaves Scheduling for a completion,
  and no notice is sent, because nothing consumes one.
- **No gesture completes a session.** A trainer attests a day, never a session.

## Consequences

- **Every past day has a fact**, and a refund can one day be computed from the days given.
- **Presumption favors the trainer, and that is a cost accepted on purpose.** A trainer who says
  nothing for seven days is taken to have given the day. The distinction between attested and
  presumed is kept so that the later refund policy may weigh them differently.
- **`Completed` says that every day is settled, not that every day was given.** A session whose
  every day was declared `NotGiven` is completed all the same, and what it owes its participants
  belongs to the refund rules (OPEN-04).
- **The days already over need no backfill.** They have no outcome, so the worker's first pass
  presumes them given and completes the sessions that are over, and does the same for the days of a
  canceled session that ended before its cancellation.
- **A trainer's mistake is corrected through the marks, never through the outcome.** The outcome of
  a day does not change. Who corrects a mark is ADR 0146, and until when is still OPEN-08.
- **It costs an aggregate, a status, a domain event, a worker, a table and a screen.**
- **Left for the record that builds it:** the closed set of causes of `NotGiven` (the cancellation's
  `TrainerUnavailable`, `VenueUnavailable` and `Other` are the candidates), what removing an
  occurrence does to its sheet, and the migration of the status. The trainer's evaluation of a
  participant is not part of the sheet (ADR 0148).

## Alternatives considered

**Time alone: a session is over when its last day ends, as `IsOver` already says.** Nothing to build
and nobody to burden. Rejected: it proves nothing, since a trainer who never came counts as having
given the day, and a derived state cannot be queried by a worker, raise an event or serve a refund.

**A day is given when at least one participant is present.** It reuses attendance and asks the
trainer for no extra gesture. Rejected: a day every participant skipped was still given (ATT-06),
and a session whose presence nobody recorded would have no proof at all, which ties a refund to a
clerical act.

**A third party confirms the day**, whether each participant or a connection log of the remote
room. It is the only independent evidence. Rejected: nothing reads the remote room beyond its
address, and asking every participant to confirm every day is a burden nobody carries. Payments
that make disputes real would reopen it.

**No presumption: a day waits for its trainer.** It never favors anybody silently. Rejected: a
suspended trainer loses every write (USR-12) and a deleted one has no account, so their sessions
would stay `Published` for good, and an administrator would have to settle each by hand.

**The marks on `Enrollment`, as the seat changes are (ENR-30).** An enrollment already lists its
days. Rejected: one gesture of the trainer would touch every enrollment of the day in one save, and
the outcome of a day has no enrollment to live on.

**The marks on `TrainingSession`.** One load serves the whole day. Rejected: the aggregate that
already guards seats, schedule and price would grow with participants times days, and an
administrator's correction (ADR 0146) would have to load the session past the guard of ADR 0122.

## Verification

None yet: this record is `Proposed`, which asks for no rule, and nothing builds the decision. The
record that builds it is `Accepted` with a rule, and moves this one's status.
