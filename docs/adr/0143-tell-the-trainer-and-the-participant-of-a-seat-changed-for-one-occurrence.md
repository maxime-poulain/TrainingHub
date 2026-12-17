# 0143 — Tell the trainer and the participant of a seat changed for one occurrence

- **Status:** Accepted
- **Amends:** [0142](0142-let-a-participant-change-seat-for-one-occurrence.md)
- **Date:** 2026-12-17

## Context

A participant may change the seat they hold for one occurrence, from the room to the remote room or
back (ADR 0142). That record stopped at the change itself: it raises no event, so nobody hears of
it. The trainer learns that somebody will be in the room on Tuesday after all only by opening the
roster, and the participant has nothing to show that the change was taken.

A seat taken and a seat given back are already told to the trainer and confirmed to the member
(ADR 0136), each through an event the enrollment raises, a fact staged in Scheduling's outbox
(ADR 0132) and two consumers. A change of seat is the third thing a member does to their seat, and
the business asked for the same two messages: a confirmation to the participant, and a notice to
the trainer.

Three things set a change apart from the other two.

- It concerns one occurrence, so the count that matters is that day's, where ADR 0142 made a seat
  fact count the room's fullest day.
- A request for the seat already held succeeds and changes nothing (ADR 0142). It must stay silent.
- The participant can change again, until forty-eight hours before the occurrence. A confirmation
  that does not say so leaves them to find the rule by being refused.

## Decision

**A change of seat for one occurrence is told to the session's trainer and confirmed to the
participant, through an event the enrollment raises when it records the change; asking for the seat
already held announces nothing.**

- **The enrollment raises `ParticipantChangedSeatDomainEvent` when it records a change**, and at no
  other time. It names the enrollment, the session, the participant and the `OccurrenceSeatChange`
  the enrollment has just added to its history: the occurrence, the seat left, the seat taken and
  the instant. What is announced is what is kept, so the two cannot differ. This amends ADR 0142,
  which raised nothing. A request for the seat already held records nothing and raises nothing; a
  refused change raises nothing.
- **The event becomes `ParticipantChangedSeatIntegrationEvent`**, one more case of the closed set
  (ADR 0102), staged by the save that changed the seat. The handler that translates it reads the
  session this unit of work holds, as the two other seat facts are translated (ADR 0136), and adds
  the training, the trainer, when the occurrence starts and ends, and the room on that occurrence:
  the seats taken once the change was made, and the seats it offers.
- **The fact counts the room, on that day.** Whichever way the participant went, the room is what
  has a capacity (ADR 0141) and what the trainer prepares: a change toward the room takes one of its
  seats that day, and a change away gives one back. The two other seat facts keep counting the
  fullest day, because an enrollment is for every day.
- **The fact is not an `IParticipantSeatFact`.** That interface says a seat's kind, the seats of
  that kind and the session's first day. A change says two seats, one day and the room. The notices
  share what they can share: who the trainer and the participant are.
- **The trainer is told**, by `NotifyTrainerWhenParticipantChangedSeatIntegrationEventHandler`, at
  the account they sign in with and in their language: who changed, for which day, the seat they
  hold that day now, and how full the room is that day. A trainer or a participant whose account is
  gone is told nothing, and nothing is retried (ADR 0033).
- **The participant is sent a confirmation**, by
  `NotifyParticipantWhenParticipantChangedSeatIntegrationEventHandler`: the day, the seat they hold
  on it now, that every other day keeps its seat, and the instant until which the seat of that day
  may change again. The consumer computes that instant from the occurrence's start and
  `TrainingSession.SeatChangeNotice`, the one place the forty-eight hours are written.
- **The confirmation does not carry the way in.** The reminder sent a day before the occurrence
  gives it from the seat held then (ADR 0140), and by that time the seat can no longer change. A way
  in written at the time of the change could be superseded by a second change; the reminder cannot.
- **Each change is one message to each reader.** A participant who changes and changes back is
  confirmed twice and the trainer is told twice, in the order the changes were made. Nothing waits
  to see whether a change holds.

## Consequences

- The trainer learns of a change when it happens, with the one number they need to prepare the
  room for that day.
- A participant holds a written trace of every change, and reads in it when the next one stops
  being possible.
- The closed set of facts grows by one, and so do the dispatcher's routes and the two guard lists
  of the serializer and the dispatcher tests.
- Two more emails leave for every change. A participant who rearranges a five-day session day by
  day sends the trainer five notices. Batching them would need a delay and a store of what is
  pending, which nothing else here has.
- The confirmation names *My enrollments* as the place to change again. The screen that offers the
  change is the next change to the application; until then the operation is the API's alone.
- A fact staged before the occurrence is moved keeps the hours it had. The participants are told of
  a moved occurrence by its own notice (ADR 0132).

## Alternatives considered

- **Leave the trainer to the roster.** The roster already names who changed which day. A trainer
  does not reopen it daily, and a room prepared for the wrong number is the cost.
- **Raise the event from the session.** The session moves the seat and holds everything the fact
  adds. The enrollment is what the participant changed, and it already announces the seat taken and
  the seat given back; a third seat event raised elsewhere would split one subject over two
  aggregates.
- **Put the session's side in the domain event.** The handler would read nothing. The enrollment
  does not know its session's trainer or its occurrences' hours, and the domain service would have
  to hand them over only so that they could be published.
- **Implement `IParticipantSeatFact` and reuse the four notices' reading whole.** One reading would
  serve six consumers. The interface's count and its first day would each mean something else for
  this fact, and a reader of either would have to know which fact it holds.
- **Read the seat again when the notice is sent, and drop a notice the participant has since
  undone.** One email instead of two for a change there and back. The fact would no longer be what
  is told, and a notice dropped because of a later change that then fails to deliver tells nobody
  anything.
- **Carry the way in, as the enrollment's confirmation does.** The participant would have the
  remote room's address at once. The reminder already brings it on the day it is needed, from the
  seat that can no longer change.

## Verification

- **`EveryChangeOfSeatForADay_IsToldToTheTrainerAndConfirmedToTheParticipant`**, in
  `EnrollmentRules`, asks that one consumer of the fact reads the trainer's account and another the
  participant's alone, as the rule of ADR 0136 beside it asks of the two other seat facts; both now
  read their consumers through one helper. It was made to fail by giving the participant's consumer
  the trainer's account as well, which left the fact with no reader of the participant's account
  alone.
- **`ASeatAlreadyHeld_IsAnnouncedToNobody`**, in the same class, asks the domain: a request for the
  seat held raises nothing, and a recorded change raises one event. It was made to fail by
  announcing a change from the branch of `Enrollment.ChangeSeat` that answers a seat already held.
- `EnrollmentSeatChangeTests` holds what the event carries, and that a refused change and a seat
  already held raise nothing.
- `EnrollmentFactTranslationTests` holds the translation: the day, both seats and the room of that
  day, and a save aborted when the session or the occurrence cannot be the one that changed.
- `EnrollmentNoticeConsumerTests` holds the two consumers, and `NotificationComposerTests` the
  words in the three languages.
- `IntegrationEventDispatcherTests.EveryRegisteredEvent_HasARoute` and
  `IntegrationEventSerializerTests.EveryRegisteredEvent_SurvivesTheRoundTripWhole` hold the fact to
  its route and its name on the wire.
