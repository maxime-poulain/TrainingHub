# 0207 — Make up a class only when the absence was reported

- **Status:** Accepted
- **Amends:** [0200](0200-make-up-a-missed-class-as-a-guest-of-another-session.md)
- **Date:** 2026-12-23

## Context

ADR 0200 let any recorded absence be made up, whether or not it was justified. Somebody who stayed
in bed and told nobody kept the same right as somebody who had warned their trainer, so a planned
date bound a participant to nothing: they could decide on the morning itself to follow the class
later.

The owner found that too lenient
([Issue #417](https://github.com/maxime-poulain/TrainingHub/issues/417)). A participant can already
report an absence until the class begins, and may ask administration to excuse it (ATT-29, ATT-30).

## Decision

**A participant may ask to make up a class only when they reported, before it began, that they
would miss it, whatever administration decided about that report.**

- **The report that already exists is the condition.** `EnrollmentDomainService` asks the enrollment
  whether its `AbsenceReport` for that class still stands, right after it has read the Absent mark.
  A report is only taken before the class begins, so one that stands was made in time, and no
  instant is compared twice.
- **The justification plays no part.** A request that is pending or refused leaves the right as it
  is. Excusing an absence and allowing another date stay two decisions, taken by administration and
  by the trainer of the host session.
- **A refusal says which condition is missing.** `MakeUp.AbsenceNotReported` answers 400 on both
  hosts, and `MakeUp.NotAnAbsence` keeps its meaning.
- **The screen says it before it matters.** The dialogs that report an absence or withdraw the report
  name the consequence, and My enrollments offers a make-up only for a reported absence.

## Consequences

- ENR-74 changes. The deadline, the proposal, the confirmation and the place of a guest stay as
  ADR 0200 decided them.
- Whoever falls ill on the way, once the class has begun, cannot make it up. The owner accepted that:
  a report takes a few seconds and may be sent until the last instant before the start.
- A participant who withdraws their report and then stays away loses the right with it.
- A request, a proposal or a booking already open when this rule arrives goes on. The condition is
  asked when a request is made, and never again.
- A make-up the participant misses as well may still be asked for again within the ninety days
  (ENR-82), since the report concerns the original class.

## Alternatives considered

**Keep every recorded absence eligible**, as ADR 0200 did. Nothing to change, and nobody is refused
for a morning that went wrong. Rejected by the owner: it asks nothing of the participant.

**Require a justification that administration accepted.** It is the strictest. Rejected: the
application collects no document or reason (ATT-30), so administration would decide without evidence,
and its delay would eat into the ninety days.

**Let the trainer decide case by case, with the missing report shown to them.** Rejected: the trainer
of the host session judges whether a class is equivalent, and would now judge the conduct of
somebody else's participant.

**Accept a report until the end of the class.** It would cover a sudden illness. Rejected: a report
made while the class is running is the message this decision wants sent beforehand.

## Verification

`EnrollmentRules.OnlyAReportedAbsence_IsMadeUp` asks the compiled domain for the same absence twice,
without and with a report. It was made to fail by an `Enrollment` that answered every class as reported.

`MakeUpTests` holds the instant before the class and its start, a retracted report, a report for
another class and each justification. `MakeUpServiceTests` and `MakeUpHandlerTests` read what both
stacks offer and refuse, `AttendanceTest` sends the refusal over HTTP to both hosts, and
`MakeUpScreenTests` and `EnrollmentsTests` read the screens in three languages.
