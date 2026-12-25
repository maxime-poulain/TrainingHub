# 0180 — Thank participants when a session completes

- **Status:** Accepted — amended by [0204](0204-add-up-anonymous-answers-and-never-store-one.md): the thank-you also invites those who attended to answer a survey, so its consumer asks Scheduling whom to invite; amended by [0220](0220-keep-the-author-of-every-answer-and-never-show-them.md): it supersedes 0204 and keeps that invitation
- **Amends:** [0145](0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)
- **Date:** 2026-12-20

## Context

Issue #258 calls for a thank-you email at the end of a session. The last scheduled end
stops enrollment activity (ADR 0166). The attendance worker completes the session once
every occurrence has an outcome, sometimes several days later. ADR 0145 kept this
transition in the audit log because nobody needed to act on it.

The session can reach `Completed` even if every occurrence was declared `NotGiven`.
A confirmed enrollment proves that a seat was taken. Neither fact proves attendance.

## Decision

**The completion fact carries only the session identifier.** Scheduling stages it in its own
outbox so Notification can thank participants without exposing attendance.

- **Keep the audit entry.** A second handler of `TrainingSessionCompletedDomainEvent`
  stages `TrainingSessionCompletedIntegrationEvent` in the same save (ADR 0132).
  An individual mark or outcome never triggers a thank-you. Canceling a session
  still follows the cancellation policy.
- **Resolve recipients after commit.** The consumer reads participant accounts through
  `IParticipantAccountQuery`. It composes a thank-you in each recipient's language
  (ADR 0091) without reading attendance sheets or certifying attendance. No SMS
  accompanies a thank-you.
- **Keep the trigger separate from logistics.** A participant who needs to change travel
  plans must hear about the affected occurrence when the change is known. A completion
  email cannot serve that purpose.

## Consequences

The worker remains the sole author of completion. Its existing transition supplies the
trigger even when settlement follows the last scheduled end by several days. Delivery
follows the outbox retry policy (NOT-07). A partial send can reach a recipient again.
The email carries no grades, attendance marks, private notes or statement about a refund.
The trigger and inclusion of sessions with no teaching are implementation assumptions
pending a business decision (OPEN-48).

## Alternatives considered

**Keep the audit entry alone.** This avoids another message but leaves participants
without the requested closing email.

**Send at the last scheduled end.** This is earlier when outcomes are pending. It
requires a separate timer and a way to distinguish a settled schedule from one still
awaiting a decision about delivery.

**Include the roster and outcomes in the fact.** This would save a lookup. It would
also copy personal data into the outbox and use attendance information the greeting
does not need.

## Verification

`IntegrationEventRules.Completion_CarriesOnlyTheSessionIdentifier` checks the completion
contract. Adding a public `Attendance` property to `TrainingSessionCompletedIntegrationEvent`
made the rule fail. The recipient and wording tests are listed under NOT-29 in the
[notification rules](../functional/scheduling-rules.md#13-notices-to-participants-and-the-trainer).
