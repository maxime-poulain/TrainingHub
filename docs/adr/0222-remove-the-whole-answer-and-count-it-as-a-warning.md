# 0222 — Remove the whole answer and count it as a warning

- **Status:** Accepted — amended by [0225](0225-count-warnings-for-ninety-days-on-one-row-per-member.md): a warning counts for 90 days on a right to answer of its own, the third active one suspends stars and comments for 90 days, and a removed answer keeps its author no longer than the others
- **Amends:** [0062](0062-let-the-proxy-forward-one-family-of-paths-without-a-token.md), [0220](0220-keep-the-author-of-every-answer-and-never-show-them.md)
- **Date:** 2026-12-26

## Context

Visitors will read the comments that participants leave on a trainer and on a training
([#471](https://github.com/maxime-poulain/TrainingHub/issues/471)). One of them can be insulting or discriminatory.
`FeedbackAnswer` names its author (ADR 0220), but nobody can report a comment, remove one or look for who wrote it.

The owner decided what follows from a removal. The two ratings leave with the comments. The author receives a warning by
email, and the third one takes their right to comment away without touching their account. The author can no longer delete
what the administration has removed. Only insulting or discriminatory words are a ground, never a low rating.

## Decision

**The administration removes the whole answer: it leaves the answers and is kept apart as one warning to its author.**

- **The removed answer is another aggregate.** `RemovedAnswer.Replace` copies both reviews, the author and the ground, and
  the same save deletes the `FeedbackAnswer`. An average or a page of comments reads the answers that remain, and has
  nothing to exclude. The author finds nothing left to change or delete.
- **One answer is one warning.** Both of its comments may be at fault. The warnings of a member are their removed answers,
  numbered by `WarningNumber`. A unique index on the author and the number refuses the second of two removals that counted
  the same warnings. `RemovedAnswer.AllowsComments` says no from the third one on, and `FeedbackAnswer` then takes stars
  alone.
- **Anybody reports, and leaves no trace.** `POST /CommentReport/{commentId}` asks for no account, records neither who
  reported nor from where, and answers the same when the comment already waits. The proxy forwards it without a session,
  the first write it forwards that way, and lets each visitor report ten comments in fifteen minutes. A comment has an
  identifier of its own, so its readers never learn that of the answer or of the enrollment.
- **The comment stays readable until an administrator decides.** They keep it or remove its answer, on the version they
  read. A comment they kept is not reported again until its author rewrites it.
- **Whoever wrote a removed answer is read for that member alone and for a search an administrator records first, and for
  nothing else.** `AuthorSearch` holds the administrator, the instant and a reason of 1 to 500 characters, and never whom it
  found. `IFoundAuthorQuery` asks for the search and for whoever made it. It answers a member ID, no name. The fact of a
  removal carries the identifier of the removed answer, and the consumer that sends the warning reads the author when it
  writes.
- **A warning lives as long as the account.** Erasing the account deletes the removed answers with the others. When cleanup
  unlinks an enrollment (RET-04), a removed answer forgets its session and its enrollment and keeps its author. Otherwise
  the warnings would run out with time.

## Consequences

- **A fair comment can disappear with an insulting one.** An insult about the trainer takes away the stars and the comment
  on the training. The administrator reads both before deciding.
- **A member whose answer was removed says nothing more about that session.** Its enrollment gives no second answer, not
  even stars, and no reminder asks for one.
- **An author who deletes the answer before the decision receives no warning.** Nothing is left to decide or to find. ADR
  0220 accepted it, and the owner kept it.
- **The administration keeps insulting words.** It has to be able to account for a warning. Nothing publishes them, and the
  account takes them with it.
- **A member ID stays longer than under RET-04 for whoever was warned.** It leads to no session and no enrollment.
- **An answer sent at the instant of the third warning may keep its comment.** Nothing locks a member for it. That comment
  can be reported like any other.
- **There is no way back.** No use case gives the right to comment back, and a warning does not expire
  ([OPEN-73](../functional/scheduling-rules.md#open-questions)).
- **An anonymous report can be abused.** The window of the proxy bounds one visitor, and a comment waits once however many
  people report it. An administrator reads each one all the same.

## Alternatives considered

**Mark the answer as removed and keep it in place.** One table and no copy. Rejected: every average, every page of comments,
the form of its author and the reminder would each have to exclude it, and the first one to forget would publish an insult.

**Remove the reported comment alone.** The stars and the other comment are not at fault. Rejected by the owner: the ratings
of an answer that insults are not kept either.

**Take the right to comment away at the first removal**, as the issue first said. It is simpler to build. Rejected by the
owner, who prefers to warn twice.

**Count the warnings on the account.** One number is quicker to read. Rejected: Identity knows nothing of surveys, and a
number says neither what was removed nor when. The removed answers already hold both.

**Require an account to report.** It would discourage abuse. Rejected: visitors read the comments, and the platform would
have to keep who reported whom.

**Show the author beside the report.** An administrator saves a step. Rejected: nobody would know who looked, nor why.

## Verification

`FeedbackRules` holds the way to the author, and four of its rules failed on changes that compile, then passed once they
were undone. `OnlyTheWarningAndTheRecordedSearch_ReadWhoWroteARemovedAnswer` caught a filter on `removed.Author` in
`CommentReportQuery`. `TheAuthorOfARemovedAnswer_IsAskedForThroughASearchAndWhoeverMadeIt` caught a
`GetByReportAsync` added to `IFoundAuthorQuery`. `NoReadOfASurvey_NamesAParticipant` caught a `MemberId` on
`CommentReportDto`, and `TheRemovalOfAnAnswer_IsAnnouncedWithoutItsAuthor` an `AuthorId` on the fact.

`FeedbackSurveyPersistenceTests` runs the races on SQL Server: two decisions on one report, a removal against a deletion,
two reports of one comment, and two removals for one member. `CommentModerationMigrationTests` proves that every comment
written before can be reported on its own.
