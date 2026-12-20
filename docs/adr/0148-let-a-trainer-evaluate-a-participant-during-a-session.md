# 0148 — Let a trainer evaluate a participant during a session

- **Status:** Accepted — amended by [0167](0167-evaluate-each-attendee-per-occurrence.md) for per-occurrence assessments. [0171](0171-read-participant-history-across-trainers.md) defines cross-trainer history.
- **Date:** 2026-12-18

## Context

The business has told participants that they are graded on their follow-up. The trainer is the only
one who sees a participant at work, and what they see does not wait for the end: a participant who
disturbs the second day of three is a fact on the second day. The trainer writes it down then, and
has twenty-four hours after the session's last day to close what they wrote. It is one evaluation
for the session, never one for each occurrence: the sheets of ADR 0145 hold the days, and the
evaluation holds the person.

The business wants the next trainer to know, whoever the participant is. Every trainer reads what a
colleague recorded about any member, and the colleague's name stays on it, so that a reader knows
who wrote what. The business has said that the confidentiality of one trainer's notes toward another
does not matter for this project, and that an administrator may not read them.

A session is private to its trainer (ADR 0122), a participant is a `UserId` (ADR 0127), a person's
name is read where the account stores it and never copied (USR-14), and an enrollment is kept as
history even when it ends (ENR-14, ENR-20).

## Decision

**A trainer writes one evaluation of each participant of their session, a grade, a comment and the
motives that apply, from the session's first day until twenty-four hours after its last day ends,
when it becomes final, and every trainer reads, under the name of the trainer who wrote it, the
evaluations and the refusals recorded about any member who has enrolled, found by name, while no
participant and no administrator reads any.**

- **One `SessionEvaluation` per enrollment**, written by the session's trainer, never for an
  occurrence. It holds a grade, a comment and any motives of `ConductMotive` (ADR 0147) that apply,
  at least one of the three, so that one list of reasons serves the evaluation and the refusal.
- **It is open from the instant the session's first occurrence starts until its last occurrence has
  ended and twenty-four hours have passed.** The session's trainer writes it and amends it as often
  as they like in that window, whatever the outcomes of the days (ADR 0145). Then it is final: nobody
  writes or amends it. The close is the clock: no trainer gesture and no worker closes it, and the
  domain is handed the present instant (ADR 0113).
- **An entry is read at once, and counts at once.** As soon as it is saved, every trainer reads it,
  marked as provisional while the window is open, and it counts toward the negative record that
  warns a trainer (ADR 0147). "Provisional" is read from the clock, not a state.
- **Only an enrollment that holds its seat is evaluated.** A `Withdrawn`, `Canceled` or `Refused`
  enrollment is not written to, and a canceled session is not written to afterward. An entry
  already written stays, as history does.
- **The history is what a trainer reads of a member.** It holds every evaluation and every refusal,
  motive included (ADR 0147), that any trainer recorded about that person. **Each entry names the
  trainer who wrote it, by first and last name, and the training it was written for.** The name is
  read from the account when the history is shown and never copied onto the entry (USR-14). The
  history holds no mark of an attendance sheet, which stay with their trainer (ADR 0146).
- **A trainer finds a member by name.** The search runs over the members who have enrolled at least
  once in a session, whatever became of the enrollment, and never over an account that has not. It
  answers a person, and the trainer opens their history from there or from the alert (ADR 0147).
- **The read of a history loads no session**: it reads by participant, like a read of a person's
  own enrollments, and it passes no ownership guard, so ADR 0122 is not amended. A session stays
  private to its trainer; what a trainer wrote about a person does not.
- **No participant reads an evaluation, and no administrator does.** No read of a participant
  carries a grade, a comment or a motive. No use case of the administrator's surface reads or writes
  an evaluation or a refusal.

## Consequences

- **The next trainer can know, about anyone and as early as it happened.** A trainer reads what
  colleagues recorded of a participant, including what a colleague wrote on the second day of a
  session still running, and decides on that (ADR 0147).
- **The history is signed.** A reader can ask the colleague who wrote an entry and weigh it by who
  wrote it, and a trainer who writes knows their name travels with it. An entry whose author's
  account was erased keeps its content and loses its name; how it is shown is left to the record
  that builds it.
- **A provisional entry can be wrong, and it is already read.** The trainer may amend it until the
  window closes, and what other trainers read changes with it. An alert already sent is not taken
  back.
- **A harsh or a mistaken evaluation follows a person to every trainer.** Neither the person nor an
  administrator can read it, contest it or remove it on the platform. How long it is kept, and what
  a person may obtain of it, are the questions of OPEN-15 and are not decided here.
- **Any trainer can look up any member who ever enrolled.** That is what the business asked for, and
  it exposes the members' names and records to every trainer, a trainer of a session they have never
  been near included.
- **The legal basis is outside the record.** Judging a person in notes that other professionals read
  and that the person cannot see touches the right of access, the accuracy of the data and the limits
  on decisions about a person. The business answers for it, and it should be settled by whoever
  answers for the protection of data before this is built.
- **It costs an aggregate, a use case to write an evaluation in both stacks, a history read and a
  search by name in both stacks, a port that answers a person's name across contexts (ADR 0116), a
  screen for the trainer and a migration.** The scale of the grade, the threshold under which it
  is negative, whether a final evaluation may be corrected and by whom, and whether it opens a
  certificate of success, are OPEN-24.

## Alternatives considered

**An evaluation internal to its author.** It was the first decision, and it asks the least of
everyone. Rejected by the business: the point of a record is that the next trainer reads it.

**An evaluation for each occurrence.** It would follow the sheets and catch a change over time.
Rejected: the business evaluates the person once for the session, and a note for each day would be
noise nobody reads. The trainer may still write on the second day; it is the same evaluation.

**An evaluation given only once the last day has ended.** It was this record's first wording, and
it keeps the evaluation whole. Rejected by the business: a participant who misbehaves on the second
day should be on record that day, and a trainer who sees it should not wait.

**An evaluation read only once it is final.** Colleagues would read settled judgments only.
Rejected by the business: it makes the second day of a session useless to everyone else until it
ends, and an alert could not warn of a participant whose last session is still running. The cost is
the provisional entry above.

**A closing gesture by the trainer.** The trainer would confirm the evaluation. Rejected: a trainer
who forgets leaves every entry provisional for good, and the business states the window as a
duration after the last day.

**An administrator who reads the evaluations.** The center would answer for a trainer who is gone.
Rejected by the business, and consistent with ADR 0146, where the administrator corrects a mark and
reads nothing else.

**An unsigned history.** A reader could not tell who wrote what, which protects the author. Rejected
by the business: the name of the trainer is part of the entry, and a reader asks the colleague.

**A history limited to the participants of one's own sessions.** It was this record's first wording:
no search, and a trainer reads only the people who hold a seat in a session of theirs. Rejected by
the business, which wants a trainer to read the history of any participant.

## Verification

None yet: this record is `Proposed`, which asks for no rule, and nothing builds the decision. The
record that builds it is `Accepted` with the rules that hold it, among them one that no use case of
the administrator's surface reads an evaluation, one that no read of a participant carries one, and
one that no history read names a session.
