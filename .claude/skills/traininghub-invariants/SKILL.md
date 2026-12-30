---
name: traininghub-invariants
description: Stress-tests a TrainingHub business invariant against every operation that can break it, meaning sequences of legal transitions, exact time boundaries, concurrent requests, background workers, outbox retries, duplicate delivery, administrative actions and account erasure. Use for quotas, capacity and seats, enrollment deadlines and minimum participants, ownership, cancellation, withholding, transfers and any rule spanning aggregates or contexts; when asked whether a rule can be bypassed, raced or replayed; or when reviewing a fix for such a defect.
---

# Test a rule against the operations that can break it

An invariant is only as strong as the weakest path that writes its state. Most real defects here are
not a broken guard but a sequence of individually legal changes, a worker that observes a deadline
late, or two commits that both pass the same check. Find the shortest such counterexample, and keep
what you reproduced separate from what you only suspect.

## Workflow

Copy this checklist and tick it as you go:

```
Invariant analysis:
- [ ] 1. Rule stated in business language, with its ID and status
- [ ] 2. Every writer listed with its before and after states
- [ ] 3. Sequences and boundaries tried
- [ ] 4. Concurrency traced to the row, constraint or transaction that enforces it
- [ ] 5. Failure, retry and duplicate delivery checked
- [ ] 6. Report written, reproduced defects separated from risks
```

1. **State the rule.** Find the [authoritative rule](../../../docs/conventions/README.md)
   and trace it through chapters 08 and 10 where available. Read its status, amendments, examples and
   cited tests. State the invariant in business language using the glossary terms, and name the party
   allowed to change it. If the rule is still open or two rules conflict, stop and give a concrete
   example of the missing business decision instead of choosing a policy.
2. **List every writer.** Include administrative actions, account erasure, transfers, workers,
   settlement, retries and reactions to domain or integration events. For each one, record:

   | Writer | Initial state | Decision | State after success | State after refusal | Facts staged |
   |---|---|---|---|---|---|

3. **Try sequences and boundaries.** Combine short sequences of individually legal changes. Test just
   below, exactly at and just above each limit. Hand one instant to every participant in a
   time-dependent decision. For delayed work, replay both orders around the same business deadline:
   the worker before the change, then the worker after it, from the same setup. For a report on
   existing code, trace the actual guards before describing the expected result.
4. **Trace concurrency to its enforcer.** Interleave two readers and two commits. Name the exact row,
   unique index or transaction that settles the race. Two inserts can both pass a quota check even when
   each new row carries its own version, because nothing they share changed. A rule that must hold
   under concurrency is held by state on one root row or by an index in the model (ADR 0099, ADR 0115).
   SQLite and in-memory tests cannot establish database behavior.
5. **Check failure and delivery.** Ask what happens when a handler fails, a lease expires or a fact
   arrives twice. Domain reactions stay inside the transaction. Integration facts are delivered at
   least once, so their consumers must tolerate a repeat.
6. **Report** with the template below. Propose a new aggregate only when it has a clear consistency
   boundary and a business meaning.

## Where the proof goes

| Claim | Test project |
|---|---|
| A sequence or a time boundary | The domain test project of the owning context |
| A use case refuses without saving | The Application Service and CQRS handler test projects of both stacks |
| A race, a row version or a unique index | `tests/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests`, with independent SQL Server contexts and a synchronization point |
| An HTTP outcome | `tests/Catalog/TrainingHub.Shared.Catalog.Api.TestKit`, run by both hosts |

A regression test must fail against the defective code before it passes against the fix.

## Report template

```markdown
**Rule:** <ID>, <invariant in business language>, <status>
**Counterexample:** <shortest sequence, with instants and actors>
**Expected:** <state, verdict, seats, commitments, notices>
**Actual:** <observed or traced outcome, with file and line>
**Evidence:** reproduced by <test> | traced in code only | not executed (risk)
**Open business choice:** <question for the owner, or none>
**Smallest regression test:** <project, name, setup, assertion>
```

## Worked example: a withdrawal around the enrollment close

Take a session with two confirmed participants and a minimum of two (MIN-03 to MIN-07). One
participant withdraws just after the enrollment closes. Run the settlement worker before the
withdrawal, then repeat from the same setup with the worker last. Compare the session's status and
verdict, the occupied seats, the trainer's calendar commitments and the notices staged in both runs.
Repeat with a withdrawal just before the close as a control. Any difference between the two orders
is a defect or an open business choice, and the report says which.
