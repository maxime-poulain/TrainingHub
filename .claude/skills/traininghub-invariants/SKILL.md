---
name: traininghub-invariants
description: Analyze a TrainingHub business invariant across state transitions, concurrent requests, event consumers and retries. Use for quotas, capacity, time limits, ownership, cancellation and cross-aggregate consistency.
---
# Test a rule against the operations that can break it

1. Read the functional row, its status, amendments, examples and tests. State the invariant in
   business language and identify the party authorized to change it. Separate an open question
   from a defect in an implemented rule.
2. List every writer, including administrative actions, account erasure, transfers, workers,
   retries and indirect changes. For each relevant writer record the initial state, decision,
   state after success, state after refusal and facts staged for delivery.
3. Try a short sequence of individually legal changes. Test just below, exactly at and just
   above each boundary. Supply one instant to every participant in a time-dependent decision.
   For delayed work, replay both orders around the same business deadline. For example, with
   two confirmed participants at a minimum of two, withdraw one just after closing. Run the
   worker before the withdrawal, then repeat from the same setup with the worker last.
   Compare status, verdict, occupied seats, calendar commitments and notices (MIN-03 to MIN-07).
   Check a withdrawal just before closing as a control. For a report on existing code, trace
   the actual guards before describing the expected result.
4. For a shared resource, interleave two readers and two commits. Identify the exact row,
   constraint or transaction that enforces the rule. Two inserts can both pass a quota check even
   when each new row has its own version. Test races with independent SQL Server contexts and a
   synchronization point. In-memory EF tests alone cannot establish database behavior.
5. Check what happens if a handler fails, a lease expires or a fact arrives twice. Keep
   transactional reactions local. Verify which effects must tolerate repeated delivery.
6. Report the rule ID, shortest counterexample, expected and actual outcomes, evidence,
   unresolved business choice and smallest regression test. Mark unexecuted scenarios as risks.
   Propose a new aggregate only when it has a clear consistency boundary and business meaning.
