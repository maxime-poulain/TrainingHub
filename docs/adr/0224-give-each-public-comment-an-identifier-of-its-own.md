# 0224 — Give each public comment an identifier of its own

- **Status:** Accepted
- **Amends:** [0223](0223-publish-the-reviews-without-saying-who-when-or-how-many.md)
- **Date:** 2026-12-26

## Context

[ADR 0223](0223-publish-the-reviews-without-saying-who-when-or-how-many.md) publishes a comment as its text alone. It
left the identifier out because an answer holds a comment on the trainer and one on the training. The identifier of that
answer, read on both pages, would tie the two together.

[ADR 0222](0222-remove-the-whole-answer-and-count-it-as-a-warning.md) lets anybody report a comment at
`POST /CommentReport/{commentId}`. `FeedbackAnswer` already names each of its comments with a `FeedbackCommentId`. The
public pages never told it, so a reader had no way to report what they were reading
([#471](https://github.com/maxime-poulain/TrainingHub/issues/471)).

## Decision

**Each public comment comes with an identifier of its own, which names that comment alone and says nothing of the answer
it belongs to.**

- **`PublicCommentDto` and `PublicCommentHttpResponse` hold `CommentId` and `Text`.** The page of a trainer reads
  `FeedbackAnswer.TrainerCommentId` and the page of a training `TrainingCommentId`. The identifiers of the answer, of its
  report and of the enrollment stay out.
- **It is drawn at random.** `FeedbackCommentId.Generate` holds no instant and no order, so two comments of one answer
  look as unrelated as any other two.
- **Everything else ADR 0223 leaves out stays out:** who wrote, when, about which session and with how many stars.
- **It is there to report the comment.** No address reads a comment by its identifier.

## Consequences

- **A reader reports the very comment they read.** Its place on the page may change between the reading and the report.
- **Whoever keeps copies of a page can tell that a text was changed.** The identifier stays when its author rewrites the
  comment. The place it keeps in the order already told as much.
- **A script can report every comment of a page.** The window of the proxy bounds one visitor to ten in fifteen minutes,
  and a comment waits once however many people report it (ADR 0222).

## Alternatives considered

**Publish no identifier, as ADR 0223 decided.** Nothing more can ever be compared. Rejected: a report has to name one
comment, and until then only a caller who already knew its identifier could send one.

**Report the place of the comment, by its subject, page and rank.** The response would not change. Rejected: a comment
written meanwhile moves the others down, and the report would reach somebody else's.

**Report the text.** It needs no identifier either. Rejected: two participants can write the same words, and the server
would have to search the comments for a text anybody may send.

**Publish the identifier of the answer.** It exists already. Rejected for the reason ADR 0223 gives: it ties what one
participant wrote about the trainer to what they wrote about the training.

## Verification

`FeedbackRules.ThePublicReviews_TellNothingAboutAnAnswerButItsText` lists what the public DTOs and contracts may hold,
`CommentId` included. It was made to fail by adding the identifier of the answer to `PublicCommentDto`.

`ReviewApplicationServiceTests.ASingleAnswer_IsReadAtOnce_OnBothPages` and its twin in `ReviewHandlerTests` compare the
identifiers with those of the two comments.
`AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` reads them on both pages over
HTTP, finds them different, and reports with them on each host.
