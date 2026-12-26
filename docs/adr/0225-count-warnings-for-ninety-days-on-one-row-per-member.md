# 0225 — Count warnings for ninety days on one row per member

- **Status:** Accepted
- **Amends:** [0220](0220-keep-the-author-of-every-answer-and-never-show-them.md), [0222](0222-remove-the-whole-answer-and-count-it-as-a-warning.md)
- **Date:** 2026-12-26

## Context

ADR 0222 counts warnings for life. A removed answer is the warning, `WarningNumber` is its rank among the removed answers of
its author, and the third one ends the right to comment for good. Those answers keep their author as long as the account, or
the count would drop.

The owner changed what a warning costs ([#482](https://github.com/maxime-poulain/TrainingHub/issues/482)). It counts for
90 × 24 hours. The third one active suspends stars and comments for 90 × 24 hours, whenever the earlier warnings end. A removal
during a suspension gives no warning, then or later. At the end the member answers again without anybody doing anything.
A removed answer keeps its author no longer than any other answer.

The model of ADR 0222 cannot say this. Whether a removal gave a warning depends on the removals before it, so a count of
recent rows gives a wrong answer after a suspension. Its unique index on the author and the number also refuses a second
“warning 1” once the first has expired. And a warning has to outlive the author of its answer, whom cleanup may forget the
day after the removal.

## Decision

**What counts against a member is kept on one feedback right, whose version settles two removals at once and which is read for
that member alone.**

- **`FeedbackRight` is an aggregate of its own, under the identifier of the account.** It holds the active warnings, each with
  the instant of its decision and its ground, and the end of the suspension. It exists for a warned member alone. Without a
  row nothing counts against somebody.
- **A removal warns in its own save.** `CommentModerationChange` replaces the answer, then calls `FeedbackRight.Warn`, which
  reads the instant and the ground of the `RemovedAnswer`. The third active warning sets the end of the suspension. During
  a suspension the call changes nothing.
- **Two removals for one member cannot count the same warnings.** The row version refuses the second, and the primary key does
  when neither found a row. The refused administrator decides again, on what the first one left.
- **Time alone ends a warning and a suspension.** Every question takes the present instant and leaves out what ended at or
  before it. No stored state says that somebody is suspended, and no worker has to run for the right to come back.
- **`FeedbackAnswer` refuses a new answer and a change while the right is suspended**, stars included, with
  `FeedbackAnswer.Suspended`. Reading and deleting stay open to the author.
- **What has ended is erased by the next nightly cleanup, in every mode.** The row goes with its last warning. Report-only mode
  and a hold protect participant records, and an ended warning is none (RET-07).
- **A removed answer forgets its author when its enrollment is unlinked**, like the answers nobody removed (RET-04). The
  warning stays on the right to answer until its own end, and names neither the answer nor its session.
- **An answer unlinked while its warning may still count is deleted whole.** The warning holds the instant of the removal,
  and so did the removed answer, which would lead to the member all the same. `FeedbackRight.MayCount` tells until when, and
  the nightly pass erases the ended warnings before it unlinks anything. The row of the right carries no audit stamp: its
  first save happened at the instant of a removal, and would outlive the warning.
- **The member reads their own warnings at `GET /FeedbackRight`,** with their grounds and their ends, and never the words that
  were removed. The address takes no identifier. No administrator reads how many warnings an author has.
- **The email says what the decision cost.** Its consumer reads the right to answer as it stood at the instant of the removal,
  so the fact still carries the removed answer alone.

## Consequences

- **A member warned again and again looks like one warned for the first time,** once their warnings have ended. The owner chose
  it.
- **No warning leads to an answer that forgot its author.** The owner asked for it. It costs the administration the comment
  and the trace of its decision, for an answer removed in the 90 days before cleanup unlinks its enrollment, which is more
  than 22 months after the end of the session. The searches recorded for it stay, as after the erasure of an account.
- **An answer handled at the very instant of the third decision may be recorded,** as ADR 0222 already accepted. Nothing locks
  the right to answer while a survey is answered.
- **An email delivered after the row was erased says less.** It names the removed comment and says that the answer is gone, and
  leaves out a warning that no longer counts.
- **Registering again starts from nothing.** The right to answer goes with the erased account (ERA-06).
- **The migration replays the removals already decided, in their order, and cannot be undone whole.** No period starts at
  the deployment. It forgets the authors whose enrollment was unlinked, and deletes their answers whose warning still
  counts. Its `Down` numbers the removals that still have an author, and restores neither the others nor the ends.

## Alternatives considered

**Keep the removed answer as the warning, and count those of the last 90 days.** Nothing new is stored. Rejected: a removal
during a suspension would count once the suspension is over, and the count would stop when cleanup forgets the author.

**Store the outcome on `RemovedAnswer`,** as an end of the warning and an end of the suspension. One table less. Rejected: two
removals at once share no row, so both could read two warnings. The removed answer would also have to keep its author as long as
the warning, and would hold a past warning for as long as the administration keeps it.

**Keep the warning number and its unique index.** It settles the race today. Rejected: numbers start again after 90 days,
so the index would refuse an honest removal.

**Record that a member is suspended, and let a worker lift it.** One flag is quicker to read. Rejected: the right would come
back when the worker runs, not at the instant the member was told.

**Store on the warning which answer it comes from.** The email and an administrator could follow it. Rejected: after cleanup it
would lead from the removed answer back to its author.

**Forget only the instant of the decision with the author.** The administration would keep the comment. Rejected: the report
keeps its own instant and its ground, and with few removals these still point to one warning.

**Keep the author until the warning has ended.** Nothing would be deleted early. Rejected: the owner wants a removed answer to
keep its author no longer than any other.

**Carry the outcome in the fact of the removal.** Its consumer would read one row less. Rejected: the fact would say how many
warnings the author of a comment has, and stay in the outbox for 14 days.

## Verification

`WhatCountsAgainstAMember_IsReadForThemAlone` reads every call to the four questions `FeedbackRight` answers. It was made to
fail by counting the active warnings of an author in `CommentReportQuery`, and passed once that was undone.
`OnlyTheAnswerAndItsRepository_ReadWhoGaveIt` and `OnlyTheWarningAndTheRecordedSearch_ReadWhoWroteARemovedAnswer` list the
new readers of an author.

`FeedbackRightTests` proves the instants, one tick before and at each end. `FeedbackSurveyPersistenceTests` runs two removals
for one member at once on SQL Server, without a row and with one. `FeedbackRightMigrationTests` replays earlier removals there.
`ParticipantRetentionWorkerTests` unlinks a removed answer one millisecond before the end of its warning and at that end, and
`FeedbackRightStorageTests` reads the columns of the row.
