# 0213 — Serve the members who waited before the next session opens

- **Status:** Accepted
- **Amends:** [0172](0172-offer-a-place-in-a-full-room-to-the-next-waiting-member.md), [0210](0210-hold-an-offered-seat-for-three-days-while-enrollment-is-open.md)
- **Date:** 2026-12-23

## Context

A member who waits for a seat in a full room waits for one session (ADR 0172). `TrainingSession` cleared its list
when that session began or was canceled. The trainer then published the next session of the training, and a member
who had waited for weeks competed with everybody else from the first minute.

The project owner decided that such a member comes first in the next session, for ten days, without ever being
enrolled automatically ([Issue #420](https://github.com/maxime-poulain/TrainingHub/issues/420), WAI-12 to WAI-14).
The owner then settled what a refusal costs, wherever the seat was offered (WAI-16).

The request lives in one aggregate and the seat in another. Nothing says who waits for a training.

## Decision

**For the ten days before a session opens to everybody, its onsite seats are offered to the members who asked for
one in another session of the training and never got it, in the order of their requests, and an offer uses up that
priority.**

**Declining an onsite seat, or not answering it in time, ends every request of the member for the training.**

- **The request outlives its session, in the same row.** `WaitingEntry` keeps when its member asked
  (`RequestedAt`) and, once the session begins, is canceled or closes to newcomers, when the priority ends
  (`PriorityEndsAt`): twelve months from the first class, that instant excluded. A class that awaits a new date
  counts by its former slot only when no other class has a date. A member still waiting in a list that runs counts too.
- **The new session holds the seat, as any offer.** `OfferPrioritySeat` adds a `WaitingEntry` with a deadline, so
  the reservation, the acceptance, the email and the erasure of an account stay those of ADR 0172.
- **The oldest request ranks a member, and one offer uses up all of them.** `EnrollmentDomainService` chooses,
  because no session sees the others. A member holds one *priority* seat at a time in the training. Until they
  answer, they keep their place in a list still running, and that list may offer them an ordinary seat beside it (ADR
  0172). A member who already has an ordinary offer to answer is passed over and keeps the priority. Taking the ordinary
  seat releases the priority one. Taking the priority one leaves the ordinary offer to its own deadline.
- **The first members served have seven days, and later ones until the opening.** No deadline passes the opening.
  `TrainingSession.PriorityServedAt` tells the two apart. A session published less than ten days before its
  opening gives the time that is left, and the opening does not move.
- **Nobody is served with less than twenty-four hours to answer**
  (`TrainingSession.MinimumPriorityOfferDuration`, exactly twenty-four included). A session published later than
  that, or a seat freed later, waits for the opening, and everybody keeps their requests. An offer already made keeps
  its deadline. The owner decided this on 24 December 2026.
- **A refusal reaches every session of the training, whatever offered the seat**: a running list, a new session before
  its opening, or an onsite invitation after the close. The places in lists still running end too. To wait again, the
  member joins a list and is ranked by that request. The owner decided this on 24 December 2026.
- **A seat already offered or held in another session stays until its own answer or deadline.** A member who declines
  April because they prefer May keeps the May seat. The owner decided this on 24 December 2026. The seat no longer stands
  for a request: `WaitingEntry.RequestedAt` becomes empty, so neither a cancellation nor the close gives back one older
  than the refusal. A member who asks again in that list makes a new request, at the back of it, which does come back.
  `TrainingSession.EndRequest` is the one place to change that.
- **The session that held the seat says so once, with the instant that counts.** It raises
  `SeatOfferDeclinedDomainEvent` with the refusal, or with the deadline the member let pass, before any change of its
  list, its status or its offers. `EndWaitingRequestsWhenSeatOfferDeclinedDomainEventHandler` then ends the requests
  made before that instant in the other sessions, in the same save. A request made later stays, even when the worker
  sees the silence after it.
- **Losing an offer without answering it costs nothing.** The enrollment close, a first class that starts before the
  deadline, a canceled session, a training withdrawn, an erased account and a member who may no longer enroll there
  raise nothing. Neither does a remote invitation, which held no seat of the room.
- **Leaving a list without an offer ends that request alone.** A request made in another session, or given back in
  one, stays.
- **A member with another class at those hours still gets the offer.** They may free themselves, and the overlap is
  checked when they accept (ENR-60). Declining or staying silent costs them their requests all the same. The owner
  decided this on 23 December 2026. It can be changed in one place, `OfferPrioritySeatsAsync`.
- **A member who cannot enroll in that session is passed over and keeps the priority**: its own trainer, an
  address not verified, a seat already held there or a refusal by its trainer.
- **A seat in the training ends the priority, by any road.** `ParticipantEnrolledDomainEvent` is raised by all of
  them, and its handler releases a seat still held elsewhere, in the same save and without an email.
- **A canceled session gives the priority back** to whoever had not answered, with the instant of their oldest
  request and the latest end among those the offer used up. A session canceled before its start keeps the
  requests made to it, for twelve months from its planned first class.
- **While such a seat is held, the enrollment period cannot change and the session cannot return to draft**
  (`TrainingSession.SeatsHeldForPriority`). The price, the dates and the place can, that of one class held elsewhere
  included. The member then reviews the new terms before accepting (`Enrollment.OfferChanged`).
- **`EnrollmentSettlementWorker` serves the members**, through `WaitingPrioritySettlement`, after it has given
  lapsed places and offers back, one new session per save.
- **Before the opening, the public offer counts the seats taken alone.** Every such hold ends by then, so the
  number is true for whoever reads it, and it does not reveal that seats are held. ADR 0210 subtracts every other
  offer. Whoever has no request there reads only that enrollment has not opened yet.

The row version of a session settles each race. Two workers on one new session, or a worker and an acceptance, meet
on that session. Two new sessions served together, an enrollment elsewhere and an erased account meet on the
session whose request is used up, because every one of those saves writes it. A refusal writes every session where the
member waits, so it meets there a worker, an acceptance or a new request. One save wins, and the other reads again.

## Consequences

- **A seat can stay empty for ten days** while members do not answer. It is open to everybody from the opening on,
  even before a worker has removed the hold: the deadline is compared with the present instant.
- **A declined seat goes on within a minute, not at once.** The change that frees it sees one session, so the next
  member is chosen by the worker's next pass. Their time runs from that pass. A host that is down makes the
  minute longer, and nobody can take the seat meanwhile.
- **A silence is judged at its deadline, before a worker sees it.** Until then the reads hide the requests it ended
  (`WaitingEntryQuery`), the ranking ignores them, and a member who asks again in one of those sessions gets a new
  request. In that minute, a running list can still offer them a seat. It stays until its own answer or deadline, as
  any seat already offered does.
- **A refusal can lose a race on another session**, as an enrollment can. The member reads a conflict and tries again.
- **Whoever notices a silence can lose that race too.** A trainer who enlarges a room where a seat was left without an
  answer writes the other sessions its member waits for. If one of them changed meanwhile, nothing is saved, and the
  trainer tries again.
- **A new request in a session where the member did not wait yet may be saved beside their refusal elsewhere.** The two
  saves share no row, so the request stays, as one made just after the refusal does.
- **A seat freed in the last twenty-four hours reaches nobody first.** It is open to everybody at the opening. In
  return, nobody loses their requests for an email they had no time to read.
- **A request counts if it is still valid when the seat is offered.** One that ends during the ten days, or while
  the worker is late, no longer does.
- **The recorded end is final.** A class moved after its session began changes nothing. The twelve months are
  counted in UTC, as the other retention periods are.
- **Enrolling can now lose a race on another session.** A member who waits elsewhere writes those sessions too, and
  may read a conflict and try again.
- **A participant who asked for a seat in another session after enrolling is still served.** Only a seat taken
  after the request ends it.
- **The request keeps an account identifier for up to twelve months more.** The worker deletes it at its end, and
  erasing the account deletes it at once. A published session whose classes all await a date never begins. The worker
  finds it by its first former slot, so its requests end too.
- **Requests of sessions that had begun before deployment are gone**, and cannot be rebuilt. The migration
  `KeepWaitingPriority` ranks the others by the creation time of their row. A member invited after a close before
  deployment has none.
- **A session delivered remotely alone uses and gives no priority.** Its room has no limit (ADR 0141).

## Alternatives considered

**Clear the list with its session**, as the code did. Nothing to keep or to delete. Rejected: waiting then gives
nothing once the session is over, and the owner decided otherwise.

**Enroll the members automatically.** The seats fill without a deadline. Rejected by the owner: a member accepts
the dates and the price of each session.

**A waiting list on the training, in an aggregate of its own.** One row would hold the order, and one lock would
settle every race. Rejected: a request is for the dates of one session, that session offers its own seats first,
and two lists would have to agree on who is still waiting.

**A table of priorities beside the sessions.** The request and the priority would be told apart. Rejected: ending
a session would move rows from one to the other, and each reader, erasure included, would have to look in both.

**Serve the next member in the save that declines the seat.** No minute of waiting. Rejected: every withdrawal,
refusal and erasure would load all the sessions of the training, for a gain nobody would notice over days.

**Pass over a member who has another class at those hours.** The seat would reach somebody who can come. Rejected by
the owner on 23 December 2026: the member may prefer the new session and free themselves.

**Move the opening when a session is published late.** The ten days would always be whole. Rejected by the owner: the
trainer chose the opening, and the priority takes the time that is left.

**Hold a seat for whatever time is left before the opening.** No member would be passed over. Rejected by the owner: a
session published ten minutes before its opening would end every request of a member who had ten minutes to answer.

**End only the request the seat was offered for.** A member who declines one date may still want another, and each
session would decide alone. Rejected by the owner on 24 December 2026: whoever declines a seat of the training waits for
it anew.

**Release a seat held elsewhere with the refusal.** One answer would settle the whole training. Rejected by the owner on
24 December 2026: a member may decline one date because they prefer the other.

**Let every use case that ends an offer write the other sessions.** No event and no handler. Rejected: a silence is noticed
by a worker, a cancellation, a late invitation or a member who leaves, and each new road could forget the rule.

## Verification

`EnrollmentRules.APriorityOffer_EndsByTheOpening_AndUsesUpThePriority` plays the exchange through
`EnrollmentDomainService`. It failed on seven changes that compile, and passes since each was undone: a priority of
eleven days, the latest request served first, a deadline of seven days for every offer, an offer that leaves the
request it answers, seven days for the first members served even past the opening, exactly twenty-four hours refused, and
no least time to answer.

`WaitingPriorityTests` holds the order, both deadlines, the twelve months and every end of a priority. Six of its
cases failed on a change that compiles: a member who cannot enroll stops the others, the last former slot counts, a
former slot counts beside a class with a date, another opening keeps the short deadline, a late invitation gives a used
priority back, and the requests of a session never dated again stay.
`WaitingPrioritySettlementTests` holds what the worker finds, writes, deletes and passes over, and
`WaitingPriorityMigrationTests` the rank of the requests already stored. On SQL Server, `WaitingPriorityPersistenceTests`
plays each race above. Two of its cases failed when the worker no longer wrote the session whose list still runs: two
new sessions served together, and an enrollment elsewhere. On both hosts,
`EnrollmentTest.TheWaitingList_IsServedBeforeTheNextSessionOpens` follows two members from the full session to the
seat of the next one.

`DeclinedSeatTests` holds every road that ends an offer, and which of them is a refusal. It failed on each change
below, all of which compile: a remote invitation, the close or a first class before the deadline counts as a silence,
a silence counts from the instant it is seen, a request made at the deadline ends too, any one change of the list, the
status or the offers forgets a silence, a refusal takes back a seat already offered elsewhere, and such a seat gives
back the former request once its session is canceled or closed. It failed too when a member who asks again kept their
old place in that list, and when a refusal that notices another silence served nobody. The twenty-four hours failed when
exactly twenty-four were refused and when nothing was, in the domain and in the query of the worker. On SQL Server,
`ARefusal_OvertakenByACancellationElsewhere_EndsTheRequestGivenBack` failed when a refusal no longer wrote the session
it reaches, and `ASilenceAndANewRequest_OfTheSameMember_KeepTheNewOneAlone` when joining a list ignored a silence no
worker had seen. On both hosts, `EnrollmentTest.TheWaitingList_EndsEveryRequestOfWhoeverDeclinesASeat` failed when the
handler ended nothing.
