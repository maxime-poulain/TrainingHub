# 0196 — Let a participant decline one moved occurrence

- **Status:** Accepted
- **Amends:** [0127](0127-enroll-a-member-through-an-aggregate-of-its-own.md), [0142](0142-let-a-participant-change-seat-for-one-occurrence.md), [0182](0182-prorate-refunds-by-undelivered-teaching-time.md)
- **Date:** 2026-12-22

## Context

Once a session has begun, a participant can no longer withdraw. When the trainer then moves a class
to an evening somebody works, that participant had two answers: leave the session for good and lose
the classes already followed, or miss the class and pay for it. The notice of the move (NOT-05)
announced the new slot and asked nothing.

[Issue #312](https://github.com/maxime-poulain/TrainingHub/issues/312) asked for a way to refuse the
new date alone. The owner decided: the seat of that occurrence is given back, the enrollment goes on,
silence means staying, and the share of the price is due even when the class is given to the others.

## Decision

**A participant may decline one occurrence moved since they enrolled, until its new start, and their
enrollment goes on for the others.**

- **One answer to one proposal.** `EnrollmentDomainService.DeclineOccurrence` receives the start the
  participant was shown. A class moved again since, or postponed without a date, answers
  `Enrollment.ProposalChanged` and the screen shows the latest slot. A class held at the time they
  agreed to has nothing to decline.
- **The seat and the refusal in one step.** `TrainingSession.ReleaseOccurrenceSeat` frees the seat of
  that day and `Enrollment.DeclineOccurrence` records a `DeclinedOccurrence`. Only the domain service
  calls them, as for every seat (ADR 0127, ADR 0142). Both rows are versioned, so a repeat cannot free
  a second seat.
- **Final for that class.** Moved again, even back to the agreed slot, it stays declined. The seat may
  have been taken since.
- **A decision, not an absence.** The participant is on no sheet of that class, receives no reminder
  or notice about it, and has those hours free for another session. Presence, exercises and
  evaluations of the other classes are untouched.
- **Its share is owed once, at the end.** `LostTeaching` counts the class among what the price covers
  and as not delivered to them, whoever else attended it, even if it is canceled later. This amends
  ADR 0182, whose fraction was the same for everybody in the session.
- **What it does not cover.** A class interrupted and then moved was followed in part, and cannot be
  declined. What is owed for its other half is an open question (OPEN-57).

## Consequences

- ENR-64, ENR-65, ENR-66 and NOT-37 are implemented, and FIN-22 is settled.
- The enrollment still counts as one participant for the minimum and the roster. The trainer reads
  who declined which class.
- Two participants of one session can be owed different shares. The amount is derived for each
  enrollment at the read, and stored nowhere.
- A participant who declines by mistake cannot take the answer back. The dialog shows both slots,
  the classes they keep, the share and the deadline before it sends anything.
- Trainers can lose participants on a class they moved until the minute it starts.

## Alternatives considered

**Leave the choice between leaving and missing the class**, as the code did. Nothing new to explain.
Rejected: it charges the participant for a change they did not make.

**Require an answer, and give up the seat without one.** The trainer knows who comes. Rejected by the
owner: somebody who reads no e-mail would lose a class they meant to attend.

**Record it as an announced absence** (ATT-30). The type exists. Rejected: an absence is expected on
the sheet, counts in the record and owes nothing.

**Close the answer some days before the new start.** The seat could be offered again. Rejected: a
class can move to the next day, and the deadline would have passed before the notice.

## Verification

`EnrollmentRules.NoCode_DeclinesAnOccurrenceExceptTheEnrollmentsDomainService` reads the compiled
calls of the two behaviors. It was made to fail by a method of `TrainingSession` that released the seat of a
day by itself.

`OccurrenceDeclineTests` holds the instants, the stale answer and the repeat,
`DeclinedOccurrenceReadTests` the readers that no longer meet the participant and the share due, and
`AttendanceTest` the exchange over HTTP on both hosts.
