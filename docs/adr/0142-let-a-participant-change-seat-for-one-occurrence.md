# 0142 — Let a participant change seat for one occurrence

- **Status:** Accepted — amended by [0143](0143-tell-the-trainer-and-the-participant-of-a-seat-changed-for-one-occurrence.md): a recorded change raises an event, and the trainer and the participant are told; amended by [0186](0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md): the way in follows the seats held on the occurrences that still have a date; amended by [0194](0194-cancel-one-occurrence-and-go-on-with-the-others.md): an occurrence can be canceled alone, and then leaves the session's occurrences; amended by [0195](0195-hold-one-occurrence-elsewhere-when-its-room-is-lost.md): a participant of an occurrence held elsewhere may switch to the remote room until it begins; amended by [0196](0196-let-a-participant-decline-one-moved-occurrence.md): a participant may hold no seat for an occurrence they declined; amended by [0199](0199-keep-the-seat-of-a-participant-on-break.md): a participant changes no seat for an occurrence they miss on break, and keeps the one they had; amended by [0200](0200-make-up-a-missed-class-as-a-guest-of-another-session.md): an occurrence also counts the guests who make up a class in it, beside the seats of its session's participants; amended by [0210](0210-hold-an-offered-seat-for-three-days-while-enrollment-is-open.md): the seats on offer to waiting members are subtracted from the seats left in the room
- **Amends:** [0127](0127-enroll-a-member-through-an-aggregate-of-its-own.md), [0136](0136-tell-the-trainer-and-the-member-of-every-seat-taken-or-given-back.md), [0138](0138-give-each-participant-the-way-in-from-their-own-seat.md), [0139](0139-announce-a-changed-remote-room-to-the-participants-who-join-it.md), [0140](0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md), [0141](0141-give-only-the-room-a-capacity.md)
- **Date:** 2026-12-17

## Context

A member enrolls in a session for one kind of seat, in the room or in the remote room
(`DeliveryChoice`, ADR 0127), and holds it for every occurrence. A session of several days gave no
way to follow one day from elsewhere: the participant withdrew and enrolled again in the other
seat, for the whole session, which ended one enrollment, started another, sent four emails and
could lose the seat to somebody else in between.

The business asked for the change itself: an enrolled participant moves between the room and the
remote room, for one occurrence, without a new enrollment. Its rules:

- only an active enrollment, in a session that still takes changes;
- until forty-eight hours before the occurrence starts, that instant included, each occurrence
  judged on its own;
- never for an occurrence that has started;
- toward the room only while the room has a seat left that day; toward the remote room always,
  since only the room has a capacity (ADR 0141);
- the seat left is free in the same step;
- a change is not an enrollment, and the number of participants does not move;
- asking for the seat already held does nothing;
- every change is kept, and the seat held today is easy to read.

Until now the session counted its seats once, for the session whole: `TrainingSession.Occupancy`.
That count cannot answer whether the room has a seat left on Tuesday once a participant may sit in
it on Monday alone.

## Decision

**A participant holds a seat per occurrence: the enrollment keeps the seat it began with and every
change made since, each occurrence counts its own seats, and only the enrollments' domain service
changes the seat of a day.**

- **The enrollment keeps its history, and the history is the state.** `Enrollment.Seat` stays the
  seat enrolled in. `Enrollment.SeatChanges` is a list of `OccurrenceSeatChange`, a value object
  naming the occurrence, the seat left, the seat taken and the instant. The seat held on a day is
  the seat of the last change made for that day, or the seat enrolled in when there is none
  (`OccurrenceSeatChange.SeatOn`). Nothing stores the day's seat a second time, so the history and
  the state cannot disagree. A change there and back is two lines.
- **No new status.** The enrollment stays `Confirmed` through a change. A change is not a state the
  enrollment enters.
- **Each occurrence counts its own seats.** `TrainingOccurrence.Occupancy` is a `SeatOccupancy`. An
  enrollment takes a seat on every occurrence, a withdrawal gives each day's seat back as that day
  holds it, and a change moves one seat on one occurrence.
- **`TrainingSession.Occupancy` keeps counting the participants by the seat they enrolled in.** It
  is the number of participants, which the minimum is judged on and which a change does not move.
- **The room's capacity is judged day by day.** This amends ADR 0141, which compared the session's
  one count with the capacity.
  - A seat in the room at enrollment needs a seat left in the room on every occurrence.
  - A change toward the room needs one that day.
  - The room's capacity may not fall below the seats taken on its fullest day.
  - The offer publishes the room's capacity less the seats taken on its fullest day: the number of
    members who can still enroll for the room.
  - The count of participants who enrolled for the room may therefore exceed the room's capacity:
    two who each gave a different day back leave a seat on every day for a third.
- **`TrainingSession.MoveSeat` decides the session's side**, in this order: the session is
  published; it has the occurrence (`TrainingSession.UnknownOccurrence`); it offers the seat asked
  for (`TrainingSession.SeatNotOffered`); the seat asked for is the seat held, and then nothing
  changes and nothing is refused, however late; the occurrence has not started
  (`TrainingSession.OccurrenceStarted`); it starts in forty-eight hours or more
  (`TrainingSession.SeatChangeTooLate`); the room has a seat left that day, for a change toward the
  room (`TrainingSession.SeatsExhausted`). `TrainingSession.SeatChangeNotice` is the one place the
  forty-eight hours are written.
- **`EnrollmentDomainService.ChangeSeat` is the only way in.** It refuses an enrollment that no
  longer holds a seat (`Enrollment.NotActive`), asks the session to move the seat, then records the
  change on the enrollment. This amends ADR 0127: the domain service that takes and gives back a
  seat also moves one, and a day's count is always the count of the seats held that day.
- **The race for the last seat of the room is the session's row version**, as for enrollment
  (ADR 0127). Occurrences are rows of the session and the use case saves the session with the
  enrollment, so two changes toward the last seat cannot both commit. The one that loses is answered
  a conflict, and reads a full room when it asks again.
- **There is no canceled occurrence.** A session is canceled whole (ADR 0135): its enrollments are
  ended with it, and a change is refused because the enrollment is not active or the session no
  longer published.
- **One operation in both stacks**: `PUT /Enrollment/{enrollmentId}/occurrences/{trainingOccurrenceId}/seat`,
  with the seat asked for. It answers `204` when the participant holds that seat, changed or not;
  `404` for an enrollment that is not the caller's or an occurrence the session does not have; `409`
  for an enrollment that holds no seat or a race lost; `400` for every other refusal.
- **Every read that says a seat says the day's seat.**
  - The participant reads, for each occurrence of an enrollment, the seat held and until when it
    may change, and the list of changes.
  - The way in follows the seats held over the days. This amends ADR 0138: a participant who
    follows some days in the room and others remotely reads both halves, and one who moved every
    day reads the half of the seat they now hold.
  - The reminder of an occurrence states that day's seat and its way in. This amends ADR 0140.
  - A changed remote room is announced to whoever follows at least one day remotely. This amends
    ADR 0139, which wrote to the participants enrolled for the remote room.
  - The trainer reads the seats taken on each occurrence, and the roster names the days a
    participant follows from another seat than the one they enrolled in.
  - A seat fact counts the seats of its kind taken on the day that has most of them. This amends
    ADR 0136, whose count was the session's.
- **A change raises no event yet.** Telling the participant and the trainer of a change is the next
  decision, and brings the event with it.
- **The migration backfills what the model now counts.** Each existing occurrence starts from its
  session's counts, which is what every day held while a seat was the same for all of them, and
  each enrollment starts with no change.

## Consequences

- A participant keeps their enrollment, its price and its place through a change. Nothing is paid,
  refunded or confirmed again.
- **The room can seat more enrolled participants than it has seats**, over days that do not
  overlap. A trainer who reads the roster sees who sits where each day; the count on the session's
  card is no longer a share of the room.
- **Enrolling for the room asks for a seat on every day.** A room full on one day refuses the
  enrollment, and the member is offered the remote room, from which they may then move to the room
  on the days it has a seat left.
- A seat fact's count and the session's count of participants are now two numbers. The trainer's
  notice prints the first, out of the room's capacity.
- The session's row is written by every change, so two changes for different days of the same
  session can meet on its version, and one is asked to try again. The contention is the price of
  one lock that is easy to reason about.
- The contract gains the operation and the fields that carry a day's seat, and the client is
  regenerated. No screen calls the operation yet.
- A participant who sits in the room on some days alone is still one participant for the minimum.

## Alternatives considered

- **Store the day's seat beside the history.** A read would be one column wide. Two copies of one
  fact need a rule that keeps them equal, and the history alone already answers.
- **Withdraw and enroll again in the other seat.** It is what the model allowed. It changes the
  seat for every day, ends an enrollment the participant did not mean to end, announces a
  withdrawal that did not happen, and gives the seat up before taking the other.
- **One enrollment per occurrence.** Each day would be an aggregate with a seat of its own. The
  price, the minimum, the withdrawal and the unique index all speak of the session, and would each
  need the days added up.
- **Keep one count for the session and derive the day's counts from the enrollments.** The session
  could not decide a seat alone any more: every enrollment and change would load every enrollment
  of the session, and the row version would no longer cover what the decision read.
- **A row version per occurrence.** Two changes for different days would not meet. An enrollment
  writes every occurrence anyway, and a second lock to reason about is not worth the contention
  avoided at this size.
- **Judge the room's capacity on the count of participants enrolled for it.** A change toward the
  remote room would free nothing, and the business asked that it free the seat.
- **A separate status while a change is under way.** A change is decided and applied in one
  transaction; nothing is ever under way.

## Verification

- **`NoCode_ChangesTheSeatOfADayExceptTheEnrollmentsDomainService`**, in `EnrollmentRules`, reads
  the compiled bodies: no backend code calls `TrainingSession.MoveSeat` or `Enrollment.ChangeSeat`
  except `EnrollmentDomainService`. It was made to fail by calling `TrainingSession.MoveSeat` from
  `EnrollmentChange`. The rule of ADR 0127 beside it,
  `NoCode_MovesASeatExceptTheEnrollmentsDomainService`, now reads its callers the same way, and
  was made to fail again by calling `TrainingSession.ReleaseSeat` from `EnrollmentChange`.
- `EnrollmentSeatChangeTests` holds the rules of a change in the domain: a seat left in the room, a
  full room, the seat freed, the remote room never refused, the forty-eight hours to the second,
  a started occurrence, each day judged alone, a seat the session does not offer, an enrollment
  withdrawn, a canceled session, and the seat already held.
- `OccurrenceSeatChangeTests` holds the reading of the history.
- `EnrollmentRepositoryTests.AChangeOfSeat_ComesBackWithItsEnrollment_AndIsCountedOnItsDayAlone`
  writes a change and reads it back through the real model.
- `SchedulingPersistenceTests.TwoParticipantsChangingToTheLastSeatOfTheRoom_OnlyOneIsSeated` plays
  the race on SQL Server.
- `EnrollmentSeatServiceTests` and `EnrollmentSeatHandlerTests` run the use case in each stack, and
  `EnrollmentTest.AMember_ChangesTheirSeatForADay_AndReadsItBack` runs it over HTTP on both hosts.
