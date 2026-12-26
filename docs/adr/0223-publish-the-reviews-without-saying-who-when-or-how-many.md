# 0223 — Publish the reviews without saying who, when or how many

- **Status:** Accepted — amended by [0224](0224-give-each-public-comment-an-identifier-of-its-own.md): each comment comes with an identifier of its own, so that it can be reported
- **Amends:** [0062](0062-let-the-proxy-forward-one-family-of-paths-without-a-token.md)
- **Date:** 2026-12-26

## Context

[ADR 0220](0220-keep-the-author-of-every-answer-and-never-show-them.md) stores each answer to a survey, with stars
and a comment about the trainer and about the training. Their trainer and the administration read averages.
[Issue #471](https://github.com/maxime-poulain/TrainingHub/issues/471) asks for more: whoever chooses a training reads
what earlier participants thought of it, on its public page and on the trainer's.

The answers belong to Scheduling, and the two pages to the Catalog. A trainer knows who attended each session, so any
detail beside a comment helps them tell who wrote it.

## Decision

**Anybody reads the average of the ratings with a range, and the comments one page at a time, on the public page of
the training or of the trainer they are about. Nothing there says who wrote, when, about which session, or with how
many stars.**

- **The average comes with a range, never with a number of ratings:** fewer than 5, 5 or more, 20 or more, 100 or
  more. Next to the average, an exact number would give away the stars of the last answer. `PublicRating` holds
  both, and does not exist before the first rating.
- **A comment is its text alone.** They are read five at a time, the latest first. A changed comment keeps its place.
  No identifier is published either. One answer holds a comment on the training and one on the trainer, and its
  identifier would tie the two together across both pages.
- **Scheduling serves them itself**, at `/Review/trainings/{id}` and `/Review/trainers/{id}`, beside the sessions it
  offers ([ADR 0128](0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)).
  `/api/Review/**` joins the paths the proxy forwards without a session.
- **Reviews appear and disappear with the page they are on.** Both use cases ask the Catalog first, through
  `ITrainingOfferQuery` and `ITrainerPublicPageQuery`, and answer 404 without a public page. Nothing is stored when a
  trainer is suspended or a training withheld, so the reviews come back with the page.
- **A rating follows the session it is about.** A session never changes its training nor its trainer. A training that
  moves to another trainer keeps its ratings, and its former trainer keeps theirs.
- **Which ratings and comments are public, and in which order, is defined once for both stacks**, in
  `PublishedReviews`. The repository of the layered stack and the query handlers of the CQRS stack both read it.
- **The page asks for the reviews once it is interactive**, not while the server prepares it. A comment its author
  deletes is then in no copy a search engine kept.

## Consequences

- **One rating is one person's stars.** The first average is the rating of the first participant to answer, now in
  public. The owner refused a minimum number of ratings (ADR 0220) and accepts this. The survey says before sending
  that a trainer can guess in a small group.
- **The order and the moment still help a guess.** The latest comment comes first and appears as soon as it is
  written, so somebody who watches the page sees when it arrived.
- **The pages of comments tell how many comments there are.** Numbered pages need it. It is a lower bound of the
  number of ratings, since a comment is optional.
- **Search engines do not read the reviews.** Whoever reads the page without JavaScript does not either.
- **Reporting a comment is another part of #471.** These pages work without it, so the two can be merged in either
  order. The issue wants reporting first, because until then only its author can take an insulting comment back.
  These pages read nothing but the answers that exist, so one that is removed leaves them at once.
- **A trainer's reviews wait for the search index.** Their page is served from the index, updated moments after the
  change, and the reviews ask the same source. A training's reviews follow its offer at once.
- **The averages are added up on each read**, with one grouping for the rating and two queries for the page of
  comments. A stored total would be faster, and would have to follow each change, deletion and erasure.

## Alternatives considered

**Show the exact number of ratings.** Most sites do. Rejected: an average of 4.0 from 3 ratings that becomes 4.3
from 4 says that the last participant gave 5 stars, and their trainer knows who answered last.

**Wait for a minimum number of ratings.** It protects the first participants. Rejected by the owner: few participants
answer, so most trainings would show nothing.

**Show the date, the session or the stars beside each comment.** It helps a reader judge a comment. Rejected: each one
narrows down who wrote it, and in a small session leaves one person.

**Copy the averages and comments into the Catalog through the outbox.** The Catalog would serve its pages alone. Rejected:
a deleted or erased comment would stay public until the copy followed, and every deletion would have two places to reach.

**Render the reviews on the server.** The first paint would hold them and search engines would index them. Rejected:
their copies would keep a comment its author has deleted.

## Verification

`FeedbackRules.ThePublicReviews_TellNothingAboutAnAnswerButItsText` lists what the public DTOs and contracts may hold.
`FeedbackRules.ThePublicReviews_AreDefinedOnce_ForBothStacks` reads the compiled calls to `PublishedReviews`.
`AnonymousAccessRules.TheProxysAnonymousPaths_AreExactlyTheApisAnonymousControllers` holds the proxy to the
controllers that answer without a token.

The first two failed on a change that compiles, and passed once it was undone: a `GivenAt` added to
`PublicCommentDto`, and a CQRS handler that selected and ordered the comments itself.

`AttendanceTest.TheReviews_AreReadByAnybody_AsLongAsThePageIsPublic` reads both addresses over HTTP on each host,
through a suspension and back.
