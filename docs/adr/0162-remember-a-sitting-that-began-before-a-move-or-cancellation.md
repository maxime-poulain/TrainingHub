# 0162 — Remember a sitting that began before a move or cancellation

- **Status:** Accepted
- **Amends:** [0145](0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md), [0149](0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)
- **Date:** 2026-12-19

## Context

A trainer moves a sitting ten minutes into the lesson (ADR 0150). The marks go with it.
Judging only the new date would let a participant leave or switch seats even though the
sheet already has their place. Canceling ten minutes in raised another problem. An open
sheet could eventually say the day was given. The same day without a sheet left no proof.

## Decision

**A sitting starts once.** A move recorded at or after the old start keeps that start in
the occurrence's existing history. Subsequent moves keep the first such start. A move
recorded before the start makes no such commitment.

- The earliest start governs withdrawal, account erasure and the protection against
  cancellation for insufficient enrollment. The seat stays fixed on a sitting already
  begun. Each later occurrence still has its own deadline (ADR 0142).
- A participant reads the optional `interruptedStart` beside the replacement schedule.
  The deadline follows the start that actually applied. The trainer's notes stay private.
- A session canceled at or after that first start and before the current end records
  `Interrupted` at cancellation, including between an interrupted sitting and its
  replacement. The cancellation opens a missing sheet or updates the existing one in
  the same transaction. The roster and any marks survive. A day ending exactly at
  cancellation keeps its ordinary outcome rules. Future days get no sheet.

## Consequences

`Interrupted` is final. It rules out both attestation and automatic presumption. It
asserts no amount of instruction delivered and sets no refund. Its instant is the
cancellation instant. Cause and private note remain on the session. The existing JSON
column carries the outcome. Readers must understand the new kind before it is written.
No historical outcome is rewritten and no missing sheet is backfilled.

## Alternatives considered

**Store another start on the session.** This would duplicate the history and still leave
the deadline for each seat unresolved. The original slot and the time of each move are
already recorded together.

**Treat a cancellation as a day not given.** A trainer can have taught part of a day.
The cancellation alone cannot support either a full lesson or no lesson.

## Verification

`AttendanceRules.ADayCutShortByCancellation_IsNeverPresumedGiven` exercises the domain
at the seven-day boundary. Before this change opening the interrupted day failed with
`AttendanceSheet.DayNotHeld`. `AttendanceSheetTests` covers the start and end instants,
withdrawal, seat changes and repeated moves. `AttendanceSheetsOnCancellationTests`
reads the outcome from a separate database context with and without a preexisting sheet.
