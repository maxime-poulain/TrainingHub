# 0127 — Enroll a member through an aggregate of its own, the session keeping the seats

- **Status:** Accepted — amended by [0135](0135-cancel-the-enrollments-with-their-session.md): a canceled session ends the enrollments that still held a seat in it, which keep it counted; amended by [0136](0136-tell-the-trainer-and-the-member-of-every-seat-taken-or-given-back.md): an enrollment raises events, and every seat a member takes or gives back is told to the trainer and confirmed to the member; amended by [0142](0142-let-a-participant-change-seat-for-one-occurrence.md): the domain service that takes and gives back a seat also moves one for a single occurrence, and each occurrence counts its own seats — amended by [0166](0166-separate-enrollment-activity-from-attendance.md); amended by [0184](0184-unlink-a-participant-31-days-after-the-operational-window.md): the participant is unlinked 31 days after the enrollment's operational window closes; amended by [0196](0196-let-a-participant-decline-one-moved-occurrence.md): a participant may give back the seat of one moved occurrence, and the enrollment goes on; amended by [0200](0200-make-up-a-missed-class-as-a-guest-of-another-session.md): a participant of another session may take a place for one occurrence as a guest, without an enrollment in it
- **Date:** 2026-12-15
- **Amends:** [0036](0036-model-the-decision-that-has-no-home-as-a-domain-service.md)

## Context

A session has counted its seats since it could be published: `TrainingSession` holds a
`SeatOccupancy`, refuses a seat past its capacity, outside its enrollment period or of a kind its
delivery does not offer, and settles its minimum once enrollment closes (ADR 0121). Nothing took a
seat yet, because nobody could enroll: there was no participant in the model, and since ADR 0126
there is a member to be one.

An enrollment says more than a count can. It names who holds the seat, which kind, at what price,
since when, and what became of it. Kept inside the session, every participant would load with
every edit of the session, the history of withdrawals would grow its rows forever, and the member's
own list of enrollments would have to open every session they ever touched. Kept apart, it is a
second aggregate holding half of one fact the session holds the other half of: the seats taken.

Some of what decides an enrollment is not the session's either. Whether the member proved their
address is the account's; whether they already hold a seat is a question over every enrollment;
whether they are the session's own trainer joins the caller to the session.

## Decision

**An enrollment is an aggregate of its own, and the session keeps the seats.**

- **`Enrollment` is one episode of one member in one session**: the session, the participant (a
  `UserId`, ADR 0112), the kind of seat (`DeliveryChoice`), the price agreed to (`Price`, frozen at
  the session's price of the moment, ADR 0124), when it began and, once over, when it ended. Its
  `EnrollmentStatus` is `Confirmed` or `Withdrawn`, and nothing else until something can enter
  another state: a state nothing can enter is not a state. A member who withdraws and enrolls again
  starts a new episode; the first is kept.
- **The session keeps the count and the rules of the count.** Its row version settles the race for
  the last seat, as it settles every concurrent edit of a session.
- **Only the enrollment's domain service takes or gives back a seat, so a session's occupancy is
  always the count of its active enrollments.** `EnrollmentDomainService` is static and recorded:
  - `EnrollAsync` refuses the session's own trainer (`Enrollment.OwnSession`), a member whose
    address is not verified (`Enrollment.UnverifiedParticipant`) and a member who already holds a
    seat (`Enrollment.AlreadyEnrolled`), then asks the session for the seat and starts the
    enrollment from what the session answered;
  - `Withdraw` refuses an enrollment that holds no seat (`Enrollment.NotActive`) and a session
    whose first occurrence has started (`Enrollment.SessionStarted`), then gives the seat back and
    ends the enrollment.
  The facts arrive through ports (`IParticipantVerification`, the enrollment repository) and the
  two aggregates arrive loaded, as ADR 0036 and ADR 0117 shape a domain service.
- **This amends ADR 0036 on one point: a domain service whose decision starts an aggregate answers
  that aggregate**, as `Result<Enrollment>`, the way a factory answers what it built. The enrollment
  exists only because the session gave it a seat, so the decision and the birth are one step; what
  the service hands back is what the use case saves, not state read back. Any other datum is still
  refused.
- **One enrollment per member and session holds a seat, which the use case asks and a filtered
  unique index settles.** `IX_Enrollment_OneActivePerParticipant` is unique on the session and the
  participant among the confirmed rows only, so a withdrawn episode never blocks the next one. A
  request that loses the race to it is answered `Enrollment.AlreadyEnrolled`, as the question
  would have answered.
- **A member enrolls only in a published session.** The use case reads one through
  `ITrainingSessionRepository.GetPublishedAsync`, so a draft or a canceled session is not found,
  and the ownership guard of ADR 0122 stays the only reader of a session by its identifier alone.
- **A withdrawal is allowed until the first occurrence starts.** A seat given back after enrollment
  closed is free again, but enrollment does not reopen for it, and the minimum settled at the close
  is not judged a second time.
- **An erased account gives back its seats in sessions not begun, and its enrollments are kept.**
  `WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler` withdraws them through the same
  domain service and commits in Scheduling's unit of work, as the reactions of ADR 0118 do; a seat
  in a session under way is history and stays.
- **The HTTP surface is a member's, and the roster is the trainer's.**
  - `POST /Enrollment`, `POST /Enrollment/{id}/withdraw`, `GET /Enrollment/{id}` and
    `GET /Enrollment/mine` sit on a fifth controller base, `MemberControllerBase`, behind
    `MemberPolicy`: a member who offers no training enrolls, and a trainer enrolls too, elsewhere.
    Somebody else's enrollment is not found.
  - `GET /TrainingSession/{id}/enrollments` answers one page of the participants of a session to
    its trainer, newest first like every page of an aggregate (ADR 0001), each named by the name
    its account states when the roster is read (ADR 0126): nothing of the account is copied onto
    the enrollment.
  - A creation answers `201` at the enrollment's address; a refusal by the model is a `400`; an
    enrollment already held or a race lost on the session is a `409`.
- **No domain event yet.** Nothing reacts to an enrollment within the platform; the first reaction
  — a confirmation sent to the participant, a notice to the trainer — brings the event with it.

## Consequences

- **A participant is a type.** Scheduling's ubiquitous language gains `Enrollment`,
  `EnrollmentStatus` and `EnrollmentDomainService`, and its third aggregate.
- **The session's occupancy and its enrollments can only drift if a seat moves past the domain
  service**, which a rule refuses; a hand edit of the database is the remaining way, as for any
  aggregate.
- **Two writes per enrollment**: the session's row and the enrollment's, in one transaction. The
  session's row version serializes enrollments in one session, which is the contention a capacity
  implies anyway.
- **`EnrollmentHttpResponse` reports a status without a reason**: both states are the participant's
  own doing, and the one withdrawal they do not choose follows the erasure of their account, after
  which nobody reads it. A session canceled under its participants will bring its cause with the
  status that records it.
- **A canceled session leaves its enrollments confirmed for now.** Cancellation reaching the
  enrollments, a payment awaited before confirmation, and switching seats in a hybrid session are
  decisions of their own, each with the state it brings.

## Alternatives considered

- **Enrollments as entities inside the session.** Rejected: every edit of a session would load its
  whole history of participants, and a member's own list would open every session they touched.
- **The count derived from the enrollments, and no occupancy on the session.** Rejected: the session
  decides capacity, delivery and the minimum, and it would have to ask a repository for every one
  of those decisions; the race for the last seat would need a lock of its own instead of the row
  version the session already has.
- **`Enrollment` deciding alone, through a port that reserves the seat.** Rejected: the seat is the
  session's state, and a port that changes another aggregate is a domain service under another
  name, without the record.
- **The session as a factory of enrollments.** Rejected: the withdrawal changes both aggregates
  too, and one home for both directions reads better than a factory on one side and a service on
  the other.
- **The roster as a bare list.** Rejected by ADR 0029: a collection leaves as a page.
- **The participant's name copied onto the enrollment.** Rejected: a copy ages, and a renamed or
  erased account would keep its old name on every roster.

## Verification

- `EnrollmentDomainServiceTests` and `DeliveryChoiceTests`, in the domain suite.
- `EnrollmentApplicationServiceTests` (layered) and `EnrollmentHandlerTests` (CQRS), each against a
  database: enrolling, the refusals, a lost race, withdrawing, somebody else's enrollment, the
  roster by name.
- `EnrollmentRepositoryTests`: the mapping, the named questions, and the filtered index refusing a
  second seat; `EnrollmentErasureConsumerTests`: the seats of sessions to come given back, the rest
  kept, twice delivered.
- `EnrollmentTest`, run by both hosts over HTTP.
- `NoCode_MovesASeatExceptTheEnrollmentsDomainService` was made to fail by calling
  `ReserveSeat` from the enrollment change; `TheDatabase_HoldsOneSeatPerMemberAndSession` by
  dropping the index's filter.
