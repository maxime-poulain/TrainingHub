# 0139 — Announce a changed remote room to the participants who join it

- **Status:** Accepted — amended by [0142](0142-let-a-participant-change-seat-for-one-occurrence.md): a changed remote room is announced to whoever follows at least one day remotely; amended by [0186](0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md): the room is announced only while a scheduled end is ahead, never on the strength of a former slot
- **Date:** 2026-12-17

## Context

Once somebody has enrolled, a session's mode and place are frozen (ADR 0127), but the remote room is
not: its address and its instructions may still change, because nobody chose a seat for a link. A
trainer changes it when a meeting tool fails, when a link expires, or on the morning of a day.

Since ADR 0138, a participant holding a seat in the remote room reads its address on "My
enrollments" and in their confirmation. When the address changed, nothing told them. They would
open the link they had, find an empty or closed room, and miss the session. The functional rules
held this as OPEN-09 and DEL-12; the analysis that settled them was accepted as recommended.

## Decision

**A change to the remote room's address or instructions, once a published session has a seat
taken, is announced** to the participants who hold a confirmed seat in that room.

- **The session decides it, in `ChangeDelivery`.** It raises `RemoteAccessChangedDomainEvent` when
  the session is published, enrollment has begun, and the new remote room differs from the old one,
  in its address or its instructions. A draft, a published session nobody has joined, and a change
  that leaves the room as it was (more seats, for instance) raise nothing: nobody has a new way in.
- **The fact names the session and nothing of the room.**
  `TrainingSessionRemoteAccessChangedIntegrationEvent` carries the session's and the training's
  identifiers, staged in Scheduling's outbox in the save that changed the room (ADR 0132). An
  address can admit anybody who holds it, and an outbox row is read by more than the one consumer
  that needs it.
- **The consumer reads the room when it writes.** `IRemoteRoomQuery` answers the address and the
  instructions in force and when the session's last day ends. Two changes made close together both
  announce the room that stands, never a room already replaced.
- **To the confirmed remote seats only.** `IParticipantAccountQuery.GetRemoteByTrainingSessionIdAsync`
  answers the accounts holding a confirmed seat in the remote room. A seat on site has no use for
  the link, and a seat given back or canceled with its session no longer takes part.
- **One email per change, with the new address and instructions in it.** The change often comes at
  the last minute, so the notice gives the way in rather than sending its reader to a screen. It is
  composed in the reader's language and greets them by name, like every notice (ADR 0091).
- **Not once the session is over.** A change after the last day ends is allowed, and announced to
  nobody: there is nothing left to join.

## Consequences

- DEL-12 is implemented and OPEN-09 is settled. A change that leaves the place unchanged on a hybrid
  session reaches the remote seats only.
- Every saved change to the room sends a notice. A trainer who corrects a typo twice in a minute
  sends two; each says the room in force when it is sent, so neither is wrong.
- The fact carries no address, so the outbox, its logs and its traces hold none either. The price is
  one read per delivery, and an announcement that finds no room left to join, the session canceled
  since, sends nothing.
- A changed place is not announced: it cannot change once somebody has enrolled (ADR 0127).

## Alternatives considered

- **Carry the address on the fact.** It spares the consumer a read, but the address would sit in
  every outbox row and in whatever logs the row, and a second change could be overtaken by the
  first's notice delivered late.
- **Tell everybody enrolled.** It is simpler, and a participant on site may like to know. But they
  hold no remote seat (DEL-05) and have no use for the link, and ADR 0138 already keeps the address
  from them.
- **Collect the changes and send one notice later.** It saves a mail when a trainer edits twice, at
  the cost of a delay that defeats the point on the day itself.
- **Raise the event from the use case.** Each stack would decide it again; the session already knows
  whether it was published, whether anybody holds a seat and what the room was.

## Verification

- **`AChangedRemoteRoom_IsAnnouncedOnceASeatIsTaken`**, in `SessionOfferRules`, changes the room of
  a published session with a seat taken, then of one without, and of a draft. It was made to fail by
  raising the event without asking whether enrollment had begun.
- **`NoFact_CarriesTheAddressOfARemoteRoom`**, in `IntegrationEventRules`, refuses a property named
  for a URL, a remote room or its instructions on any integration event. It was made to fail
  by adding the room's URL to the fact.
- `TrainingSessionEventTests` covers when the session raises the event, `RemoteRoomFactTranslationTests`
  the fact, `RemoteRoomQueryTests` and `ParticipantAccountQueryTests` the reads over SQLite,
  `RemoteRoomNoticeConsumerTests` the consumer, and `NotificationComposerTests` the notice.
