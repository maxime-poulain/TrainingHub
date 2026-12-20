# 0168 — Keep attendance corrections for each occurrence

- **Status:** Accepted — amended by [0169](0169-correct-recorded-attendance-from-administration.md) for administrative corrections
- **Amends:** [0149](0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)
- **Date:** 2026-12-20

## Context

A trainer marks someone absent, then the participant arrives late. The sheet used
to keep only the last mark. [ADR 0149](0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)
left corrections open indefinitely. Completing the session can happen minutes
after the last day, while the trainer still has a week to grade that day under
[ADR 0167](0167-evaluate-each-attendee-per-occurrence.md). This resolves OPEN-08.

## Decision

**Attendance recording closes exactly seven days after the occurrence ends.**
The session trainer can record marks, correct them and add observations from the
current scheduled start inclusive until that deadline exclusive. Rescheduling
moves both limits with the sheet. A given day remains editable even after session
completion. An interruption or a declaration that the day was not given freezes
its entries immediately. Presumption occurs only once the window has closed.
A day that ended by the time of cancellation keeps its ordinary window.

The first mark establishes a value. Repeating that value changes nothing.
Replacing it with a different recorded mark appends the previous and new marks,
the authenticated account ID and the server instant. A trainer cannot reset a
mark to unknown. The trainer sees the author's role on the sheet. Administrative
corrections and their reasons remain separate work under #248.

A trainer may append a private observation to any marked entry, including an
absence, without assigning a grade. Each observation keeps its time and up to
500 characters of trimmed text. Repeating the latest text adds nothing.

## Consequences

The entry keeps both histories in the existing Entries JSON document. Older
entries read with empty histories. A write competes on the same sheet version
as grading. The trainer can read the histories while suspended. Participants
receive neither history. No event carries an observation.

An absence excludes any earlier grade from all calculations, including the
divisor and negative assessments. The revisions remain available if eligibility
returns. Observations never contribute a score or a negative assessment.
A correction cannot change the outcome, capacity or agreed price.

## Alternatives considered

Closing marks on session completion would give the last day less time than
the first and make a worker's polling time part of the rule. Closing them on
attestation would discourage trainers from confirming delivery promptly.
Requiring a grade for a comment would invent a score for a participant who
never attended.

## Verification

`AttendanceRules.AttendanceRecordingUsesTheCurrentOccurrenceWindow` checks the
start and deadline to one tick and the effect of each outcome. Making the upper
bound inclusive would admit the deadline itself. The shared HTTP scenario
`CorrectingAttendanceKeepsPrivateHistoryAndRecomputesEligibility` exercises a
correction after closing, retries, confidentiality and grade eligibility.
