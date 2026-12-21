# 0166 — Separate enrollment activity from attendance

- **Status:** Accepted — amended by [0186](0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md): activity counts the scheduled ends alone, and a confirmed seat with nothing left scheduled awaits new dates
- **Amends:** [0127](0127-enroll-a-member-through-an-aggregate-of-its-own.md), [0138](0138-give-each-participant-the-way-in-from-their-own-seat.md)
- **Date:** 2026-12-20

## Context

A participant secured a seat on Monday and missed the session on Tuesday.
The trainer may leave the attendance sheet open for seven days. During that
interval the session can still be published. Neither the reservation nor the
worker's eventual completion tells us whether the participant came (#261).

## Decision

Keep the enrollment confirmed after the last occurrence. Derive activity at
read time. A confirmed enrollment is active only in a published session while
at least one scheduled end is still in the future. This includes gaps between
occurrences. A withdrawal or cancellation ends activity immediately.

Both member reads return `isActive` and omit joining details when inactive.
A delayed confirmation email checks the same rule. A completion continues to
raise the existing session event for audit. It writes no enrollments.

## Consequences

The roster, historical seats, price and attendance sheets remain available under
their existing policies. The filtered index still enforces a single confirmed
enrollment per member and session. Its historical name contains "Active".
There is no new stored state or migration, including for previously completed
sessions. A response describes the instant of the read. It cannot revoke a link
already sent to a participant.

Attendance marks describe individuals. Day outcomes describe delivery. A missing
mark leaves attendance unknown, including on a presumed day. A day not given
cannot count as an absence. Cancellation preserves earlier observations.
Evaluation follows its own window (EVA-02), and refunds follow the FIN rules.
A whole-session attendance summary remains a separate decision.

## Alternatives considered

A new enrollment status at completion would lag the last end and require
rewriting historical rows. Deriving activity from attendance would give an
absent member different reservation rights and make corrections change those
rights. Storing a participation verdict on the enrollment would also conflate
a canceled reservation with attendance on days before cancellation.

## Verification

`SessionOfferRules.ConfirmationAloneCannotKeepAnEnrollmentActive` checks the
last tick before the end and the exact boundary. Both application styles
exercise detail and page reads before the worker runs. The shared attendance
HTTP test checks the same history after completion.
