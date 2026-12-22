# 0138 — Give each participant the way in from their own seat

- **Status:** Accepted — amended by [0142](0142-let-a-participant-change-seat-for-one-occurrence.md): the way in follows the seats held over the days, so a participant who follows some days in the room and others remotely reads both halves — amended by [0166](0166-separate-enrollment-activity-from-attendance.md); amended by [0186](0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md): the seat held for an occurrence that awaits a new date gives no way in; amended by [0195](0195-hold-one-occurrence-elsewhere-when-its-room-is-lost.md): an occurrence held elsewhere gives the way in to its own place; amended by [0199](0199-keep-the-seat-of-a-participant-on-break.md): the way in follows the seats of the occurrences the participant attends, never the ones they miss on break; amended by [0200](0200-make-up-a-missed-class-as-a-guest-of-another-session.md): a guest who makes up a class reads the way in to that class alone
- **Amends:** [0128](0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md), [0136](0136-tell-the-trainer-and-the-member-of-every-seat-taken-or-given-back.md)
- **Date:** 2026-12-17

## Context

ADR 0128 kept the access details out of the open offer:

> The street, the access instructions, the remote room's address, the minimum and the history of
> moves stay out: they are for whoever holds a seat, or for the trainer.

The second half of that sentence was never built. A member enrolled in a session read its mode and
its city and nothing else, so a participant on site did not know the street, and a participant in
the remote room never received the room's address. Only the trainer read them. A comment on the read
model even said the way in would come "with the confirmation, not with the list", and the
confirmation (ADR 0136) did not carry it either. The functional rules held it as DEL-11, decided and
not built.

A delivery has two halves: a place (a name, an address, instructions to get in) and a remote room (an
address and what to know before opening it). A hybrid session has both, and its seats are counted
apart (DEL-05): a participant holds one kind of seat, and needs one half.

## Decision

**The holder of a confirmed enrollment reads how to get in from their own seat, and nobody else reads
it** — the trainer apart, who reads the whole delivery of their own session (ADR 0122).

- **A seat in the room reads the place**: its name, street, postal code, city and instructions. **A
  seat in the remote room reads the remote room**: its address and instructions. Neither reads the
  other half.
- **Only while the enrollment is confirmed.** A withdrawn enrollment, or one canceled with its session
  (ADR 0135), reads nothing: its holder no longer takes part.
- **From the moment the seat is taken, and for as long as the enrollment is confirmed.** There is no
  window before the session; the participant can plan the trip or test the software.
- **`SessionAccess.For` decides it, once**, for both stacks' reads and for the confirmation. The
  session's projection carries what the session gives every seat only in an internal property. The
  join that reads a session for an enrollment narrows it to `Access` and drops the rest, so no stack
  can publish the whole.
- **The enrollment read carries it**: `GET /Enrollment/{id}` and `GET /Enrollment/mine` answer
  `session.access`, routes already reserved to the enrollment's holder. "My enrollments" shows the
  place, or a button that opens the remote room in a tab of its own.
- **The confirmation carries it too.** The member's confirmation (ADR 0136) adds the place or the
  remote room. It reads it through `IEnrollmentAccessQuery` when the notice is sent, not from the fact,
  so the confirmation says what the screen says.

## Consequences

- DEL-11 is implemented. The open offer is unchanged and still carries none of it, a guarantee
  `NoOpenSessionContract_CarriesWhatOnlyAParticipantReads` still defends.
- A participant can forward the remote room's address. That was always so for anybody who reads it;
  a link cannot be held to its reader by the platform.
- A changed remote room is not yet announced (OPEN-09, DEL-12). The participant reads the new address
  on the screen, but nobody tells them it changed. That is the next decision.
- The contract gains `SessionAccessHttpResponse`, and the client is regenerated.

## Alternatives considered

- **Show the whole delivery to every participant.** It is simpler, and a participant on site could
  fall back on the remote room. But they hold no remote seat (DEL-05), and the address would reach
  people who have no use for it.
- **Show it only shortly before the session.** That would narrow the window in which an address can
  leak, at the cost of a clock rule and a reminder to mail. Without a reason to keep the address back,
  a participant is better served having it at once.
- **The confirmation only, not the screen.** The read model's comment had planned it this way. A
  participant on the move on the day would have to find a mail; the screen is where they look.
- **Decide it in each stack's projection.** That is two definitions of the same rule, which ADR 0128
  already refused for the offer.

## Verification

- **`AParticipant_ReadsTheAccessOfTheirOwnSeatAlone`**, in `SessionOfferRules`, asks the shared
  definition over a hybrid session. A seat reads its own half, a withdrawn enrollment reads nothing,
  and a session read before its enrollment is known gives no access. It was made to fail by handing a
  remote seat the whole delivery.
- `SessionAccessTests` covers each status and seat, and that the join narrows the session.
  `EnrollmentAccessQueryTests` covers the adapter over SQLite. `EnrollmentTest`, run by both hosts,
  reads the place of a seat in the room over HTTP, and not the remote room.
  `NotificationComposerTests` and `EnrollmentNoticeConsumerTests` cover the confirmation, and
  `EnrollmentsTests` covers the screen.
