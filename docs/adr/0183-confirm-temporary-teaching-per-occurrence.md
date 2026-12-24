# 0183 — Confirm temporary teaching per occurrence

- **Status:** Accepted — amended by [0212](0212-return-a-colleagues-class-only-with-their-consent.md): a class a colleague agreed to teach goes back to its trainer only with that colleague's consent, and nobody is invited to their own class; amended by [0214](0214-keep-a-class-with-the-colleague-who-agreed-to-teach-it.md): a class a colleague holds is asked of nobody else, and that colleague can give it up until it starts
- **Date:** 2026-12-20
- **Amends:** [0117](0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md), [0118](0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md), [0122](0122-decide-whose-session-it-is-in-the-use-case-and-answer-somebody-elses-as-not-found.md), [0145](0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md), [0167](0167-evaluate-each-attendee-per-occurrence.md)

## Context

[Issue #256](https://github.com/maxime-poulain/TrainingHub/issues/256) raises the
question of trainer replacement. USR-07 and AC-USR-03 previously excluded it.
The responsible trainer may be absent for part of a session, including after a
first class has been taught. A private availability declaration alone remains
insufficient to change any appointment under CAL-10.

## Decision

**Keep the responsible trainer on the session. Assign teaching per occurrence
with the invited colleague's explicit consent.**

Only the responsible trainer or an administrator can flag a future class
or propose a colleague. An invitation covers a selection. The earliest selected
start closes it, or an earlier proposed time does. A proposal with a different
date covers one occurrence and keeps its duration. The colleague can decline.
The session records the requester, selection, colleague, proposed time, outcome
and timestamps. A declined or expired invitation leaves the absence open.

The proposer confirms the colleague’s competence for the selected classes.
Before acceptance check the active trainer account, verification and absence of
a participant seat again. Apply availability and journeys to the entire selection.
Update the session and all affected calendars under their existing version checks
in one Scheduling transaction. No appointment moves before that commit. Concurrent
edits require a fresh read. Catalog and identity checks are current reads. They
are outside Scheduling's optimistic version checks.

If the venue closes or the class otherwise cannot go ahead, the principal trainer
or administration may confirm the postponement immediately. Verify the original
start again before changing anything. Release the assigned calendar commitment,
end invitations for that time and stage a single undated notice (AC-NOT-24).
The principal can later use Planning to set a new date, even after the missed
start. The recorded postponement distinguishes a class that never began from
a class interrupted during teaching.

A class awaiting cover has no sheet, reminder or presumption of delivery. The
settlement worker records a postponement once when the start passes without
acceptance. A new invitation for that undelivered occurrence needs a future time.
Only the assigned trainer can open the corresponding sheet and grade that class.
The confirmed substitute shares disciplinary authority from the start of their
first assignment until the end of their last assignment, including gaps (ENR-44).
Suspension or removal of the substitute releases future duties and reopens the
search for a colleague. Invitations still awaiting that trainer’s answer expire
or become unavailable. The responsible trainer still manages the session. Withdrawing that trainer retains the existing
cancellation flow, which frees the substitute's calendar too.

Invitations and answers go to the people arranging coverage. Participants receive
only logistical notices for a postponement or a changed schedule. No medical
details are collected. A confirmed change of time uses the existing rescheduling
event and delivery path. The outbox retains its at-least-once delivery semantics.

## Consequences

The Scheduling schema gains a child table, `TrainerReplacement`, and two fields
on occurrences. Existing rows inherit the session trainer. A stored invitation
depends on the session version, including when its answer alone changes.

The requester and the proposal time identify who confirmed competence and when.
There is no course-specific qualification register. One outstanding invitation per
class avoids competing commitments. Acceptance also releases the colleague’s
waiting-list entry and any reserved place. A missed start awaiting cover proves
that no instruction was delivered. This differs from a missing historical sheet,
which cannot establish delivery (FIN-12, FIN-24).

## Alternatives considered

Changing the session trainer would rewrite the attribution of past classes.
Reserving a colleague before acceptance would block other teaching without
consent. Inventing a new start would present an unconfirmed time to participants.

## Verification

`SessionAndCalendarRules.BothStacks_AnswerInvitationsThroughOneSchedulingChange`
guards the common transaction. `TrainerReplacementTests` checks transfer,
calendar conflicts and delayed rescheduling. `EnrollmentNoticeConsumerTests`
checks participant privacy. See AC-USR-03 through AC-USR-08.
