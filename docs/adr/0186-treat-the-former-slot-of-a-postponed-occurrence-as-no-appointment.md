# 0186 — Treat the former slot of a postponed occurrence as no appointment

- **Status:** Accepted — amended by [0197](0197-follow-up-on-a-postponed-occurrence-until-it-has-a-date.md): a wait is followed up on after fourteen days, then seven
- **Amends:** [0136](0136-tell-the-trainer-and-the-member-of-every-seat-taken-or-given-back.md), [0138](0138-give-each-participant-the-way-in-from-their-own-seat.md), [0139](0139-announce-a-changed-remote-room-to-the-participants-who-join-it.md), [0142](0142-let-a-participant-change-seat-for-one-occurrence.md), [0166](0166-separate-enrollment-activity-from-attendance.md)
- **Date:** 2026-12-21

## Context

ADR 0183 lets the responsible trainer or the administration postpone an occurrence without a new
date, and has the settlement worker record the same postponement when a start passes without
cover. `TrainingOccurrence.Postpone` sets `PostponedAt` and leaves `Schedule` as it was: the
occurrence keeps its former slot for reference until `TrainingSession.RescheduleOccurrence` gives
it a new date.

Every other reader kept taking that schedule for an appointment:

- ADR 0166 ends an enrollment's activity at "the last scheduled end". `EnrollmentSessionProjections`
  and `EnrollmentAccessQuery` handed `EnrollmentStatus.IsActiveAt` the latest `Schedule.EndsAt` of
  every occurrence, former slots included.
- The seat facts of ADR 0136 carried "the first day": the earliest `Schedule.StartsAt`, whatever
  had become of that occurrence. The invitation to an offered seat (WAI-10) named the same instant.
- `RemoteRoomQuery` announced a changed remote room (ADR 0139) until the latest end, former or not.
- The open offer (ADR 0128), the enroll dialog and the waiting list listed a former slot as a date
  like any other.

Take a session of one class, on Monday from 9 to 12. On Friday its venue closes and the trainer
postpones the class without a date. Until Monday noon the participant read an active enrollment and
the street to go to. From Monday noon they read "Session over", for a session in which nothing was
taught, and the screen no longer offered the withdrawal that `EnrollmentDomainService.Withdraw`
still accepted (ENR-10, #309). A member who enrolled on Saturday was confirmed for Monday at 9.
Nothing told the trainer or the administration how long the class had been waiting for its date.

[Issue #310](https://github.com/maxime-poulain/TrainingHub/issues/310) asked what an enrollment is
while every occurrence awaits a new date. Its owner decided that the seat is held without a way in,
that a former slot is named as one, that withdrawal stays open while teaching never began, that
enrollments and seat offers stay open under their ordinary rules, and that the trainer and the
administration read since when each occurrence waits, the longest wait first, with nothing
automated.

## Decision

**The former slot of an occurrence that awaits a new date is no appointment: it keeps no enrollment
active, ends none, gives no way in and is announced to nobody as a date.**

- **The occurrence says it, and the session says what is still scheduled.**
  `TrainingOccurrence.AwaitsNewDate` holds from the recorded postponement until a new date is set.
  `TrainingSession.FirstScheduledStart` and `TrainingSession.LastScheduledEnd` read the occurrences
  that still have a date, and answer `null` while every occurrence awaits one. An occurrence whose
  cover is still being sought keeps its date until its start passes (ADR 0183).
- **Activity counts the scheduled ends alone.** This amends ADR 0166. `EnrollmentStatus.IsActiveAt`
  receives the last scheduled end. Beside an occurrence that kept its date, an enrollment stays
  active until that occurrence ends, and no longer.
- **A confirmed seat with nothing left to attend awaits new dates.**
  `EnrollmentStatus.AwaitsNewDatesAt` holds for a confirmed enrollment in a published session that
  is not active while an occurrence awaits a new date. It is derived at each read, as activity is,
  and stored nowhere. Both member reads answer `awaitsNewDates` beside `isActive`, and never both.
  It is not the end of the session: "Session over" is said only of a session whose every occurrence
  kept its date. A withdrawal or a cancellation ends it at once.
- **Withdrawal follows the session, not activity.** "My enrollments" offers it while the enrollment
  is active or awaits new dates and no occurrence has begun. An occurrence that began before it was
  moved keeps it closed (ADR 0162).
- **The way in comes from the seats held on the occurrences that still have a date.** This amends
  ADR 0138 and ADR 0142. Both member reads and `EnrollmentAccessQuery` hand `SessionAccess.For`
  those seats alone. A participant who follows a dated occurrence in the room and an undated one
  remotely reads the place and no link. An enrollment that awaits new dates reads nothing.
- **A changed remote room is announced only while a scheduled end is ahead.** This amends ADR 0139.
  `RemoteRoomQuery` answers nothing while every occurrence awaits a new date.
- **A seat fact carries the first scheduled start, or none.** This amends ADR 0136.
  `IParticipantSeatFact.StartsAt` is nullable on `ParticipantEnrolledIntegrationEvent` and
  `ParticipantWithdrewIntegrationEvent`, under the version they have, as ADR 0141 made `Seats`.
  Without a start, the trainer's and the member's notices say that the session awaits new dates
  and name no day. The invitation to an offered seat does the same through
  `SeatOfferDetails.StartsAt`.
- **Whoever is offered the session reads a former slot as one.** `SessionOccurrenceDto.Postponed`
  marks it on the open offer and on a waiting entry. The offer, the enroll dialog and the waiting
  list say "Was planned for …. New date pending." Enrollments and seat offers stay open under their
  ordinary rules, the twenty-four hours of a seat offer included (WAI-05).
- **The trainer and the administration read since when.** `TrainingOccurrenceDto.PostponedAt` and
  `ReplacementSlotDto.PostponedAt` carry the instant of the postponement. `ReplacementScheduleQuery`
  keeps its first two orders, a pending invitation and then a class still to come or to cover, and
  within them lists the sessions with an occurrence awaiting a new date first, the longest wait
  first. Nothing reminds, escalates or sets a deadline.
- **What it does not cover.** `TrainingSession.MoveSeat` still judges an occurrence awaiting a new
  date by the slot it keeps, and the screen offers no change of seat for it. `EnrollmentVisibility`
  still counts the retention window from the latest slot, former or not. The refund on a
  withdrawal (FIN-14), the review deadline of a postponement and whoever takes over one that lasts
  (#320) are untouched. Each is held as an open question (OPEN-52 to OPEN-56).

## Consequences

- ENR-52 to ENR-56 are implemented. ENR-10, ENR-11, ENR-22, ENR-23, ENR-32, ENR-34, ENR-42, DEL-11,
  DEL-13, DEL-14, NOT-15, NOT-17, NOT-19, NOT-21, NOT-22, WAI-09 and WAI-10 change with them.
- Nothing is stored and nothing migrates. `PostponedAt` exists since ADR 0183, and every answer is
  derived from it at the read, for the sessions postponed before this record too.
- The contracts gain `awaitsNewDates` on both member reads, `postponed` on an offered occurrence
  and `postponedAt` on the trainer's occurrence and on a replacement slot. The client is
  regenerated.
- A read follows the recorded postponement. Between a start that passes without cover and the
  settlement worker's next pass, a minute by default, the occurrence still reads as scheduled.
- A reader of the seat facts must accept a fact without a start. The version is kept because the
  member only became optional (ADR 0024), but a reader built before this record fails on such a
  fact. During a rolling deployment that delivery is retried under ADR 0033 and may end as poison,
  which ADR 0061 lets an operator send again. The consumers live in this repository and ship with
  the publisher. The cost is accepted.
- A member who enrolls while every occurrence awaits a new date receives a confirmation without a
  way in. The notice of the new date (NOT-05) carries none either: "My enrollments" shows it once a
  date is set, and the reminder of that occurrence brings it (NOT-21).
- The cancellation notice still names the first start on record, a former slot included (NOT-13).
- A session with an occurrence awaiting a new date never reads as over and never completes
  (ADR 0183). A postponement nobody resolves holds its seats until somebody sets a date or cancels
  the session. The wait is now visible, and nothing else brings it to an end.

## Alternatives considered

**Keep reading a former slot as a date**, as the code did. One rule answers every reader and no
contract grows. Rejected: it shows a way in to a class nobody gives, says "Session over" where
nothing was taught, hides a withdrawal the domain accepts and confirms a newcomer for a date
already called off.

**Keep the enrollment active until a new date is set.** The participant keeps one status and the
details they already had. Rejected: the owner chose a seat held without a way in. An active
enrollment says there is something to join, and the address of a class called off sends its reader
to a closed room.

**Store the state on the enrollment**, as a status of its own. A stored status can be filtered and
counted. Rejected: every postponement and every new date would have to rewrite the enrollments of
the session, in the same save or late, and ADR 0166 already refused a stored status for what the
session's dates say at the read. Every reader of `EnrollmentStatus` would gain a case that still
means confirmed.

**Take an occurrence for undated as soon as its cover is sought** (`NeedsReplacement`). It would
close the minute between a missed start and the worker's pass. Rejected: a class whose cover is
sought is still an appointment, which a colleague may accept, and its participants would lose the
way in to a class that takes place.

**Keep the start on the seat facts and add a flag beside it.** A reader built before the change
survives. Rejected: that reader would go on announcing a former slot as the day the session begins,
which is the defect. A start that is absent cannot be announced.

**Withhold every way in while any occurrence awaits a new date.** It is one condition where the
decision needs a filter. Rejected: a participant still has to get into the occurrences that kept
their date.

**Close enrollments and seat offers while dates are pending.** Nobody would commit to dates still
unknown. Rejected by the owner: the session stays on offer under its ordinary rules, and naming the
former slot tells a newcomer what they agree to. Closing would need a state of its own and a rule
for reopening.

## Verification

`SessionOfferRules.AFormerSlot_KeepsNoEnrollmentActive_AndEndsNone` postpones one occurrence of a
two-day session, then the other, and asks the session and `EnrollmentStatus` at the instants around
each former slot. It was made to fail by counting the occurrences that await a new date in
`TrainingSession.LastScheduledEnd`.

`UndatedPostponementTests` and `EnrollmentStatusTests` hold the domain's side. Both stacks read the
held seat, the session with one dated occurrence, the new date and the cancellation in
`EnrollmentApplicationServiceTests` and `EnrollmentHandlerTests`. `EnrollmentAccessQueryTests` and
`RemoteRoomQueryTests` hold the way in, `EnrollmentFactTranslationTests`,
`EnrollmentNoticeConsumerTests` and `NotificationComposerTests` the facts and the notices,
`TrainerReplacementChangeTests` the wait and its order, and `AttendanceTest` the same history over
HTTP on both hosts. See AC-ENR-45 to AC-ENR-50.
