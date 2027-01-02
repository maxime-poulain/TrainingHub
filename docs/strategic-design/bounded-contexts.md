# Bounded contexts

What the system is about, cut into the pieces that have their own language — and the argument for
each cut. Everything below is read off the model as it stands; where a boundary is intended rather
than built, it says so.

## Subdomains

Not every part of a system deserves the same care. Distinguishing them is the first strategic act,
because it decides where effort goes.

| Subdomain | Kind | Why | Where it lives |
|---|---|---|---|
| Training Catalog | **Core** | The reason the system exists: a trainer describes what they teach. Catalog governs ownership, publication and discovery. | `src/Shared/Catalog/TrainingHub.Shared.Catalog.Domain/` |
| Scheduling | **Core** | The other half of the business: a described training becomes something delivered on given days, in a given place, by a trainer who cannot be in two rooms at once. | `src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain/` |
| Identity & Access | Supporting | Necessary, not distinctive. Bought rather than modeled — ASP.NET Core Identity, unmodified. | `Shared.Infrastructure/ThirdParty/Identity/` |
| Notification | Generic | Sending an email is the same problem for everybody. | `IEmailSender` in `Shared.Application/Notifications/`, a MailKit adapter behind it — see [ADR 0031](../adr/0031-send-email-over-smtp-and-prove-it-against-a-real-server.md) |
| Search Indexing | Generic | Keeping a read model in step with writes. | `ITrainingSearchIndexer` and `ITrainingSearchQuery`, over an inverted index |
| Media Storage | Generic | Bytes under a key. Solved by an industry protocol. | `IObjectStore`, S3 adapter — see [ADR 0021](../adr/0021-store-a-photo-beside-the-row-that-names-it.md) |

The two core subdomains are the only ones this repository models. The other four are consumed
through ports, which is what makes them replaceable and what keeps their vocabulary out of the
domain.

## Why `Trainer` and `Training` share one context

`Trainer` and `Training` look like candidates for a boundary each. They are not, and the model says
so in three places:

1. **They share one transaction and one `DbContext`.** Both are mapped in `TrainingContext`, and a
   single `UnitOfWork` commits them together.
2. **One references the other directly.** `Training.TrainerId` is a typed identifier of the *same*
   model, not an identifier copied across a boundary.
3. **A change to one cascades inside the other's unit of work.**
   `DeleteTrainingWhenTrainerDeletedDomainEventHandler` deletes trainings while the trainer's transaction
   is still open — the opposite of what crossing a boundary would allow.

Two aggregates that commit together, reference each other by type and cascade synchronously are two
aggregates in **one** context. Drawing a line between them would produce a diagram that no code
honors, which is the failure mode this document exists to avoid.

Two lines *are* real, and the code states both out loud. One runs between the domain and
authentication — see the next two sections. The other runs between the catalog and Scheduling, which
share no project reference, no `DbContext` and no transaction — see *Context — Scheduling*.

---

## Context — Training Catalog

**The core.** A trainer keeps a professional profile and publishes the trainings they teach.

### Responsibility

Own everything that is true about a trainer's public identity and about the trainings they offer:
what a training may be called, what it promises, what it requires, and who is allowed to change it.

### Ubiquitous language

Every term below is a type in `src/Shared/Catalog/TrainingHub.Shared.Catalog.Domain/`. The name in the document *is* the
name in the code; that is the point of a ubiquitous language.

| Term | What it means in this business | Rule it carries |
|---|---|---|
| **Trainer** | Someone who publishes trainings. Not an account — see *Identity & Access*. | Aggregate root; created only when its account asks to become a trainer, one per account (ADR 0126) |
| **Training** | A training a trainer offers. A catalog entry, not a scheduled event. | Aggregate root; belongs to exactly one trainer |
| **Name** | A trainer's `Firstname` and `Lastname` | Each 2 to 50 characters once trimmed; both refusals are reported together |
| **Email** | The address a trainer wishes to be contacted at, split into `LocalPart` and `Domain` | Must be a valid address. **Not unique** — see below |
| **Bio** | A trainer's own description of themselves | Optional; at most 500 characters, and blank is a refusal rather than an empty bio |
| **TrainerPhoto** | The portrait a trainer publishes | At most 5 MiB; PNG, JPEG or WebP, recognized by reading the bytes rather than trusting the caller |
| **TrainingTitle** | What a training is called | 5 to 100 characters, and unique **per trainer** |
| **TrainingDescription** | What the training covers | At most 500 characters; a draft may have none, a published training has one (TRG-14, TRG-15) |
| **TrainingPrerequisites** | What a participant needs beforehand | The same |
| **AcquiredSkills** | What a participant leaves with | The same |
| **IndicativePrice** | What a training usually costs, as its trainer suggests it | Optional; an amount excluding VAT, from 0 to 100,000 euros, to the cent, and a Belgian rate of 0, 6, 12 or 21 %. Never what a participant pays: a new session starts from it and keeps its own price ([ADR 0125](../adr/0125-start-a-session-from-the-price-its-training-suggests.md)) |
| **Topic** | What a training is filed under | A **closed set of sixteen**: Programming, Design, Marketing, Business, Personal Development, Leadership, Software Architecture, Cloud Computing, DevOps, Databases, Security, Web Development, Data and Analytics, Testing and Quality, Project Management, Agile Practices — each a subject, never a product (ADR 0079) |
| **TrainingStatus** | Whether a training is kept by its owner, offered to the public, or kept back by the administration | `Draft`, `Published` or `Withheld`; created as a draft or published at once, and only the owner's two states are the owner's to leave ([ADR 0226](../adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)) |
| **TrainerStatus** | Whether a trainer is in good standing or under sanction | `Active` or `Suspended`; the whole of a suspension is this one field and its reason |
| **WithholdingReason** | Why the administration kept a training back, in its own words | Required, at most 500 characters; present if and only if the training is `Withheld` |
| **SuspensionReason** | Why a trainer was suspended, in the administration's own words | Required, at most 500 characters; present if and only if the trainer is `Suspended` |
| **TrainingTransferDomainService** | Handing a training to another trainer, who becomes its owner | The recipient must be able to accept it; only ownership of the training changes (XFR-01). Existing sessions keep their trainer (INT-02) |

Five entries in that table are worth pausing on, because each encodes a business decision rather
than a technical one.

**A contact address is not a login.** `Trainer.ContactEmail` carries no uniqueness rule, and the
aggregate says why: a trainer may publish a professional address different from the one their
account was opened with, and two trainers of the same organization may legitimately share one. The
account's email is unique; the contact address is not. They are different concepts that happen to
have the same shape.

**A title is unique per trainer, not globally.** Two trainers may both teach "Introduction to
Domain-Driven Design"; one trainer may not list it twice. It is one of the rules the aggregate
cannot answer alone — the others are its trainer's quota, standing and proved address — so it asks a
port for each: `IUniquenessTitleChecker`, `ITrainingCounter`, `ITrainerStanding` and
`ITrainerVerification`. The domain states the rule without knowing how the fact is looked up.

**A transfer belongs to neither aggregate.** Handing a training over reads the *recipient's*
catalog in order to mutate the *giver's* training, and neither `Training` — which knows one owner
— nor `Trainer` — which holds no training — can decide it alone. It is the catalog's one recorded
domain service, and the only term in this table that is not a noun of the business:
`TrainingTransferDomainService`, static and stateless, deciding through the same ports creation
uses ([ADR 0036](../adr/0036-model-the-decision-that-has-no-home-as-a-domain-service.md)).

**Visibility is composed, never stored.** A training is publicly visible when it is `Published`
**and** its trainer is `Active`. There is no third field holding the answer, and that is what makes
a suspension liftable: it writes one column on one aggregate and touches no training, so nothing
has to remember which trainings it hid — it hid none, and the catalog simply became invisible
with its owner. Cascading the sanction onto each training was considered and refused for exactly
this reason
([ADR 0050](../adr/0050-retire-a-training-rather-than-delete-it.md)).

### Aggregates

- `Trainer` — the profile, its contact address, its bio and its portrait.
- `Training` — the catalog entry, its content and its topics.

Each is an independent consistency boundary: `Training` names its owner by `TrainerId` and never
holds a `Trainer` instance.

### Invariants

- A training's title is unique among the trainings of the same trainer.
- A draft needs a title and nothing else. A published training is complete: a description,
  prerequisites, acquired skills and at least one topic. `Training` holds it at all three doors, the
  creation of a published training, a publication and an edit made while published, and names
  everything missing at once (`Training.Incomplete`, TRG-14, TRG-15,
  [ADR 0226](../adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)).
- A trainer has at most ten trainings published or withheld (`Training.MaximumPerTrainer`); the
  eleventh is refused each time a training is published, whether it is created that way, published
  from the list or published by an edit (QUO-01, QUO-03). A draft holds no place in the quota, so a
  trainer writes as many as they like (QUO-04), while a training the administration withheld still
  holds one (`TrainingCountsTowardTheQuotaSpecification`, ADR 0052); and checking only at creation
  would leave the limit bypassable in three moves: unpublish one, create a replacement, publish the
  first back. A transfer asks the recipient's quota too (`Training.RecipientCatalogFull`).
- The first publication of a training is dated once, on `Training.FirstPublishedOn`, and the catalog's
  newest trainings are sorted by it. Taken back to a draft and published again, it is
  back, not new (DSC-07).
- Saving a training and moving it between draft and published is one operation, refused or accepted
  whole, in one order for both stacks: `TrainingEdition` (STA-09).
- A training always belongs to a trainer; there is no orphan training.
- A training changes hands only to a trainer who could have published it themselves: room under the
  ten, no training of theirs already carrying that title, an address proved, and neither side
  suspended. Even a draft needs room in the recipient's quota. A trainer cannot
  transfer a training to themselves or transfer a withheld training. Both trainers receive a notice
  after the transfer (ADRs 0151 and 0155).
- A trainer whose account has not proved its address creates no training, not even a draft, and receives none: creation
  and transfer ask `ITrainerVerification`, and the refusal names the missing proof (ADR 0090).
- Every value object is valid by construction — an aggregate never holds a malformed field, because
  it never accepts a raw `string`.
- Owners can delete only their drafts. Erasing a trainer's account deletes every
  training they own, including withheld ones (ADR 0151).
- A training moves between `Draft` and `Published`, and each move announces itself. A
  transition to the state it is already in is refused rather than ignored: a change that changes
  nothing must not raise a fact. Deleting announces itself too, on all three paths that delete a
  training — the everyday one on each stack, and the cascade that removes a departing trainer's
  catalog, which was the last one still silent. It did not before, and the
  absence is why a deleted training used to stay in the search index for ever.
- A draft keeps its title, and the title stays taken. It is taken by something its
  owner can see in their own listing and can publish, rename or delete, so the refusal names
  something actionable rather than something invisible.
- A suspended trainer may not increase their public footprint: creating, publishing and
  transferring — giving and receiving alike — are refused by the domain. Every other write, editing
  and unpublishing included, is refused at the boundary (ADR 0053): repairing means something only
  if repairing leads somewhere, and no review loop exists. The trainer keeps every read, and reads
  the reason on their own profile.

### Actors

| Actor | What they may do | Status |
|---|---|---|
| **Trainer** | Everything in this context, and only to their own data | Implemented — `ICurrentUserService.TrainerId` |
| **Visitor** | Browse the public catalog, write to a trainer through it, register, then sign in | Implemented — the reading needs no account (ADR 0062, ADR 0070, ADR 0082) |
| **Member** | Become a trainer, once, with a name and a contact address | Implemented — `POST /Auth/become-trainer`, which writes the catalog and nothing else (ADR 0126) |
| **Administrator** | Suspend and reinstate a trainer; withhold and release a training; list either, filtered by state; read the delivery backlog and hand a poison message back to the worker, find participants and correct recorded marks and attendance times, review attendance challenges, absence justification requests and disputed teaching minutes, exclude a participant and correct an exclusion, arrange temporary teaching cover, read the practical needs shared for a session, hold one occurrence elsewhere or cancel it, read what participants think of each completed session, keep a reported comment or remove its answer, look for the author of a removed one, close rooms and open them again | Implemented — forty-two endpoints under `/Administration`, behind the `Administrator` role (ADR 0051, ADR 0052, ADR 0055, ADR 0061). Removing a trainer is still not among them, and now by decision rather than by delay: erasure is the account's own act, behind the account's own password (ADR 0085) |

The administrator's row has said three different things in three commits, and the sequence is the point. It
began by saying the permission was absent — no role was ever granted, so the rules it named could
only be reached from a unit test. ADR 0051 gave the actor a role, a policy and a token that needs no
trainer, and the row said the authority existed while the use cases did not. Those use cases are
four of the endpoints the row counts now, and the one line that stayed unclaimed — removal — has since been claimed by a
different actor at a different door, which is what the row always predicted. An administrator
is an **account, not a trainer**, which is why their token carries no `trainer_id`, why the trainer
surface refuses them rather than raising on the missing claim, and why the administrative endpoints
sit on a controller base of their own.

The first row's *only to their own data* has one deliberate exception, and it is worth naming
because it looks like a leak and is not. Transferring a training reads two facts about the
**recipient's** catalog — how full it is, and whether a title of that name is already in it. The
caller never sees either: both come back as a refusal or as nothing at all, so the command decides
on data it is not shown. That is the whole of what one trainer may learn about another here.

### Business capabilities

- Become a trainer, from a member's account (ADR 0126).
- Maintain a trainer profile (name, contact address, bio).
- Publish and withdraw a portrait.
- Author a training: start it as a draft, edit it, publish it, take it back to a draft, delete it,
  with the price it suggests.
- Hand a training to another trainer, when their catalog can take it.
- Consult one's own catalog.
- Offer the public catalog to anybody: search it, read a training and its trainer's page.
- Receive a visitor's message at the published contact address (ADR 0082).
- Sanction and lift: suspend and reinstate a trainer, withhold and release a training
  (administration).
- Erase the account — the trainer, their trainings and their portrait, in one act (ADR 0085).

### Use cases

Every one of them exists twice — once per application style. See the
[use-case table in the README](../../README.md#use-cases) for the handler of each.

| Use case | Actor | Aggregate |
|---|---|---|
| Become a trainer | Member | `Trainer` |
| Read own profile | Trainer | `Trainer` |
| Edit own profile | Trainer | `Trainer` |
| Erase own account | Trainer | `Trainer` (and its Identity account) |
| Publish or replace a portrait | Trainer | `Trainer` |
| Remove a portrait | Trainer | `Trainer` |
| View a trainer's portrait | Trainer | `Trainer` |
| Create a training, as a draft or published | Trainer | `Training` |
| Edit a training, and publish it or take it back to a draft with the same save | Trainer | `Training` |
| Delete a training | Trainer | `Training` |
| Transfer a training | Trainer | `Training` (and the recipient's catalog) |
| Publish a training | Trainer | `Training` |
| Take a training back to a draft | Trainer | `Training` |
| Read one own training | Trainer | `Training` |
| List own trainings | Trainer | `Training` |
| Suspend a trainer | Administrator | `Trainer` |
| Reinstate a trainer | Administrator | `Trainer` |
| Withhold a training | Administrator | `Training` |
| Release a training | Administrator | `Training` |
| List trainers, or trainings, by state | Administrator | `Trainer`, `Training` |
| Read the poisoned messages, and requeue one | Administrator | — (the outbox) |
| Search the catalog, and count its topics | Visitor | — (the search index) |
| Read an offered training, and its trainer's page | Visitor | `Training`, `Trainer`, read |
| View a published portrait | Visitor | `Trainer` |
| Write to a trainer | Visitor | — (a fact, `TrainerContactedIntegrationEvent`) |

### What this context deliberately does not do

- **It does not schedule anything.** `Training` has no date, no session, no capacity and no seat
  price. It may suggest an indicative price, which a new session starts from and then owns
  ([ADR 0125](../adr/0125-start-a-session-from-the-price-its-training-suggests.md)). That absence is
  the clearest statement in the model about where this context ends.
- **It does not authenticate.** See below.

It did once say a third thing — *it does not serve a catalog* — and that sentence outlived its
truth by eleven merges, under this very heading, where a reader would take it for a decision rather
than for a lag. It is gone, and what replaced it is the honest version: the context **does** serve
a catalog, at the catalog's seven anonymous endpoints, and every *write* is still scoped to its
owner.
The five endpoints removed in ADR 0055's prehistory are still removed, because what came back came
back anonymous, read-only, and over the search index rather than over the trainers' own rows. The
rule that now keeps this list honest is `EveryClaimOfAbsence_AgreesWithTheCode` (ADR 0092): the two
bullets above are computed from the model on every build, so the third one's failure mode is closed
rather than merely corrected.

---

## Context — Identity & Access

**Supporting, and bought rather than built.** Accounts, passwords, lockout, tokens.

### Responsibility

Establish who is making a request. Nothing else.

### Ubiquitous language

| Term | What it means |
|---|---|
| **User / account** | A set of credentials — username, email, password hash, lockout state |
| **Username** | Unique. What one signs in with |
| **Account email** | Unique. Not the same concept as a trainer's contact address |
| **Role** | Modeled by the framework. One is granted: `Administrator`, seeded in Development and granted by hand elsewhere (ADR 0051) |
| **Token** | A JWT, issued at sign-in and again when a member becomes a trainer, carrying the account and, for a trainer only, the trainer it maps to |
| **Reset credential** | 256 bits mailed as a link, stored only as a digest, one per account, alive for fifteen minutes or one use — whichever ends first (ADR 0084) |
| **Verification credential** | Mailed as a link, stored only as a digest; proves the account's address, which creating a training, receiving one by transfer and enrolling in a session all require (ADR 0090) |
| **Account language** | The language the account reads its notices in (ADR 0091) |
| **Account name** | The first and last name the account holder gave at registration; what a roster, an attendance sheet and a notice call them |
| **Member** | Any account that is not an administrator's, trainer or not (ADR 0126) |

### Aggregates

None. The context is `IdentityUser<Guid>` and `IdentityRole<Guid>`, used unmodified — the model
belongs to the framework, which is what *supporting* means here — and the tables this repository
adds beside them without modeling anything: the reset credential, the verification credential, the
account's language and the account holder's name.

### The boundary, and where to see it

The code makes this boundary explicit, in three artifacts:

1. **A separate `DbContext` with its own migration history.** `TrainingIdentityDbContext` and
   `TrainingContext` use the same database and default schema. Identity & Access stages account
   facts in the Catalog outbox through `IIntegrationEventPublisher<IUnitOfWork>`. When both stores
   must commit together, a `TransactionScope` coordinates them. Scheduling has its own schema
   and outbox (ADR 0132).
2. **A single opaque reference.** The kernel's `UserId` is a typed identifier and the *only* thing
   either domain knows about an account: `Trainer.UserId` in the catalog, an enrollment's
   participant and the author of a reschedule or of a cancellation in Scheduling. No `IdentityUser`
   type is reachable from a domain.
3. **A translation service.** `ICurrentUserService` exposes `UserId`, `IsTrainer` **and** `TrainerId`
   as separate properties, and its own documentation explains why: *"authentication knows about accounts, the
   domain knows about trainers, and conflating them is what lets one caller edit another's work."*

Together those three are an anti-corruption layer reduced to its minimum — two types and a rule.

### Actors

Visitor (register as a member, sign in, recover a forgotten password) and Member — any account but
an administrator's, trainer or not (present a token, read the account, choose its language, prove
its address, become a trainer, and erase the account — for a trainer the one write that removes
rows from both contexts at once, ADR 0085, ADR 0126). An administrator does two things with their
own account: change its password and choose the language it is written to in (POL-12, ADR 0160,
ADR 0206).

### Business capabilities

Registration, becoming a trainer, authentication, token issuance, lockout, password recovery, email
verification, the account's language, account erasure.

---

## Context — Notification

**Generic.** Telling someone something happened.

- **Language:** `EmailMessage` — a recipient, a subject, a body. Deliberately primitive: the port
  carries no domain type, so the notifier can never grow an opinion about trainers.
- **Aggregates:** none.
- **Status:** real. `IEmailSender` is declared in the application layer beside its forty-eight consumers
  and implemented by `SmtpEmailSender` over MailKit, at whatever relay the `Smtp` section names
  ([ADR 0031](../adr/0031-send-email-over-smtp-and-prove-it-against-a-real-server.md),
  [ADR 0217](../adr/0217-name-a-relay-and-ship-no-mail-server.md)). The
  protocol is the boundary: only the infrastructure names the mail client, and a rule holds that
  line.
- **Fed by:** the transactional outbox, end to end. Registration, recovery, verification, address
  changes, the account's erasure, a session completed or canceled, an occurrence moved or
  postponed without a date, canceled alone, held elsewhere or declined, a date still missing, a colleague invited, a seat offered, taken, given back or
  changed for one occurrence, a break asked for, answered or ended early, a make-up class asked for or changed, a reconfirmation invitation due, a remote room changed or an occurrence a day away, a training handed
  over, and the administration's decisions commit `TrainerCreatedIntegrationEvent`,
  `TrainerContactEmailChangedIntegrationEvent`, `TrainerSuspendedIntegrationEvent`,
  `TrainerReinstatedIntegrationEvent`, `TrainingWithheldIntegrationEvent`,
  `TrainingTransferredIntegrationEvent`,
  `TrainerContactedIntegrationEvent`, `PasswordResetRequestedIntegrationEvent`,
  `EmailVerificationRequestedIntegrationEvent`,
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
  `TrainingOccurrenceReminderDueIntegrationEvent` and `FeedbackReminderDueIntegrationEvent` with the change itself, or for the last two with the
  ledger line that settles them (ADR 0002, ADR 0024,
  ADR 0056, ADR 0082, ADR 0084, ADR 0085, ADR 0090, ADR 0132, ADR 0136, ADR 0139, ADR 0140, ADR 0143, ADR 0155), and the delivery worker hands each fact to the consumer
  that composes its `EmailMessage` — after the commit, at-least-once (ADR 0025). The three
  sanction notices go to the account's address rather than the published contact address, resolved
  through `ITrainerAccountQuery` when the notice is sent; neither the reset link nor the
  verification link exists until its
  consumer mints it, which is what keeps the two secrets in this list off the outbox row entirely
  (ADR 0084, ADR 0090); and the farewell's address travels on its own fact, because by delivery time the
  rows that could answer it are gone (ADR 0085). Scheduling's notices to a trainer go the same way
  as the sanctions', through `ITrainerAccountQuery`, and its participants are resolved through
  `IParticipantAccountQuery`, both when the notice is written (ADR 0132). The colleagues a canceled
  session frees are named by `IFreedColleagueQuery` (NOT-55).
  For a participant's cancellation email, use only the account's first name in the greeting.
  If it is missing, use a neutral greeting in the recipient's language (NOT-13).
- **Session maintained.** On training unpublication, Scheduling stages the session ID once
  when it keeps an occupied session. The consumer checks the session and its confirmed
  recipients again at delivery. Skip this email if the session has ended, was canceled or
  has an occurrence awaiting a new date after a confirmed postponement.
  This email has no accompanying text (NOT-12).
- **Undated postponement.** Notification also accepts `TrainingOccurrencePostponedIntegrationEvent`
  from the direct declaration or replacement workflow under #256. A confirmed participant receives the original start
  in Brussels time and instructions to skip travel or connection until a new date is set.
- **Decisions on one occurrence.** A cancellation reaches whoever had the class promised, a change
  of place whoever is due in its room, and both reach the trainers. The notice of a move says until
  when it can be declined, and the answer is told to the trainer (NOT-30, NOT-36, NOT-37).
- **Break.** A request reaches the responsible trainer, their answer the participant, and an early
  return the trainer. While on break the participant still reads that a date changed, and receives
  neither the reminder nor the way in of a class they miss (NOT-39, NOT-40).
- **Make-up class.** Each step is told to whoever did not decide it. A guest is reminded of the class
  they booked and hears what changes about it, and nothing of the host session's other dates
  (NOT-41 to NOT-44).
- **Missing date.** Scheduling stages a reminder to the trainer, then an alert to the administrators,
  whose accounts Identity answers through `IAdministrationAccountQuery` (NOT-38).
- **Simulated SMS.** Independent consumers use `ISmsSender` before either start for a dated
  move, for a canceled occurrence and even at the scheduled start for a postponement without a new date. The adapter keeps messages in memory for that delivery scope alone
  (NOT-32). The sender has no mobile provider.

---

## Context — Search Indexing

**Generic.** Keeping a read model in step with the writes.

- **Language:** `IndexAsync(Guid trainingId, Guid trainerId)`, `RemoveAsync(Guid trainingId)`,
  `HideTrainerCatalogAsync(Guid trainerId)` and `ShowTrainerCatalogAsync(Guid trainerId)`.
  Note the primitives: the port speaks `Guid`, never `TrainingId`. Its own remark says so — *"the
  search engine sitting behind it knows nothing about the domain's typed identifiers."* That is a
  published language in miniature. The removal is what lets a withdrawn or deleted training leave
  the index; without it ADR 0050 would have changed nothing a visitor could observe. The pair that
  follows it says a trainer's standing in one call: public visibility is composed from two
  aggregates and stored nowhere on the write side, so the read model composes it too (ADR 0056).
  Since ADR 0059 the language has a read half as well — `SearchAsync(term, topics, order, paging)`
  and, since ADR 0069, `FacetsAsync(term)` — which is the
  query surface ADR 0055 refused to open before there was an index to answer it.
- **Aggregates:** none.
- **Status:** built (ADR 0059). An inverted index in tables of the same database: one entry per
  training, holding the title and the two facts public visibility is composed of, one row per
  word of that title so that a search seeks instead of scanning, and one row per topic the training
  is filed under (ADR 0069). One adapter writes it, the query
  port reads it, and `GET /Catalog/trainings` is its first reader. Since ADR 0062 it has a second,
  `GET /Catalog/trainings/{id}`, which asks this index one question only — is this training on
  offer — and reads the write model for everything it then shows. Those two were the whole
  anonymous surface for one merge and have not been since: the facets, the trainer's public page,
  the two portrait addresses and the contact door joined them, and a counted claim now holds the
  size of that surface rather than a sentence naming its members (ADR 0069, ADR 0070, ADR 0082).
- **Fed by:** the transactional outbox, end to end. Every change that alters what a visitor
  would be shown commits its own fact with it — `TrainingCreatedIntegrationEvent`,
  `TrainingEditedIntegrationEvent`, `TrainingTransferredIntegrationEvent`,
  `TrainingPublishedIntegrationEvent`, `TrainingUnpublishedIntegrationEvent`,
  `TrainingDeletedIntegrationEvent`, `TrainingWithheldIntegrationEvent`,
  `TrainerSuspendedIntegrationEvent` and `TrainerReinstatedIntegrationEvent` — and the delivery
  worker replays each fact into this port after the commit (ADR 0002, ADR 0024, ADR 0025) — the
  index only ever learns of trainings the database accepted. A transfer is an indexing event like
  the others: what a public search would show changes, because the training is filed under a
  different trainer. The last three are the sanctions (ADR 0056), and the two trainer facts are
  why this port speaks about a catalog at all: a suspension writes to no training, so the index
  is told about its owner once instead of about each training in turn. A fact says what to look at
  again, and the index follows the present state of the training and its trainer. A fact delivered
  late or twice therefore changes nothing a visitor sees
  ([DSC-03 and FCT-01](../functional/catalog-rules.md)).

---

## Context — Media Storage

**Generic.** Bytes under a key.

- **Language:** `ObjectKey`, `StoredObject`, and three operations — put, get, delete. No bucket, no
  endpoint, no URL. `ITrainerPhotoStore` sits above it and is the only thing that knows a key looks
  like `trainers/{trainerId}/{photoId}`.
- **Aggregates:** none. The domain holds a photo's *identity* and never its address.
- **Status:** implemented, against SeaweedFS through the S3 protocol. There is deliberately **no
  `Replace` operation**, and that absence is the safety argument — see
  [ADR 0021](../adr/0021-store-a-photo-beside-the-row-that-names-it.md).

---

## Context — Catalog Discovery

**Emerging, and now partly visible.** The public site: search trainings, browse by topic, read a
trainer's profile.

This context still does not exist as a context — it owns no store of its own, and what a visitor
reads is served by Training Catalog over Search Indexing's index and, under a training, by
Scheduling's offered sessions (ADR 0128) and public reviews (ADR 0223). ADR 0062 made the reading exist at all, with two anonymous
endpoints and two screens above them; the surface has grown since, as the list below says. A reader
should know which of the things below were built for a context that may never be extracted:

- **The search index** exists and answers (ADR 0059), through `ITrainingSearchQuery`, and the facts
  that maintain it — `TrainingCreatedIntegrationEvent`, `TrainingEditedIntegrationEvent`,
  `TrainingTransferredIntegrationEvent`, `TrainingPublishedIntegrationEvent`,
  `TrainingUnpublishedIntegrationEvent`, `TrainingDeletedIntegrationEvent`,
  `TrainingWithheldIntegrationEvent`, `TrainerSuspendedIntegrationEvent` and
  `TrainerReinstatedIntegrationEvent` — already land durably in the outbox on every commit.
- **The catalog's two reads** exist and are anonymous (ADR 0062): a paged title search over the
  index, and a reading of one offered training that takes its *visibility* from the index and its
  *content* — description, prerequisites, acquired skills, topics, and the trainer's name — from the
  write model, live. Screens sit above them, behind no session at all: `/catalog`, also served at
  the root address, `/catalog/{id}` and, since ADR 0070, `/catalog/trainers/{id}`.
- **The portrait is published**, at `GET /Catalog/trainings/{id}/photo/{photoId}` — an address
  naming a training and a photo and never a person, which is both what a visitor can have been given
  and what makes its year-long `immutable` cache true by construction. What made it publishable is
  ADR 0063: the metadata ADR 0021 deferred stripping is stripped when the bytes arrive, the domain
  records that it was, and a portrait carrying no such record is refused. The authenticated
  `GET /Trainer/{id}/photo` stays where it is, addressed by identifier rather than by `me`, and now
  says `max-age` with an `ETag` instead of `immutable` — its address does not name the photo, so its
  bytes do change.
- **The catalog's facets** exist (ADR 0069): the index files each entry under the topics its
  training declares, `GET /Catalog/topics` counts the offered shelves — absent rather than zero —
  and the search takes a `topic`. The first word of this context's expected language, spoken by
  running code. ADR 0080 turned that word plural: the search takes as many shelves as a visitor
  ticks and answers whatever sits on at least one of them, and the counts answer the term they
  typed rather than the whole catalog.
- **The trainer's public page** exists (ADR 0070): `GET /Catalog/trainers/{id}` answers who an
  offering person is and what they offer — visibility from the index, identity read live from the
  write model — and the navigation runs both ways between a training and its author. Offered or
  invisible: a person with nothing on offer answers the same 404 as one who never existed.
- **The CQRS query side** already projects straight into DTOs without loading aggregates, which is
  the shape a public read model wants.

**Expected relationship:** downstream of Training Catalog, fed by the integration events the
outbox already stores, with its own read model. It would own no aggregate — a discovery context
reads, it does not decide. What is missing is no longer a store, and no longer the experience
either: ADR 0059 built the one and ADR 0062 the other. What is missing is the reason to extract a
context — a store shaped by how a visitor browses rather than by how a trainer writes. The
facets, the trainer's public page and the second order were all on that list and arrived without
needing one (ADR 0069, ADR 0070, ADR 0071), which is itself evidence: until something on it
cannot be served this way, a page over the same database is the honest size of it.

**Expected language:** *catalog*, *search result*, *facet*, *listing* — deliberately different
words from the write side, because a search result is not a `Training`.

---

## Context — Scheduling

**Core.** A trainer plans when, where and for how many a training is delivered.

### Responsibility

Own everything that is true about one planned delivery of a training: the occurrences it is made
of, how and where it is delivered, when it can be enrolled in, how many seats are taken and by whom,
what its trainer is already committed to, and whether each occurrence of it was given. What the training *is* stays the Training Catalog's.


### Ubiquitous language

Every term below is a type in `src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain/`. The
name in the document *is* the name in the code, as it is for the catalog.

| Term | What it means in this business | Rule it carries |
|---|---|---|
| **TrainingSession** | One planned delivery of a training. A draft can be empty, but publication requires at least one occurrence | Aggregate root; born a draft, for one training and one trainer |
| **TrainerCalendar** | Everything one trainer is committed to deliver | Aggregate root; one per trainer, identified by the trainer; refuses an overlap |
| **TrainingSessionStatus** | Where a session stands | `Draft`, `Published`, `Canceled`, `Completed` or `Discarded`. Canceled and completed sessions refuse every change. Only drafts without enrollment history can be discarded. The same commit removes them |
| **AttendanceSheet** | What was recorded of one occurrence: who was there, and whether the occurrence was given | Aggregate root; one per occurrence, opened by its trainer, by the cancellation of a session after the occurrence began, or by the settlement ([ADR 0149](../adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)); lists the enrollments that held a seat for that occurrence, and the guests who make up a class there, marked as such ([ADR 0200](../adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md)). The trainer can close it after the occurrence ends. Cancellation can record an interruption before then (ADR 0162). Its outcome never changes ([ADR 0145](../adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)) |
| **EvaluationScore** | A grade for one attendee | Integer from 0 to 10. A grade below 6 requires an explanation. Below 3 it is negative. |
| **FeedbackSurvey** | Who may give an opinion of one completed session, and until when | Aggregate root; one per completed session, open for 14 days. It invites the confirmed participants present or late at one class or more, and holds no answer ([ADR 0220](../adr/0220-keep-the-author-of-every-answer-and-never-show-them.md)) |
| **FeedbackAnswer** | What one participant thinks of the trainer and of the training | Aggregate root; one per enrollment, held by a unique index. It names its author and shows them to nobody. Its author changes it until the survey closes and deletes it at any time (ENR-110 to ENR-112) |
| **ReviewSubject** | Which of the two comments is meant | `Trainer` or `Training` |
| **ReportGround** | Why a comment is reported | `Insulting` or `Discriminatory`. A low rating is no ground |
| **ReportStatus** | Where the report of a comment stands | `Pending`, `Kept` or `Removed`. The `CommentReport` belongs to the answer, one per comment at most, and never says who reported (ENR-115 to ENR-117) |
| **RemovedAnswer** | An answer the administration removed, with both its reviews and what was decided about it | Aggregate root. It replaces the answer in the same save and warns its author, whom it forgets when their enrollment is unlinked. It is deleted then if that warning may still count ([ADR 0222](../adr/0222-remove-the-whole-answer-and-count-it-as-a-warning.md), ADR 0225) |
| **FeedbackRight** | What counts against a warned member: their active warnings and the end of a suspension | Aggregate root, under the identifier of the account, for a warned member alone. The third active warning suspends stars and comments for 90 days, and time alone gives the right back ([ADR 0225](../adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md)) |
| **Warning** | One removal that counts against its author | The instant of the decision and its ground. It ends 90 × 24 hours later |
| **AuthorSearch** | Who looked for the author of a removed comment, when and why | Aggregate root. It never says whom it found (ENR-121) |
| **SearchReason** | Why an administrator looks for an author | From 1 to 500 characters, read by the administration alone |
| **SubjectReview** | One participant's review of the trainer or of the training | A whole number of stars from 1 to 5, required, and an optional comment of 1,000 characters at most (ENR-96, ENR-109) |
| **FeedbackAverages** | What the trainer and the administration read | The mean stars of the trainer and of the training, to one decimal, from the first answer and while the survey is open too. It tells neither how many answered nor who (ENR-98) |
| **PublicRating** | What anybody reads of the ratings of a trainer or of a training | The mean stars to one decimal, with their range. It exists from the first rating on ([ADR 0223](../adr/0223-publish-the-reviews-without-saying-who-when-or-how-many.md)) |
| **RatingRange** | How many ratings stand behind a public average | Fewer than 5, 5 or more, 20 or more, or 100 or more. The exact number is never told (ENR-126) |
| **OccurrenceEvaluation** | One revision of the trainer's assessment of an attendee | Grade, comment and conduct motives for one enrollment on one sheet. Only the latest eligible revision contributes to the session average (ADR 0167). |
| **AttendanceEntry** | One participant's line on a sheet | The enrollment, the seat for that occurrence and one mark; every mark begins `NotRecorded` |
| **AttendanceCorrection** | A change between recorded marks | The entry keeps both marks, the authenticated author and the instant (ATT-05) |
| **AttendanceCorrectionReason** | The confidential justification for an administrative correction | Required for each administrative change, 1 to 500 characters after trimming. The trainer sees the change without the reason (ATT-13). |
| **AttendanceReview** | A challenge to the participant’s own entry on an existing sheet | One pending request per entry. A refusal permits one appeal. Decisions check the current mark and correction count. Approval follows the administrative correction rules and supplies a missing mark once the trainer’s window has closed (ADR 0198). The receipt expires with the evidence (ATT-31). |
| **ReviewedMark** | The mark and correction count the administrator saw | Every correction requires a fresh decision, even if the mark returns to its former value (ATT-31). |
| **LateOfferRevision** | The terms a member reviewed for one late invitation, or for a seat held before the opening | Acceptance requires the same dates, postponements, place, seat and total price (ENR-61, WAI-13). |
| **DeclinedOffer** | A member's refusal of an onsite seat, spoken or silent | The member and the instant that counts: their answer, or the deadline they let pass. It ends what they asked before that instant (WAI-16). |
| **AttendanceObservation** | Private text about one participant on one occurrence | Requires a mark, including Absent. Independent of grades (ATT-27) |
| **MemberAppointment** | A class a member attends or teaches | Combines a dated schedule with the actual onsite location, when known, to check neighboring trips (ENR-60). |
| **TravelAcknowledgment** | A member's acceptance of one exact travel warning | Carries the reference of the warning shown. Any change to the trip or the session needs a new one (ENR-60). |
| **AbsenceReport** | A declaration for a single occurrence on a confirmed enrollment | Holds the optional request, the administrator who reviewed it, the time and the decision independently of the attendance mark (ATT-29, ATT-30). |
| **AttendanceMark** | What the trainer saw of one participant during one occurrence | `NotRecorded`, `Present`, `Late` or `Absent`; the trainer takes the last three; a mark proves nothing about the occurrence and refunds nothing |
| **OccurrenceOutcome** | What happened during one occurrence | `Given`, when the trainer closes the sheet; `NotGiven`, with a cause and an optional confidential note; `Interrupted` when cancellation cuts an occurrence short (ADR 0162), or `PresumedGiven` after seven days without a verdict; recorded once |
| **AttendanceInterval** | A visit or break observed to the minute | A visit may have just an arrival or departure. A break must have both endpoints (ATT-32) |
| **AttendanceTime** | A participant’s visits, known breaks and observed end of teaching | The sheet retains attributable revisions and derives minutes only from complete evidence on the current schedule (ATT-32) |
| **TeachingRecord** | Actual minutes taught excluding breaks | One trainer declaration after interruption. Administrative corrections retain the reviewed history, author, instant and private reason. A disputed presumption may be corrected directly. Only the latest minutes count toward delivery, up to the planned duration (ATT-11, ATT-23, FIN-12, ADR 0182) |
| **TaughtMinutes** | How long a class was actually taught, without its breaks | A whole number of minutes, zero when nothing was taught |
| **NotGivenCause** | Why a trainer says an occurrence was not given | `TrainerUnavailable`, `VenueUnavailable` or `Other` |
| **OccurrenceSchedule** | When an occurrence takes place | Two instants, the end after the start; written in Brussels time, and the hour that does not exist or happens twice is refused |
| **OccurrenceRepetition** | A preview of independent occurrences | Keep Brussels hours and the total count while skipping Sundays and Belgian statutory holidays |
| **OccurrenceReschedule** | One move of an occurrence, as it is kept | From when, to when, by whom, at what instant, in which category, with what note |
| **CanceledOccurrence** | One occurrence called off while its session goes on | Its former schedule, its seats, its cause, its author and what happened to it before; it leaves the schedule and stays on record ([ADR 0194](../adr/0194-cancel-one-occurrence-and-go-on-with-the-others.md)) |
| **OccurrenceVenue** | Where one occurrence is held when it is not in its session's place | A physical address and the capacity of its room ([ADR 0195](../adr/0195-hold-one-occurrence-elsewhere-when-its-room-is-lost.md)) |
| **VenueChange** | One move of an occurrence to another place, as it is kept | From where, to where, why, by whom and at what instant |
| **VenueChangeReason** | Why an occurrence is held elsewhere | Required; 1 to 500 characters, trimmed; confidential, never told to participants |
| **ReplacementOutcome** | An update on temporary teaching cover | `Pending`, `Accepted`, `Declined`, `Expired` or `Unavailable` for an invitation. `Postponed` for a class without confirmed cover at its start (ADR 0183), or one an organizer postpones, with the colleague who held it (NOT-54). `TakenBack` when the trainer teaches after all, `Withdrawn` when that leaves a colleague no longer needed, and `ReturnRequested`, `ReturnAccepted`, `ReturnDeclined`, `ReturnExpired`, `ReturnUnavailable` or `ReturnWithdrawn` for a class asked back (ADR 0212). `GivenUp` when a colleague can no longer teach a class they accepted, and `Withdrawn` also for an earlier invitation to a class a colleague holds (ADR 0214). |
| **RescheduleReason** | Why an occurrence is moved | `Planned` or `Unforeseen`; a planned move needs 48 hours of notice, an unforeseen one waives it |
| **RescheduleNote** | What the person who moved an occurrence wrote about it | Optional; at most 500 characters |
| **SessionCancellation** | Why and when a session was canceled, and by whom when a person did it | Recorded by every cancellation, the trainer's and the system's alike |
| **CancellationCause** | Why a session was canceled | `TrainerUnavailable`, `VenueUnavailable`, `InsufficientDemand` or `Other`, chosen by the trainer; `TrainingWithdrawn`, `TrainerWithdrawn` or `BelowMinimum`, recorded by the system alone |
| **CancellationNote** | What the trainer wrote about canceling a session | Optional; at most 500 characters; confidential, never told to participants |
| **DeliveryMode** | How a session is delivered | `Onsite`, `Remote` or `Hybrid` |
| **DeliveryChoice** | The kind of seat a participant takes | `Onsite` or `Remote`; only a choice the session's mode offers |
| **DeliveryConfiguration** | A mode with everything it needs and nothing it does not | A place and its capacity, a remote room, or both; a missing or superfluous part is refused. Only the room has a capacity |
| **TrainingLocation** | The place where the on-site part is delivered | A venue, an address and how to get in; a value the session carries, not a reference to a catalog of places |
| **VenueName** | What a place is called by the people who go there | Optional on a place; when given, not blank and at most 100 characters |
| **RoomCode** | The identifier of one managed physical room across sessions | A shared postal address does not imply a shared room. The same code reserves the same room regardless of its display name (SES-28). |
| **PostalAddress** | The postal address of a place | Street, postal code and city, each required and bounded |
| **AccessInstructions** | What a participant needs to know to get in | At most 500 characters |
| **RemoteAccess** | How the remote part is joined | An absolute HTTPS address, and what to know before opening it |
| **Capacity** | How many seats a room offers | At least one; a remote room has none |
| **MinimumParticipants** | The number below which a session is not worth delivering | Required to publish; at least one, and never above the room's capacity in a session held in a room alone, nor set above that of an occurrence held elsewhere; until enrollment is settled, the places of guests leave it within reach there; held to once, when the enrollment closes |
| **Price** | What a seat in a session costs, in euros | An amount excluding VAT, from 0 to 100,000 euros, to the cent, and a Belgian rate of 0, 6, 12 or 21 %; the session's, not the training's; required to publish, frozen by the first enrollment ([ADR 0124](../adr/0124-price-a-session-not-a-training.md)) |
| **EnrollmentPeriod** | When a session can be enrolled in | Closes after it opens; at publication and afterwards, closes no later than the first occurrence starts and has not closed yet; frozen by the first enrollment |
| **SeatOccupancy** | How many seats are taken, in the room and in the remote room | Kept by the session for its participants; moved by the session alone, when `EnrollmentDomainService` asks |
| **OccurrenceOccupancy** | How many seats are taken at one occurrence, and how many of those in the room are guests' | Kept by each occurrence, guests and places held for a make-up proposal included; moved with the guest's own count, so neither drifts from the other; never above the room's capacity for the seats in the room ([ADR 0211](../adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)) |
| **CalendarCommitment** | One stretch of a trainer's time that is spoken for | A session and occurrence ID, a schedule and the physical address when known. Only the calendar reserves a commitment. |
| **Unavailability** | A private period when a trainer cannot teach | Identified by `UnavailabilityId`, with its start included and end excluded. Existing commitments remain until the trainer moves them. |
| **RefundEntitlement** | What a participant is owed for undelivered teaching at cancellation or completion | Weight each occurrence once by duration. Round the undelivered share of the agreed price including VAT up to the cent. An absence changes nothing. Insufficient evidence leaves the amount pending, unless the session is free (FIN-02, FIN-07–13, FIN-16, ADR 0182) |
| **Enrollment** | One member's place in one session, including the history of how participation ended | Aggregate root; a seat of a kind the session offers, at the price agreed to then, which the session's later price does not move, and under the title its training carried then; one holding a seat per member and session; a member who withdraws and enrolls again starts a new one. Before either session starts, a participant can exchange seats at the agreed price in one transaction. An `EnrollmentTransferId` links the withdrawal and the new enrollment without moving attendance or evaluations (ENR-62). A withdrawal keeps whether it is refunded, settled when it is made (FIN-26) |
| **AgreedTitle** | What a training was called when a seat was taken in it | 1 to 100 characters, trimmed, the same whatever its capitals; set once, when the enrollment starts, and absent when no title could be kept; read by its participant beside the present title ([ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)) |
| **StatedPrerequisites** | What a training asks of its participants when one of them wants a seat | 1 to 500 characters, trimmed, as the Catalog states them; a training may state none; turns a member's confirmation into a declaration and never judges their level |
| **PrerequisitesReference** | Which exact text of the prerequisites a member read | Sent back to confirm that text; any change to the text gives another reference |
| **PrerequisitesDeclaration** | What a participant confirmed about the prerequisites, and when | Set once, when the enrollment starts; verified by nobody, and read by its participant alone; cleared when the enrollment is unlinked ([ADR 0203](../adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)) |
| **OccurrenceSeatChange** | One change of the seat a participant holds for one occurrence, as it is kept | The occurrence, the seat left, the seat taken and the instant; always to the other kind of seat; the seat held on an occurrence is the seat of the last change made for it, or the seat enrolled in ([ADR 0142](../adr/0142-let-a-participant-change-seat-for-one-occurrence.md)) |
| **DeclinedOccurrence** | One moved occurrence a participant gave up, keeping the others | The occurrence, the start declined and the instant, before that start; final ([ADR 0196](../adr/0196-let-a-participant-decline-one-moved-occurrence.md)) |
| **ParticipationBreak** | The occurrences one participant misses by agreement, keeping every seat | Named occurrences and a later one to come back for, never a range of dates; asked for, then answered, then perhaps ended early; one open at a time; only an approved one takes the participant off a sheet ([ADR 0199](../adr/0199-keep-the-seat-of-a-participant-on-break.md)) |
| **BreakOccurrence** | One occurrence named in a break | The occurrence and the start the participant was shown; one that moved since makes the request stale |
| **BreakDecision** | The trainer's answer to a request for a break | Who answered, when and whether they approved; never before the request |
| **ParticipationBreakStatus** | Where a break stands at an instant | `Requested`, `Lapsed`, `Retracted`, `Refused`, `Approved` or `Ended`; derived from the break and the occurrences yet to begin, never stored |
| **AccommodationRequest** | The practical needs a participant shares in order to attend, on their enrollment alone | At least one need, each once, never without a consent; replaced whole, and deleted when the enrollment or the session ends; no event carries it ([ADR 0202](../adr/0202-keep-a-participants-practical-needs-on-their-enrollment-alone.md)) |
| **AccommodationNeed** | One thing to arrange for a participant, never why | One of five values. A refusal does not repeat what was sent |
| **AccommodationConsent** | The participant's agreement to share their needs | Exists only once given, with its instant |
| **MakeUp** | One absence followed up in one class of another session of the same training | Aggregate root; names the enrollment and never the account; one open per absence, which a filtered unique index settles; the place itself is counted by the host occurrence, from the proposal on ([ADR 0200](../adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md), [ADR 0211](../adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)) |
| **HostClass** | The class proposed or booked to make up another | Its session, its occurrence and the start the participant was shown; one that moved since asks for a new confirmation |
| **MakeUpDates** | The instants a make-up lives by | The missed start, ninety days after which no class may start, and the end of the three days to confirm, never past the class's start |
| **SpentProposals** | What one absence has used of its three make-up proposals | From 0 to 3; carried from one request to the next; what the trainer or the calendar decides uses none (ENR-103) |
| **MakeUpStatus** | Where a make-up stands | `Requested`, `Proposed` or `Booked` while open; `Refused`, `Canceled`, `Closed` or `Missed` once over |
| **MakeUpStep** | What just happened to a make-up | What a notice is about, such as `Moved` or `Reopened`, which the status alone would not tell |
| **LostTeaching** | The occurrences one participant was promised and no longer has | Those canceled since they enrolled and those they declined, each counted once; owed at the end by duration |
| **RoomClosure** | Rooms nobody can book for whole days, for maintenance or because their building is shut | Aggregate root; declared and lifted by the administration, never edited. It shows the classes booked in it and changes none ([ADR 0205](../adr/0205-close-a-room-without-moving-the-classes-already-booked-in-it.md)) |
| **ClosedRooms** | The rooms one closure names | 1 to 50 room codes, each once, in one order; a site is the list of its rooms |
| **ClosurePeriod** | The days a closure lasts | A first and a last day, both closed, in Brussels time; it says whether a class falls in it |
| **ClosureReason** | Why the rooms are closed | 1 to 500 characters, read by the administration alone |
| **ConductMotive** | The trainer's confidential reason for refusing a seat | One of seven values. Only Other requires a trimmed explanation of 1–500 characters. Evaluations use the same list. |
| **Reprimand** | A formal warning for a single incident during the enrollment | Records the severity, decision maker and time. The decision to exclude remains separate. |
| **ReprimandSeverity** | How serious a formal warning is | Three minor warnings, two serious warnings or one of each permit a decision. |
| **DisciplinaryJustification** | The written reason for a reprimand, its correction or a reinstatement | Required, not blank, trimmed |
| **ExclusionMotive** | The grounds and explanation for ending participation during a session | Physical assault, a death threat, harassment or theft can justify immediate exclusion. |
| **ExclusionDocument** | Evidence of the individual handover and the response | A timely signature authorizes an established entitlement for settlement. It states when the session began and when the exclusion was decided, never an end of the session (ENR-105). |
| **HandoverStep** | What staff attest about handing over an exclusion | `InPerson` or `Video` for the meeting, `Refused` when the participant does not sign, `Handwritten` or `Electronic` for the signature |
| **CorrectedExclusion** | The original decision and its administrative correction | Retains the decision maker, grounds and time together with the administrator and the correction time. |
| **EnrollmentStatus** | Where an enrollment stands | `Confirmed`, `Withdrawn`, `Left`, `Refused`, `Excluded` or `Canceled` with its session. Confirmation survives the last occurrence and carries no attendance verdict. |
| **EnrollmentDomainService** | The one way a seat is taken, changed for an occurrence or given back | Domain service; refuses the session's own trainer, an address not verified and a second seat, then asks the session for the seat and starts the enrollment; changes the seat of one occurrence until forty-eight hours before it starts; withdraws only before the first occurrence starts, gives each occurrence's seat back ([ADR 0127](../adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)) and settles whether the withdrawal is refunded, seven days before the first class at the latest ([ADR 0227](../adr/0227-refund-a-withdrawal-made-seven-days-before-the-first-class.md)); gives back an erased account's seat without announcing it, refunded as a withdrawal at the instant of the erasure would be, and ends an enrollment as `Canceled` when its session is ([ADR 0135](../adr/0135-cancel-the-enrollments-with-their-session.md)); takes the place of a guest for one occurrence when it is proposed, keeps or exchanges it at the confirmation, and gives it back, once its time to answer is over included ([ADR 0200](../adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md), [ADR 0211](../adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)) |
| **TrainingSessionPlanningDomainService** | The one way a session and its trainer's calendar change together | Domain service; plans, moves, removes and reschedules an occurrence, cancels and discards a session, withdraws its training or its trainer, and settles its enrollment at the close; asks the session first, the calendar second, and changes both or neither |
| **TrainingWithdrawal** | How a training left the trainer who planned its sessions | `Final` for a deletion or a transfer, `Reversible` for an unpublication or a withholding. A published session with occupied seats stays open only to its current participants |
| **TrainerWithdrawal** | How the trainer of a session was taken away from it | `Final` for a deletion with the account, `Reversible` for a suspension. Either cancels published sessions unless already over. Suspension preserves all drafts |

Three of those words are worth pausing on.

**A session is not a training.** The catalog describes what is taught and changes rarely; a session
says on which days, in which room, for how many, and changes until somebody has enrolled. The
session names its training by an identifier of its own, `TrainingId`, and copies nothing of it but
a starting price, taken once when the session is created and the session's own from then on
(ADR 0125). An enrollment keeps two things more: the title its training carried when the seat was
taken, which a later rename does not move ([ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)), and the
prerequisites its participant confirmed ([ADR 0203](../adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)).

**An occurrence is one sitting.** A two-day session has two, `TrainingOccurrence`s the session
holds and nobody reaches except through it. Its schedule is asked for the way people write one —
a day and two times of day in Brussels — and kept as two instants, which mean the same thing
wherever they are read.

**A calendar is the trainer's, not the session's.** A session cannot see the other sessions of its
trainer, so *a trainer is never in two occurrences at once* has no home in it. The calendar is that
home. Every change that concerns both — planning, moving, removing or rescheduling an occurrence,
canceling or discarding a session, withdrawing its training or its trainer, settling its
enrollment, changing delivery or publishing — is made through `TrainingSessionPlanningDomainService`, and
the aggregates' halves of it are reachable through nothing else
([ADR 0117](../adr/0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)).
The application commits the two in one transaction, and two requests taking the same slot both
change the same calendar, whose version lets exactly one through. A slot is taken from the draft
onward.

### Aggregates

- `TrainingSession` — the occurrences, the delivery, the enrollment period, the minimum of
  participants, the price, the seats taken and whether anyone has ever enrolled.
- `TrainerCalendar` — the trainer’s commitments, travel constraints and private periods of unavailability.
- `Enrollment` — one member's seat in one session, and what became of it.
- `AttendanceSheet` — what was recorded of one occurrence of a session, and whether it was given.
- `FeedbackSurvey` — who may give an opinion of one completed session, and until when.
- `FeedbackAnswer` — what one participant thinks of the trainer and of the training, who they are, and the reports of
  their comments.
- `RemovedAnswer` — an answer the administration removed, by whom and why.
- `FeedbackRight` — the warnings that still count against a member, and until when they may not answer surveys.
- `AuthorSearch` — who looked for the author of a removed comment, when and why.
- `MakeUp` — one missed class to follow in another session, and what became of the request.
- `RoomClosure` — the rooms closed for a period, by whom, and whether they were reopened.

Each is its own consistency boundary, and they name each other by identifier only. They commit
together through `ISchedulingUnitOfWork`, in `SchedulingDbContext` and the `scheduling` schema
([ADR 0114](../adr/0114-give-each-bounded-context-a-persistence-of-its-own.md)).

### Invariants

- A session belongs to one training and to the trainer who owned that training when the session
  was created.
- An occurrence ends after it starts, is not planned in the past, and overlaps no other occurrence
  of its session.
- A trainer is never committed to two occurrences at once, across all their sessions.
- Scheduling previews dates without reserving them and saves a selection in one transaction
  (SES-08, SES-23–27). Each occurrence starts on an eligible Brussels date and ends no later
  than the following midnight. Sundays and Belgian statutory holidays are excluded.
- The schedule freezes at the first enrollment, not at publication, and stays frozen even if that
  seat is released. From then on an occurrence moves only by a reschedule, which keeps its
  duration and records itself. A published occurrence that has begun already moves only that way,
  and is no longer removed, so a session that has begun stays begun (LIF-05, RES-12, RES-13).
- The first enrollment also freezes the delivery's mode and place, the enrollment period, the
  minimum of participants and the price, and they stay frozen even if that seat is released. The
  room's capacity and the remote room's address and instructions still change. With nobody ever
  enrolled, a place held for a guest freezes the schedule, the mode and the place, and an
  occurrence once held elsewhere freezes the mode and the place (SES-16, SES-17). A replacement
  that holds the session freezes all three too (SES-35).
- A room's capacity never drops below the seats already taken in it at the occurrence with the highest onsite occupancy, and a
  minimum never exceeds what the delivery can seat, and is never set above what it can seat at an
  occurrence held elsewhere.
- A published session keeps at least one occurrence.
- A planned reschedule gives 48 hours of notice; an unforeseen one does not. Only an occurrence of
  a published session that is not over yet is rescheduled.
- Only a draft without enrollment history can be discarded (LIF-07). A published session is canceled instead, unless every one of its
  occurrences is already over; a session still under way may be canceled.
- Every cancellation records why, and when: a cause the trainer chose among four, with an optional
  confidential note and the account that canceled, or a cause only the system records — a
  withdrawn training, a withdrawn trainer, a minimum not reached.
- A canceled session ends the enrollments that still held a seat in it, in the save that canceled
  it: each becomes `Canceled`, a withdrawn one stays withdrawn, and the seats stay counted
  ([ADR 0135](../adr/0135-cancel-the-enrollments-with-their-session.md)).
- A participant on break keeps every seat, and is expected at none of the classes the break names,
  from the approval of the session's trainer until the return or an earlier end. An enrollment has
  one open break at most, which ends with it
  ([ENR-67 to ENR-73](../Scheduling/business-rules/pauses-and-make-up-sessions.md),
  [ADR 0199](../adr/0199-keep-the-seat-of-a-participant-on-break.md)).
- An enrollment gives one answer at most to the survey of its session. The answer keeps the account of its
  author, and no response, message or event names them. Its stars count at once. It is changed only until the
  survey closes, and deleted with the account that gave it. It loses its author in the save that unlinks its
  enrollment ([ENR-95 to ENR-114](../Scheduling/business-rules/surveys-and-responses.md),
  [ADR 0220](../adr/0220-keep-the-author-of-every-answer-and-never-show-them.md)).
- An answer the administration removed is one warning to its author, even when both comments are at fault, and none during a
  suspension. A warning counts for 90 days. The third active one refuses their stars and comments for 90 days, new or
  changed. Two removals decided at once for one member never count the same warnings. A removed answer is never given again for
  the same enrollment ([ENR-115 to ENR-123](../Scheduling/business-rules/public-reviews-and-moderation.md), [ADR 0222](../adr/0222-remove-the-whole-answer-and-count-it-as-a-warning.md), [ADR 0225](../adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md)).
- Anybody reads the ratings and comments of a training or of a trainer while its page is public. They follow the
  session they are about, so a training that moves keeps its own, and its former trainer keeps theirs
  ([ENR-125 to ENR-128](../Scheduling/business-rules/public-reviews-and-moderation.md),
  [ADR 0223](../adr/0223-publish-the-reviews-without-saying-who-when-or-how-many.md)).
- A guest who makes up a missed class holds a place on that date alone, taken after the waiting
  list. The host session counts them in the room of that occurrence, and nowhere else. The absence
  stays recorded, and is made up once at most
  ([ENR-74 to ENR-84](../Scheduling/business-rules/pauses-and-make-up-sessions.md),
  [ADR 0200](../adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md)).
- That place is held from the trainer's proposal, for three days and never past the start of the class.
  A participant has one make-up place in a class at most, whichever absence it is for.
  A missed class gives three proposals at most, and only what the participant decides uses one. In a
  session held in a room alone, the capacity less the guests of a date stays at or above the minimum
  until enrollment is settled
  ([ENR-100 to ENR-104](../Scheduling/business-rules/pauses-and-make-up-sessions.md),
  [ADR 0211](../adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)).
- A reservation changes the session and calendar together. A trainer can declare an
  unavailable period independently. It prevents new bookings and flags commitments that
  need to move. The calendar requires 60 free minutes between physical locations and
  keeps medical evidence outside the system (CAL-04–11).
- A session is published with everything at once: an occurrence, none started, a delivery, an
  enrollment period that has not closed yet and closes no later than the first occurrence, a
  minimum of participants, a price, and a training on offer, which the session asks the Catalog for itself
  ([ADR 0119](../adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)).
  A period that opened already is accepted, and enrollment is open from publication; one that has
  closed is refused, on publication and on any later change, since nobody could join the session
  and it would only wait to be canceled below its minimum.
- A trainer can return a published session to draft only before the first occurrence starts,
  before anyone has enrolled and unless the session is kept for its participants. Its calendar
  commitments remain. The first enrollment permanently rules out both a return to draft and
  deletion. Even the last withdrawal only frees a seat. The session remains available under its
  usual enrollment rules, and the member can still read it in My enrollments. While a seat is held
  for a member before the opening, the session also stays published and its enrollment period stays
  fixed, until they answer or enrollment opens (WAI-12)
  ([LIF-05 and LIF-07](../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#session-transitions),
  [ENR-07](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#withdrawal-and-enrollment-history) and [ENR-23](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#offers-and-participant-lists)).
- A colleague asked to teach an occurrence holds the session as published while they may
  answer and once they accept, until the occurrence returns to its trainer. After they decline,
  answer too late or are no longer available, the trainer who returns the session to draft or
  gives the occurrence another time is to teach it again. The session reads as held to its
  trainer, by the same decision that would refuse the change (SES-35).
- The trainer takes back their own absence until the occurrence starts (SES-36). Once a colleague
  accepted, it returns only if that colleague agrees before the start (SES-37).
- While a colleague who accepted holds an occurrence, nobody else is asked to teach it. Only that
  colleague can give it up, until it starts. It then awaits cover, in nobody's calendar (SES-38).
  An organizer who postpones it instead frees that colleague, who is told (NOT-54).
  So does the cancellation of the session, for each class that has yet to begin (NOT-55).
- When a training leaves the catalog, published sessions with occupied seats continue for the
  remaining participants and accept nobody new. Empty published sessions are canceled unless
  already over. Account erasure or suspension cancels every published session the trainer has
  yet to finish, even with participants. Reinstatement brings no canceled session back
  ([ADR 0118](../adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)).
- A session is held to its minimum once, when its enrollment closes: canceled below it, whoever
  enrolled, and confirmed at or above it. A departure at or after the close preserves a reached
  minimum before releasing the seat. A settled enrollment period stays frozen
  ([ADR 0161](../adr/0161-preserve-the-enrollment-verdict-at-the-close.md)).
  A session that has already begun when judged stays published even below its minimum
  ([ADR 0123](../adr/0123-never-cancel-a-session-for-its-minimum-once-it-has-started.md)).
- A participant may reconfirm the first dated class in the last week (ENR-59). The enrollment
  records the revision it accepted. Silence leaves the seat and minimum count intact. The trainer
  alone sees reply totals. Only an unanswered revision warrants an invitation (NOT-34). An invitation
  recorded while its participant withdraws does not stop the withdrawal. Any other change made at
  that moment does (ENR-108,
  [ADR 0209](../adr/0209-save-a-withdrawal-once-more-past-the-invitation-to-confirm.md)).
- A session's occupancy is the count of the enrollments that hold a seat in it, and of those its
  cancellation ended: a seat is taken or given back
  by `EnrollmentDomainService` alone, with the enrollment it belongs to. Each occurrence counts the
  seats held for that occurrence, a guest's and one held for a proposal included, and the room's capacity is judged per occurrence: a participant changes seat for
  one occurrence, toward the room only while it has a seat left for that occurrence
  ([ADR 0142](../adr/0142-let-a-participant-change-seat-for-one-occurrence.md)). A member holds one seat
  per session, which a filtered unique index settles when two requests race; they do not enroll in
  a session of their own, nor before proving their address, and withdraw only before the first
  occurrence starts. An occurrence postponed without a new date never began, so its former slot
  closes no withdrawal (ENR-10, ADR 0183). A move after a sitting began never reopens withdrawal
  or changes of seat for that occurrence. Earlier moves simply replace the schedule (ADR 0162).
  A withdrawal made at least seven days before the first class that has a date is owed the full agreed price,
  and so is one made while no class has a date. That is settled at the withdrawal, and a transfer made
  later than that loses it for the sessions that follow (FIN-26 to FIN-28, [ADR 0227](../adr/0227-refund-a-withdrawal-made-seven-days-before-the-first-class.md)).
  A canceled or a completed session refuses a withdrawal or a change of seat
  before anything the enrollment says (ENR-40). An erased account gives back its seats in sessions not begun, refunded
  as a withdrawal at the instant of the erasure would be (FIN-26), and its enrollments stay as history
  ([ADR 0127](../adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)).
- An enrollment keeps the title its training carried when the seat was taken. The title is asked of
  the Catalog once, by the step both stacks enroll through, and nothing sets it again: not a rename,
  a transfer, a withdrawal from the catalog or a deletion of the training, nor whatever ends the
  enrollment. A title that cannot be kept refuses no seat. Its participant alone reads it, beside
  the title the Catalog states now (ENR-49, ENR-50, [ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)).
- No seat is taken in a training that states prerequisites until the member confirms the text it
  states now, whether they enroll, accept an offer or a late invitation, or transfer. The enrollment
  keeps what they confirmed, and a later change of the text rewrites nothing. The declaration is
  their own: nobody verifies it, and it refuses nobody for their level
  (ENR-90–94, [ADR 0203](../adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)).
- A confirmed enrollment in a published session stays active between occurrences and becomes
  inactive at the last scheduled end. Scheduling stops returning joining details then, even
  when the attendance worker is still waiting for an occurrence outcome. Individual participation
  depends on marks and occurrence outcomes (ENR-42–43, [ADR 0166](../adr/0166-separate-enrollment-activity-from-attendance.md)).
- The former slot of an occurrence that awaits a new date is no appointment. It keeps no enrollment
  active and ends none: a confirmed seat with nothing left scheduled awaits new dates, held without
  joining details and open to withdrawal while no occurrence has begun. A seat fact carries the
  first scheduled start or none, and whoever is offered the session reads a former slot as one.
  Nothing is stored: each read derives it from the recorded postponement
  (ENR-52–56, [ADR 0186](../adr/0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md)).
- A trainer can read another trainer's latest eligible evaluation and unexpired refusal motive by participant. The
  history excludes attendance marks, correction reasons and private observations. Names
  and titles come from the current accounts and Catalog (ENR-38, ADR 0171).
- Present and late attendees require a grade per occurrence. Each evaluation window ends
  seven days after its occurrence. Missing grades never block completion or lower the
  average (EVA-01 through EVA-05, ADR 0167).
- `ParticipantRetention` limits access independently of physical cleanup. Evaluations and
  private notes expire after 12 months. Attendance and operational enrollment history expire
  after 24 months. The nightly review counts retained enrollments past that limit, those
  among them due for unlinking and those a hold keeps linked, and those with no known end
  apart, without identifying participants or removing evidence. Thirty-one days
  after that limit, cleanup unlinks each enrollment from its participant and keeps its seat,
  agreed price, agreed title and refunds, without the prerequisites declaration (RET-04, ENR-49, ENR-93, ADR 0184). A failed batch is
  retried row by row, and only a row that fails again waits for the next pass. Account erasure hides disciplinary cases
  from the roster and administrative lookup (RET-01 through RET-06, ADR 0170). Both APIs recalculate
  [session averages](../functional/participant-retention.md#session-averages) from surviving
  eligible grades. No historical average is kept, even anonymously.
- The scheduled start opens recording. Seven days after the scheduled end, first marks,
  trainer corrections and observations close together. Administrative corrections lock only the mark (ATT-13). Interruption and non-delivery freeze entries
  immediately. A given occurrence keeps its window after completion (ATT-26, ADR 0168).
- An occurrence is proven by the attendance sheet its trainer closes. No mark is taken before the occurrence has
  begun, and the sheet is closed only once it has ended. The worker presumes delivery after
  seven days for open sheets and for missing sheets of published sessions (ATT-10). Once every
  occurrence has an outcome, the worker completes the published session. A person attests a day and never a session. A canceled
  session never completes. Its cancellation records `Interrupted` for an occurrence under way,
  preserving the marks on an existing sheet or opening one in the same save (ADR 0162).
  An earlier occurrence with a sheet follows the ordinary outcome rules. After cancellation,
  missing sheets stay missing, including those from before attendance tracking began. A started
  occurrence without an outcome leaves the refund amount undetermined, unless the session is free
  (FIN-02, ATT-17, FIN-11)
  ([ADR 0145](../adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md),
  [ADR 0149](../adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)). A sheet keeps the
  schedule of its occurrence: an occurrence rescheduled after its sheet was opened takes the sheet with it, in the
  same save, and its marks stay
  ([ADR 0150](../adr/0150-keep-an-attendance-sheet-on-its-day-when-the-day-moves.md)).
- The domain is handed the present instant and never reads a clock
  ([ADR 0113](../adr/0113-hand-the-domain-the-present-instant-never-a-clock.md)).

### The boundaries with the Training Catalog and with Identity & Access, and where to see them

Scheduling references no project of the catalog, and no foreign key leaves its schema. What it
needs from the catalog, and of an account, arrives through the layers no context owns
([ADR 0116](../adr/0116-ask-another-context-through-a-port-no-context-owns.md)):

| File | What it does |
|---|---|
| `Shared.Application/Queries/ITrainingOwnerQuery.cs` | Answers which trainer owns a training, as the catalog's trainer, or that there is none. Declared where both contexts reach it, answered by the catalog's infrastructure |
| `Shared.Application/Queries/ITrainingOfferQuery.cs` | Answers whether a training is on offer — published, and its trainer not suspended — from the catalog's write model, about one training, such as that of a cancellation notice (NOT-18) or that whose reviews a visitor asks for (ENR-128), or about those of a page of a member's enrollments ([ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)). It also names which trainings of such a page the administration withholds, as identifiers and never the reason ([ADR 0187](../adr/0187-tell-a-participant-that-their-training-is-withheld-never-why.md)) |
| `Shared.Scheduling.Domain/…/ITrainingOffer.cs` and `Shared.Scheduling.Infrastructure/Queries/TrainingOffer.cs` | The port a session asks at publication, about its own training, and the adapter that passes the question to the one above ([ADR 0119](../adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)) |
| `Shared.Application/Queries/ITrainingIndicativePriceQuery.cs` | Answers the price a training suggests, in plain numbers, or none. Asked once, when a session is created, through `StartingPriceFactory`; the session keeps its own price afterwards ([ADR 0125](../adr/0125-start-a-session-from-the-price-its-training-suggests.md)) |
| `Shared.Api/Authorization/ActiveTrainerPolicy.cs` | The name of the policy that refuses a suspended trainer. Scheduling's writes carry it; the catalog decides it |
| `Shared.Scheduling.Domain/TrainingId.cs` and `TrainerId.cs` | Scheduling's own identifiers for a training and a trainer of the catalog, so the references cross the boundary as values and never as types. A trainer is never named by the account behind them ([ADR 0120](../adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md)) |
| `Shared.Application/Queries/ITrainingTitleQuery.cs` | Answers what some trainings are called, in one question for a page of a member's enrollments and for every notice Scheduling writes, from the catalog's write model. Read when asked ([ADR 0128](../adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)). One answer is copied: the title an enrollment keeps from the moment its seat is taken, through `AgreedTitleFactory` ([ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)) |
| `Shared.Application/Queries/ITrainingPrerequisitesQuery.cs` | Answers what a training asks its participants to know, or nothing, from the catalog's write model. Asked when a member reads the text and again when they ask for the seat, through `StatedPrerequisitesFactory`. The enrollment keeps the text its participant confirmed ([ADR 0203](../adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)) |
| `Shared.Application/Queries/ITrainerPublicPageQuery.cs` | Answers which of some trainers have a public page, from the search index and through the adapter that serves the page. Asked when a refusal is emailed and when a refused enrollment is read, before either links to the trainer (ENR-107), and before a trainer's reviews are published (ENR-128, [ADR 0208](../adr/0208-link-a-refused-participant-to-the-trainer-only-while-they-have-a-public-page.md)) |
| `Shared.Api/Controllers/AnonymousControllerBase.cs` | The one open base, declared where no context owns it: the catalog's base narrows it, and Scheduling's offered sessions and public reviews derive from it, so the proxy forwards without a token exactly what a controller deriving from it serves ([ADR 0128](../adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)) |
| `Shared.Application/Queries/ITrainerAccountQuery.cs` | Answers where a notice to a session's trainer goes: the account behind the catalog's trainer, its address and its language, answered by the catalog when the notice is written |
| `Shared.Application/Accounts/IAccountNameStore.cs` and `Shared.Scheduling.Infrastructure/Queries/ParticipantVerification.cs` | What Scheduling reads of an account: the name a roster and an attendance sheet show, read when either is read, and whether a member proved their address before enrolling, asked through `IAccountVerificationQuery`. Neither is copied onto an enrollment |
| `Shared.Scheduling.Application/Queries/IParticipantAccountQuery.cs` and `Shared.Scheduling.Infrastructure/Queries/ParticipantAccountQuery.cs` | Where a participant's notice goes and in which language: the account's address, name and language, read from the Identity store when the notice is written and never copied onto an enrollment (ADR 0091, ADR 0132) |
| `Shared.Scheduling.Application/IntegrationEventHandlers/` | Every consumer Scheduling has. Six answer the catalog's facts — `TrainingDeleted`, `TrainingTransferred`, `TrainingUnpublished`, `TrainingWithheld`, and the deletion and the suspension of a trainer — and two more answer `AccountErased`, for the seats and for the answers to surveys. Each of those commits through `ISchedulingUnitOfWork`, the one kind of consumer allowed to commit, and only by name ([ADR 0118](../adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md), ADR 0127, ADR 0220). The others write Scheduling's notices and commit nothing |

### Actors

| Actor | What they may do | Status |
|---|---|---|
| **Administrator** | Find participants with recorded marks by both names and correct one mark with a confidential reason | Implemented on both stacks. Only the trainer may supply the first mark, except in answer to a request after the trainer’s window (ADM-07, ATT-13, ATT-31). |
| **Trainer** | Create a session for one of their own trainings, plan, move and remove its occurrences, describe how it is delivered, when it can be enrolled in, the fewest participants it needs and its price, publish it, return it to draft or discard the draft before the first enrollment, reschedule an occurrence and cancel a published session, read it back and read who holds a seat; approve or refuse a participant's request for a break; propose a class to a participant who asks to make one up, or refuse; open the attendance sheet of an occurrence of their own session, take each participant's mark, close it or declare the occurrence not given, and read it | Implemented, on both stacks, with screens reached from each training's "Sessions" — the attendance sheet opens from the Planning tab (ATT-24, ATT-25), and a request for a break is answered from the Participants tab (ENR-68). A session of somebody else's is not found rather than forbidden |
| **Member** | Enroll in a published session of somebody else's, in a seat it offers, once they confirmed the prerequisites of its training; change the seat held for one occurrence; withdraw before it begins; ask for a break with a date of return, take the request back or return early; ask to make up a class they missed, confirm the class proposed or give it up; read their own enrollments, each with its session, the title enrolled under and its training's present title | Implemented, on both stacks, with screens: the catalog's training page and "My enrollments", which offers the change of seat per occurrence and the break (ENR-67, ENR-72). An enrollment of somebody else's is not found |
| **Visitor** | Read the sessions a training is offered in — when, how, where, at what price and, once enrollment is open, how many seats are left — without signing in | Implemented, on both stacks, under the catalog's training page ([ADR 0128](../adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)) |

### Business capabilities

- Create a session for a training you own. Plan its occurrences and set its delivery, its enrollment period, its minimum
  and its price, then publish it. Before the first enrollment, return it to draft and discard
  the draft. Cancel a published session until its last occurrence ends.
- Move a day before anybody enrolls and before it begins, and reschedule it afterwards, with notice.
- Enroll in a session, change the seat held for one occurrence, withdraw before it starts.
- Hold each session to its minimum once its enrollment closes (ADR 0121).
- Answer what the Catalog does to a training or a trainer, give back an erased account's seats and delete its
  answers to surveys.
- Ask those who attended a completed session to rate its trainer and its training, and show the averages (ADR 0220).
- Remove an insulting or discriminatory comment with its answer, and warn its author (ADR 0222).
- Take the attendance sheet of each occurrence, attest it or declare it not given, presume the occurrences nobody
  attested and complete the sessions whose every occurrence has an outcome (ADR 0145, ADR 0149).
- Tell the participants and the trainer what changed, and remind each participant a day before
  each occurrence.

### Use cases

Every one of them exists twice, once per application style.

| Use case | Actor | Aggregate |
|---|---|---|
| Create a training session | Trainer | `TrainingSession`, starting from the price its training suggests, asked of the Catalog through `ITrainingIndicativePriceQuery` |
| Plan an occurrence | Trainer | `TrainingSession` and `TrainerCalendar`, through `TrainingSessionPlanningDomainService`, in one transaction |
| Confirm an appointment | Member or trainer | Scheduling checks all dates across roles for this account. The refusal identifies the conflicting interval privately (USR-17). Adding or moving an occurrence of a published session is checked the same way (USR-18). |
| Move an occurrence | Trainer | `TrainingSession` and `TrainerCalendar`, through `TrainingSessionPlanningDomainService`, until the first enrollment or, once published, until it begins (RES-12) |
| Remove an occurrence | Trainer | `TrainingSession` and `TrainerCalendar`, through `TrainingSessionPlanningDomainService`, until the first enrollment or, once published, until it begins (RES-13) |
| Reschedule an occurrence | Trainer | `TrainingSession` and `TrainerCalendar`, through `TrainingSessionPlanningDomainService`; announced to the participants |
| Say how a session is delivered | Trainer | `TrainingSession`, on the version the caller read |
| Say when a session can be enrolled in | Trainer | `TrainingSession`, on the version the caller read |
| Set a session's minimum of participants | Trainer | `TrainingSession`, on the version the caller read |
| Set a session's price | Trainer | `TrainingSession`, on the version the caller read |
| Publish a session | Trainer | `TrainingSession` checks the catalog offer through `ITrainingOffer`. Scheduling also checks the physical room for each dated occurrence (SES-28). |
| Unpublish a session | Trainer | `TrainingSession` before the first enrollment and first start (LIF-05), unless a replacement still holds it (SES-35). The calendar keeps its hours |
| Take back a reported absence | Trainer or administrator | `TrainingSession` and the trainer's calendar, before the occurrence starts and while no colleague holds it (SES-36) |
| Ask for a class back | Trainer | `TrainingSession`, for an occurrence a colleague teaches and at a time the trainer is free (SES-37) |
| Give a class back or keep it | The colleague who teaches it | `TrainingSession` and both calendars, before the occurrence starts (SES-37) |
| Give up a class | The colleague who teaches it | `TrainingSession` and that colleague's calendar, before the occurrence starts (SES-38) |
| Discard a session | Trainer | `TrainingSession` and `TrainerCalendar`, through `TrainingSessionPlanningDomainService`. The same commit removes a draft without enrollment history (LIF-07) |
| Cancel a session | Trainer | `TrainingSession`, `TrainerCalendar` and its `Enrollment`s, in one transaction; announced to the participants |
| Read one own session | Trainer | `TrainingSession` |
| Read one own training's sessions | Trainer | `TrainingSession`, a page newest first; a training of somebody else's answers none |
| Read who holds a seat in one own session | Trainer | `Enrollment`, each named by its account |
| Open the attendance sheet of one own occurrence | Trainer | `AttendanceSheet`, once the occurrence has begun. After cancellation the trainer can only reopen an existing sheet, without changing it (ATT-17) |
| Record or correct attendance times | Assigned trainer or administrator | The sheet checks the current mark, window and reviewed revision. Administrative changes require a private reason (ATT-32) |
| Print an attendance statement | Enrollment owner | Scheduling combines the account name and training title with retained evidence from this enrollment alone (ENR-51) |
| Read a participation summary | Enrollment owner | Scheduling counts the owner’s marks and missing evidence separately. The printable statement still requires confirmed teaching (ENR-51, ENR-57). |
| Read the attendance sheet of one own occurrence | Trainer | `AttendanceSheet`, each participant named by their account |
| Evaluate an attendee | Session trainer | `AttendanceSheet` keeps each `OccurrenceEvaluation` revision per enrollment and occurrence (EVA-01 to EVA-04). |
| Find a participant and read their history | Any trainer | Match both names against retained enrollments. Read eligible evaluations and refusals by account, including provisional grades, without opening a session (ENR-38). |
| Read evaluations | Session trainer | Latest eligible grades and their session mean per enrollment (EVA-05). |
| Find a participant and read that person's marks | Administrator | Both names, then the selected account. No session roster (ADM-07). |
| Correct a recorded mark | Administrator | `AttendanceSheet` requires a different mark and a confidential reason. Only administration may change that mark again. Corrections stop after 24 months and cannot create a first mark without a pending request (ATT-31) or change the outcome (ATT-13). |
| Take the mark of one participant | Trainer | `AttendanceSheet`, first mark or correction within the occurrence window (ATT-05, ATT-26) |
| Offer support after repeated absences | Assigned trainer | Only the second retained absence on that trainer’s confirmed teaching for this enrollment carries a private prompt (ATT-28) |
| Report or retract an absence | Participant | A confirmed participant can change a declaration before the dated occurrence begins. The enrollment keeps the seat (ATT-29). |
| Review an absence | Administrator | An administrator decides a pending justification request independently of attendance. Unlinking the participant clears reports (ATT-30). |
| Add a private observation | Trainer | `AttendanceSheet`, any recorded mark in the same window, without a grade (ATT-27) |
| Close the attendance sheet of one own occurrence | Trainer | `AttendanceSheet`, once the occurrence has ended; the occurrence is `Given` |
| Declare an occurrence not given | Trainer | `AttendanceSheet`, once the occurrence has ended, with a cause and an optional note |
| Answer the survey of a completed session, or change the answer | Participant | `FeedbackSurvey` admits the enrollment within 14 days of the completion, after one class or more attended. `FeedbackAnswer` holds the two ratings and the comments, and keeps its author (ENR-95, ENR-96, ENR-109 to ENR-111). `FeedbackRight` refuses it during a suspension (ENR-118) |
| Read one own answer, or delete it | Participant | `FeedbackAnswer`, at any time. Deleting it takes its stars out of the averages (ENR-110, ENR-112). Not once the administration removed it (ENR-120) |
| Read one's own right to answer | Signed-in member | `FeedbackRight`: the active warnings, their grounds and their ends, and the end of a suspension. Nobody reads those of somebody else (ENR-129) |
| Report a comment | Anybody, without an account | `FeedbackAnswer`, as insulting or discriminatory. The comment stays readable (ENR-115, ENR-116) |
| Keep a reported comment, or remove its answer | Administrator | `FeedbackAnswer`, on the version read. A removal leaves a `RemovedAnswer` and warns its author on their `FeedbackRight` (ENR-117, ENR-118) |
| Look for the author of a removed comment | Administrator | `AuthorSearch`, recorded with its reason before it answers a member ID (ENR-121) |
| Read the averages of a survey | Session trainer or administrator | The `FeedbackAnswer`s of the session, from the first one and while the survey is open too, without their comments or authors (ENR-98) |
| Close rooms for a period | Administrator | `RoomClosure`, under the lock of each room; the classes already booked are shown and their trainers told (SES-30 to SES-32) |
| Reopen the rooms of a closure | Administrator | `RoomClosure`, once, until its last day ends (SES-33) |
| Read the closures and the classes they affect | Administrator | `RoomClosure`, with the bookings of its rooms that have not begun |
| Read My commitments | Signed-in member | Scheduling combines the caller’s enrollments and teaching assignments. Only the authorized detail provides access instructions (CAL-12). |
| Download My commitments as a calendar file | Signed-in member | The same read, with the commitments the member lost marked as canceled. The file gives no way in and nothing records the download (CAL-13 to CAL-18). |
| Check travel before taking an onsite seat | Member | Scheduling combines the member’s effective seat on each date with assigned teaching. Only the member sees and may accept a short trip (ENR-60, NOT-35). |
| Enroll in a session | Member | `TrainingSession` and `Enrollment`, through `EnrollmentDomainService`, in one transaction; the training's title is asked of the Catalog once and kept by the enrollment (ENR-49). The member confirms the prerequisites first (ENR-90) |
| Read the prerequisites to confirm | Member | Scheduling names the training of a published session that takes newcomers and asks the Catalog for the text through `ITrainingPrerequisitesQuery` (ENR-90) |
| Change the seat held for one occurrence | Member | `TrainingSession` and `Enrollment`, through `EnrollmentDomainService`, in one transaction; the session's version settles the last seat of the room |
| Decline one moved occurrence | Participant | `TrainingSession` and `Enrollment`, through `EnrollmentDomainService`, in one transaction. The start answered must be the present one. The enrollment and its other seats go on (ENR-64). |
| Cancel one occurrence, or hold it elsewhere | Trainer or administrator | `TrainingSession` and the calendar of whoever teaches it, through `TrainingSessionPlanningDomainService`. The slot confirmed must be the present one (CAN-07, SES-29). |
| Withdraw from a session | Member | `TrainingSession` and `Enrollment`, through `EnrollmentDomainService`, in one transaction. The member reads the refund first, and one no longer due keeps their seat (FIN-29) |
| Ask for accommodations, change or withdraw the request | Participant | `Enrollment`, once its session is known to have a class left that they attend. Withdrawing deletes the request (ENR-85, ENR-86). |
| Read the accommodation requests of a session | Responsible trainer, replacement or administrator | `Enrollment`, for the classes the caller must act on, without those missed on break. A replacement reads those they teach alone, and nobody reads a guest's from the host session (ENR-87). |
| Reconfirm attendance | Participant | `EnrollmentDomainService` checks the current first class revision and the response window. The enrollment keeps the reply (ENR-59). |
| Leave a session in progress | Participant | `EnrollmentDomainService` ends the enrollment and releases only remaining places. Started classes keep their attendance and evaluations (ENR-58). |
| Ask to make up a missed class, or take it back | Participant | `MakeUp`, through `EnrollmentDomainService`, against the sheet of the missed class and the absence report made before it (ENR-74, ENR-82) |
| Propose a class, or refuse | Trainer | The host `TrainingSession` and `MakeUp`, through `EnrollmentDomainService`, in one transaction. Only the host session's own trainer proposes (ENR-76), and the proposal takes the place (ENR-100). The session's version settles the last one (ENR-79) |
| Confirm the class | Participant | The host `TrainingSession` and `MakeUp`, through `EnrollmentDomainService`, in one transaction. The place held is kept, or exchanged for the other kind of seat (ENR-79) |
| Read the requests that await an answer | Trainer | `MakeUp`, for the trainings of their published sessions, each participant named by their account |
| Read one own enrollment, or a page of them | Member | `Enrollment`, with the title it keeps and its session, whose training's present title, place on the offer and withholding are asked of the Catalog through `ITrainingTitleQuery` and `ITrainingOfferQuery` (ENR-50). A refused one names the trainer to write to only while `ITrainerPublicPageQuery` says they have a public page (ENR-107) |
| Read a training's offered sessions | Anybody | `TrainingSession`, published, open to newcomers, enrollment not closed, closing soonest first |
| Read the public reviews of a training or of a trainer | Anybody | The `FeedbackAnswer`s of its sessions, as a `PublicRating` and the text of the comments, while the Catalog says that the page is public (ENR-125 to ENR-128) |

And six reactions, written once for both stacks, each run by the outbox after the fact it
answers was committed. A session canceled or discarded by any of them gives its trainer's hours
back, through `TrainingSessionPlanningDomainService`.

**Drafts on final withdrawal.** Deleting or transferring the training or deleting the trainer
releases the draft's calendar reservations. Scheduling discards the draft only if nobody ever
enrolled. Earlier versions allowed a return to draft after the last withdrawal. Scheduling
cancels such a legacy draft unless all its occurrences have ended, in which case it remains
a draft. Both outcomes preserve enrollment history
([INT-01, INT-02 and INT-05](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts),
[ADR 0165](../adr/0165-preserve-a-session-after-its-first-enrollment.md)).

| Fact | What happens to the sessions |
|---|---|
| `TrainingDeleted` | Empty published sessions are canceled unless already over. Sessions with occupied seats close to newcomers. Drafts follow the final withdrawal rule above. |
| `TrainingTransferred` | The same, for every session not given by the training's current owner, who plans their own |
| `TrainingUnpublished` | Empty published sessions are canceled unless already over. Sessions with occupied seats close to newcomers. Drafts are kept. |
| `TrainingWithheld` | The same as an unpublication, the notice to the participants of a session it keeps included (INT-04). Scheduling reads the training from the fact and never the reason |
| `TrainerDeleted` | Published sessions still to end are canceled, even with participants. Drafts follow the final withdrawal rule above. Only an erased account deletes a trainer |
| `TrainerSuspended` | Published sessions still to end are canceled, even with participants. Drafts keep their hours. A reinstatement brings none back |

And one reaction to a fact no context owns: `AccountErased` gives back the account's seats in the
sessions that have not begun, through `EnrollmentDomainService`, and keeps its enrollments as
history, without the accommodation requests they held (ENR-88). It also closes the account's open
make-ups and gives back the places not used yet (ENR-84). A second consumer of the same fact deletes
the account’s `FeedbackRight` and every `FeedbackAnswer` and `RemovedAnswer` still linked to it (ENR-113–114, ENR-119).

Each host periodically settles published sessions still awaiting a verdict after enrollment
closes. Cancellation below the minimum releases the trainer's hours
([ADR 0121](../adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md)).
A confirmed session is not a status: its trainer reads it as a published session whose enrollment
is settled, beside the seats taken, whether anybody ever enrolled, and whether it is kept for its
participants.

Before that settlement, the same worker gives back the places of the make-up proposals nobody
answered in time, one host session per save, to the waiting list first. It raises no event and sends
no email: both sides read it on their screens (ENR-100, NOT-41,
[ADR 0211](../adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)).

And one reaction inside the transaction: a canceled session ends the enrollments that still held a
seat in it, as `Canceled`, in the save that canceled it, whoever canceled it
([ADR 0135](../adr/0135-cancel-the-enrollments-with-their-session.md)).

Each host runs the attendance worker on a timer. Seven days after an occurrence ends, the worker
presumes delivery on an open sheet. It creates a missing sheet only for a published session.
It completes each published session whose every occurrence has an outcome. Completing raises
`TrainingSessionCompletedDomainEvent`. Scheduling logs the transition and stages the session ID
in its outbox. Notification thanks confirmed participants in their language. A thank-you
says nothing about individual attendance or the outcome of an occurrence (NOT-29,
[ADR 0180](../adr/0180-thank-participants-when-a-session-completes.md)). The save that completes the
session also deletes the accommodation requests of its participants
([ADR 0202](../adr/0202-keep-a-participants-practical-needs-on-their-enrollment-alone.md)) and opens its
`FeedbackSurvey`, to which the thank-you invites those who attended (NOT-49,
[ADR 0220](../adr/0220-keep-the-author-of-every-answer-and-never-show-them.md)). The day before it closes, whoever
has not answered is reminded once (NOT-56,
[ADR 0221](../adr/0221-remind-of-a-survey-once-the-day-before-it-closes.md)).

**Teaching choices (NOT-33).** The trainer who teaches the occurrence, including a
replacement, can adapt the methods, technologies and modules without prior approval.
The learning objectives, delivery arrangements and financial commitments still apply.
This discretion concerns the current session and grants no right to edit the catalog.

And one reaction inside the transaction beside the enrollments': a canceled session opens, in the
save that canceled it, each missing sheet of an occurrence begun and records any interruption
([ADR 0149](../adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)).

And one more reaction inside the transaction: a rescheduled occurrence moves its sheet, if one was opened,
to the new schedule, in the save that moved it, and its marks stay
([ADR 0150](../adr/0150-keep-an-attendance-sheet-on-its-day-when-the-day-moves.md)).

Make-ups follow inside the transaction too. A host class canceled, with its session or alone, or
declared not given opens the request again. A host class that moves keeps the place and asks the participant to
confirm its new date within three days. An absence corrected or an enrollment ended closes what is
still open and gives an unused place back
([ADR 0200](../adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md),
[ADR 0211](../adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)).

And one reminder nobody asks for: a second worker finds each confirmed enrollment with an
occurrence a day away, records it in a ledger so that it is sent once, and stages the fact a
consumer turns into an email. A reminder is waived, recorded and not sent, when the confirmation
sent at enrollment already announced that start
([ADR 0140](../adr/0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md)).

And the notices, each written by a consumer of one of Scheduling's own facts, staged in an outbox
of its own: to the participants of a canceled session and of an occurrence that moved, to the trainer of a
session the system canceled, to the member and the trainer for a seat taken, changed for an occurrence or
given back, to the participants who follow remotely for a new room, and the reminder (ADR 0132,
ADR 0136, ADR 0139, ADR 0140, ADR 0143).

On enrollment, Scheduling checks the participant's negative record in other sessions
(ENR-39). Its specification counts an eligible refusal or negative evaluation only once.
The trainer receives a separate alert with a count and a protected link. Notification
never receives the underlying entries. The 12-month window follows the history deadline.

A trainer can refuse an enrollment before the first start (ENR-35–37). The enrollment and
the session change in one save. The participant alone receives an email. The agreed price
determines the full refund due (FIN-23). The decision survives expiry of the motive.

- **Late admission (ENR-61).** Scheduling records one trainer approval per invitation,
  protects onsite priority and confirms a seat only if the dates, the place, the seat and the price still match what the member accepted.
- **Waiting list (WAI-01–16).** Scheduling
  keeps the order of requests per session and reserves room capacity for the first eligible
  member across every occurrence. Only acceptance creates an enrollment. Waiting and live offers
  do not freeze the session or count toward its minimum. Remote seats stay available in hybrid
  sessions under the usual enrollment rules ([ADR 0172](../adr/0172-offer-a-place-in-a-full-room-to-the-next-waiting-member.md)).
  An offer lasts three days or until enrollment closes ([ADR 0210](../adr/0210-hold-an-offered-seat-for-three-days-while-enrollment-is-open.md)).
  Members who never got a seat keep a priority for twelve months from the start of the session they
  waited for. When a new session of the training is published, its onsite seats are held for them, one
  each and in the order of their requests, during the ten days before enrollment opens to everybody
  (WAI-12 to WAI-14). Nobody is offered one with less than twenty-four hours to answer. A member who
  declines an onsite seat, or does not answer in time, loses every request they made for the
  training, in the same save (WAI-16). A seat already offered to them in another session stays until
  its own answer or deadline.
- **Exclusion.** Scheduling holds the decision, reprimands and correction history on one
  enrollment. The session continues. Earlier marks and evaluations survive, while future
  sheets, access and reminders omit that participant. A correction belongs to administration.
  A documented meeting and a signature within 31 calendar days govern payment authorization.
  The refund covers remaining instruction, rounded up at the final cent. A personal absence
  leaves delivered hours consumed (ENR-44 through ENR-48, FIN-24, ADR 0181).

- **Replacement assignment.** The session retains its principal. A confirmed replacement may act during the assignment. A colleague accepts specific future occurrences and takes their attendance and evaluations. An absence can be flagged before a colleague is known. The responsible trainer or administration can also confirm a postponement immediately, independently of any invitation (ADR 0183). The class returns to its trainer without one while nobody agreed to cover it, and with the colleague's consent afterwards (ADR 0212). While the colleague holds it, nobody else is asked, and they may give it up until it starts (ADR 0214).
- **Participant logistics (#258).** The replacement workflow (#256) triggers the alert
  immediately when postponement is certain or at the scheduled start if nobody has accepted
  by then (NOT-27). An attendance outcome comes too late. SES-17 still freezes the session’s own place after the first enrollment. One occurrence can be held elsewhere (SES-29, NOT-30).
  A change of trainer alone requires no participant alert (NOT-31).

### What this context does not do yet

The remaining gaps are listed here. The
[functional rules](../functional/scheduling-rules.md) carry each item's status:

- **Participant rights.** What safeguards apply to copies outside Scheduling, what may
  participants access or contest, on what legal basis are assessments shared across trainers,
  and is an impact assessment required ([OPEN-50](../functional/scheduling-rules.md#open-questions))?
- **Payments.** Scheduling calculates entitlements. Transferring funds remains open.
  A canceled enrollment keeps its agreed price and its seat history.

---

## Not decided

What follows is named because the model's silences point at it, and kept out of the map so nobody
mistakes it for something a user can reach. It is a **hypothesis**, not a plan.

Scheduling, and then enrollment, used to be described here. Both serve use cases now, so they live
in a context above, with the same evidence the others carry.

One hypothesis is worth naming for what it is *not*. **Moderation** — a sanction with a reason, a
duration, an author, an appeal — would be a context, because those concepts describe a judgment
rather than a trainer or a training and nobody else owns them. The trainer standing decided above
presupposes little of it: one reversible state and its reason, kept while the sanction lasts and
written to the log, with no duration, no author on the aggregate, no appeal and no history kept. If a sanction ever
needs to be explained, timed or contested, that is the moment to draw the boundary — and not before.
