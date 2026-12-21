# 0136 — Tell the trainer and the member of every seat taken or given back

- **Status:** Accepted — amended by [0138](0138-give-each-participant-the-way-in-from-their-own-seat.md): the member's confirmation carries how to get in from their seat; amended by [0141](0141-give-only-the-room-a-capacity.md): a seat fact carries the capacity of the room alone, and a remote seat is counted against none; amended by [0142](0142-let-a-participant-change-seat-for-one-occurrence.md): a seat fact counts the seats of its kind taken on the day that has most of them; amended by [0186](0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md): a seat fact carries the first scheduled start, or none while every occurrence awaits a new date
- **Amends:** [0127](0127-enroll-a-member-through-an-aggregate-of-its-own.md)
- **Date:** 2026-12-17

## Context

A member enrolls in a session, or withdraws from it, and nobody hears of it. The trainer learns who
holds a seat only by opening the list of participants. The member has the screen's answer and
nothing they can keep. ADR 0127 shipped the enrollment with no domain event on purpose, and said
that the first reaction to an enrollment would bring the event with it. The functional rules held
the question open as OPEN-22 (ENR-25).

Scheduling already tells people about its sessions: the participants of a cancellation or of a
moved day, and the trainer of a cancellation the system decided. Each notice is a fact staged in
Scheduling's own outbox, read by a consumer that composes the email in its reader's language
(ADR 0091, ADR 0132). A seat taken or given back fits the same path.

A seat changes hands in three ways. A member enrolls, a member withdraws, or the account is erased
and its seats in sessions not yet begun are given back (ADR 0127). Only the first two are anybody's
choice.

## Decision

**Every seat a member takes or gives back by their own choice is told to the session's trainer and
confirmed to the member; a seat given back because the account was erased is announced to
nobody.**

- **`Enrollment` raises two domain events**: `ParticipantEnrolledDomainEvent` when it starts, and
  `ParticipantWithdrewDomainEvent` when its participant withdraws. Each names the enrollment, the
  session, the member and the kind of seat, and nothing else.
- **The erasure has a door of its own**, `EnrollmentDomainService.WithdrawTheErasedAccount`. It
  gives the seat back exactly as `Withdraw` does, and raises nothing. The participant chose nothing,
  and the erasure is already a fact of its own.
- **Two facts leave through Scheduling's outbox**, `ParticipantEnrolledIntegrationEvent` and
  `ParticipantWithdrewIntegrationEvent`. The handler that translates each event reads the session as
  the change left it, inside the same save. It adds the training, the trainer, the first day, and the
  seats of that kind taken and offered. The count travels in the fact because nothing later can
  recover it. No name and no address travel: those are read where each notice is sent (ADR 0056).
- **Four consumers send one email per change**, each through the composer, in its reader's language:
  - the trainer reads who enrolled or withdrew, and how many seats of that kind are now taken;
  - the member reads that their seat is confirmed, of which kind, and that they may withdraw until
    the session begins, or that their withdrawal is recorded.
- **The participant is named as the list of participants already names them**: by their name, or
  by their address when the account states none. The trainer is told nothing they could not
  already read.
- **An account gone by the time the fact is delivered is not written to**, and nothing is retried
  (ADR 0033).

## Consequences

- OPEN-22 is settled, and ENR-25 and NOT-12 change with it.
- A popular session sends its trainer one email per seat. A digest would need a scheduled worker,
  a record of what was reported and a time of day; it can replace this without touching the facts.
- The enrollment aggregate now raises events, so its use cases commit them through the same save
  that changes the seat. A refused enrollment or withdrawal raises nothing.
- `IParticipantAccountQuery` gains a read of one member's account, beside the read of a session's
  participants.
- Two facts join the closed set routed at compile time (ADR 0102): their names, their arm in the
  dispatcher and the lists of facts the strategic design keeps.

## Alternatives considered

- **A daily digest for the trainer.** Fewer emails, but it needs a scheduled worker, a ledger of what
  was reported, and a decision about when a day ends. The facts chosen here would feed it unchanged.
- **Announce the erasure's withdrawal too.** The trainer would learn a seat is free, but the notice
  could not name anybody, because the name leaves with the account. It would also make the member's
  confirmation write to an address that no longer exists.
- **Read the seats when the notice is sent.** The fact would be smaller, but the count would be
  whatever the session holds by then, which is not what the change produced.
- **Tell the trainer only.** OPEN-22 asked about the trainer. The member's confirmation was chosen
  alongside it, so that a member keeps a record of what they did.

## Verification

- **`AnErasedAccountsSeat_IsAnnouncedToNobody`** asks the domain itself: an enrollment withdrawn
  through `WithdrawTheErasedAccount` raises no event, while one withdrawn through `Withdraw` raises
  `ParticipantWithdrewDomainEvent`. It was made to fail by letting the erasure's door announce the
  withdrawal.
- **`EverySeatChange_IsToldToTheTrainerAndConfirmedToTheMember`** requires, for each of the two
  facts, a consumer that reads the trainer's account and one that reads the member's. It was made to
  fail by having the member's confirmation of a withdrawal read the trainer's account instead.
- `EnrollmentDomainServiceTests` covers the events raised and the ones not raised.
  `EnrollmentFactTranslationTests` covers the seats as the change left them.
  `EnrollmentNoticeConsumerTests` covers the four consumers, and `NotificationComposerTests` the
  words in three languages.
