# 0181 — Separate exclusion and correction authority

- **Status:** Accepted
- **Date:** 2026-12-20
- **Amends:** [0122](0122-decide-whose-session-it-is-in-the-use-case-and-answer-somebody-elses-as-not-found.md)

## Context

A trainer may end an enrollment in their own session. An administrator may do the
same across trainers and is the only person who can correct a mistake. Requiring
both policies on one endpoint would lock out both actors (ADR 0054). Letting the
browser choose the authority would allow a trainer to bypass ownership.

## Decision

Keep the active trainer and member policies on the trainer action. Check session
ownership or a confirmed replacement assignment before reading the enrollment. Authority
runs from the first assigned start through the gaps between assigned classes and stops
at the last assigned end. The caller cannot supply an assignment. The separate #256
workflow is responsible for writing the accepted colleague on each occurrence. Put center
decisions and corrections under the administrative base. Search by both names,
then review one participant's sessions without disclosing any other participants.

The API derives the caller's authority to act for the center from the authenticated
role (ADR 0051). Neither the command nor the HTTP body accepts a role, author,
decision time or reprimand count. Scheduling checks the enrollment, the session,
the decision maker and the time together (ENR-44 through ENR-48). No replacement
can act without a verified assignment under #256.

Keep the decision, previous reprimands and correction history on the enrollment.
Save both root versions in one transaction. Each participant read derives the
refund from the same effective exclusion and current delivery evidence (FIN-24).
No decision queues a participant notice. The center explains the grounds and justification
in an individual meeting, records handover and keeps evidence of any refusal and signature.
Staff record a witnessed paper or electronic signature. The original signed document stays
with the center. A timely signature can authorize a known amount. Expiry blocks payment
without extinguishing the entitlement. Calendar days follow Brussels time.

History exposes only the fact and date of an effective exclusion alongside the training
title for 12 months. It omits the decision maker, grounds, document and private observations.
At delivery the alert checks the decision again. A grade on the same enrollment and sitting
does not add a second concern. Correction removes the exclusion from future alerts.

## Consequences

The routes share one operation in each stack. Reading a staff case requires
separate mappings so neither private observations nor reprimands reach the
participant. Missing delivery evidence can be supplied later without creating
a second entitlement. The original decision survives an administrative correction.

The architecture test `ExclusionAndCorrection_RequireTheIntendedAuthority`
checks both controller pairs. The shared HTTP and domain tests exercise the
ownership, time, identity and correction rules.
