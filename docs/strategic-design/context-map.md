# Context map

Who depends on whom, in which direction, and — the part most context maps leave out — **where the
seam is visible in the code**. A relationship you cannot point at is a relationship nobody is
keeping.

## The map

```mermaid
flowchart TB
    subgraph built ["Built"]
        TC["<b>Training Catalog</b><br/>core domain<br/>Trainer · Training"]
        SC["<b>Scheduling</b><br/>core domain<br/>TrainingSession · TrainerCalendar · Enrollment · AttendanceSheet · FeedbackSurvey · FeedbackAnswer · RemovedAnswer · FeedbackRight · AuthorSearch · MakeUp · RoomClosure"]
        IA["<b>Identity &amp; Access</b><br/>supporting · off the shelf"]
        MS["<b>Media Storage</b><br/>generic · S3 protocol"]
        NT["<b>Notification</b><br/>generic · SMTP"]
        SI["<b>Search Indexing</b><br/>generic · inverted index"]
    end

    subgraph planned ["Announced"]
        CD["<b>Catalog Discovery</b><br/>public read side"]
    end

    IA -- "upstream · ACL: UserId + ICurrentUserService" --> TC
    TC -- "upstream · ports: owner, offer, indicative price, title, prerequisites, trainer's account · policy: ActiveTrainer" --> SC
    IA -- "upstream · UserId, member and trainer claims · verification, name, address, language" --> SC
    IA -- "Catalog outbox · delivery worker · erased account" --> SC
    TC -- "outbox facts · delivery worker · withdrawn trainings and trainers" --> SC
    TC -- "outbox facts · delivery worker · EmailMessage" --> NT
    IA -- "Catalog outbox · delivery worker · EmailMessage" --> NT
    SC -- "outbox facts · delivery worker · EmailMessage" --> NT
    TC -- "outbox facts · delivery worker · Guid, Guid" --> SI
    TC -- "port: IObjectStore, no Replace" --> MS
    SI -. "feeds the read model" .-> CD
    TC -. "outbox facts" .-> CD
```

## Contexts on this map

| Context | Kind | State |
|---|---|---|
| Training Catalog | Core domain | Built |
| Scheduling | Core domain | Built |
| Identity & Access | Supporting | Built — off the shelf |
| Media Storage | Generic | Built |
| Notification | Generic | Built |
| Search Indexing | Generic | Built |
| Catalog Discovery | Core (read side) | Announced |

Each has its own section in [bounded-contexts.md](bounded-contexts.md), and an architecture rule
checks that the two lists agree.

---

## Identity & Access → Training Catalog

**Pattern:** customer/supplier, with an **anti-corruption layer**. Identity is upstream: it decides
what an account is, and the catalog adapts.

**Why an ACL and not conformity.** The catalog refuses to adopt Identity's model. It does not
store an `IdentityUser`, it does not treat the account's email as the trainer's contact address, and
it does not let a controller pass an account identifier where a trainer is expected. Conforming
would have been less code and would have produced the bug the code names out loud: *"conflating them
is what lets one caller edit another's work."*

**Where the two contexts meet**

| File | What it does |
|---|---|
| `Shared/UserId.cs` | The only account-shaped thing the model names — an opaque typed identifier, in the kernel because several contexts refer to the same account managed by Identity and Access (ADR 0112) |
| `Shared/ICurrentUserService.cs` | Translates a request into `UserId`, `IsTrainer` and `TrainerId`, as separate properties |
| `Shared.Infrastructure/ThirdParty/Identity/TrainingIdentityDbContext.cs` | A `DbContext` of its own, with its own migration history |
| `Shared.Application/Queries/ITrainerIdentityQuery.cs` and `Shared.Catalog.Infrastructure/Queries/TrainerIdentityQuery.cs` | The token asks the catalog which trainer an account is, if any, when it is issued (ADR 0126) |
| `Shared.Application/Queries/IAccountVerificationQuery.cs`, behind `Shared.Catalog.Infrastructure/Repositories/TrainerVerification.cs` | The catalog asks whether the account behind a trainer proved its address, before a training is created or received (ADR 0090) |
| `Shared.Application/Queries/ITrainerAccountQuery.cs` and `Shared.Catalog.Infrastructure/Queries/TrainerAccountQuery.cs` | Where a notice to a trainer goes: the account's address and language, read when the notice is written (ADR 0056, ADR 0091) |

**What it costs.** Two identifiers for one person, and a mapping to maintain. Bought in exchange for
being able to replace the authentication scheme without touching an aggregate.

---

## The one place both write sides used to commit together

Registration was the exception, and it is worth stating plainly rather than hiding behind the map.
It opened a `TransactionScope` around **both** the creation of the Identity account and the creation
of the `Trainer`, so that either both existed or neither did (ADR 0040).

It no longer is. A registration opens a member's account, and the scope now holds the account and
the invitation to prove its address, written to the Identity store and the Catalog outbox. A trainer comes
into being later, when the member asks for it through `POST /Auth/become-trainer`, which writes the
Catalog and nothing else ([ADR 0126](../adr/0126-register-a-member-and-make-a-trainer-by-choice.md)).

**Why the scope is still acceptable here:** the stores share one physical database, so this is a
local transaction rather than a distributed one — no coordinator, no two-phase commit, no
partial-failure protocol. The day Identity moves to its own store, the invitation becomes a fact
published after the account is created rather than beside it.

**The rule this protects:** there is no such thing as a trainer without its account, and an account
becomes a trainer's only by asking. `POST /Trainer`
does not exist; a trainer comes into being through its account's own request or not at all.

---

## Training Catalog → Scheduling

**Pattern:** customer/supplier. The catalog is upstream: it decides what a training is, whose it is,
whether it is on offer and what it suggests a session costs, and Scheduling asks.

**Why a port and not a reference.** One bounded context never references another (ADR 0109), and
reading the catalog's tables from Scheduling's own `DbContext` would take the same reference
through the database. So the question is declared where no context owns it and answered by the
context that knows
([ADR 0116](../adr/0116-ask-another-context-through-a-port-no-context-owns.md)).

**The seam, file by file:**

| File | What it does |
|---|---|
| `Shared.Application/Queries/ITrainingOwnerQuery.cs` | The question: which trainer owns this training? A `Guid` in, the catalog's trainer as a `Guid?` out, no type of either context. The catalog's own ownership policy asks it too ([ADR 0120](../adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md)) |
| `Shared.Catalog.Infrastructure/Queries/TrainingOwnerQuery.cs` | The one adapter that answers it, over the catalog's own rows |
| `Shared.Application/Queries/ITrainingOfferQuery.cs` and `Shared.Catalog.Infrastructure/Queries/TrainingOfferQuery.cs` | The second question: is this training on offer? Answered from the catalog's write model rather than its search index, because a publication commits at once. A member's enrollments ask it about a whole page of trainings, to know which titles lead to the catalog ([ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)), and which of the others the administration withholds: identifiers come back, and never the reason ([ADR 0187](../adr/0187-tell-a-participant-that-their-training-is-withheld-never-why.md)). The cancellation notice asks it whether it may link to the training's page (NOT-18), and the public reviews of a training ask it whether they may be read (ENR-128) |
| `Shared.Scheduling.Domain/…/ITrainingOffer.cs` and `Shared.Scheduling.Infrastructure/Queries/TrainingOffer.cs` | The port a session asks at publication, about its own training, and the adapter that passes the question to the one above ([ADR 0119](../adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)) |
| `Shared.Application/Queries/ITrainingIndicativePriceQuery.cs` and `Shared.Catalog.Infrastructure/Queries/TrainingIndicativePriceQuery.cs` | The third question: what does this training suggest a session costs? Plain numbers, which `Shared.Scheduling.Application/Factories/StartingPriceFactory.cs` judges with the session's own rules when a session is created, and never again ([ADR 0125](../adr/0125-start-a-session-from-the-price-its-training-suggests.md)) |
| `Shared.Application/Queries/ITrainingTitleQuery.cs` and `Shared.Catalog.Infrastructure/Queries/TrainingTitleQuery.cs` | The fourth question: what are these trainings called? Asked for a member's enrollments, participant history and every notice Scheduling writes ([ADR 0128](../adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)). One answer is copied: `Shared.Scheduling.Application/Factories/AgreedTitleFactory.cs` judges it with Scheduling's own rule when a seat is taken, and the enrollment keeps that title from then on ([ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)) |
| `Shared.Application/Queries/ITrainerAccountQuery.cs` and `Shared.Catalog.Infrastructure/Queries/TrainerAccountQuery.cs` | The fifth question: which account stands behind this trainer, at which address and in which language? Notices use the address and language. Participant history asks only for account IDs so Identity can resolve current author names in one batch (ADR 0171). |
| `Shared.Application/Queries/ITrainingPrerequisitesQuery.cs` and `Shared.Catalog.Infrastructure/Queries/TrainingPrerequisitesQuery.cs` | The sixth question: what does this training ask its participants to know? `Shared.Scheduling.Application/Factories/StatedPrerequisitesFactory.cs` judges the answer with Scheduling's own rule, for the member who reads it and for the seat they ask for. The enrollment keeps the text its participant confirmed ([ADR 0203](../adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)) |
| `Shared.Application/Queries/ITrainerPublicPageQuery.cs` and `Shared.Catalog.Infrastructure/Search/CatalogDetailQuery.cs` | The seventh question: which of these trainers have a public page? A participant a trainer refused is linked to that page, in the notice and in their enrollments, only while it exists (ENR-107). The adapter that serves the page answers, from the search index, so the link and the page agree ([ADR 0208](../adr/0208-link-a-refused-participant-to-the-trainer-only-while-they-have-a-public-page.md)). A trainer's public reviews ask it too, and leave with the page (ENR-128, [ADR 0223](../adr/0223-publish-the-reviews-without-saying-who-when-or-how-many.md)) |
| `Shared.Api/Authorization/ActiveTrainerPolicy.cs` | The name of the policy a suspended trainer fails. Scheduling's trainer writes carry it; the catalog's handler decides it |
| `Shared.Scheduling.Application/IntegrationEventHandlers/` | The six consumers through which Scheduling answers the catalog: `TrainingDeleted`, `TrainingTransferred`, `TrainingUnpublished` and `TrainingWithheld`, `TrainerDeleted` and `TrainerSuspended`. The folder also holds the two consumers of an erased account and the consumers that write Scheduling's notices |

**What the ports answer, and what they do not.** Facts: the owning trainer, or nothing; whether
the training is on offer, and whether the administration withholds it, never why; the price it
suggests, or none; what it is called; what it asks its participants to know; where its trainer's
account is written to; and whether a trainer has a public page. Whether a suggestion is a price a session
may carry is the session's to judge, and a session keeps its own price once created. That the caller must be that owner is Scheduling's rule, and an unknown
training and somebody else's are refused alike, so the refusal says nothing about what exists. That
a session is published only for a training on offer is the session's rule, and the session asks the
second question itself, so no caller can answer it for the wrong training.

**What it costs.** The two contexts commit apart, so what the catalog does to a training reaches
its sessions after the fact, through the outbox. Scheduling answers each fact in a consumer of its
own that commits through `ISchedulingUnitOfWork`. On transfer, the consumer asks the port
who owns the training now. When a training leaves the catalog, Scheduling keeps published
sessions with occupied seats for their current participants and accepts nobody new. Even a
brief unpublication can cancel an empty published session that has yet to end
([ADR 0118](../adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)).
Scheduling alone knows whether anyone ever enrolled. It uses that fact to protect legacy drafts
from deletion without changing the Catalog's messages
([ADR 0165](../adr/0165-preserve-a-session-after-its-first-enrollment.md)).


---

## Identity & Access → Scheduling

**Pattern:** customer/supplier, behind the same anti-corruption layer the catalog uses. Identity
decides what an account is; Scheduling names one by the kernel's `UserId` and stores nothing else
of it.

| File | What it does |
|---|---|
| `Shared/UserId.cs` and `Shared/ICurrentUserService.cs` | The participant of an enrollment, and the author of a reschedule or of a cancellation, are accounts named by `UserId`. A trainer is never named that way ([ADR 0120](../adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md)) |
| `Shared.Api/Controllers/MemberControllerBase.cs` | The base Scheduling's enrollment endpoints derive from: any account but an administrator's (ADR 0126) |
| `Shared.Application/Queries/IAccountVerificationQuery.cs`, behind `Shared.Scheduling.Infrastructure/Queries/ParticipantVerification.cs` | Whether a member proved their address, asked when they enroll (ADR 0090, ADR 0127) |
| `Shared.Application/Accounts/IAccountSearch.cs` | Identity supplies exact name matches to Scheduling. Only people with recorded marks appear in administration (ADM-07). Trainer search requires a retained enrollment and excludes contact details (ENR-38). |
| `Shared.Application/Accounts/IAccountNameStore.cs` | Current participant names for rosters, attendance sheets and participant history |
| `Shared.Scheduling.Application/Queries/IParticipantAccountQuery.cs` and `Shared.Scheduling.Infrastructure/Queries/ParticipantAccountQuery.cs` | The address, the name and the language a notice needs, read from the Identity store when the notice is written (ADR 0091, ADR 0132) |
| `WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler` | Scheduling's consumer of `AccountErasedIntegrationEvent`: the erased account's seats in sessions not begun are given back, its enrollments stay as history, and nobody is told (ADR 0127, ADR 0136) |
| `DeleteFeedbackAnswersWhenAccountErasedIntegrationEventHandler` | Scheduling's second consumer of `AccountErasedIntegrationEvent`: delete answers still linked to the account, including removed answers, and its warnings and suspension. Averages reflect the remaining answers (ENR-113–114, ENR-119, ADR 0220, ADR 0225) |

**What it costs.** Nothing of an account is copied onto an enrollment, so a roster and a notice
read the account when they are written, and an erased account's past enrollments name nobody.
Scheduling still holds the participant ID. This allows records to be linked even after Identity
has erased the name, until cleanup unlinks each enrollment 31 days after its operational window
(RET-04, ADR 0184). Administrative attendance and discipline lookups check for a current account.
The roster withholds disciplinary details when there is no account name. The nightly review
counts retained enrollments and unlinks them, with the answers they gave to surveys, entirely within
Scheduling (ERA-07, RET-04–06,
[participant retention](../functional/participant-retention.md)).

**Waiting list.** Scheduling owns request order, offer deadlines and room capacity.
Identity supplies the same account verification and recipient details used for enrollment.
Erasing the account ends the request and releases any reserved capacity for the next member
([WAI-01–08](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md)). The priority for the next session of a
training, and what declining a seat ends in the other sessions, are read and decided within Scheduling
too (WAI-12–14, WAI-16). No new context is involved.

---

## Training Catalog → Notification

**Pattern:** open host service with a **published language**, in miniature.

The catalog publishes facts; the notifier consumes them. Identity & Access and Scheduling are
upstream of the same seam, each with facts of its own, as the list below says. The contract is `EmailMessage(Recipient,
Subject, Body)` — three strings, no domain type. The notifier cannot develop an opinion about
trainers because it is never shown one.

**The seam:** `Shared.Application/Notifications/IEmailSender.cs` — and, since the outbox landed, the facts that feed it:
`TrainerCreatedIntegrationEvent`, `TrainerContactEmailChangedIntegrationEvent`,
`TrainerSuspendedIntegrationEvent`, `TrainerReinstatedIntegrationEvent`,
`TrainingWithheldIntegrationEvent`, `TrainingTransferredIntegrationEvent`, `TrainerContactedIntegrationEvent`,
`PasswordResetRequestedIntegrationEvent`, `EmailVerificationRequestedIntegrationEvent`,
`PasswordChangedIntegrationEvent`, `AccountErasedIntegrationEvent`,
`TrainingSessionCompletedIntegrationEvent`, `TrainingSessionCanceledIntegrationEvent`, `TrainingOccurrenceRescheduledIntegrationEvent`,
`TrainingOccurrenceCanceledIntegrationEvent`, `TrainingOccurrenceVenueChangedIntegrationEvent`,
`TrainingOccurrencePostponedIntegrationEvent`, `TrainingSessionMaintainedIntegrationEvent`,
`ParticipantEnrolledIntegrationEvent`, `ParticipantWithdrewIntegrationEvent`, `ParticipantLeftIntegrationEvent`, `EnrollmentRefusedIntegrationEvent`, `TrainerReplacementChangedIntegrationEvent`, `SeatOfferedIntegrationEvent`,
`ParticipantChangedSeatIntegrationEvent`, `ParticipantDeclinedOccurrenceIntegrationEvent`,
`ParticipationBreakRequestedIntegrationEvent`, `ParticipationBreakDecidedIntegrationEvent`, `ParticipantReturnedFromBreakIntegrationEvent`,
`MakeUpChangedIntegrationEvent`, `RoomClosureAffectedSessionIntegrationEvent`, `AnswerRemovedIntegrationEvent`,
`NewDateReminderDueIntegrationEvent`, `NewDateEscalationDueIntegrationEvent`,
`EnrollmentReconfirmationDueIntegrationEvent`, `TrainingSessionRemoteAccessChangedIntegrationEvent`,
`TrainingOccurrenceReminderDueIntegrationEvent` and `FeedbackReminderDueIntegrationEvent`, committed to the
outbox by thirty-eight producers.
For a reconfirmation invitation, the fact identifies an enrollment and the revision of the first
class. Scheduling checks both at delivery. The account supplies the address and language (NOT-34).
The replacement workflow (#256) separates the private invitation from the public postponement notice.
Its fact carries the session, occurrence and training identifiers and the original start.
The reason, trainer names and replacement proposals stay private.
The contracts live in `src/Shared/TrainingHub.Shared.Application/IntegrationEvents/`.
Scheduling also consumes the enrollment fact to alert the trainer when the participant
has a negative record (ENR-39). The fact carries no assessment or alert count.
Six facts come from `Shared.Catalog.Application/EventHandlers/`. The changes of a session, an enrollment or a replacement come from
`Shared.Scheduling.Application/EventHandlers/`, which writes to Scheduling's own outbox (ADR 0132).
The reminder worker stages the reminders, the reconfirmation invitations, the two facts about a date still missing and the reminders of a survey about to close (ADR 0140, ADR 0197, ADR 0221). When unpublishing or withholding a training first causes a session to be kept,
the consumer stages the maintained session ID with that decision (NOT-12).
The others go through the Catalog outbox
from the contact, password reset request, password change, verification and account erasure flows
(ADRs 0002, 0024, 0056, 0082, 0084, 0085 and 0090). Scheduling uses the same published language.
A session's participants are told of its cancellation and of a moved day, and
its trainer of a cancellation the system decided; a trainer is told of every seat a member takes or
gives back in one of their sessions, and the member is sent a confirmation (ADR 0136), and the
same two are written when a participant changes seat for one day (ADR 0143); and the
participants in a session's remote room are given its new address when it changes (ADR 0139), and
every participant is reminded a day before each occurrence (ADR 0140). When a session completes, Scheduling
publishes the session ID so Notification can thank confirmed participants. Attendance
marks and outcomes stay inside Scheduling. Even when all occurrences were marked
not given, administrative completion triggers the thank-you (NOT-29, ADR 0180).
When rooms are closed, the trainer of each session booked in them is told (NOT-51, ADR 0205).
The consumer of the completion asks Scheduling whom its feedback survey invites and adds the invitation to their email (NOT-49, ADR 0220).
Whoever has not answered is reminded once, the day before the survey closes (NOT-56, ADR 0221).
Answers stay inside Scheduling: no fact, notice or question of another context names who gave one (ENR-111). The reminder names an enrollment that has not answered.
When the administration removes an answer, the fact names the removed answer alone. Its consumer asks Scheduling whom to warn and what the removal cost them (NOT-57, ADR 0222, ADR 0225).
While a member's right to answer is suspended, their thank-you leaves without the invitation and no reminder follows (NOT-49, NOT-56).
Scheduling itself serves the public ratings and comments to the two pages of the Catalog that show them
(ENR-125, ADR 0223).
Scheduling derives enrollment activity on each read. No activity event crosses a context
boundary and completion says nothing about individual attendance (ADR 0166).
A seat fact names the first scheduled start, and none while every occurrence awaits a new date:
Notification then says that the dates are pending and announces no former slot (ADR 0186).
A second port sits beside the sender for the notices to a trainer, `ITrainerAccountQuery`, among
the ports no context owns since Scheduling asks it too, and answered by the Catalog, which opens
two stores to do it. Those notices are addressed to the account rather than to the published
contact address, and it answers where that is when the notice is sent rather than when the
decision committed. Scheduling's own `IParticipantAccountQuery` answers the participants the same
way. Its `IFreedColleagueQuery` names the colleagues a canceled session frees, whose accounts the
trainer's port then answers (NOT-55).

**State:** real, since [ADR 0031](../adr/0031-send-email-over-smtp-and-prove-it-against-a-real-server.md):
the facts land durably with the changes that justify them, the delivery worker (ADR 0025)
hands them to the policies that build the `EmailMessage`s, and a MailKit adapter sends each one
over SMTP to whatever relay the `Smtp` section names
([ADR 0217](../adr/0217-name-a-relay-and-ship-no-mail-server.md)).
The words themselves are nobody's policy: a consumer asks `INotificationComposer`, whose adapter
sits beside the sender and reads the translations, and it asks in the recipient's own language —
read wherever that consumer reads their address, and never taken from whoever caused the notice
([ADR 0091](../adr/0091-write-to-everyone-in-the-language-they-read.md)).
Administrators have no trainer record and no participant record. `IAdministrationAccountQuery` answers their
accounts from the host, where the role is known, for the alert about a date still missing (ADR 0197).
The integration suites receive the emails on an SMTP listener of their own and read them back from it.

For a dated move, a canceled occurrence or a postponement without a new date, an independent consumer uses
`ISmsSender` to simulate a text
for each confirmed account in its own language. `SimulatedSmsSender` retains only the
account ID and message during the delivery scope. No phone number, external provider
or durable SMS store is involved (NOT-32).

---

## Training Catalog → Search Indexing

**Pattern:** open host service with a published language, and the clearest example of one here.

`IndexAsync(Guid trainingId, Guid trainerId)` takes **primitives**. The port's own remark explains
the decision: *"the search engine sitting behind it knows nothing about the domain's typed
identifiers."* Passing `TrainingId` would have made the index a downstream *conformist* of the
domain model; passing `Guid` keeps the contract translatable.

The language now has a read half as well, `ITrainingSearchQuery`, which
ADR 0055 refused to open
until there was an index behind it and
[ADR 0059](../adr/0059-give-the-search-index-a-body-and-a-query-surface.md) opens now that there is.

**The seam:** `Shared.Catalog.Application/Search/ITrainingSearchIndexer.cs` — and the facts that feed it:
`TrainingCreatedIntegrationEvent`, `TrainingEditedIntegrationEvent`,
`TrainingTransferredIntegrationEvent`, `TrainingPublishedIntegrationEvent`,
`TrainingUnpublishedIntegrationEvent`, `TrainingDeletedIntegrationEvent`,
`TrainingWithheldIntegrationEvent`, `TrainerSuspendedIntegrationEvent` and
`TrainerReinstatedIntegrationEvent`, committed to the outbox
by nine policies (ADR 0002, ADR 0024, ADR 0056). The port answers four operations, not one:
`RemoveAsync` is what a withdrawal, a deletion and a withholding call, and its absence is what used
to leave a deleted training in the index for ever (ADR 0050); `HideTrainerCatalogAsync` and
`ShowTrainerCatalogAsync` are what a sanction calls, one call about a trainer rather than one per
training, because a suspension writes to none of them.

**State:** built (ADR 0059). Tables of this database — one entry per training, one row per word
of its title, one row per topic it is filed under (ADR 0069) — written by a single adapter and read through the port's query half. The write side is
unchanged: the delivery worker (ADR 0025) replays the committed facts into this port after each
commit, so the index only ever learns of trainings the database accepted, and it learns of them
eventually rather than at once. The port carries no document, so the adapter reads back the one
training a fact spoke about, or its trainer's standing, and writes what they say now: the order in
which facts arrive does not matter (FCT-01). A public visibility composed from two aggregates and stored nowhere on
the write side (ADR 0050, ADR 0056) is stored here, which is what a read model is for.

Its readers are the catalog's anonymous endpoints — `GET /Catalog/trainings`,
`GET /Catalog/trainings/{id}` and `GET /Catalog/topics`, then the trainer's page and the two
portrait addresses — with a screen above the first two since
ADR 0062, and the catalog's facet chips over the third since ADR 0069. All but the search and the
topics read this
index for one thing only — whether something is on offer — and read the write model for what they
say, which is the shape a title-only index leaves: a description copied here would go stale on the
next edit, and a trainer's name copied here would go stale on a rename no fact carries. Catalog
Discovery as a *context* — a store of its own, a language of its own — still does not exist,
though its first word now runs: the facets ADR 0069 counts from this index.

**Why a transfer is one of the nine.** Nothing about the training's content changes when it
changes hands, which is why it looks like an ownership detail and is not: the index is what a
public catalog would read, and the trainer a training is filed under is part of what that page
shows. A seam described as fed by *create and edit* is a seam that would serve the wrong author
([ADR 0036](../adr/0036-model-the-decision-that-has-no-home-as-a-domain-service.md)).

**Why withdrawal and deletion are two of the nine, and not one.** Both call `RemoveAsync`, and merging
them would look like a simplification. It would cost the index the only distinction that matters
downstream: a training taken back to a draft is one its owner can offer again, and a deleted one is gone. A
consumer that will one day do more than remove — retain a tombstone, keep a redirect, count what a
trainer withdrew — must not have to guess which happened
([ADR 0050](../adr/0050-retire-a-training-rather-than-delete-it.md)).

---

## Training Catalog → Media Storage

**Pattern:** generic subdomain behind a port, with a deliberately reduced interface.

Three operations — put, get, delete — and **no replace**. That absence carries the safety argument:
replacing a photo means writing a *new* key, committing the row that names it, then deleting what
was displaced. A `Replace` operation would read as one atomic step, would be implemented as an
overwrite, and would put that ordering out of reach of everyone who called it. See
[ADR 0021](../adr/0021-store-a-photo-beside-the-row-that-names-it.md).

**The seam, in layers:**

| Layer | Speaks |
|---|---|
| `Trainer.Photo` | A `TrainerPhoto` — an identity, a media type, a size. Never an address |
| `ITrainerPhotoStore` | Trainers and photos |
| `IObjectStore` | Keys and bytes |
| `S3ObjectStore` | Buckets and endpoints |

The key layout — `trainers/{trainerId}/{photoId}` — belongs to the second layer, in the adapter of
`ITrainerPhotoStore`, and to nothing above or below it. An architecture rule holds the claim that exactly one project in the solution has ever heard of
the AWS SDK.

The port's newest caller is the only post-commit one: the erasure's collector. Its fact,
`TrainerDeletedIntegrationEvent`, carries the photo's identity precisely because the rows that
could answer it are gone by delivery time, and the delivery worker deletes the bytes *after* the
transaction that removed the trainer has committed — the outbox retries what a cleanup between
commit and crash would orphan forever (ADR 0085). The same fact reaches Scheduling, which
withdraws the trainer from their sessions (ADR 0118).

---

## Training Catalog → Catalog Discovery *(announced)*

**Expected pattern:** downstream read model, fed by integration events, with its own storage and its own
language.

**Why it is on the map before it exists:** because three pieces of the current model were shaped for
it, and a reader who does not know that will read them as over-engineering.

| Already there | For |
|---|---|
| A real search index, maintained on every create, edit, transfer, publication and withdrawal, cleared on deletion, told a trainer's standing in one call, and readable through `ITrainingSearchQuery` (ADR 0059) | The search the public pages read (ADR 0062, ADR 0070), already answering at `GET /Catalog/trainings` |
| A public portrait at `GET /Catalog/trainings/{id}/photo/{photoId}`, whose address names a photo rather than a person and is therefore `immutable` by construction, serving only bytes the domain records as stripped of their metadata (ADR 0063) | A portrait served publicly, behind a CDN |
| A CQRS query side that projects into DTOs without loading aggregates | A read model that does not pay for the write model |

**What is not decided:** whether discovery gets its own store, or reads a projection of the same
database. The facts it would subscribe to are now durable — `TrainingCreatedIntegrationEvent`,
`TrainingEditedIntegrationEvent`, `TrainingTransferredIntegrationEvent`,
`TrainingPublishedIntegrationEvent`, `TrainingUnpublishedIntegrationEvent`,
`TrainingDeletedIntegrationEvent`, `TrainingWithheldIntegrationEvent`,
`TrainerSuspendedIntegrationEvent` and `TrainerReinstatedIntegrationEvent` land in the
transactional outbox with every commit (ADR 0024, ADR 0056) —
but the subscriber still does not exist. What ADR 0050 added to that list is the ability to express
what a public catalog must *not* show, and ADR 0056 the ability to express it about a trainer
rather than about each of their trainings — which is what makes this context buildable rather than
merely announced. ADR 0059 went one step further and built the index those facts maintain, so what
is missing here is no longer a store: it is whatever else a discovery experience turns out to be.
The facets arrived with ADR 0069 — each topic at least one matching training declares, counted
from this index, browsable at `GET /Catalog/topics`, several of them at a time and under the
visitor's own search since ADR 0080 — the trainer's public page with ADR 0070,
reachable from every training it offers, and the second order with ADR 0071, newest first, which
follows the first publication since ADR 0226; none of them needed a store of its own, which is itself evidence that a
page over the same database is still the honest size of this context.

---

## How to read the direction of an arrow

Upstream is whoever can change without asking. In this map:

- **Identity is upstream of the catalog** — the framework's model changes on its own schedule, and
  the ACL absorbs it.
- **The catalog is upstream of Scheduling** — a session is planned for a training the catalog
  describes, and never the other way round.
- **Identity is upstream of Scheduling** — a participant is an account, and Scheduling reads what
  it needs of it without storing any.
- **Scheduling is upstream of Notification, beside the catalog and Identity** — each publishes
  facts, and the notifier adapts.
- **The catalog is upstream of everything else it touches** — it publishes facts, and the consumers adapt.
  That is why every port it owns speaks the smallest possible vocabulary: a published language is
  only cheap to keep if there is little of it.
