# 0212 — Return a colleague's class only with their consent

- **Status:** Accepted — amended by [0214](0214-keep-a-class-with-the-colleague-who-agreed-to-teach-it.md): the rule now covers a third colleague and an absence reported again, and the colleague can also give the class up unasked
- **Amends:** [0183](0183-confirm-temporary-teaching-per-occurrence.md)
- **Date:** 2026-12-23

## Context

A trainer reports that they will miss a class, then finds they can teach it after all. ADR 0183 lets
a colleague take a class over with their explicit consent, and says nothing of the way back
([Issue #439](https://github.com/maxime-poulain/TrainingHub/issues/439)).

Two defects came from that silence:

- **An absence could not be taken back.** The class was postponed at its start although its trainer
  was there.
- **The trainer could take a class from the colleague who had agreed to teach it.** They invited
  themselves as the replacement and accepted. The colleague was never asked. If the trainer left that
  invitation unanswered, the class was marked as awaiting cover and postponed at its start, although the
  colleague was ready to teach it.

The project owner decided that a trainer takes back alone an absence nobody covers, and that a colleague
who agreed is asked. Professionally they would give the class back. They are not obliged to.

## Decision

**A class a colleague agreed to teach goes back to its trainer only with that colleague's consent, given
before the class starts.**

- **While no colleague has agreed, the trainer decides alone** (SES-36). Taking the absence back ends any
  request that covers the class, and the colleague asked is told. The other classes of that request stay
  absent. The administration, which may report an absence, may undo the report.
- **Once a colleague has agreed, the trainer asks and the colleague answers** (SES-37). The request covers
  one class. The colleague stays its trainer while they consider it, when they refuse and when they have
  not answered at the start, so a silence never leaves a class without a trainer. Only the session's
  trainer asks: the administration never speaks for them here.
- **Nobody is their own replacement.** `TrainingSession` refuses to invite its own trainer. The class of a
  trainer who holds it needs no invitation, a postponed class receives its new date in Planning, and a
  class held by a colleague is asked back.
- **The request is a `TrainerReplacement` with an outcome of its own, `ReturnRequested`.** It has the same
  requester, deadline, version and history as an invitation, and needs no new table or column.
  `ReplacementConsent.AnsweredBy` alone says whose answer counts. The domain, the use case and the page
  all ask it.
- **The trainer's time is checked twice and reserved once.** It is checked when they ask, so a colleague is
  not disturbed for nothing. It is reserved when the colleague agrees, in the same commit that frees the
  colleague's. If the trainer is no longer free by then, the request ends and the colleague keeps the class.
- **An acceptance holds the session only while it still counts.** Once the colleague gave their last class
  back, the schedule can change again (SES-35). A class they lost is in nobody's calendar, so it keeps
  holding the session. Only a request that moves the class ends that, never one refused or left unanswered.
  Otherwise the session could return to draft without the trainer's time, and they could plan another class
  at the same hours.

## Consequences

- **A self-invitation stored by an earlier version ends without effect.** It is recognized by what it is: a
  pending invitation of the session's trainer to a class a colleague holds. The page shows it to nobody and
  the answer is not found. The next proposal or request for a return, or else the worker at the start,
  closes it as expired and clears the search it had reopened, before any class is postponed. Until then the
  class stays marked as absent, and its reminder of the day before is not sent. No migration is needed.
- **If the colleague is suspended before they answer**, nobody is left to consent. The request becomes an
  ordinary invitation of the trainer to a class nobody holds, and the trainer accepts it or takes the
  absence back.
- **If the class is postponed or canceled, or its trainer is suspended,** the request ends and the
  colleague is told they no longer need to answer.
- **A third colleague is outside this decision.** Asking one to cover a class already covered, or reporting
  an absence again after an acceptance, still marks the class as awaiting cover, as ADR 0183 left it.

- **An absence reported again can hold the session longer than needed.** If the trainer took back a class
  its colleague had lost, then reports it absent again and nobody covers it, the old acceptance counts
  again. The trainer frees the session by taking that absence back.

## Alternatives considered

**Let the trainer take the class back and tell the colleague.** One click and no wait. Rejected by the
project owner: the colleague gave their time and may have prepared the class.

**Keep the self-invitation, and send it to the colleague.** No new operation. Rejected: an invitation marks
the class as awaiting cover, so a silence would postpone a class that has a trainer.

**Reserve the trainer's time when they ask.** The return could never fail. Rejected for the reason ADR 0183
gives: two calendars would hold one class, and an unanswered request would block other work.

**Give returns their own table.** Rejected: the same facts, the same deadline and the same worker would
exist twice, and one request at a time per class would have to be checked across both.

## Verification

`SessionAndCalendarRules.AClass_ChangesHandsOnlyInTheRecordedDecisions` reads the compiled calls that assign
a class and the callers of its return. It was made to fail by assigning a class to the session's trainer
from `TrainingSession.ChangeDelivery`.

`ClassReturnTests` proves the boundaries, the refusals and the end of each request.
`TrainerReplacementChangeTests` proves both stacks, the worker's question and a self-invitation stored
earlier. `ClassReturnPersistenceTests` runs the rival decisions on SQL Server.
`TrainerCalendarTest.AReportedAbsence_IsTakenBackAlone_AndAColleaguesClassWithTheirConsent` holds the same
answers from both hosts.
