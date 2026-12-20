# 0179 — Confirm temporary teaching per occurrence

- **Status:** Accepted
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

Only the currently assigned trainer or an administrator can flag a future class
or propose a colleague. An invitation covers a selection. The earliest selected
start closes it, or an earlier proposed time does. A proposal with a different
date covers one occurrence and keeps its duration. The colleague can decline.
The session records the requester, selection, colleague, proposed time, outcome
and timestamps. A declined or expired invitation leaves the absence open.

Before acceptance check the active trainer account, verification and absence of
a participant seat again. Apply availability and journeys to the entire selection.
Update the session and all affected calendars under their existing version checks
in one Scheduling transaction. No appointment moves before that commit. Concurrent
edits require a fresh read. Catalog and identity checks are current reads. They
are outside Scheduling's optimistic version checks.

A class awaiting cover has no sheet, reminder or presumption of delivery. The
settlement worker records a postponement once when the start passes without
acceptance. A new invitation for that undelivered occurrence needs a future time.
The substitute can open and evaluate only their own sheets. The responsible
trainer still manages the session. Withdrawing that trainer retains the existing
cancellation flow, which frees the substitute's calendar too.

Invitations and answers go to the people arranging coverage. Participants receive
only logistical notices for a postponement or a changed schedule. No medical
details are collected. A confirmed change of time uses the existing rescheduling
event and delivery path. The outbox retains its at-least-once delivery semantics.

## Consequences

The Scheduling schema gains a child table, `TrainerReplacement`, and three fields
on occurrences. Existing rows inherit the session trainer. A stored invitation
depends on the session version, including when its answer alone changes.

The project has no qualification register for individual courses. Active and
verified is the current eligibility proxy. The authority to grade follows the
sheet. One outstanding invitation per class avoids competing commitments. These
are implementation assumptions to review with the business. Reconcile outstanding
waiting-list offers when #254 is integrated.

## Alternatives considered

Changing the session trainer would rewrite the attribution of past classes.
Reserving a colleague before acceptance would block other teaching without
consent. Inventing a new start would present an unconfirmed time to participants.

## Verification

`SessionAndCalendarRules.BothStacks_AnswerInvitationsThroughOneSchedulingChange`
guards the common transaction. `TrainerReplacementTests` checks transfer,
calendar conflicts and delayed rescheduling. `EnrollmentNoticeConsumerTests`
checks participant privacy. See AC-USR-03 through AC-USR-06.
