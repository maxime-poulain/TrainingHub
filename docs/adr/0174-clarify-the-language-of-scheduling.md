# 0174 — Clarify the language of Scheduling

- **Status:** Accepted
- **Date:** 2026-12-20

## Context

Enrollment opens on Monday. Nobody takes a seat until Wednesday. The last
participant withdraws on Thursday. On which day does `EnrollmentHasBegun` become true?
The name suggests Monday. The session sets it on Wednesday and keeps it on Thursday
([ADR 0165](0165-preserve-a-session-after-its-first-enrollment.md)).

[Issue #262](https://github.com/maxime-poulain/TrainingHub/issues/262) identifies seven
ambiguities in the [business glossary](../strategic-design/ubiquitous-language.md#agreed-scheduling-terms),
code and screens. Some names also appear in stored data and HTTP responses. The domain
expert approved all seven choices. Issue #262 tracks their implementation.

## Decision

**Use the same words for each business action and fact in the model and on screen,
while preserving the names existing clients and stored records depend on.**

1. **The first enrollment freezes the session's terms.** Call the flag
   `TrainingSession.HasEverHadAnEnrollment`. Opening the period only changes the answer
   to `EnrollmentPeriod.HasOpenedAt(now)`. After the last withdrawal, occupancy is zero
   and the price stays frozen (SES-15, FIN-18). The session cannot return to draft (LIF-05).
2. **A session has begun when any occurrence reaches its first start.** Rename
   `TrainingSession.HasStarted(now)` to `HasBegun(now)`, keeping `FirstStart <= now`.
   At 10 a.m. on Monday the trainer moves a 9 a.m. class to Friday. A participant who
   tries to withdraw on Tuesday is too late. For attendance, *started* refers to the
   current scheduled start, now Friday ([ADR 0162](0162-remember-a-sitting-that-began-before-a-move-or-cancellation.md)).
3. **A session kept for its participants refuses newcomers.** Name that enrollment error
   `TrainingSessionErrorCodes.SessionKeptForParticipants`. When the owner unpublishes a
   training, a future published session with seats taken stays published for those
   participants. An empty one is canceled with `CancellationCause.TrainingWithdrawn`
   (INT-03, INT-10). The cause still names an actual cancellation.
4. **A participant withdraws from a session. An owner unpublishes a training.**
   Keep “Withdraw from this session?” for the participant. Pair the owner's “Unpublish”
   button with “Unpublish ‘Project Management’?” and use the same verb in deletion errors.
   In Scheduling, `TrainingWithdrawal` also covers withholding, transfer and deletion.
   Keep that broader term separate from the owner's action (STA-03, INT-01–04).
5. **An occurrence has its own identity and attendance sheet.** A trainer can teach
   two occurrences on Monday and attest each separately (SES-05, ATT-01). Use
   *occurrence* on screen. Rename `DayOutcome` to `OccurrenceOutcome` and
   `DayNotHeld` to `OccurrenceNotHeld`. Use `DeclareOccurrenceNotGivenAsync` in
   the application service and `DeclareOccurrenceNotGivenCommand` in CQRS.
   Keep *day* for a calendar date or a duration.
6. **Create a session. Plan an occurrence.** Creation produces an empty draft.
   Planning adds an occurrence and reserves the trainer's time (LIF-01, SES-11).
   Use `PlanOccurrence` for `ScheduleOccurrence` on both `TrainingSessionPlanningDomainService`
   and `TrainingSession`, matching `PlanOccurrenceAsync` and `PlanTrainingOccurrenceCommand`.
   Moving or rescheduling an existing occurrence preserves its ID.
7. **Final means canceled or completed.** Keep `IsFinal` as it stands. Say “the
   session's lifecycle has ended” when including a discarded draft, which the same
   transaction removes (LIF-07, LIF-09, LIF-12–14). Use *over* for the clock. A session
   can be over at its last scheduled end and still be published while awaiting an outcome.

## Consequences

The cost is a deliberate difference between internal names and existing contracts.
Both hosts keep their routes, statuses, OpenAPI operation and schema names, and JSON
fields. Map the renamed flag to `TrainingSessionHttpResponse.EnrollmentHasBegun`
(`enrollmentHasBegun`). Keep `DeclareDayNotGivenAsync` on the HTTP controllers and
generated client. In EF Core, map the flag explicitly to the existing `EnrollmentHasBegun`
column. Preserve the `Outcome` and `Cancellation` JSON shapes and stored values.

Keep the published `domainErrors` strings `TrainingSession.TrainingWithdrawn`,
`TrainingSession.EnrollmentHasBegun` and `AttendanceSheet.DayNotHeld` and their translation
keys. Each code still has one field on its aggregate's holder (ADR 0015). A different
public spelling requires a separate compatibility decision.

## Alternatives considered

**Keep the current words and explain them in the glossary.** This avoids changing
callers. A trainer still sees “Add a day” when adding a second occurrence on Monday.

**Use `HasEnrollmentHistory`.** It matches `EnsureNoEnrollmentHistory` and is shorter.
Readers could mistake it for a check on the history still visible under RET-01.
The first enrollment still counts after that history disappears from view.

**Rename the public contracts too.** This gives a uniform spelling but breaks clients
that branch on an error string or read `enrollmentHasBegun`.

## Verification

`SchedulingVocabularyRules.InternalNamesPreserveThePublishedVocabulary` checks the
JSON enrollment flag and three error strings used by clients. The rule failed when
the published error code changed from `TrainingSession.TrainingWithdrawn` to
`TrainingSession.SessionKeptForParticipants`.

When updating the English, French and Russian resources, check the confirmations and
both occurrences on the same date with bUnit.

For implementation, extend `EnrollmentSettlementRules.AWithdrawalCannotMakeASessionDisposable`
to check the flag before enrollment and after withdrawal. Check a move just before
and exactly at the first start in `AttendanceSheetTests`. In the shared HTTP TestKit,
check both hosts' JSON and refusal codes for a kept session and the cancellation cause
for an empty one. Regenerate the client and compare its public surface. Read existing
sessions and attendance sheets through a fresh `SchedulingDbContext` and check
`TheModel_IsTheOneItsMigrationsDescribe`.
