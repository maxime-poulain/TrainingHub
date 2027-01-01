# Participant data retention and negative records

Both APIs enforce operational deadlines under [#259](https://github.com/maxime-poulain/TrainingHub/issues/259).
Physical cleanup starts in report-only mode. An enrollment is unlinked from its participant
31 days after its 24-month operational window ([ADR 0184](../adr/0184-unlink-a-participant-31-days-after-the-operational-window.md)). What participants may access or contest
remains [open](scheduling-rules.md#open-questions) (OPEN-50).
The alert window follows the 12-month history limit (ENR-39).

## Two separate decisions

**OPEN-15** asked when Scheduling must stop keeping identifiable data for a particular purpose.
The owner settled it: 31 days after the 24-month window, unlink (RET-04).
**OPEN-25** is settled at 12 calendar months, measured from the source event. A financial dispute
may justify preserving evidence while the entry has already stopped influencing trainers.

| Data and purpose | Operational limit | Start of the period |
|---|---|---|
| Enrollment details and seat changes for session administration | 24 calendar months | Withdrawal, refusal, exclusion or cancellation time for an ended enrollment. For a confirmed enrollment, the last occurrence end or earlier session cancellation. |
| Attendance marks, review requests, appeals, decisions and correction history for attendance disputes | 24 calendar months | Scheduled end of the occurrence, or the interruption time if it ended early. |
| Observations, evaluations, all revisions, comments and conduct motives | 12 calendar months | Scheduled end of the occurrence, or the interruption time if it ended early. |
| Refusal motive and explanation (#244) | 12 calendar months | Time of refusal. |
| The enrollment's link to the participant's account, its discipline details and its prerequisites declaration (ENR-93) | 24 calendar months, then 31 days | The enrollment's own end, as for its details. |
| Practical accommodations asked for, and the consent that covers them (#362) | Until the request is withdrawn, or the enrollment or the session ends, whichever comes first. No window follows. | Not applicable. |
| The author of an answer to a survey (#471) | The deadline of the enrollment that answered, or until the author deletes the answer or erases their account. | The enrollment's own end, as for its link. |
| The author of an answer the administration removed (ENR-117) | The deadline of the enrollment that answered, or the erasure of the account, like any other author (ENR-119). | The enrollment's own end, as for its link. |
| The stars and comments of a removed answer (ENR-117) | None, unless its author erases their account while the answer still names them, or its enrollment is unlinked while its warning may still be active (ENR-119). Only the administration reads the comments. | Not applicable. |
| A warning, and the suspension three of them start (ENR-118) | 90 × 24 hours, or the erasure of the account. Erased by the next nightly review, in every mode (RET-07). | The decision that removed the answer. |
| A search for the author of a removed comment (ENR-121) | None. It names the administrator, never the author. | Not applicable. |
| The stars and comments of an answer to a survey (#471) | None, unless the author deletes the answer or erases their account before unlinking ([OPEN-70](scheduling-rules.md#settled-questions)). | Not applicable. |
| A waiting list request, with the account that made it (#420) | 12 calendar months, or until the member gets a seat, declines one, does not answer in time or leaves the list. | Start of the first occurrence of the session they waited for, or its former slot when none has a date (WAI-14). |
| Contribution to a negative record (#247) | 12 calendar months at most | Same starting point as the source evaluation, exclusion or refusal. |

For a rescheduled occurrence use its updated scheduled end (ATT-20). Only a recorded
interruption uses the interruption time (ATT-23). A move cannot revive expired data.
Calculate the cutoff in UTC by adding calendar months, using the last valid day for a shorter
month. Each entry expires independently. A later incident never resets an earlier deadline.
At the cutoff the entry is already expired. A late save, correction, read, delivery retry
or restore never extends it. A provisional evaluation can count as soon as it is saved.
The period above sets its latest possible expiry. Do not start a deadline for an ongoing
session from the date a seat was booked.

## What a trainer can learn

Both hosts require a visible enrollment for trainer search and direct history access.
Evaluation history follows the 12-month deadline. History hides each refusal at its 12-month deadline,
including a refusal on hold. The enrollment remains searchable for 24 months. The alert window ends with history visibility.

- Limit history to unexpired evaluations, neutral exclusions and refusals under ENR-38. Exclude attendance marks,
  private observations, administrative reasons, financial evidence and restricted copies.
- For ENR-39, count one qualifying entry per enrollment and occurrence, using the latest eligible
  evaluation. A score below 3/10 or any conduct motive qualifies, even when both apply. A
  refusal counts once. A current exclusion counts once for 12 months from its effective instant.
  A negative assessment for that sitting contributes no second warning. A correction removes
  the exclusion from subsequent reads and undelivered alerts. An absence, a late arrival, a missing grade or an observation alone contributes nothing
  (EVA-02 through EVA-04). Never refuse an enrollment automatically.
- Start with entries from other sessions that already qualified at the enrollment instant.
  Before delivery or retry, remove entries that have expired or lost eligibility. Never add
  an assessment that first became negative after enrollment. Suppress an empty warning.
  Check the current history independently whenever a trainer opens it.
- From the instant of account erasure, exclude the participant from name searches, direct
  history reads and pending alerts, even before asynchronous cleanup. Never reconnect an old
  record to a new account by matching a name or email address.

## Where participant data survives

| Store | Current behavior and policy implications |
|---|---|
| Identity and Scheduling | Erasure removes the account name. Scheduling withdraws confirmed seats in published sessions that have yet to start. It retains the enrollment, including the participant ID, agreed price, agreed title, prerequisites declaration, seat changes and declined occurrences. The ID links records across sessions until cleanup unlinks each enrollment, 31 days after its operational window (ENR-20, ERA-05–07, RET-04). |
| Attendance sheets | `ReviewsDocument` stores the enrollment and participant IDs, requested and original marks, submission time, appeal flag, reviewer ID, decision and review time in `Reviews` (ATT-31). `AttendanceEntriesDocument` stores enrollment IDs, marks, correction history and private observations in `Entries`. `EvaluationsDocument` stores every revision, including scores, comments and conduct motives, in `Evaluations`. Free text may identify people. Removing an enrollment alone leaves those JSON records in place (ATT-05, ATT-27, EVA-01–05). |
| Accommodation requests | `AccommodationRequestDocument` stores the needs and the consent instant in `Enrollment.AccommodationRequest`. The column is emptied, never flagged, when the request, the enrollment or the session ends, and when the account is erased (ENR-88). No other table, message or log holds a need. |
| Make-ups | `MakeUp` names the enrollment marked absent, the two classes, the dates of the exchange and how many of the three proposals are used, never the account (ADR 0200, ADR 0211). It names nobody once cleanup unlinks the enrollment. A guest’s mark is on the sheet of the host class, under that same enrollment, and expires with that sheet. Erasure closes what is open and releases the place (ENR-84). |
| Answers to a survey | `FeedbackAnswer` stores the enrollment, the account of its author, two ratings, two optional comments and the reports of these comments, which never say who reported. See [Feedback after a session](#feedback-after-a-session). |
| Removed answers | `RemovedAnswer` stores the same reviews, the account of the author until its enrollment is unlinked, and the administrator who removed it. The row is deleted instead if its warning may still be active then. `AuthorSearch` stores the administrator, the instant and the reason of a search, and the identifier of the removed answer. |
| Warnings | `FeedbackRight` stores, under the account of a warned member, the instant and the ground of each active warning and the end of a suspension. It names no answer, session or enrollment, and nobody else reads it (ENR-129, [ADR 0225](../adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md)). |
| Reminder of a survey | `FeedbackReminder` records the survey and the instant its reminders were staged, and names nobody. Each reminder is an outbox message that carries an enrollment which had not answered, swept 14 days after its delivery (NOT-56, [ADR 0221](../adr/0221-remind-of-a-survey-once-the-day-before-it-closes.md)). |
| Waiting list | `WaitingEntry` stores the account ID, when it asked and the end of its priority, in the session it waited for or the one that holds a seat for it (ADR 0213). A worker deletes it at that end, also when the session was never dated again. Declining an onsite seat, or not answering in time, deletes every request the member made for the training (WAI-16). A seat already offered in another session keeps the account ID until it is answered or ends. Erasing the account deletes it and releases the seat. |
| Refusals | The 12-month cleanup removes the motive and explanation outside held sessions. The status survives the 24-month visibility window to enforce the same-session ban and preserve refund evidence (ENR-35–37, FIN-23). |
| Delivery and operations | An erasure message carries the account ID and email. By default the outbox sweeps delivered messages after 14 days. Pending and poison messages require separate review. API file logging defaults to 31 retained files (ERA-07, `OutboxOptions`, `ApiLoggingOptions`). |

The deployment owner must document backup rotation and how to reapply erasures before restoring access. The repository defines no backup expiry schedule.

### Feedback after a session

`FeedbackAnswer` keeps the stars and the comments of one participant, with the identifiers of their enrollment
and of their account ([ADR 0220](../adr/0220-keep-the-author-of-every-answer-and-never-show-them.md), ENR-111). Survey results,
reviews, notices and events never identify the author. A recorded search for a removed comment can
reveal the member ID to the requesting administrator (ENR-121). The author reads, changes and deletes their own answer (ENR-110,
ENR-112). The anonymity of an answer is therefore a promise of the product, and three things limit it:

- Whoever can read the database or its backups can read who wrote what. Deleting an answer does not reach a
  backup.
- An answer counts as soon as it is written. The trainer knows who attended and sees the average move, so in a
  small group they may guess who answered and with how many stars. The form says so before sending. Anybody may
  watch the public average and the latest comment change too (ENR-126, ENR-127).
- The access log of the host records who called the address of an answer and when, without the stars or the
  comment.

Three things end the link to the author:

- **The author deletes the answer.** The row is deleted, and nothing says who wrote it any more. An offensive
  comment deleted this way can no longer be answered for, which the owner accepts.
- **The account is erased.** Scheduling deletes answers still linked to the account when it processes the erasure
  (ENR-113).
- **The enrollment is unlinked** (RET-04). The answer stops naming the account in the same save (ENR-114).
  Otherwise it would lead back to the account that the enrollment no longer names. The stars and the comments
  stay. A comment can still identify somebody by what it says.

An answer the administration removed follows the last two of these
([ADR 0225](../adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md), ENR-119). Its author can no longer delete it.
Every administrator reads its comments. Only one who recorded a search with its reason reads the member ID (ENR-121).
Whoever reported a comment is recorded nowhere.

The warning it gave is kept apart and lasts 90 days (ENR-118). It names the member and no answer. Both carry the instant of
the decision, so an answer unlinked while its warning may still be active is deleted whole. Nothing then leads from the
warning to what was removed, and the administration no longer reads that comment or its own decision.

Cleanup is off by default, and a session on hold keeps both links. No other period applies to the author
([OPEN-70](scheduling-rules.md#settled-questions)). Restrict access to the database, its backups and these logs
accordingly. After restoring a backup, delete the answers of erased accounts again before
anybody has access. An answer its author had deleted comes back too, and nothing records that it was deleted.

The totals collected under ADR 0204 named nobody. They are dropped with the change of schema, because their
participants were promised that only averages would be read.

## Reading a disciplinary case

Administration checks that the account still exists before reading a participant’s cases.
After erasure, even a saved link returns an empty page with a zero total. A trainer may
still see the seat on the session roster (ENR-20). A row without an account name omits
the entire case, including reprimands, the explanation, the signature record and the
amount due. The 24-month enrollment limit also applies to both reads. The separate
12-month limit on the neutral history entry and alert remains in force (ENR-39).

## Practical accommodations

This review is an engineering analysis of what the platform does (ENR-85 to ENR-89, ADR 0202). It is
not legal advice, and nobody qualified has approved it. The open points are OPEN-63.

**What the data can reveal.** The list names arrangements, never a cause. A need such as step-free
access can still suggest something about somebody's health. Treat it as data that may fall under
Article 9 of the GDPR, although no field asks for health data.

| Question | What the platform does |
|---|---|
| What is collected? | One to five choices from a closed list, and when the participant agreed. No free text, diagnosis or document. A body with any other member is refused, and a refusal never repeats what was sent. |
| For what purpose? | Preparing the classes of that session. Nothing sorts, counts or filters participants by need, and no need affects admission, attendance, evaluation or price. |
| On what agreement? | An explicit consent, asked for each time the choices change, beside a text that says what is shared, with whom and until when. A participant can enroll and attend without asking for anything. |
| Who reads it? | The participant, the responsible trainer, a replacement trainer for the classes they teach, and the administration. Reading stops when the class is over, and a class the participant misses on break shows nothing. The trainer of a session where the participant only makes up a class reads nothing of it (ENR-87). |
| Where else does it go? | Nowhere. No event, outbox message, email, text message, log, trace, roster, attendance sheet, history or audit entry holds a need. The answers that carry one are sent with `Cache-Control: no-store`. |
| How is it withdrawn? | From My enrollments, in two steps, without a reason. The seat is kept. |
| When is it deleted? | On withdrawal, when the enrollment ends, when the session is completed or canceled, and when the account is erased. It is removed from the row, with its consent. |

What remains to be known or decided:

- **A completed session comes a little later than its last class.** The worker completes it once each
  class has an outcome, at most seven days after the last one unless a class still awaits a date.
  Until then the request is stored, and only its participant can read it.
- **A session that awaits a date for a long time keeps its requests**, since they still serve. The
  administration is alerted after three weeks (NOT-38).
- **An erased account's request goes with the outbox.** The worker deletes it moments after the
  erasure commits. In between, an organizer could read the needs without a name.
- **An organizer can write down what they read.** The platform cannot take back a note or a screenshot,
  and an observation on the attendance sheet accepts free text (ATT-27). Tell trainers not to copy a
  need there.
- **A backup keeps what it held.** Withdrawal cannot reach it. Restoring one must be followed by
  deleting the requests of ended enrollments and sessions, and those of erased accounts, before
  anybody has access.
- **A development log can hold a need.** In the Development environment EF Core writes parameter
  values. Everywhere else it masks them. Never point a development host at real participants.
- **The proof of a consent goes with the request.** Keeping it longer would keep a trace that
  somebody had asked.

## What happens at expiry

Both hosts filter enrollment lists before counting and paging. The attendance and
evaluation views exclude expired details even when cleanup is late. Administrative
attendance lookup also checks that the account still exists. ATT-13 closes at attendance
expiry. Apply the same deadlines before exposing restored data.

At 02:00 UTC each host reviews sheets in batches of 50. The `ParticipantRetention` section
controls `HourUtc`, `BatchSize`, `ReportOnly` (default true) and `HeldSessionIds` (session GUIDs).
Review the counts first. With reporting only disabled, the worker removes evaluations,
revisions, observations and outcome text at 12 months. At 24 months it removes attendance
entries, corrections, their reasons and linked occurrence reminders. It keeps the outcome,
the enrollment freeze and financial records. A hold skips physical cleanup only. Releasing
a hold applies the original dates on the next pass. Apply identical settings on every host.

The same pass erases the warnings and the suspensions that have ended (RET-07). `ReportOnly` and a hold do not keep
them: they are no evidence of a session, and nothing uses them any more.

Sheets, refusal motives, the count below and ended warnings run as separate steps. Each step reads the keys
it reviews once, then works through them in batches, each in its own scope, so a row added
during the pass neither shifts a batch nor is counted twice. When a batch fails, its rows are
retried one at a time. Only a row that fails again is skipped, such as a stored document the
domain refuses or a row-version conflict with the other host. It is logged with its step,
position and exception type, never its content, and waits for the next pass while the other
rows and steps still run.

Each nightly pass also reports one count of retained enrollments whose operational
window has closed (RET-05). Both hosts use the same UTC cutoff as their enrollment lists.
This is a snapshot per host. Do not add host totals together. Two enrollments by one person
count twice. A session with multiple occurrences or seat changes still contributes only one
row per enrollment. Held sessions count too. An enrollment with no known end stays out of
that count. A second total reports those enrollments for separate review. The log contains
no participant or enrollment identifiers, names, amounts, case details or per-session breakdown.

Both modes count expired rows, including those already unlinked. Among them, before the pass
unlinks any, they count those past their deadline that still name their participant: outside
held sessions as `UnlinkingDueEnrollments`, which is what cleanup unlinks in that pass or would
unlink in preview, and in held sessions as `HeldUnlinkingDueEnrollments`. An enrollment already
unlinked is in neither, so the night after a cleanup reports none due. At the first cleanup
pass at or after 31 days after the end of the 24 calendar months that follow the enrollment end
(UTC), replace the account key with the enrollment's own key and clear refusal, reprimand, exclusion and correction
details and the prerequisites declaration. The required key remains unique per episode without a lookup back to the account.
The same save unlinks the feedback answer of that enrollment from its author (ENR-114), also when the administration
removed that answer (ENR-119). A warning it gave keeps its own end.
Keep the agreed price, agreed title, seat history, exclusion time and refund amounts. A hold delays the
write without extending visibility. Unknown ends require review. Preview mode leaves enrollment links in place. The nightly review still erases expired
warnings and suspensions, even in preview or for held sessions (RET-07).

The 31 days run from the end of the window, never from the enrollment's end. During them the
enrollment is hidden from every list and still linked, and a hold placed then still stops the
unlinking. A session that ended on March 1, 2027 stays readable until March 1, 2029, and its
enrollments are unlinked from April 1, 2029. An end on February 28 or 29, 2028 closes its
window on February 28, 2030 and is unlinked from March 31, 2030.

This is unlinking within Scheduling. Other stores, exported identifiers and small groups
can still permit identification. Review these before claiming anonymous data.

An earlier correction can change eligibility under EVA-03 only while the evaluation survives.

### Session averages

Keep no historical session average, even
as an anonymous statistic. This decision applies regardless of group size or the retention
period ultimately selected. Never archive a group mean, a previous participant mean or a
sum and count to reconstruct either after expiry.

EVA-05 currently calculates a participant's average per enrollment. At each expiry, exclude
the expired occurrence's grade from both the sum and the count. Use only the latest eligible
grade from each remaining occurrence. Zero still counts. Once no eligible grades remain,
return a null average and a count of zero. A correction cannot restore an expired grade.

### Other statistics and exceptions

The proposal would allow anonymous attendance totals to survive without a fixed deadline
only while small groups, dates and other available data cannot identify a participant.
Reassess that risk when new data becomes available. Otherwise discard those totals.

Keep a minimal restriction for the same participant and session while re-enrollment remains
possible (ENR-36), even if the explanation expires first. Remove it when it can no longer
affect admission. A retained refusal status alone cannot extend the alert window.

RET-04 is the sole exception to participant immutability under ENR-15 (ADR 0184). FIN-05 still
protects the agreed price. Hold sessions with outstanding disputes or refunds requiring
the participant identity before enabling cleanup. Record
the purpose, authority, scope, owner and review date for each exception. Release the hold
when its grounds end and apply the original deadline. Do not enable cleanup until the
deployment owner has approved the treatment of existing records.

For existing records, use the original business dates. First report overdue counts without
changing data. Isolate records with missing dates for review. A rollout must never restart
all periods at deployment or sweep historical data without checking for exceptions.

## Approval and legal review

The operator acting as data controller should record the applicable jurisdictions, decision
owner, approval date and policy version. Obtain advice from the data protection officer
where designated or qualified counsel. Confirm the basis and necessity of each use, including
sharing subjective assessments across trainers. Review participant notices, access,
rectification, objection, erasure and restrictions, and whether a data protection impact
assessment is required. A hidden field in the application cannot settle a data subject request.
These questions are OPEN-50.

Where the [GDPR](https://eur-lex.europa.eu/eli/reg/2016/679/oj/eng) applies, review Articles
5–6, 12–22, 25, 30, 32 and 35. Check sensitive free text under Article 9 and local financial
obligations separately. The proposed periods are product choices subject to this review.
The deployment owner should document responsible staff, cleanup frequency, backup expiry,
restore checks and handling of undeliverable messages before rollout.

## Acceptance examples including alerts

| Scenario | Expected behavior |
|---|---|
| One participant has grades of 8 and 0 from two occurrences. The 8 expires first. | The mean changes from 4 to 0 with one counted grade. When the 0 expires, the mean is null and the count is zero. No historical average survives. |
| A session of ten participants once averaged 7.5. All evaluations expire. | No group average survives, even if it would be anonymous. |
| An account is erased after a warning was queued. | A direct history link stops working and the warning is suppressed, even if the worker has yet to run. |
| An attendance mark expires before the nightly cleanup. | Neither host displays a review or allows a request, decision or correction at the cutoff, even while the mark remains in storage. |
| A negative evaluation relates to an occurrence ending March 4, 2026 at 10:00 UTC. | It can count at 09:59 UTC on March 4, 2027. At 10:00 UTC it drops out, even if cleanup has yet to run. |
| A positive evaluation becomes negative between enrollment and a retry. | The retry adds no warning about that evaluation. |
| A notice for the March 4 entry queued at 09:59 UTC is retried at 10:01 UTC. | Omit the expired entry. If it was the only one, send no warning. The ordinary enrollment notice still applies. |
| A trainer corrects attendance to absent after recording a low grade. Attendance is restored after the alert window closes, if corrections are still allowed. | The grade stops counting immediately. Restoring eligibility cannot restore an expired evaluation or restart the alert window. |
| A refusal expires while the session still accepts enrollments. | The refusal stops contributing to alerts. The participant still cannot enroll again in that session. |
| A session ended on March 1, 2027. | Its enrollments leave every list on March 1, 2029 and keep their participant until April 1, 2029. The first nightly pass from then with cleanup enabled unlinks them. Their seats, agreed prices, agreed titles and refunds stay. |
| A participant erases their account with a refund outstanding. | Keep the agreed price and the evidence needed to settle the refund. Removing the account name alone does not establish anonymity. |
