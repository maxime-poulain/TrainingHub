---
name: traininghub-invariants
description: Analyze a TrainingHub business invariant across state transitions, concurrent requests, event consumers and retries. Use for quotas, capacity, time limits, ownership, cancellation and cross-aggregate consistency.
---

# Test a rule against the operations that can break it

A rule that holds inside one use case can still break across a sequence of them, between two
concurrent requests or when a delivery fails or repeats. Steps 3 to 5 walk those three ways.

## The method

1. **State the rule.** Read the functional row, its status, amendments, examples and tests.
   State the invariant in business language and identify the party authorized to change it.
   Separate an open question from a defect in an implemented rule.
2. **List every writer**, including administrative actions, account erasure, transfers, workers,
   retries and indirect changes. For each relevant writer record the initial state, decision,
   state after success, state after refusal and facts staged for delivery.
3. **Chain legal changes around each boundary.** Try a short sequence of individually legal
   changes. Test just below, exactly at and just above each boundary. Supply one instant to
   every participant in a time-dependent decision. For delayed work, replay both orders around
   the same business deadline. For example, with two confirmed participants at a minimum of two,
   withdraw one just after closing. Run the worker before the withdrawal, then repeat from the
   same setup with the worker last. Compare status, verdict, occupied seats, calendar
   commitments and notices (MIN-03 to MIN-07). Check a withdrawal just before closing as a
   control.
4. **Interleave two writers on a shared resource**, with two readers and two commits. Identify
   the exact row, constraint or transaction that enforces the rule. Two inserts can both pass a
   quota check even when each new row has its own version. The mechanisms in use and the suite
   that proves a race are in the "Concurrency and uniqueness" and "Tests" sections of
   `.claude/skills/traininghub-persistence/references/reads-and-writes.md`. Test races with
   independent SQL Server contexts and a synchronization point. In-memory EF tests alone cannot
   establish database behavior.
5. **Break the delivery.** Check what happens if a handler fails, a lease expires or a fact
   arrives twice. Keep transactional reactions local. Verify which effects must tolerate repeated
   delivery.

## The report

For a report on existing code, trace the actual guards before describing the expected result.
Give each finding in this order:

- **Rule.** Its functional ID and the invariant in business language.
- **Counterexample.** The shortest sequence of legal steps that breaks it, with the instants
  that matter.
- **Expected and actual outcomes.**
- **Evidence.** The guard, constraint or test you read or ran. Mark an unexecuted scenario as a
  risk.
- **Business choice.** The decision still missing, if any.
- **Regression test.** The smallest test that fails on the counterexample.

Propose a new aggregate only when it has a clear consistency boundary and business meaning.
