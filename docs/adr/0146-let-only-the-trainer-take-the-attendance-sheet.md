# 0146 — Let only the trainer take the attendance sheet

- **Status:** Accepted — amended by [0169](0169-correct-recorded-attendance-from-administration.md) for administrative corrections; amended by [0198](0198-let-an-accepted-review-supply-the-mark-nobody-recorded.md): an accepted review supplies a missing mark once the trainer's window has closed
- **Date:** 2026-12-18

## Context

ATT-04 says that the responsible trainer records and corrects attendance, and leaves open who else
may (OPEN-07). The model has three kinds of actor around a session, and each has a claim.

- **The trainer.** A session is private to its trainer (USR-10, ADR 0122), has exactly one, and
  never changes it (USR-07). A suspended trainer loses every write (USR-12).
- **An administrator.** The administration surface exists, behind `AdministratorPolicy`, and an
  administrator is the one who can answer for a trainer who cannot act any longer.
- **A participant.** The seats are theirs, and a mark about them is data about them. The business keeps the marks of a sheet to its trainer, and shows them to nobody they concern.

The business takes presence at the start of the day. In a training center the front desk does it,
and the trainer takes it where there is none. The platform has no center and no front desk, and a
trainer may teach in a room that has neither.

## Decision

**Only the trainer of a session takes and reads its attendance sheets; an administrator may
replace a recorded mark by another, and a participant neither reads nor writes any.**

- **The trainer takes and corrects the marks of their own sheets**, through the ownership guard: the
  sheet of another trainer is "not found" (ADR 0122). A suspended trainer takes none (ADR 0053), and
  the presumption of ADR 0145 stands for the days they could not attest.
- **An administrator replaces a recorded mark by another recorded mark, with a reason.** The
  correction keeps the previous mark, the new one, its author, its instant and its reason (ATT-05).
  An administrator never records a mark where none was, never changes an outcome, and never opens a
  sheet. The correction loads the sheet alone, never the session, so ADR 0122 is not amended.
- **A participant reads no mark and writes none.** No read of the participant carries a mark or an outcome,
  and no notice is sent when a mark is taken.
- **Nobody else takes a sheet.** There is no assistant, no front desk and no check-in by the
  participant.

## Consequences

- **A sheet nobody took stays unrecorded.** A day a suspended trainer never marked keeps every mark
  `NotRecorded`, because no administrator may invent a presence nobody saw. That cost is accepted on
  purpose, and the presumption keeps the session from waiting on it.
- **A mistake has a recourse** after the trainer's own window closes, whoever the trainer is and
  whatever became of their account.
- **The participant cannot see or contest a mark on the platform.** A disagreement goes to the
  trainer outside it. What a participant may obtain of the data held about them is a question of
  retention and access, not of a screen (OPEN-15).
- **The marks stay with their trainer.** The history other trainers read (ADR 0148) holds evaluations and
  refusals, never the marks of a sheet.
- **It adds an administrator's endpoint**, in both hosts and in the BFF, and a rule that no use case
  of that endpoint loads a session.
- **Which corrections the trainer may make, and until when, is still OPEN-08.** `Completed`
  (ADR 0145) is the natural limit and is not decided here.

## Alternatives considered

**The trainer alone.** The simplest, and the closest to ADR 0122. Rejected: a trainer who made a
mistake and was then suspended, or deleted, leaves a wrong mark with no recourse.

**A front desk or an assistant the trainer names for a session.** It is how a training center
works, and it spares the trainer a task at the start of the day. Rejected for now: the platform
models no center and no front desk, and a delegate is a new actor beside a session that has exactly
one trainer (USR-07). A model of centers would reopen it.

**The participant reads their own marks.** It is transparent and lets them contest a mark. Rejected:
the business keeps the marks of a sheet to its trainer.

**The participants mark themselves present.** It is independent evidence and takes work off the
trainer. Rejected: `Late` is the trainer's judgment, a remote participant has nothing to check in
against, and a code or a window would have to be designed for a mark that the trainer must confirm
anyway.

**An administrator who may also take a sheet the trainer never took.** It would close the case of
the unrecorded sheet. Rejected: it makes the platform assert a presence that nobody saw, which is
the one thing a mark must never be.

## Verification

None yet: this record is `Proposed`, which asks for no rule, and nothing builds the decision. The
record that builds it is `Accepted` with the rules that hold it, among them one that no use case of
the administrator's endpoint loads a `TrainingSession`.
