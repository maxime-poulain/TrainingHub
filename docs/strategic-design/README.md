# Strategic design

Strategic design explains where TrainingHub draws its business boundaries, why each context
owns particular decisions and how the contexts work together. The [business glossary](ubiquitous-language.md)
defines the language each context uses. The [functional rules](../functional/README.md)
give each rule's identifier, implementation status, decision records and tests.

## The domain, in one page

TrainingHub is an open platform, not a training center: anyone can register, become a trainer and
give their own trainings (ACC-01, TRN-01).

A **member** signs up and, by choice, becomes a **trainer**
([ADR 0126](../adr/0126-register-a-member-and-make-a-trainer-by-choice.md)): they keep a
professional profile — a name, a contact address, a bio, a portrait — and publish the **trainings**
they teach. A training has a title, a description, what a
participant needs beforehand, what they leave with, and one or more **topics** drawn from a closed
set of sixteen. It stays a draft, with a title alone if need be, until its trainer publishes it
([ADR 0226](../adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)).

A trainer then plans a **training session** for one of those trainings — the occurrences it is
made of, each on its day — and a **calendar** per trainer refuses to commit them to two at once.
The trainer says how the session is delivered, on site, remotely or both, when it can be enrolled
in, the fewest participants worth delivering it to and what a seat costs, then publishes it. That is
a second context, Scheduling. It answers on its own what the catalog does to a training or a
trainer, and cancels a session below its minimum only if it checks at or after closing and before the first start (MIN-12). Participants can announce an absence in advance without giving up a seat (ATT-29). Its trainer
proves each day on an attendance sheet, closing it as given or declaring it not given; a day nobody
attests is presumed given seven days after it ends, and a published session whose every day has an
outcome is completed (ADR 0145, ADR 0149). At completion, confirmed participants receive
a thank-you email that makes no claim about attendance (ADR 0180). A cancellation ends
the enrollments that still held a seat. Scheduling announces cancellations, reschedules,
seat changes and remote access changes to the people concerned. It reminds each
participant a day before each occurrence. A reschedule can also trigger a simulated
text message before both start times (NOT-32).

Two facts about the catalog are worth stating immediately, because they explain most of the
design:

**A training is a catalog entry, not a scheduled event.** It has no date, no session, no capacity
and no seat price: those belong to a session, in a context of its own. It may suggest a price, which
a new session starts from and then owns. A session counts the seats it
has given away, and an `Enrollment` of Scheduling says who took each one: a member enrolls in a
published session, changes the seat they hold for one day, and can withdraw before teaching begins or leave permanently while it is in progress (ENR-58)
([ADR 0127](../adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md),
[ADR 0142](../adr/0142-let-a-participant-change-seat-for-one-occurrence.md)).
The first enrollment makes the session part of the participant's history. Even when the last
participant withdraws, Scheduling keeps the session and prevents its return to draft
([ADR 0165](../adr/0165-preserve-a-session-after-its-first-enrollment.md)).

A confirmed enrollment becomes inactive when the last occurrence ends, even if the trainer
has yet to close the attendance sheet. Only attendance records show who actually came
([ADR 0166](../adr/0166-separate-enrollment-activity-from-attendance.md)).

**Every write is scoped to its owner, and the reading is not.** A trainer edits their own profile
and their own trainings, and nothing else. What a visitor may *read* is a different question, and
it now has a different answer: the catalog is public, it is the front door — the root address
serves it — and a visitor searches it, narrows it by subject, opens a training and the page of the
person who offers it, without an account at all (ADR 0062, ADR 0069, ADR 0070, ADR 0074).

The five endpoints that were removed are still removed, and the difference is what makes the shape
legible: they handed one trainer another's name, contact address and bio to any signed-in caller,
enumerable. What came back came back anonymous and read-only, over a search index that holds what
a visitor may be shown rather than over the trainers' own rows — which is why a read scoped to one
caller was never the same thing as a catalog read.

## The map, at a glance

```mermaid
flowchart LR
    IA["Identity &amp; Access<br/><i>supporting</i>"] --> TC["<b>Training Catalog</b><br/><i>core domain</i>"]
    IA --> SC["<b>Scheduling</b><br/><i>core domain</i>"]
    TC --> SC
    TC --> NT["Notification<br/><i>generic</i>"]
    SC --> NT
    IA --> NT
    TC --> SI["Search Indexing<br/><i>generic</i>"]
    TC --> MS["Media Storage<br/><i>generic</i>"]
    SI -.-> CD["Catalog Discovery<br/><i>announced</i>"]

    classDef core fill:#ffe066,stroke:#b45309,color:#000
    classDef other fill:#e5e7eb,stroke:#6b7280,color:#000
    classDef future fill:#dbeafe,stroke:#1d4ed8,color:#000,stroke-dasharray:4 3
    class TC,SC core
    class IA,NT,SI,MS other
    class CD future
```

Two core domains, one supporting context bought off the shelf, three generic subdomains behind
ports, and one context that does not exist yet but has already shaped three decisions.

## The documents

| Document | Answers |
|---|---|
| [ubiquitous-language.md](ubiquitous-language.md) | What business terms mean in each context, with examples and links to the rules |
| [bounded-contexts.md](bounded-contexts.md) | What each context owns, in whose language, with which aggregates, actors, capabilities and use cases — and why `Trainer` and `Training` share one context while Scheduling has its own |
| [context-map.md](context-map.md) | Who depends on whom, under which DDD pattern, and **where the seam is visible in the code** |
| [event-storming.md](event-storming.md) | The three main flows as commands, events, policies and invariants, each event in a design-level table — with the open questions marked |

When a rule changes, update its functional entry and the invariants and flows it affects.
Check the glossary for changes in meaning and the context map for changes in responsibility
or dependencies.

## An honest note on scale

The catalog is a small domain: two aggregates, fourteen domain events, thirty use cases.
Scheduling adds eleven aggregates of its own and twenty-four domain events. One offers a reserved place,
one ends the other requests of whoever refuses it, one follows a replacement, seven concern the session itself and eight concern a member's seat or a break from it. Four concern a class made up elsewhere, or what ends it, one the closing of rooms and one the removal of an answer (ADR 0132, ADR 0136, ADR 0139, ADR 0143, ADR 0145, ADR 0194, ADR 0195, ADR 0196, ADR 0199, ADR 0200, ADR 0205, ADR 0222). A
strategic-design document for a system this size risks being longer
than the model it describes, and risks inventing boundaries to fill the page.

Three choices keep it from doing that:

- **No boundary is drawn that the code does not honor.** `Trainer` and `Training` are the obvious
  candidates for a split, and [bounded-contexts.md](bounded-contexts.md) argues in three points why
  they are one context. Getting that wrong is the standard way these documents become fiction.
- **What is intended is separated from what is built.** *Catalog Discovery* is on the map because
  three existing decisions were made for it. *Moderation* is named in a section called
  **Not decided**, and kept off the map on purpose; *Scheduling* sat there until it served its first
  use case, and *Enrollment* until a member could enroll, in Scheduling. There was briefly a third
  category,
  **Decided, not yet built**, holding the training lifecycle of
  [ADR 0050](../adr/0050-retire-a-training-rather-than-delete-it.md) while the record was
  `Proposed`: its terms were promised to be types and were not yet, so they were kept outside the
  sections the rules read. The lifecycle is built, so the section is gone and the terms sit in the
  language table where every other term does. The category was never meant to have residents for
  long. What Scheduling still lacks is listed under its *What this context does not do yet*.
- **The documents answer to a test.** See below.

The trainer takes attendance from each started day in Planning. A recorded outcome is final,
and a missing mark stays unknown when the sheet closes (ATT-24, ATT-25). The sheet keeps a history of corrections
and private observations for each participant. Its recording window follows the occurrence
even after session completion (ATT-05, ATT-26–27). An administrator may correct an existing
mark with a confidential reason after that window closes until attendance expires (ATT-13, RET-03, ADM-07).
A successful attendance review can supply a missing mark after the recording window (ATT-31).
Scheduling keeps each evaluation on the attendance sheet of its occurrence. The evaluation
window is independent of session completion. Trainers can also find a participant by
both names and read eligible evaluations and refusals across sessions without seeing another
trainer's attendance sheet (ENR-38, ADR 0171). See [EVA-01 to EVA-05](../Scheduling/business-rules/evaluations-and-retention.md#eligibility-and-scores).

## How this stays true

Documentation goes stale silently, which is the one failure mode this repository refuses everywhere
else — the README's project graph is compared edge by edge with the real project references, and
every architecture decision record is defended by a rule ([ADR 0013](../adr/0013-make-every-record-answer-to-a-test.md)).

The same treatment applies here. `StrategicDesignRules` checks six things on every build:

| Rule | What it prevents |
|---|---|
| `EveryAggregate_IsPlacedInExactlyOneBoundedContext` | A new aggregate arriving and belonging, on paper, to nothing |
| `EveryDomainEvent_AppearsInTheEventStorming` | A new business fact that the boards never mention |
| `EveryDomainService_AppearsInTheEventStorming` | A decision no aggregate could own, drawn nowhere |
| `EveryTermInTheUbiquitousLanguage_IsATypeInTheDomain` | The document and the code calling the same thing by different names |
| `EveryContextOnTheMap_HasItsOwnSection` | The map and the descriptions drifting apart |
| `EveryContextOnTheMap_AgreesWithItsSectionsStatus` | The map calling a context built while its own section still calls it a port |

Others hold what these documents *enumerate* or *deny* rather than what they name:
`EveryNamedList_AgreesWithTheCode` derives each list of facts from the consumers that read them
([ADR 0041](../adr/0041-derive-every-named-list-from-the-code.md)),
`EveryCountedClaim_AgreesWithTheCode` does the same for every number on this page
([ADR 0038](../adr/0038-derive-every-counted-claim-from-the-code.md)),
`EveryClaimOfAbsence_AgreesWithTheCode` holds each sentence that says something does not exist
([ADR 0092](../adr/0092-hold-a-documents-claims-of-absence-to-the-code.md)), and
`EveryIntegrationEvent_AppearsInTheStrategicDesign` holds that every fact on the wire is named on
the boards.

The reasoning behind this documentation — why it lives here rather than among the records, and what
it deliberately leaves open — is in
[ADR 0023](../adr/0023-document-the-strategic-design-and-hold-it-to-the-model.md).

## Where to go next

- The tactical patterns, in prose: [the README's domain model](../../README.md#domain-model).
- The decisions and their rejected alternatives: [the records](../adr/).
- The decisions as executable rules: `tests/TrainingHub.Architecture.Tests/Rules/`.
