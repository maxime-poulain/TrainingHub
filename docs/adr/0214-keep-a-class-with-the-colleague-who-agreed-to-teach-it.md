# 0214 — Keep a class with the colleague who agreed to teach it

- **Status:** Accepted
- **Amends:** [0183](0183-confirm-temporary-teaching-per-occurrence.md), [0212](0212-return-a-colleagues-class-only-with-their-consent.md)
- **Date:** 2026-12-24

## Context

Jean will miss a class and Sophie agrees to teach it. Jean could still ask Marc for the same class
([Issue #444](https://github.com/maxime-poulain/TrainingHub/issues/444)). The request marked the class as
awaiting cover, whoever held it. If Marc never answered, the class was postponed at its start, although
Sophie was there to teach it. If Marc accepted, he took the class from Sophie, who was never asked. Reporting
the absence again led to the same postponement.

ADR 0212 ended this for a trainer who invited themselves, and left a third colleague outside its decision.

Sophie had no way out either. Once she had agreed, the application let her give a class back only when Jean
asked for it. If she fell ill, she had to reach him some other way.

The project owner decided that the trainer cannot ask another colleague while one who agreed holds the class,
and that this colleague says themselves when they can no longer teach it.

## Decision

**While a colleague who agreed to teach a class holds it, nobody else is asked to teach it, and only that
colleague can give it up.**

- **One held class refuses the whole selection.** An invitation and a new report of the absence are both
  refused with `TrainingSession.HeldByAColleague`, for the trainer and for the administration. A colleague
  answers for a whole selection, so nobody is asked for a part the organizer did not choose. The refusal says
  to remove the class, and when somebody else can be asked for it.
- **The colleague gives up one class at a time, until it starts** (SES-38). `TrainingSession.GiveUpClass`
  leaves the class without a holder and frees the colleague's calendar in the same commit. From the first
  start on, it is refused. For any other trainer, the session's own included, there is no such class to give
  up. The administration has no such action. The colleague's other classes stay with them.
- **No reason is asked.** It could be medical. The colleague confirms, and nothing more is stored.
- **The class then awaits cover, held by nobody and in no calendar.** The trainer may ask another colleague, or
  take the absence back if they are free (SES-36). If nobody covers it, it is postponed at its start. Until
  then it holds the session as a class lost by a suspension does (SES-35).
- **The trainer is told once, and the participants are not.** The email has an outcome of its own, `GivenUp`,
  and links to the page where the trainer decides. If they had asked for the class back, that request ends
  without a second email. The class still stands, so participants have nothing to learn.

## Consequences

- **What an earlier version stored is repaired without a migration.** A class may still be stored as both held
  and awaiting cover. `TrainingSession.ExpireReplacements` leaves it with its colleague, and ends an
  invitation sent to a third one, who is told they are no longer needed. The worker does it on its first pass,
  before it postpones anything. Until then nobody can accept such an invitation, and the page shows it to
  nobody. A self-invitation still ends as ADR 0212 decided.
- **A stored invitation over a held class and an open one ends for both.** The open class still awaits cover,
  and the trainer asks again for that one alone.
- **Rival decisions are settled by the session's row version.** If the colleague gives the class up while
  somebody postpones it, or while they agree to give it back, the first save wins and the other is refused.
- **A trainer who would prefer another colleague settles it with the first one.** That colleague gives the
  class up, or gives it back when the trainer asks (SES-37).
- **Postponing or canceling a held class stays as it was.** The trainer and the administration may still do
  either, and the colleague then no longer teaches it. This record protects who teaches a class, not whether
  it takes place.
- **A suspension and the erasure of an account are unchanged.** The colleague's classes still to come await
  cover, as ADR 0183 decided.

## Alternatives considered

**Let the trainer ask another colleague at any time.** The behavior until now: the trainer always had somebody
else to try. Rejected by the project owner: a silence postponed a class that had a trainer.

**Keep the class with the first colleague until another accepts.** A silence would cost nothing. Rejected: the
second colleague would still take the class from the first, who gave their time and may have prepared it.

**Ask the first colleague before inviting the second.** Their consent would be explicit. Rejected: the trainer
would await two answers for one class. The first colleague can give it up in one step, and the trainer is then
free to ask.

**Treat a give-up as a suspension.** `TrainingSession.WithdrawSubstitute` already reopens a class and frees the
calendar. Rejected: it takes every class to come from the colleague and ends every invitation they hold, while
they gave up one class.

## Verification

`SessionAndCalendarRules.AHeldClass_IsReopenedOnlyInTheRecordedDecisions` reads the compiled calls that mark a
class as awaiting cover, those that check that no colleague holds it, and the one way into `GiveUpClass` from
both stacks. It was made to fail by removing the check from `TrainingSession.RequestReplacement`, then from
`TrainingSession.ProposeReplacement`, by reopening the class from `TrainingSession.RequestReturn`, and by giving
a class up from `TrainerReplacementChange.RequestReturnAsync` and from `TakeBackAbsenceCommandHandler`.

`HeldClassTests` proves the refusals, the last instant and the end of an open request.
`TrainerReplacementChangeTests` proves both stacks and what an earlier version stored.
`ClassReturnPersistenceTests` runs the rival decisions on SQL Server.
`TrainerCalendarTest.AColleaguesClass_IsAskedOfNobodyElse_UntilTheyGiveItUp` holds the same answers from both
hosts.
