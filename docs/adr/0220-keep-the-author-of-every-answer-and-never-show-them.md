# 0220 — Keep the author of every answer and never show them

- **Status:** Accepted — amended by [0222](0222-remove-the-whole-answer-and-count-it-as-a-warning.md): the administration's search exists, for a removed answer alone, and an author can neither change nor delete an answer the administration removed, which keeps their account ID as long as the account; amended by [0225](0225-count-warnings-for-ninety-days-on-one-row-per-member.md): a removed answer forgets its author with its enrollment, like the others, and its author can neither answer nor change an answer while three warnings suspend them
- **Supersedes:** [0204](0204-add-up-anonymous-answers-and-never-store-one.md)
- **Amends:** [0180](0180-thank-participants-when-a-session-completes.md)
- **Date:** 2026-12-25

## Context

ADR 0204 adds up the answers to a survey and forbids storing one. Nobody can match an answer to its
author, and nobody can correct, remove or erase one either.

[Issue #471](https://github.com/maxime-poulain/TrainingHub/issues/471) makes these answers a public
review. Participants rate the trainer and the training apart, each with a comment, and visitors will
read both. A public comment can be insulting, so it has to be found, removed and answered for. Its
author may change their mind, delete it or erase their account. A total allows none of this.

## Decision

**Each answer is stored with the member ID of its author, and no response, message or event ever
names that author to the public, the trainer or another participant.**

- **The author stays inside the aggregate.** `FeedbackAnswer.Author` is a `UserId` that the domain, its
  repository and its EF Core configuration read. No DTO, HTTP contract, event or email carries it.
  Answering raises no event, because the event would say who answered and when.
- **Only the administration will reach it**, through a search that records who asked and why. This change
  does not build that search. Until it exists, no use case answers the question.
- **Answers live in Scheduling.** It owns the survey, the attendance that gives the right to answer and
  the enrollment that answers. The Catalog would have to be told all three.
- **An answer is an aggregate of its own.** No rule spans two answers, so two participants never collide,
  and a comment can later be reported and removed alone. A unique index on `EnrollmentId` holds each
  participant to one answer.
- **An answer counts as soon as it is written.** The owner decided that it waits neither for the closing nor
  for other answers, and refused a minimum number of them. The trainer and the administration read the
  averages from the first answer, while the survey is still open.
- **An answer goes with its account.** Erasing the account deletes its answers. When cleanup unlinks an
  enrollment from its participant (RET-04, [ADR 0184](0184-unlink-a-participant-31-days-after-the-operational-window.md)),
  the same save unlinks the answer from its author. Otherwise the answer would lead back to the account.
- **What ADR 0204 decided about the life of a survey still holds.** There is one per completed session.
  `AttendanceSettlement` opens it in the save that completes the session, and it closes fourteen days
  later. From then on an answer is neither given nor changed, and its author can still delete it. The
  completion fact carries the session identifier alone. Its consumer asks Scheduling whom to invite, and
  the thank-you carries the invitation.

## Consequences

- **Anonymity becomes a promise of the product.** It was a guarantee of the database. Whoever can read the
  database, or one of its backups, can read who wrote what. The access log of the host says who called the
  address of an answer and when, without the stars or the comment.
- **A trainer can guess, and immediacy makes it easier.** They know who attended, and they see an average move
  right after an answer. The first average is one person's ratings. Two readings around a later answer, a
  change or a deletion can give those ratings too, and the moment suggests who sent them. The owner accepts
  this cost, and the form says it before sending.
- **The author is kept as long as their enrollment names them.** RET-04 unlinks both, 31 days after the 24-month
  window, and only where the deployment has turned cleanup on. No shorter period was asked for.
- **Whoever deletes their answer in time is no longer found.** The row is gone, and with it the only trace the
  database keeps of who wrote an offensive comment. The owner accepts this: a participant may always take back what they wrote.
- **The totals collected under ADR 0204 are dropped.** Those participants were promised that only averages would
  be read and that nobody could be matched to an answer. Their totals name no author, so none could ever be
  changed or erased. The surveys shipped on 2026-12-22 and showed nothing for fourteen days, so no average
  could be read before 2027-01-05. Whoever answered a survey that is still open can answer it again.

## Alternatives considered

**Keep the totals.** Nobody can be exposed by what is not stored. Rejected: a public comment that cannot be
removed, corrected or traced cannot be published.

**Encrypt the author.** A copy of the database alone would name nobody. Rejected: the application needs the
author to show, change, delete and erase an answer, so it holds the key. Whoever operates it has both.

**Require a minimum number of answers.** It makes guessing harder, and ADR 0204 asked for five. Rejected by the
owner: few participants answer, so most sessions would never show anything.

**Publish the answers of a session together at the closing.** Nobody could tie an answer to the day it was sent,
and ADR 0204 already waited fourteen days. Rejected: the owner prefers that an opinion be read at once, and one
rule fewer to build and to explain.

**Make answers entities of the survey.** One root would hold them all. Rejected: the survey's version would refuse
one of two participants who answer at once, for a rule that does not exist, and every change would load every
answer.

## Verification

`FeedbackRules.OnlyTheAnswerAndItsRepository_ReadWhoGaveIt` reads the compiled calls to `FeedbackAnswer.Author`.
`FeedbackRules.NoReadOfASurvey_NamesAParticipant` reads the members of the DTOs and HTTP contracts of feedback.
`FeedbackRules.NoEvent_TellsThatSomebodyAnswered` reads the names of the events.

Each rule failed on a change that compiles, and passed once it was undone: a CQRS query that compared
`answer.Author` with the caller, a `LastAuthorId` added to `SessionFeedbackDto`, and a `FeedbackGivenDomainEvent`
beside the aggregate. The first rule also reads the properties a query names, so a LINQ filter counts as a reader.

`FeedbackAnswerMigrationTests.AnOpenSurvey_KeepsItsDeadline_AndLosesItsTotals` proves on SQL Server that an open
survey survives the migration without its totals.
