# Event storming

## Is this worth doing here?

Event storming earns its keep in two ways: **discovering** a domain nobody has modeled yet, and
**explaining** one that is already built. On a domain of two aggregates and fourteen events, there is
nothing left to discover — so this document makes no pretense of being a workshop record. It is here
for the second reason, and one property of this codebase makes it unusually effective:

> **The reactions are already named as policies.** `DeleteTrainingWhenTrainerDeleted`,
> `AuditWhenTrainerNameChanged`, `PublishIntegrationEventWhenTrainerCreated`.

Those are the stems of file names in `Shared.Catalog.Application/EventHandlers/`, each followed by
the event's own suffix and `Handler` (ADR 0087). The *when X then Y* notation of an
event storming does not have to be invented for this repository — it maps one-to-one onto files that
exist. A reader who understands the boards below can open any handler and recognize it.

The counts above are the Catalog's, where this document began. Scheduling arrived later with
aggregates and events of its own; Board 3 and the second design-level table are its share, and
they follow the same convention in `Shared.Scheduling.Application/EventHandlers/`.

What this document is **not**: exhaustive. Commands that only read are left out, and so is every
validation failure that never reaches the domain.

## Notation

| Color | Means | Where it lives in the code |
|---|---|---|
| 🟠 **Domain event** | A business fact, past tense | `…/DomainEvents/*.cs` |
| 🔵 **Command** | An intent, imperative | An application service, or a `*Command` |
| 🟡 **Aggregate** | What decides whether the command is allowed | `Trainer`, `Training`; `TrainingSession`, `TrainerCalendar`, `Enrollment`, `AttendanceSheet`, `FeedbackSurvey`, `FeedbackAnswer`, `RemovedAnswer`, `FeedbackRight`, `AuthorSearch`, `MakeUp`, `RoomClosure` on Board 3 |
| 🟣 **Policy** | *When this happened, do that* | `…/EventHandlers/*.cs`, and `…/IntegrationEventHandlers/*.cs` for a reaction to another context's fact |
| 🟢 **Read model** | What a screen reads | A `*Dto`, a query handler |
| 👤 **Actor** | Who starts it | — |
| 🔴 **Hotspot** | An open question | — |

---

## Board 1 — Becoming a trainer, and having a face

```mermaid
flowchart LR
    A0(["👤 Visitor"]) --> C0["🔵 Register"]
    C0 --> X0["Identity & Access context"]
    C0 --> OB
    A1(["👤 Member"]) --> C1["🔵 Become a trainer"]
    C1 --> AG1["🟡 Trainer"]
    AG1 --> E1["🟠 TrainerCreatedDomainEvent"]
    E1 --> P1["🟣 Publish TrainerCreatedIntegrationEvent"]
    P1 --> OB["Transactional outbox"]
    OB -->|"delivery worker, post-commit"| X1["Notification context"]

    A2(["👤 Trainer"]) --> C2["🔵 Edit own profile"]
    C2 --> AG1
    AG1 --> E2["🟠 TrainerNameChangedDomainEvent"]
    AG1 --> E3["🟠 TrainerContactEmailChangedDomainEvent"]
    E2 --> P2["🟣 Write an audit entry"]
    E3 --> P3["🟣 Publish TrainerContactEmailChangedIntegrationEvent"]
    P3 --> OB

    A2 --> C3["🔵 Publish a portrait"]
    C3 --> AG1
    C3 --> X2["Media Storage context"]

    A1 --> C6["🔵 Erase the account"]
    C6 --> AG1
    C6 --> X0
    AG1 --> E6["🟠 TrainerDeletedDomainEvent"]
    E6 --> P8["🟣 Delete their trainings"]
    E6 --> P9["🟣 Publish TrainerDeletedIntegrationEvent"]
    P9 --> OB
    OB -->|"delivery worker, post-commit"| X2

    A3(["👤 Administrator"]) --> C4["🔵 Suspend a trainer"]
    A3 --> C5["🔵 Reinstate a trainer"]
    C4 --> AG1
    C5 --> AG1
    AG1 --> E4["🟠 TrainerSuspendedDomainEvent"]
    AG1 --> E5["🟠 TrainerReinstatedDomainEvent"]
    E4 --> P4["🟣 Write an audit entry"]
    E5 --> P5["🟣 Write an audit entry"]
    E4 --> P6["🟣 Publish TrainerSuspendedIntegrationEvent"]
    E5 --> P7["🟣 Publish TrainerReinstatedIntegrationEvent"]
    P6 --> OB
    P7 --> OB
    OB -->|"delivery worker, post-commit"| X3["Search Indexing context"]
    OB -->|"deletion and suspension only, post-commit"| X4["Scheduling context"]

    classDef event fill:#ff9d4d,stroke:#c2410c,color:#000
    classDef command fill:#7cb9ff,stroke:#1d4ed8,color:#000
    classDef aggregate fill:#ffe066,stroke:#b45309,color:#000
    classDef policy fill:#c4a7f5,stroke:#6d28d9,color:#000
    classDef actor fill:#fff3bf,stroke:#a16207,color:#000
    classDef external fill:#e5e7eb,stroke:#6b7280,color:#000

    class E1,E2,E3,E4,E5,E6 event
    class C0,C1,C2,C3,C4,C5,C6 command
    class AG1 aggregate
    class P1,P2,P3,P4,P5,P6,P7,P8,P9 policy
    class A0,A1,A2,A3 actor
    class X0,X1,X2,X3,X4,OB external
```

### What the board is really saying

**Registration stays inside Identity & Access.** `Register` opens a member's account and creates no
`Trainer`: its scope holds the account and the invitation to prove its address, written to the
Identity store and the outbox. A member becomes a trainer afterwards, by asking: `Become a trainer`
writes the Catalog and nothing else, and `TrainerCreatedDomainEvent` is raised then rather than at
registration ([ADR 0126](../adr/0126-register-a-member-and-make-a-trainer-by-choice.md)). For a
long time registration was the one command that wrote to two contexts; erasure is the one that
still does — see [context-map.md](context-map.md).

**Erasure crosses the boundary, and the fact carries what nothing can look up.** Any member erases
their account. For a trainer, `Erase the account` marks the trainer for deletion — the cascade
deletes the trainings in the same unit of work — deletes the Identity account, and commits two
facts before the scope completes; for a member who is nobody's trainer it commits the farewell's
fact alone. Scheduling hears both: `TrainerDeletedIntegrationEvent` withdraws the trainer from
their sessions, and `AccountErasedIntegrationEvent` gives back the member's seats in the sessions
that have not begun and deletes their answers to surveys, removed ones included (ADR 0118, ADR 0127, ADR 0220, ADR 0222). The
policy above commits `TrainerDeletedIntegrationEvent` with the portrait's identity on it, because
its consumer, the collector that deletes the bytes, runs after the rows it could have asked are
gone. The farewell's fact belongs to Identity & Access and is committed by the endpoint itself —
see below with the recovery pair (ADR 0085).

**Editing a profile can raise two events.** `Trainer.Edit` raises one for a changed name and
one for a changed contact address. A bio change alone raises neither. Both events carry
**the old and the new value**, which makes the two policies possible:
the audit entry is complete without loading anything, and the warning can be sent to an address the
aggregate has already forgotten.

**Warning the previous address is a security policy, not a courtesy.** If the change was not the
trainer's doing, the message reaches the person who still controls the old mailbox. It exists
because the event carries the old value — a design decision on the event, paying off in a policy.
Since the outbox landed, the policy's job is to commit the fact — both addresses, flattened into
`TrainerContactEmailChangedIntegrationEvent` — atomically with the change itself; the delivery
worker then hands it to the consumer that composes and sends the warning, for a change that is
guaranteed real.

**Publishing a portrait raises nothing at all**, and that is deliberate. A domain event would need a
handler; handlers here run *inside* the transaction the aggregate is being saved in; and deleting
the displaced bytes inside a transaction that may still roll back is the worst available moment. The
cleanup stays in the use case, after the commit.

### 🔴 Hotspots

None left on this board. The one that stood here longest — *nothing removes a trainer* — closed in
three parts, years of the board's life apart: ADR 0051 gave the administration its actor, the
administrative endpoints gave that actor its commands, and ADR 0085 opened the last door at the
account's own side. It closed the way the hotspot predicted it would: erasing a trainer is a right
the account holds, not a sanction the administration applies, and the two arrived by different
doors.

---

## Board 2 — Publishing a training

```mermaid
flowchart LR
    A(["👤 Trainer"]) --> C1["🔵 Create a training,<br/>as a draft or published"]
    A --> C2["🔵 Edit a training,<br/>and move it with the same save"]
    A --> C3["🔵 Delete a training"]
    A --> C4["🔵 Transfer a training"]
    A --> C5["🔵 Take a training<br/>back to a draft"]
    A --> C6["🔵 Publish a training"]
    B(["👤 Recipient trainer"]) -.->|"receives"| C4

    C1 --> AG["🟡 Training"]
    C2 --> AG
    C3 --> AG
    C5 --> AG
    C6 --> AG
    C4 --> DS["TrainingTransferDomainService"]
    DS --> AG

    AG --> INV{{"⚠ A title is unique<br/>per trainer"}}
    DS --> INV2{{"⚠ Training is not withheld;<br/>neither side is suspended;<br/>the recipient has proved their address,<br/>has room and is free of the title"}}
    AG --> INV4{{"⚠ To create, draft included:<br/>the owner is not suspended<br/>and has proved their address"}}
    AG --> INV3{{"⚠ To publish: the owner is not suspended,<br/>has room under the quota<br/>and nothing is missing"}}
    INV --> E1["🟠 TrainingCreatedDomainEvent"]
    INV4 --> E1
    INV3 -->|"created published"| E1
    INV3 -->|"edited while published"| E2
    INV --> E2["🟠 TrainingEditedDomainEvent"]
    INV2 --> E4["🟠 TrainingTransferredDomainEvent"]
    INV3 --> E5["🟠 TrainingPublishedDomainEvent"]
    AG --> E6["🟠 TrainingUnpublishedDomainEvent"]
    AG -->|"a draft, or its trainer erased"| E7["🟠 TrainingDeletedDomainEvent"]

    E1 --> P1["🟣 Publish TrainingCreatedIntegrationEvent"]
    E2 --> P2["🟣 Publish TrainingEditedIntegrationEvent"]
    E4 --> P4["🟣 Publish TrainingTransferredIntegrationEvent"]
    E5 --> P5["🟣 Publish TrainingPublishedIntegrationEvent"]
    E6 --> P6["🟣 Publish TrainingUnpublishedIntegrationEvent"]
    E7 --> P7["🟣 Publish TrainingDeletedIntegrationEvent"]
    P1 --> OB["Transactional outbox"]
    P2 --> OB
    P4 --> OB
    P5 --> OB
    P6 --> OB
    P7 --> OB
    OB -->|"delivery worker, post-commit"| SI["Search Indexing context"]
    OB -->|"delivery worker, post-commit"| SCH["Scheduling context"]
    OB -->|"delivery worker, post-commit"| NO["Notification context"]

    SI --> RM["🟢 Public catalog search"]

    TD["🟠 TrainerDeletedDomainEvent"] --> P3["🟣 Delete the trainer's trainings"]
    P3 --> AG

    ADM(["👤 Administrator"]) --> C7["🔵 Withhold a training"]
    ADM --> C8["🔵 Release a training"]
    C7 --> AG
    C8 --> AG
    AG --> E8["🟠 TrainingWithheldDomainEvent"]
    AG --> E9["🟠 TrainingReleasedDomainEvent"]
    E8 --> P8["🟣 Write an audit entry"]
    E9 --> P9["🟣 Write an audit entry"]
    E8 --> P10["🟣 Publish TrainingWithheldIntegrationEvent"]
    P10 --> OB

    classDef event fill:#ff9d4d,stroke:#c2410c,color:#000
    classDef command fill:#7cb9ff,stroke:#1d4ed8,color:#000
    classDef aggregate fill:#ffe066,stroke:#b45309,color:#000
    classDef policy fill:#c4a7f5,stroke:#6d28d9,color:#000
    classDef actor fill:#fff3bf,stroke:#a16207,color:#000
    classDef readmodel fill:#86efac,stroke:#15803d,color:#000
    classDef external fill:#e5e7eb,stroke:#6b7280,color:#000
    classDef invariant fill:#fecaca,stroke:#b91c1c,color:#000

    class E1,E2,E4,E5,E6,E7,E8,E9,TD event
    class C1,C2,C3,C4,C5,C6,C7,C8 command
    class AG,DS aggregate
    class P1,P2,P3,P4,P5,P6,P7,P8,P9,P10 policy
    class A,B,ADM actor
    class RM readmodel
    class SI,SCH,NO,OB external
    class INV,INV2,INV3,INV4 invariant
```

### What the board is really saying

**One rule guards both writes.** Creating and editing go through the same private method, and it
checks the same thing: a trainer may not list the same title twice. Creation is edition applied to
a training with nothing in it yet — which is why `Training.CreateAsync` is asynchronous while `Trainer.Create` is not.
The trainer aggregate has no rule it cannot answer alone; the training aggregate has several — the
title, the quota, its trainer's standing and its trainer's proved address — and asks a port for each.

**A draft is where a training waits, and publishing is where it is judged.** A trainer starts with a
title and comes back as often as they like: nothing else is required, no place in the quota is taken
and nobody else sees it (TRG-14, QUO-04). `Training` asks for the rest when the training reaches the
public, and at every edit while it stays there (TRG-15). The save and the move are one command:
taken back to a draft, a training leaves the catalog before its content is judged, and published, it
enters with the content just saved (STA-09,
[ADR 0226](../adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)). Such a save raises both facts, the edit and the
move, in one commit. A draft raises `TrainingCreatedDomainEvent` and `TrainingEditedDomainEvent` like
any other training. The index follows the training as it stands and offers a published one alone, so
no reader has to tell the drafts apart.

**One fact behind no aggregate at all.** `TrainerContactedIntegrationEvent` is the exception this
board could not have shown before ADR 0082: a visitor writing to a trainer changes nothing about
either aggregate, so no domain event precedes it and no handler translates one. The command
commits it directly, and the outbox row *is* the record that it happened — which is why it appears
here as a fact without a preceding blue sticky, and why the consumer that reads it,
`SendContactMessage`, resolves the trainer's published contact address at delivery rather than
carrying it on the wire.

**Four more of the same shape, one context over.** `PasswordResetRequestedIntegrationEvent`,
`EmailVerificationRequestedIntegrationEvent`, `PasswordChangedIntegrationEvent` and
`AccountErasedIntegrationEvent` belong to Identity & Access,
whose model is the framework's, so no blue sticky could ever precede them either: the recovery,
verification, and erasure endpoints commit them directly (ADR 0084, ADR 0085, ADR 0090). The first
two go further than the contact fact went — their consumers, `SendPasswordResetLink` and
`SendVerificationLink`, do not merely resolve a detail at
delivery, they *mint the secret* at delivery, so neither token ever touches the outbox row at
all. The verification fact carries `UserId` and nothing else, and the *nothing else* is ADR 0091's
correction: it carried the requester's culture until then, which let a message leave in the language
of whoever pressed the button rather than in the language of the account it was addressed to. The
address is read off the account at delivery like every notice's (ADR 0056), and the language is now
read from the same place — one authority beats two that can disagree. The other two are the owner's
alarm bells, each committed in the same transaction as the
change it announces — and the erasure's carries the address and the username on the wire, because
by delivery time the rows that held them are gone.

**Nine events, nine facts, one index that hears them all.** `TrainingCreatedIntegrationEvent`,
`TrainingEditedIntegrationEvent`, `TrainingTransferredIntegrationEvent`,
`TrainingPublishedIntegrationEvent`, `TrainingUnpublishedIntegrationEvent`,
`TrainingDeletedIntegrationEvent`, `TrainingWithheldIntegrationEvent`,
`TrainerSuspendedIntegrationEvent` and `TrainerReinstatedIntegrationEvent` are nine distinct
integration events even though the indexer that
consumes them upserts, removes and hides, and could treat several of them alike. They are kept apart on
the wire so the reactions can diverge — an edit might one day also invalidate a cache or notify
subscribed students, a create never would, a transfer is the only one that changes which trainer
the entry is filed under, and withdrawing is not deleting however identical the removal looks from
the index — and a consumer that cares about the difference must not have to guess it back out of a
merged message. That consumer has since arrived. Scheduling hears five of the nine, and to it a
deletion and a transfer withdraw a training for good while an unpublication and a withholding
withdraw it for now. A final withdrawal discards only drafts without enrollment history
(ADR 0118, ADR 0165). The notices hear three more, to tell an owner what the administration decided (ADR 0056).

**Publication and withdrawal both update the index.** An owner can delete only a draft,
finished or not. The list offers deletion in that state (ADR 0144) and the aggregate enforces it
(ADR 0151). Erasing the owner's account removes their entire catalog, whatever the status of each
training. A transfer reindexes the training and notifies both trainers (ADR 0155).

**Only the administration can release a withheld training.** The owner cannot publish, unpublish,
delete or transfer it. `Release` makes it a `Draft` (ADRs 0052, 0151 and 0226). It is also why the board now has a second actor issuing commands rather
than a second aggregate — the administration acts on `Training` through the same aggregate, with a
permission the trainer does not hold (ADR 0051).

**Deleting a trainer reaches into another aggregate.** `TrainerDeletedDomainEvent` is handled by a
policy that deletes trainings *inside the same unit of work*. This is the strongest evidence that
`Trainer` and `Training` share a bounded context: across a real boundary this would have to be an
integration event and an eventual, compensable deletion.

**The transfer is the board's first multi-actor edge — and its one domain service.** Handing a
training over reads the *recipient's* catalog to mutate the *giver's* training, a decision no
aggregate can own: `TrainingTransferDomainService` decides through the same ports creation uses,
and only it can reach the aggregate's internal reassignment (ADR 0036).

### 🔴 Hotspots

- **Which uniqueness wins under concurrency?** The rule is checked before the write, and a unique
  index in the database is what actually enforces it — the check produces a good message, the
  constraint produces the guarantee.

---

## Board 3 — Scheduling a session

```mermaid
flowchart LR
    A(["👤 Trainer"]) --> C1["🔵 Cancel a session"]
    A --> C2["🔵 Reschedule an occurrence"]
    A --> C10["🔵 Plan, move or remove an occurrence;<br/>discard a draft"]
    A --> C14["🔵 Return a session to draft"]
    C14 --> AG
    AG --> HIST{{"⚠ First enrollment prevents<br/>return to draft and discard"}}
    A --> C7["🔵 Change the remote room"]
    C7 --> AG
    A --> C12["🔵 Open, mark, annotate and close an occurrence;<br/>declare it not given"]
    C12 --> SH["🟡 AttendanceSheet"]
    AW(["⏱ Attendance worker"]) --> C13["🔵 Presume the occurrences nobody attested;<br/>complete a settled session"]
    C13 --> SH
    C13 --> AG
    C13 --> FS["🟡 FeedbackSurvey"]
    M --> C15["🔵 Answer the survey of a completed session,<br/>change the answer or delete it"]
    C15 --> FS
    C15 --> FA["🟡 FeedbackAnswer"]
    C15 --> FR["🟡 FeedbackRight"]
    V(["👤 Visitor"]) --> C16["🔵 Report a comment"]
    C16 --> FA
    AD(["👤 Administrator"]) --> C17["🔵 Keep a reported comment,<br/>or remove its answer"]
    C17 --> FA
    C17 --> RA["🟡 RemovedAnswer"]
    C17 --> FR
    AD --> C18["🔵 Look for the author of a removed comment"]
    C18 --> AS["🟡 AuthorSearch"]
    M(["👤 Member"]) --> C5["🔵 Enroll in a session"]
    M --> C6["🔵 Withdraw from a session"]
    M --> C9["🔵 Change seat for one occurrence"]
    M --> C362["🔵 Ask for accommodations or withdraw the request"]
    C362 --> EN
    C5 --> ES["EnrollmentDomainService"]
    C6 --> ES
    C9 --> ES
    AF["Identity & Access's fact:<br/>AccountErasedIntegrationEvent"] --> C11["🔵 Give back an erased account's seats"]
    C11 --> ES
    AF --> C21["🔵 Delete an erased account's answers"]
    C21 --> FA
    ES --> EN["🟡 Enrollment"]
    ES --> AG
    EN --> E3["🟠 ParticipantEnrolledDomainEvent"]
    TR244["Trainer"] --> C244["Refuse enrollment"]
    C244 --> EN
    M --> BreakRequest["🔵 Ask for a break, take the request back<br/>or return early"]
    BreakRequest --> ES
    A --> BreakDecision["🔵 Approve or refuse a break"]
    BreakDecision --> ES
    M --> MakeUpRequest["🔵 Ask to make up an absence,<br/>confirm the class or give it up"]
    MakeUpRequest --> ES
    A --> C19["🔵 Propose a class, or refuse"]
    C19 --> ES
    ES --> MU["🟡 MakeUp"]
    MU --> E19["🟠 MakeUpChangedDomainEvent"]
    E19 --> P23["🟣 Publish MakeUpChangedIntegrationEvent"]
    P23 --> OB
    AD205(["👤 Administrator"]) --> C20["🔵 Close rooms for a period,<br/>or reopen them"]
    C20 --> RC["🟡 RoomClosure"]
    RC --> E23["🟠 RoomClosureDeclaredDomainEvent"]
    E23 --> P24["🟣 Publish RoomClosureAffectedSessionIntegrationEvent,<br/>once per session booked there"]
    P24 --> OB
    EN --> E20["🟠 EnrollmentEndedDomainEvent"]
    SH --> E21["🟠 AbsenceCorrectedDomainEvent"]
    SH --> E22["🟠 OccurrenceNotGivenDomainEvent"]
    E20 --> P20["🟣 Close the make-ups,<br/>in the same transaction"]
    E21 --> P20
    E1 --> P21["🟣 Reopen the make-ups of a lost class,<br/>in the same transaction"]
    E9 --> P21
    E22 --> P21
    E2 --> P22["🟣 Keep the guests' places and ask them<br/>to confirm the new date, in the same transaction"]
    P20 --> MU
    P21 --> MU
    P22 --> MU
    M --> C254["🔵 Join or leave the waiting list"]
    C254 --> AG
    AG --> E254["🟠 SeatOfferedDomainEvent"]
    E254 --> P254["🟣 Check eligibility and invite after commit"]
    AG --> E256["🟠 SeatOfferDeclinedDomainEvent"]
    E256 --> P256["🟣 End the member's other requests for the training,<br/>in the same transaction"]
    P256 --> AG
    M --> C255["🔵 Accept a reserved seat"]
    C255 --> ES
    EN --> E244["🟠 EnrollmentRefusedDomainEvent"]
    E244 --> P244["🟣 Notify the participant after commit"]
    EN --> E4["🟠 ParticipantWithdrewDomainEvent"]
    EN --> E5["🟠 ParticipantChangedSeatDomainEvent"]
    E3 --> P3["🟣 Publish ParticipantEnrolledIntegrationEvent"]
    E4 --> P4["🟣 Publish ParticipantWithdrewIntegrationEvent"]
    EN --> E8["🟠 ParticipantDeclinedOccurrenceDomainEvent"]
    E8 --> P13["🟣 Publish ParticipantDeclinedOccurrenceIntegrationEvent"]
    P13 --> OB
    EN --> E16["🟠 ParticipationBreakRequestedDomainEvent"]
    EN --> E17["🟠 ParticipationBreakDecidedDomainEvent"]
    EN --> E18["🟠 ParticipantReturnedFromBreakDomainEvent"]
    E16 --> P16["🟣 Publish ParticipationBreakRequestedIntegrationEvent"]
    E17 --> P17["🟣 Publish ParticipationBreakDecidedIntegrationEvent"]
    E18 --> P18["🟣 Publish ParticipantReturnedFromBreakIntegrationEvent"]
    P16 --> OB
    P17 --> OB
    P18 --> OB
    E5 --> P5["🟣 Publish ParticipantChangedSeatIntegrationEvent"]
    P3 --> OB
    P4 --> OB
    P5 --> OB
    W(["⏱ Settlement worker"]) --> C3["🔵 Settle a closed enrollment"]
    RW(["⏱ Reminder worker"]) --> C8["🔵 Stage the reminders owed"]
    C8 --> P6["🟣 Record in the ledger, publish TrainingOccurrenceReminderDueIntegrationEvent"]
    P6 --> OB
    CF["Catalog's facts"] --> C4["🔵 Withdraw a training or a trainer"]
    C1 --> DS["TrainingSessionPlanningDomainService"]
    C2 --> DS
    C10 --> DS
    C3 --> DS
    C4 --> DS
    DS --> AG["🟡 TrainingSession"]
    DS --> CAL["🟡 TrainerCalendar"]

    AG --> INV{{"⚠ Published and not over;<br/>an occurrence moved keeps its length<br/>and its notice"}}
    INV --> E1["🟠 TrainingSessionCanceledDomainEvent"]
    AG --> LEGACY{{"⚠ Final withdrawal of a legacy draft<br/>with enrollment history and time left"}}
    LEGACY --> E1
    INV --> E2["🟠 TrainingOccurrenceRescheduledDomainEvent"]
    INV --> E9["🟠 TrainingOccurrenceCanceledDomainEvent"]
    INV --> E10["🟠 TrainingOccurrenceVenueChangedDomainEvent"]
    E9 --> P14["🟣 Publish TrainingOccurrenceCanceledIntegrationEvent"]
    E10 --> P15["🟣 Publish TrainingOccurrenceVenueChangedIntegrationEvent"]
    P14 --> OB
    P15 --> OB
    AG --> INV2{{"⚠ Published, and somebody<br/>has enrolled"}}
    INV2 --> E6["🟠 RemoteAccessChangedDomainEvent"]
    E6 --> P7["🟣 Publish TrainingSessionRemoteAccessChangedIntegrationEvent"]
    P7 --> OB
    E1 --> P8["🟣 Cancel confirmed enrollments,<br/>in the same transaction"]
    P8 --> ES
    E1 --> P10["🟣 Open the sheets of the occurrences held,<br/>in the same transaction"]
    P10 --> SH
    AG --> E7["🟠 TrainingSessionCompletedDomainEvent"]
    E7 --> P9["🟣 Write an audit entry"]
    E7 --> P12["🟣 Publish TrainingSessionCompletedIntegrationEvent"]
    E7 --> P19["🟣 Delete the accommodation requests,<br/>in the same transaction"]
    P19 --> EN
    P12 --> OB

    E1 --> P1["🟣 Publish TrainingSessionCanceledIntegrationEvent"]
    E2 --> P2["🟣 Publish TrainingOccurrenceRescheduledIntegrationEvent"]
    E2 --> P11["🟣 Move the occurrence's sheet with it,<br/>in the same transaction"]
    P11 --> SH
    P1 --> OB["Scheduling's transactional outbox"]
    P2 --> OB
    OB -->|"delivery worker, post-commit"| NO["Notification"]

    classDef event fill:#ff9d4d,stroke:#c2410c,color:#000
    classDef command fill:#7cb9ff,stroke:#1d4ed8,color:#000
    classDef aggregate fill:#ffe066,stroke:#b45309,color:#000
    classDef policy fill:#c4a7f5,stroke:#6d28d9,color:#000
    classDef actor fill:#fff3bf,stroke:#a16207,color:#000
    classDef external fill:#e5e7eb,stroke:#6b7280,color:#000
    classDef invariant fill:#fecaca,stroke:#b91c1c,color:#000

    class E1,E2,E3,E4,E5,E6,E7,E8,E9,E10,E16,E17,E18,E19,E20,E21,E22 event
    class C1,C2,C3,C4,C5,C6,C7,C8,C9,C10,C11,C12,C13,C14,C15,C16,C17,C18,C19,C21,C362,BreakRequest,BreakDecision,MakeUpRequest command
    class AG,CAL,DS,ES,EN,SH,FS,FA,MU aggregate
    class P1,P2,P3,P4,P5,P6,P7,P8,P9,P10,P11,P12,P13,P14,P15,P16,P17,P18,P19,P20,P21,P22,P23 policy
    class A,W,M,RW,AW actor
    class CF,AF,OB,NO external
    class INV,INV2,HIST,LEGACY invariant
```

Scheduling raises twenty-four events. A private reservation raises `SeatOfferedDomainEvent`.
Refusing it, or not answering in time, raises `SeatOfferDeclinedDomainEvent` (WAI-16).
Seven are about sessions that already exist. Every cancellation goes
through `TrainingSession.RecordCancellation`, which raises `TrainingSessionCanceledDomainEvent`.
A trainer can cancel a published session. The system can cancel it when enrollment falls short
of the minimum at settlement (ADR 0121) or when a training or trainer leaves the catalog
(ADR 0118). The same event covers the legacy draft exception (ADR 0165).
An occurrence moves through
`RescheduleOccurrence`, which raises `TrainingOccurrenceRescheduledDomainEvent`. Each is
translated into a fact staged in Scheduling's own outbox, written by the save that decided it, and
the notices to the participants, and to the trainer when the system decided a cancellation, wait
on it (ADR 0132). Both carry the cause or the reason, never the note a trainer wrote: the note is
confidential, and a notice reads the category. On cancellation, the participant email
uses the first name when available and gives the first start in Brussels time (NOT-13). Each colleague
who was still to teach one of the classes receives one email that lists them (NOT-55).
Four seat events follow a member’s own actions. `ParticipantEnrolledDomainEvent` when they take a seat,
`ParticipantWithdrewDomainEvent` when they give it back by their own choice, and
`ParticipantChangedSeatDomainEvent` when they change the seat they hold for one occurrence.
`ParticipantDeclinedOccurrenceDomainEvent` when they decline one that was moved and keep the others
(ADR 0196). A seat given
back for an erased account raises nothing, because the member chose nothing, and a request for the
seat already held raises nothing, because nothing changed. Each fact carries the seats as the
change left them — the room's, for that occurrence, for a change of seat — and the trainer is told and the
member gets a confirmation (ADR 0136, ADR 0143).
A break moves no seat. `ParticipationBreakRequestedDomainEvent` when a participant asks for one,
`ParticipationBreakDecidedDomainEvent` when the session's trainer answers, and
`ParticipantReturnedFromBreakDomainEvent` when the participant ends it early (ADR 0199). A request
taken back and a break closed with its enrollment raise nothing.
A make-up raises `MakeUpChangedDomainEvent` at each step somebody hears of, with the step it took
(ADR 0200). A proposal left without an answer raises nothing: the screens say that its time is over and
its place released (ADR 0211). Nor does one that gives way to its participant's own enrollment in that
session. Three facts exist so that the make-ups around them follow in the same save:
`EnrollmentEndedDomainEvent`, `AbsenceCorrectedDomainEvent` when a mark stops being Absent, and
`OccurrenceNotGivenDomainEvent` when a trainer declares a class not given.
Closing rooms raises `RoomClosureDeclaredDomainEvent`, so that the trainers of the classes booked there
are told. Reopening them raises nothing (ADR 0205). The
third about a session is `RemoteAccessChangedDomainEvent`, raised by `ChangeDelivery` when the
address or the instructions of the remote room change once somebody has enrolled in a published
session:
its fact names the session and nothing of the room, and the consumer reads the room when it writes,
to the participants who follow at least one occurrence remotely, until the session's last occurrence ends
(ADR 0139, ADR 0142).
The fourth is `TrainingSessionCompletedDomainEvent`, raised by a worker, never by a person, when a
published session's every occurrence has an outcome (ADR 0145). The handler stages the session ID
for a thank-you email even when every outcome is `NotGiven`. The email makes no
claim about attendance (ADR 0180, NOT-29). It also invites those who attended to answer the survey the
same save opened. Giving, changing or deleting an answer raises no event, because the event would say who
answered and when (ADR 0220). Reporting a comment, keeping one or looking for an author raises none either. Removing an
answer raises `AnswerRemovedDomainEvent`, which names the removed answer and not its author, so that they are warned
(ADR 0222, NOT-57). An answer whose author was unlinked raises nothing, because nobody is left to warn.
One occurrence can also be decided on alone. `TrainingOccurrenceCanceledDomainEvent` says that it was
called off while the others go on (ADR 0194), and `TrainingOccurrenceVenueChangedDomainEvent` that it
is held in another place (ADR 0195). The notices give the cause of a cancellation and the new
address, never the note nor the reason.
Recording an interruption sends no additional notice beyond the usual cancellation
message (NOT-28). A change of trainer alone stays private (NOT-31).
For a reschedule with both starts still ahead, a second consumer simulates a text
message independently of the email (NOT-32).

The trainer or an administrator can confirm that the original time is impossible
before the scheduled start, even without a replacement proposal. If no new date
is known, the replacement workflow (#256, PR #303) stages
`TrainingOccurrencePostponedIntegrationEvent` for the consumers in PR #302 (NOT-27).
While a colleague can still accept that time, participants hear nothing. If nobody
has accepted by the start, the decision is due then. The email and simulated text
consumers look up confirmed participants at delivery, including for a decision made
at the scheduled start. Both say to skip the trip or connection and that the new
date is pending. A known replacement date uses the dated reschedule policy (NOT-05).

Adapting a module while preserving the learning objectives, logistics and financial
commitments requires no Scheduling command. The choice produces no email or SMS
(NOT-33).

The worker also stages `EnrollmentReconfirmationDueIntegrationEvent` with the enrollment's invitation
revision (NOT-34). A participant can reconfirm in My enrollments. The session owns the revision of
the first dated class. A changed schedule invalidates earlier answers without rewriting the roster.
The trainer reads private totals. Silence changes neither occupancy nor the minimum (ENR-59).

The occurrence reminder also depends on the clock. `TrainingOccurrenceReminderDueIntegrationEvent` is staged
because time passed, not because an aggregate changed: a worker finds each confirmed enrollment whose
session has an occurrence a day away, records it in a ledger and stages the fact in the same save,
and a consumer reminds the participant (ADR 0140). A reminder is waived, recorded and never
staged, when the member enrolled less than a day before the occurrence and it has not moved since:
the confirmation already said so. A reminder is bookkeeping about a delivery, so
no aggregate holds it. The same worker follows up on an occurrence left without a date: it stages
`NewDateReminderDueIntegrationEvent` after fourteen days for the trainer, then
`NewDateEscalationDueIntegrationEvent` seven days later for the administration (ADR 0197). It also stages
`FeedbackReminderDueIntegrationEvent` a day before a survey closes, for each participant invited who has not
answered, and records the survey in a ledger that names nobody (ADR 0221). The first
design-level table and its counts below are the catalog's; Scheduling's follows it.

One thing on Scheduling's side is the kind a board exists to show. Planning an occurrence changes
two aggregates — the `TrainingSession` that holds it and the `TrainerCalendar` that keeps its
trainer out of two rooms at once — and neither can see the other's rule.
`TrainingSessionPlanningDomainService` is where they meet: it asks the session, then the calendar,
and changes both or neither. Planning, moving, removing and rescheduling an occurrence, canceling
and discarding a session, withdrawing its training or its trainer and settling its enrollment all
go through it, and through nothing else (ADR 0117).
`EnrollmentDomainService` is the second meeting point: taking a seat or giving it back changes the
session that counts it and the `Enrollment` that says whose it is, and neither moves without the
other (ADR 0127). A change of seat for one occurrence goes the same way (ADR 0142), and the
enrollment announces it once it is recorded (ADR 0143). It is also what ends an enrollment when its
session is canceled: `CancelEnrollmentsWhenTrainingSessionCanceledDomainEventHandler`, a policy
inside the canceling transaction, asks it for each confirmed enrollment, so no participant is left
holding a seat in a canceled session (ADR 0135). A guest's place for one occurrence is taken and given
back there as well, with the `MakeUp` that says whose it is, from the proposal on
(ADR 0200, ADR 0211).

**The last withdrawal frees a seat.** The session stays published and can accept another
member under the usual rules. The first enrollment permanently sets `HasEverHadAnEnrollment`,
so the trainer cannot return the session to draft and discard it. The withdrawn enrollment
still leads to the session in My enrollments. A refused command raises no event
([LIF-05 and LIF-07](../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#session-transitions),
[ENR-07](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#withdrawal-and-enrollment-history) and [ENR-23](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#offers-and-participant-lists)).

**The seat is taken under a title (ENR-49–50).** Enrolling asks the Catalog once what the training
is called, and the enrollment keeps the answer. Scheduling consumes no fact about a rename, and a
training unpublished or deleted since leaves the kept title where it is. A title that cannot be
kept refuses no seat and raises no event
([ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)).

**The prerequisites come before the seat (ENR-90–94).** The member confirms the text the training
states now, whichever way they come to it, once nothing else refuses them the seat (ENR-41). A text that changed since they read it stops the
command, and the board stays as it was. The declaration raises no event of its own
([ADR 0203](../adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)).

**The last scheduled end (ENR-42–43).** Time alone ends enrollment activity. No command
or event changes the confirmed enrollment. The member still sees the session in history
without joining details. Later, the attendance worker can complete the session. That event
records no individual attendance ([ADR 0166](../adr/0166-separate-enrollment-activity-from-attendance.md)).

**New dates pending (ENR-52–54).** A postponement without a date takes the occurrence out of what
is scheduled. No command or event changes the confirmed enrollment: at each read, a seat with
nothing left scheduled awaits new dates, and a new date makes it active again. A seat taken or
given back meanwhile stages its fact with the first scheduled start, or with none
([ADR 0186](../adr/0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md)).

**Catalog withdrawals.** When a training leaves the catalog, Scheduling keeps published
sessions with occupied seats for their current participants and cancels empty ones unless
already over. Losing the trainer cancels even sessions with participants unless already over.

When unpublishing or withholding a training first causes a session to be kept for its
participants, Scheduling stages `TrainingSessionMaintainedIntegrationEvent` with only the
session ID in the same transaction. Both consumers take one step for it, so a session an
earlier withdrawal already kept is not announced again, and the fact names neither its cause
nor the administration's reason, which stays its owner's to read
([ADR 0187](../adr/0187-tell-a-participant-that-their-training-is-withheld-never-why.md)).
The notice's consumer checks that the session is still published and has not ended. If a
postponed class still needs a new date, only the postponement notice applies (NOT-27).
Otherwise, it emails confirmed participants that the session continues as planned (NOT-12,
INT-04). No SMS accompanies this email.

A reversible withdrawal (`TrainingUnpublished`, `TrainingWithheld` or `TrainerSuspended`)
keeps drafts and their calendar reservations. A final withdrawal (`TrainingDeleted`,
`TrainingTransferred` or `TrainerDeleted`) releases those reservations and discards drafts
without enrollment history. For a legacy draft with history, Scheduling records a cancellation
and raises `TrainingSessionCanceledDomainEvent` unless every occurrence has ended. In that case
it preserves the draft without announcing a cancellation
([INT-01–06](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts),
[ADR 0165](../adr/0165-preserve-a-session-after-its-first-enrollment.md)).


---

## Design level — every event, in one table

| Command | Aggregate | Rule it must satisfy | Event raised | Policy | Handler |
|---|---|---|---|---|---|
| Become a trainer | `Trainer` | One trainer per account; the name and the contact address valid by construction | `TrainerCreatedDomainEvent` | Commit `TrainerCreatedIntegrationEvent` to the outbox; the worker sends the welcome email after the commit | `PublishIntegrationEventWhenTrainerCreatedDomainEventHandler` |
| Edit own profile | `Trainer` | Name and address valid by construction | `TrainerNameChangedDomainEvent` | Record the change | `AuditWhenTrainerNameChangedDomainEventHandler` |
| Edit own profile | `Trainer` | — | `TrainerContactEmailChangedDomainEvent` | Commit `TrainerContactEmailChangedIntegrationEvent` to the outbox; the worker warns the old address after the commit | `PublishIntegrationEventWhenTrainerContactEmailChangedDomainEventHandler` |
| Erase the account | `Trainer` | The caller's own password is correct *(Identity)* | `TrainerDeletedDomainEvent` | Delete their trainings | `DeleteTrainingWhenTrainerDeletedDomainEventHandler` |
| Erase the account | `Trainer` | — | `TrainerDeletedDomainEvent` | Commit `TrainerDeletedIntegrationEvent` to the outbox; after the commit the worker collects the portrait's bytes and Scheduling withdraws the trainer from their sessions | `PublishIntegrationEventWhenTrainerDeletedDomainEventHandler` |
| Create a training, as a draft or published | `Training` | Title unique per trainer; the trainer is not suspended and has proved their address. Published at once: they publish fewer than ten and nothing is missing (TRG-15) | `TrainingCreatedDomainEvent` | Commit `TrainingCreatedIntegrationEvent` to the outbox; the worker indexes after the commit | `PublishIntegrationEventWhenTrainingCreatedDomainEventHandler` |
| Edit a training | `Training`, moved with the same save by `TrainingEdition` | Title unique per trainer; nothing missing while it is published. A move asks what publishing or taking back asks | `TrainingEditedDomainEvent`, and `TrainingPublishedDomainEvent` or `TrainingUnpublishedDomainEvent` when it moves | Commit `TrainingEditedIntegrationEvent` to the outbox; the worker reindexes after the commit | `PublishIntegrationEventWhenTrainingEditedDomainEventHandler` |
| Transfer a training | `Training`, decided by `TrainingTransferDomainService` | The training is not withheld. The trainers are different and active. The recipient has proved their address, has room under the quota and is free of the title. | `TrainingTransferredDomainEvent` | Commit `TrainingTransferredIntegrationEvent` to the outbox; after the commit the worker reindexes under the new owner, Notification tells both trainers and Scheduling withdraws the training from the former owner's sessions | `PublishIntegrationEventWhenTrainingTransferredDomainEventHandler` |
| Publish a portrait | `Trainer` | ≤ 5 MiB, PNG/JPEG/WebP, content matches the declared type | *(none, deliberately)* | — | — |
| Remove a portrait | `Trainer` | — | *(none, deliberately)* | — | — |
| Delete a training | `Training` | Caller owns it and it is a draft | `TrainingDeletedDomainEvent` | Commit `TrainingDeletedIntegrationEvent` to the outbox; after the commit the worker removes it from the index and Scheduling withdraws it from its sessions | `PublishIntegrationEventWhenTrainingDeletedDomainEventHandler` |
| Take a training back to a draft | `Training` | It is published: neither already a draft nor withheld | `TrainingUnpublishedDomainEvent` | Commit `TrainingUnpublishedIntegrationEvent` to the outbox; after the commit the worker removes it from the index and Scheduling withdraws it from its sessions | `PublishIntegrationEventWhenTrainingUnpublishedDomainEventHandler` |
| Publish a training | `Training` | It is a draft; the owner is not suspended and publishes fewer than ten; nothing is missing, named all at once. The first publication is dated | `TrainingPublishedDomainEvent` | Commit `TrainingPublishedIntegrationEvent` to the outbox; the worker indexes it after the commit | `PublishIntegrationEventWhenTrainingPublishedDomainEventHandler` |
| Suspend a trainer | `Trainer` | The trainer is not already suspended | `TrainerSuspendedDomainEvent` | Record the sanction | `AuditWhenTrainerSuspendedDomainEventHandler` |
| Suspend a trainer | `Trainer` | — | `TrainerSuspendedDomainEvent` | Commit `TrainerSuspendedIntegrationEvent` to the outbox; after the commit the worker notifies the account and hides the catalog, and Scheduling cancels the trainer's published sessions | `PublishIntegrationEventWhenTrainerSuspendedDomainEventHandler` |
| Reinstate a trainer | `Trainer` | The trainer is suspended | `TrainerReinstatedDomainEvent` | Record the lifting | `AuditWhenTrainerReinstatedDomainEventHandler` |
| Reinstate a trainer | `Trainer` | — | `TrainerReinstatedDomainEvent` | Commit `TrainerReinstatedIntegrationEvent` to the outbox; the worker notifies the account and shows the catalog again after the commit | `PublishIntegrationEventWhenTrainerReinstatedDomainEventHandler` |
| Withhold a training | `Training` | It is not already withheld | `TrainingWithheldDomainEvent` | Record the decision and its reason | `AuditWhenTrainingWithheldDomainEventHandler` |
| Withhold a training | `Training` | — | `TrainingWithheldDomainEvent` | Commit `TrainingWithheldIntegrationEvent` to the outbox; after the commit the worker notifies the owner and removes the entry, and Scheduling withdraws it from its sessions and tells the participants of each session it keeps that theirs continues, never why (INT-04) | `PublishIntegrationEventWhenTrainingWithheldDomainEventHandler` |
| Release a training | `Training` | It is withheld | `TrainingReleasedDomainEvent` | Record the lifting | `AuditWhenTrainingReleasedDomainEventHandler` |

Fourteen events, eighteen handlers, and two commands that raise nothing — both by decision.
Publishing and removing a portrait are as informative as the fourteen that do raise something: the
bytes live in a store a rollback could not put back, so the aggregate says nothing and the caller
cleans up after the commit. Of the eighteen reactions, six act inside the transaction — the
cascade and five audit lines, ADR 0002's *domain* side — and twelve commit an integration event
into the outbox, to be acted on after the commit.

No row carries *(no command yet)* any longer: the trainer-deletion row waited years for its
command and got it at the account's own door rather than the administration's (ADR 0085). Four
other commands changed hands along the way: suspending a trainer, reinstating one, withholding a
training and releasing it are administrative decisions, and they are issued by four of the endpoints
under `/Administration`. Three of the four have since earned an integration event as well
(ADR 0056): the excuse ADR 0050 recorded — no surface raises the sanction, no context consumes it
— was retired by those endpoints and by the consumers now waiting, the notice to the trainer and
the index that has to stop offering what was taken down.

**One of the four will never earn one, and that is a decision rather than a delay.** Withholding has
consumers waiting — the owner to notify, the index entry to drop. Releasing has none: the training
is a `Draft` again, where it was not indexed and where nobody was listening. Same test, opposite
answer (ADR 0052).

## Design level — Scheduling

At cancellation or completion, Scheduling derives the refund on each eligible
enrollment read (FIN-11–13, FIN-16, ADR 0182). It weights the undelivered part of
the agreed price including VAT by teaching duration. Missing evidence leaves the
decision pending, unless the session is free (FIN-02). A trainer can declare minutes after interruption. An administrator
can correct that declaration or a disputed presumption. Both write the existing
sheet with its version, keeping the verdict and the history. Neither action raises
a new notification. Later evidence changes the next read. The cancellation notice
uses the same decision once, including the amount when known. Neither event
carries amounts or attendance marks. No money changes hands.

A withdrawal settles its own refund at the instant it is made (FIN-26 to FIN-29,
ADR 0227): the full agreed price until seven days before the first class that has a date,
or while none has one, and nothing afterward. A late transfer forfeits that refund even
if all dates are pending (FIN-28). The enrollment keeps the answer, so later
changes to the session leave it alone. The confirmation to the member reads it, and the
fact carries no amount.

Before the first start, refusing an enrollment entitles the participant to a full refund
(FIN-23, #244). From that first start, **Exclude participant** checks the trainer's
ownership, a confirmed replacement assignment or the center's authority, then the grounds and recorded reprimands.
It ends one enrollment and keeps the decision on that enrollment. A reprimand never
triggers exclusion by itself. **Correct exclusion** restores the enrollment and retains
the original decision. Only administration can do this (ENR-44 through ENR-48).
The center explains the decision in an individual meeting and records delivery of the document.
A refusal preserves the option to sign through the 31st calendar day after delivery. A witnessed
signature within the window permits settlement of a confirmed amount. No exclusion notice is sent.
Reads derive the remaining refund. An absence during delivered instruction does not
increase it (FIN-24). The next trainer receives a neutral alert for 12 months unless administration corrects the decision.

**Planning repeated occurrences (ADR 0175).** A trainer chooses consecutive days
or weekly repetition and a total count. Skip Sundays and Belgian statutory holidays.
The trainer corrects any conflicts in the preview. Scheduling rechecks and saves the whole selection together
(SES-23–27). Each resulting occurrence reserves time on the
trainer’s calendar under its own ID. An occurrence from Thursday at 21:00 to Friday
at 00:00 reserves one interval. A later reschedule targets that occurrence alone.

**Trainer availability (ADR 0176, ADR 0178).** Planning checks the 60 minutes needed for
travel between locations (CAL-08). When a trainer declares unavailability, the calendar
blocks new bookings and shows which occurrences need to move (CAL-09–11). Existing
commitments stay in place until the trainer acts. Only an actual reschedule triggers
the reschedule notice. The reason for the absence stays private.

| Command | Aggregate | Rule it must satisfy | Event raised | Policy | Handler |
|---|---|---|---|---|---|
| Create a session | `TrainingSession` | The caller owns the training, asked of the catalog through `ITrainingOwnerQuery`; somebody else's and an unknown one are refused alike. The session starts from the price its training suggests | *(none)* | — | — |
| Plan an occurrence | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | Neither canceled nor completed; nobody has enrolled yet and no replacement holds the session (SES-35); it starts in the future and overlaps no other occurrence of its session; once published, enrollment still closes no later than the first occurrence, and the trainer attends no other class then (USR-18); the trainer is free | *(none)* | — | — |
| Move an occurrence | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | The same as planning one; once published, the occurrence has not begun (RES-12) and no replacement holds its session (SES-35) | `TrainerReplacementChangedDomainEvent`, for a request left unanswered past its deadline | Stage `TrainerReplacementChangedIntegrationEvent`; the worker tells the requester | `PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler` |
| Remove an occurrence | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | Neither canceled nor completed; nobody has enrolled yet and no replacement holds the session (SES-35); a published session keeps at least one, and every occurrence that has begun (RES-13) | *(none)* | — | — |
| Declare, change or remove unavailability | `TrainerCalendar` | The trainer edits their own private interval on the version read. Show affected occurrences without moving them. | *(none)* | — | — |
| Say how a session is delivered | `TrainingSession` and `TrainerCalendar` | Neither canceled nor completed; once somebody has enrolled, while a guest holds a place, while a replacement holds the session (SES-35) or once an occurrence was held elsewhere, the mode and the place no longer change (SES-17); the room seats everybody already in it at the occurrence with the highest onsite occupancy, and the minimum, beside the guests until enrollment is settled (ENR-101) | *(none)* | — | — |
| Change the remote room | `TrainingSession` | The same command, on a published session somebody has enrolled in, when the address or the instructions of the remote room differ | `RemoteAccessChangedDomainEvent` | Commit `TrainingSessionRemoteAccessChangedIntegrationEvent` to Scheduling's outbox; the worker gives the new room to the participants who follow at least one occurrence remotely | `PublishIntegrationEventWhenRemoteAccessChangedDomainEventHandler` |
| Say when a session can be enrolled in | `TrainingSession` | Neither canceled nor completed; nobody has enrolled yet; once published, not closed already and closing no later than the first occurrence | *(none)* | — | — |
| Set a session's minimum of participants | `TrainingSession` | Neither canceled nor completed; nobody has enrolled yet; the delivery can seat it, at each occurrence held elsewhere too, and beside the guests of each date in a room alone (ENR-101) | *(none)* | — | — |
| Set a session's price | `TrainingSession` | Neither canceled nor completed; nobody has enrolled yet | *(none)* | — | — |
| Publish a session | `TrainingSession`, which asks `ITrainingOffer` | A draft; at least one occurrence and none started; a delivery; an enrollment period not closed, closing no later than the first occurrence; a minimum; a price; a training on offer | *(none)* | — | — |
| Unpublish a session | `TrainingSession` | Published, before the first start and first enrollment, not kept for its participants (LIF-05), not held by a replacement (SES-35) and with no seat held before the opening (WAI-12) | `TrainerReplacementChangedDomainEvent`, for a request left unanswered past its deadline | Stage `TrainerReplacementChangedIntegrationEvent`; the worker tells the requester | `PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler` |
| Discard a session | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | A draft without enrollment history (LIF-07). The same commit releases its hours and removes it | *(none)* | — | — |
| Cancel a session | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | Published and not over; a cause among those the trainer may choose | `TrainingSessionCanceledDomainEvent` | End the enrollments that still held a seat as `Canceled`, in the same save, through `EnrollmentDomainService` | `CancelEnrollmentsWhenTrainingSessionCanceledDomainEventHandler` |
| Cancel a session | `TrainingSession` | — | `TrainingSessionCanceledDomainEvent` | Commit `TrainingSessionCanceledIntegrationEvent` to Scheduling's outbox; the worker tells the participants, the trainer when the system decided, and each colleague who was still to teach (NOT-55) | `PublishIntegrationEventWhenTrainingSessionCanceledDomainEventHandler` |
| Confirm that an occurrence cannot take place (NOT-27) | `TrainingSession` and the assigned trainer’s calendar | The principal or administration confirms the scheduled start. Release that appointment, end pending invitations for it and leave the new date open. | `TrainerReplacementChangedDomainEvent` | Stage one `TrainingOccurrencePostponedIntegrationEvent` immediately, and one `TrainerReplacementChangedIntegrationEvent` that names the colleague who held the class, if any, so that they are told (NOT-54). An automatic postponement also frees the calendar. | `ReleaseCalendarWhenTrainerReplacementChangedDomainEventHandler`, `PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler` |
| Invite, answer or postpone | `TrainingSession` with the calendars for the selected occurrences | No selected class is held by a colleague who accepted it (SES-38). Recheck eligibility and availability at consent. Past classes keep their teacher. | `TrainerReplacementChangedDomainEvent` | Stage `TrainerReplacementChangedIntegrationEvent` for the colleague or requester. A postponement reaches the participants. A schedule change also raises the existing rescheduling fact. | `PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler` |
| Take back a reported absence | `TrainingSession` and the trainer’s calendar, decided by `TrainingSessionPlanningDomainService` | Published; not begun; no colleague holds it (SES-36). The calendar must be free if a colleague was suspended or gave the class up, since its hours were released | `TrainerReplacementChangedDomainEvent`, for the absence and for each request it ends | Stage `TrainerReplacementChangedIntegrationEvent`; the worker tells the trainer and the colleague no longer needed | `PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler` |
| Ask for a class back, give it back or keep it | `TrainingSession` with the calendars of the trainer and the colleague, decided by `TrainingSessionPlanningDomainService` | Published; not begun; a colleague teaches it and no other request is open. The colleague alone answers, and the trainer is still free (SES-37) | `TrainerReplacementChangedDomainEvent` | Stage `TrainerReplacementChangedIntegrationEvent`; the worker asks the colleague, then tells the trainer the answer | `PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler` |
| Give up a class | `TrainingSession` and the calendar of the colleague who teaches it, decided by `TrainingSessionPlanningDomainService` | Published; not begun; only the colleague who holds it (SES-38). The class awaits cover again, its hours are released and a request to give it back ends | `TrainerReplacementChangedDomainEvent` | Stage `TrainerReplacementChangedIntegrationEvent`; the worker tells the session's trainer alone | `PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler` |
| Reschedule an occurrence | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | Published; the occurrence not over; 48 hours of notice unless unforeseen; the same duration; it fits the session and the trainer's calendar | `TrainingOccurrenceRescheduledDomainEvent` | Commit `TrainingOccurrenceRescheduledIntegrationEvent` to Scheduling's outbox; the worker tells the participants | `PublishIntegrationEventWhenTrainingOccurrenceRescheduledDomainEventHandler` |
| Reschedule an occurrence | `AttendanceSheet` | — | `TrainingOccurrenceRescheduledDomainEvent` | Move the occurrence's sheet, if it was opened, to the new schedule, in the same save; its marks stay | `RescheduleTheSheetWhenTrainingOccurrenceRescheduledDomainEventHandler` |
| Cancel one occurrence | `TrainingSession` and the calendar of whoever teaches it, decided by `TrainingSessionPlanningDomainService` | Published; not begun; the slot confirmed is the present one; another occurrence given or to come (CAN-07) | `TrainingOccurrenceCanceledDomainEvent` | Commit `TrainingOccurrenceCanceledIntegrationEvent`; the worker tells the participants and the trainers | `PublishIntegrationEventWhenTrainingOccurrenceCanceledDomainEventHandler` |
| Hold one occurrence elsewhere | `TrainingSession` and the calendar of whoever teaches it, decided by `TrainingSessionPlanningDomainService` | Published, onsite or hybrid; not started; the room seats everyone due in it; time to travel (SES-29) | `TrainingOccurrenceVenueChangedDomainEvent` | Commit `TrainingOccurrenceVenueChangedIntegrationEvent`; the worker gives the address to those due in the room and tells the trainers | `PublishIntegrationEventWhenTrainingOccurrenceVenueChangedDomainEventHandler` |
| Enroll in a session | `TrainingSession`, `Enrollment` and the member’s own `MakeUp` there, decided by `EnrollmentDomainService` | Not the session's own trainer; an address proved; no seat held in it already; the session published, open to newcomers and to enrollment; a seat it offers, with room on every occurrence for an onsite seat. A place held for the member's own make-up proposal in that session gives way to the seat, and the request opens again. Their own request on the waiting list does not stop them from taking an onsite one (ENR-103). The enrollment keeps the title its training carries then, which refuses nothing (ENR-49). The prerequisites of the training confirmed as they read now (ENR-90) | `ParticipantEnrolledDomainEvent` | Commit `ParticipantEnrolledIntegrationEvent` to Scheduling's outbox; the worker confirms to the member and tells the trainer. In the same transaction, end the member's waiting priority in the other sessions of the training (WAI-14) | `PublishIntegrationEventWhenParticipantEnrolledDomainEventHandler`, `EndWaitingPriorityWhenParticipantEnrolledDomainEventHandler` |
| Change seat for one occurrence | `TrainingSession` and `Enrollment`, decided by `EnrollmentDomainService` | The session neither canceled nor completed, which answers first; a confirmed enrollment in a published session; a seat the session offers; at least 48 hours left (ENR-26), except that a switch to remote after a venue change is allowed until the start (ENR-63). A switch to onsite needs room on that occurrence. The seat already held changes nothing | `ParticipantChangedSeatDomainEvent` | Commit `ParticipantChangedSeatIntegrationEvent` to Scheduling's outbox; the worker confirms to the member and tells the trainer | `PublishIntegrationEventWhenParticipantChangedSeatDomainEventHandler` |
| Decline one moved occurrence | `TrainingSession` and `Enrollment`, decided by `EnrollmentDomainService` | A confirmed enrollment; the class moved since; the start answered is the present one and still ahead; not interrupted (ENR-64) | `ParticipantDeclinedOccurrenceDomainEvent` | Commit `ParticipantDeclinedOccurrenceIntegrationEvent`; the worker confirms to the participant and tells the trainer | `PublishIntegrationEventWhenParticipantDeclinedOccurrenceDomainEventHandler` |
| Ask for a break | `Enrollment`, decided by `EnrollmentDomainService` on the session's occurrences | A confirmed enrollment and no open break; classes in a row, at the starts shown, none begun nor the first of the session; a later class to come back for (ENR-67, ENR-71) | `ParticipationBreakRequestedDomainEvent` | Commit `ParticipationBreakRequestedIntegrationEvent`; the worker tells the trainer | `PublishIntegrationEventWhenParticipationBreakRequestedDomainEventHandler` |
| Approve or refuse a break | `Enrollment`, decided by `EnrollmentDomainService` on the session's occurrences | The session's own trainer; the request they read, still pending; to approve, every start unchanged and ahead (ENR-68) | `ParticipationBreakDecidedDomainEvent` | Commit `ParticipationBreakDecidedIntegrationEvent`; the worker tells the participant | `PublishIntegrationEventWhenParticipationBreakDecidedDomainEventHandler` |
| Return early from a break | `Enrollment`, decided by `EnrollmentDomainService` on the session's occurrences | An approved break; gives back the classes yet to begin, and changes nothing when none is left (ENR-72) | `ParticipantReturnedFromBreakDomainEvent` | Commit `ParticipantReturnedFromBreakIntegrationEvent`; the worker tells the trainer | `PublishIntegrationEventWhenParticipantReturnedFromBreakDomainEventHandler` |
| Take back a request for a break | `Enrollment`, decided by `EnrollmentDomainService` | Not answered yet; a repeat changes nothing (ENR-72) | *(none)* | — | — |
| Ask for accommodations, change or withdraw the request | `Enrollment`, read with its `TrainingSession` | A confirmed enrollment with a class left to attend, neither declined nor missed on break, needs from the closed list and an explicit consent (ENR-85, ENR-86). Withdrawing deletes | *(none, deliberately: a fact would say something about one person)* | — | — |
| Offer a whole-session seat | `TrainingSession` | An onsite seat opens before close, a new session holds one for a member with a priority before enrollment opens, with at least twenty-four hours left to answer (WAI-12 to WAI-14), or the trainer authorizes a late invitation | `SeatOfferedDomainEvent` | Skip ineligible members and stage the invitation in the same commit | `PublishIntegrationEventWhenSeatOfferedDomainEventHandler` |
| Decline an onsite seat, or let its deadline pass *(member, or whoever changes the list next)* | `TrainingSession` | An offer the member could still answer, or whose own deadline passed. The close, the first class, a cancellation, an erasure and a member who may no longer enroll decline nothing (WAI-16) | `SeatOfferDeclinedDomainEvent` | End the requests they made before that instant in every other session of the training, in the same transaction. A seat already offered there stays until its own answer or deadline | `EndWaitingRequestsWhenSeatOfferDeclinedDomainEventHandler` |
| Refuse an enrollment | `TrainingSession` and `Enrollment` through `EnrollmentDomainService` | The active trainer owns the session, the enrollment is confirmed, the motive is valid and the first occurrence has yet to start | `EnrollmentRefusedDomainEvent` | Give back the seats, preserve the minimum decision and stage the participant notice without the motive. The notice links to the trainer only while they have a public page when it is sent (ENR-107) | `PublishIntegrationEventWhenEnrollmentRefusedDomainEventHandler` |
| Withdraw from a session | `TrainingSession` and `Enrollment`, decided by `EnrollmentDomainService` | The session neither canceled nor completed, which answers first; a confirmed enrollment; the first occurrence has not started, and one postponed without a new date never did (ENR-10); a refund the member was told of is still due (FIN-29). An invitation to confirm recorded at the same moment changes nothing (ENR-108) | `ParticipantWithdrewDomainEvent` | Commit `ParticipantWithdrewIntegrationEvent` to Scheduling's outbox; the worker confirms to the member, with the refund due, and tells the trainer | `PublishIntegrationEventWhenParticipantWithdrewDomainEventHandler` |
| Transfer an enrollment | Both sessions and enrollments, decided by `EnrollmentDomainService` | The participant confirms a current offer for the same training and price while both groups are open and before teaching starts. Admission ignores only the commitment being replaced (ENR-62), and the prerequisites are confirmed again (ENR-91). It refunds nothing, and made after the refund deadline it loses the refund of a later withdrawal (FIN-28); a refund the member was told is kept still is (FIN-29) | `ParticipantWithdrewDomainEvent` and `ParticipantEnrolledDomainEvent` | Release the former seat under WAI-05 and publish both facts in one commit. A retry produces neither fact | `PublishIntegrationEventWhenParticipantWithdrewDomainEventHandler`, `PublishIntegrationEventWhenParticipantEnrolledDomainEventHandler` |
| Leave a session in progress | `TrainingSession` and `Enrollment`, through `EnrollmentDomainService` | Only the confirmed participant may leave after teaching starts and while teaching remains (ENR-58) | `ParticipantLeftDomainEvent` | Scheduling stages a `ParticipantLeftIntegrationEvent` for each affected trainer | `PublishIntegrationEventWhenParticipantLeftDomainEventHandler` |
| Settle a closed enrollment *(settlement worker)* | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | Published, enrollment closed, still unsettled. A departure may already have confirmed the session (ADR 0161). The worker cancels for `BelowMinimum` only before the session starts | `TrainingSessionCanceledDomainEvent`, when it cancels | The two of a cancellation | The two of a cancellation |
| Withdraw a training *(the catalog's facts)* | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | Apply the draft rules above (INT-01–04). Keep published sessions with occupied seats for current participants. Cancel empty published sessions for `TrainingWithdrawn` unless already over. Deletion or transfer also cancels legacy drafts with history unless already over | `TrainingSessionCanceledDomainEvent`, when it cancels | The two of a cancellation | The two of a cancellation |
| Withdraw a trainer *(the catalog's facts)* | `TrainingSession` and `TrainerCalendar`, decided by `TrainingSessionPlanningDomainService` | Apply the draft rules above (INT-05–06). Cancel published sessions for `TrainerWithdrawn` unless already over. Account erasure also cancels legacy drafts with history unless already over | `TrainingSessionCanceledDomainEvent`, when it cancels | The two of a cancellation | The two of a cancellation |
| Give back an erased account's seats *(Identity's fact)* | `TrainingSession` and `Enrollment`, decided by `EnrollmentDomainService` | A confirmed enrollment in a published session that has not begun. It is refunded as a withdrawal at the instant of the erasure would be (FIN-26) | *(none, deliberately: the member chose nothing)* | — | — |
| Review retained enrollments nightly (RET-05) | `Enrollment` | At or beyond the 24-month operational cutoff, count each retained enrollment once, including sessions on hold. Among them, count those 31 days past it that still name their participant: due for unlinking outside held sessions, and held apart. Count enrollments with no known end apart. Preserve financial evidence. | *(none)* | Log the totals without identifiers. | `ParticipantRetentionWorker` |
| Ask to make up a missed class | `MakeUp`, decided by `EnrollmentDomainService` | A mark of Absent on a class given; that absence reported before the class began (ADR 0207); a confirmed enrollment; less than ninety days since; nothing open and nothing made up (ENR-74, ENR-75) | `MakeUpChangedDomainEvent` | Commit `MakeUpChangedIntegrationEvent`; the worker tells the trainer | `PublishIntegrationEventWhenMakeUpChangedDomainEventHandler` |
| Propose a class, or refuse | `TrainingSession` and `MakeUp`, through `EnrollmentDomainService` | The host session's own trainer, for another session of the same training, inside the ninety days; a refusal may come from any trainer who gives it (ENR-76). To propose: enrollment open to everybody, no make-up place of theirs in that class already, and a free place on that date once the waiting list is counted, remotely when the room of a hybrid session is full, and in a room alone with the minimum still within reach until enrollment is settled. The place is held for three days (ENR-79, ENR-100 to ENR-104) | `MakeUpChangedDomainEvent` | Commit `MakeUpChangedIntegrationEvent`; the worker tells the participant | `PublishIntegrationEventWhenMakeUpChangedDomainEventHandler` |
| Confirm the class | `TrainingSession` and `MakeUp`, through `EnrollmentDomainService` | Within three days and before the start; the place held is kept, and the other kind of seat needs one free; no overlap, and a short trip accepted (ENR-77 to ENR-80) | `MakeUpChangedDomainEvent` | Commit `MakeUpChangedIntegrationEvent`; the worker tells both | `PublishIntegrationEventWhenMakeUpChangedDomainEventHandler` |
| Take back a request or give the place up | `TrainingSession` and `MakeUp`, through `EnrollmentDomainService` | Until the class starts; the place is free at once, and one of the three proposals is used once a class was proposed, unless the trainer moved it or it has no date or no trainer (ENR-82, ENR-103) | `MakeUpChangedDomainEvent` | Commit `MakeUpChangedIntegrationEvent`; the worker tells the trainer once they had answered | `PublishIntegrationEventWhenMakeUpChangedDomainEventHandler` |
| Give back a place nobody confirmed *(settlement worker)* | `TrainingSession` and `MakeUp`, through `EnrollmentDomainService` | A proposal whose time to answer is over (ENR-100). It uses one of the three, unless the trainer moved the class or it has no date or no trainer (ENR-103). The third closes the make-up. A proposal, a refusal, a move or a cancellation that comes first gives the place back in its own save | *(none, deliberately: the screens say it)* | Offer the place to the waiting list first (WAI-04) | `MakeUpSettlement` |
| End an enrollment | `TrainingSession` and `MakeUp` | Whatever ended it (ENR-84) | `EnrollmentEndedDomainEvent` | Close its open make-ups and release the place, in the same save | `CloseMakeUpsWhenEnrollmentEndedDomainEventHandler` |
| Correct an absence | `TrainingSession` and `MakeUp` | The participant's own mark stops being Absent (ENR-84) | `AbsenceCorrectedDomainEvent` | Close the make-up of that class and release the place, in the same save | `CloseMakeUpsWhenAbsenceCorrectedDomainEventHandler` |
| Declare an occurrence not given | `TrainingSession` and `MakeUp` | A guest was booked in it (ENR-83) | `OccurrenceNotGivenDomainEvent` | Open the request again, in the same save, as for a class canceled | `ReopenMakeUpsWhenOccurrenceNotGivenDomainEventHandler` |
| Clean expired participant data nightly *(retention worker)* (RET-04) | `AttendanceSheet` and `Enrollment` | Only once a deployment turns `ReportOnly` off, and never in a held session. At 12 months remove evaluations, revisions, observations and outcome text, and a refusal's motive and explanation. At 24 months remove attendance entries, corrections and linked occurrence reminders. 31 days after the end of the 24 months that follow the enrollment's end, unlink its participant and clear its discipline details (ADR 0184), while RET-01 hides it from 24 months. Keep the outcome, every enrollment, its agreed price, seat changes and refund evidence | *(none)* | Log counts without identifiers. Retry a failed batch row by row; only a row that fails again waits for the next pass | `ParticipantRetentionWorker`, `ParticipantRetentionBatch` |
| Record or correct attendance times | `AttendanceSheet` | Record visits at minute precision. Reject overlapping visits and subtract only overlapping portions of known breaks. Apply the trainer or administrative window and retain corrections privately (ATT-32) | *(none)* | — | — |
| Open an attendance sheet | `AttendanceSheet` | The session trainer can open a sheet for a started occurrence. After cancellation, only an existing sheet can be reopened. Repeated requests leave it unchanged. Another trainer’s session or an unknown occurrence returns 404 (ATT-15 to ATT-17, ATT-22) | *(none)* | — | — |
| Print a statement (ENR-51) | `Enrollment` and `AttendanceSheet` | Read current Present and Late marks on retained days confirmed given. Corrections change the revision on the next issue | *(none)* | — | — |
| Evaluate an attendee | `AttendanceSheet` | Assigned trainer, attendee present or late, before the seven-day deadline. Keep each revision. Scores below 6 and Other require a comment (EVA-01 to EVA-04). | *(none)* | Recompute the mean on read from recorded scores (EVA-05) | — |
| Add a private observation (ATT-27) | `AttendanceSheet` | A marked entry within the recording window. Keep observations on the sheet only, independently of grades | *(none)* | — | — |
| Correct a recorded mark as administrator (ATT-13, ADM-07) | `AttendanceSheet` | Before attendance expires, verify the reviewed mark, keep the confidential reason and lock further trainer changes to the mark. | `AbsenceCorrectedDomainEvent`, when the mark stops being Absent | The one of a corrected absence | The one of a corrected absence |
| Request, appeal or decide an attendance review (ATT-31) | `AttendanceSheet` | Verify enrollment ownership on submission and administrator rights on decision. Preserve earlier decisions, escalate a missing mark while the trainer can record it, supply it on approval afterwards (ADR 0198) and check the reviewed mark and its correction count before approval or refusal. | `AbsenceCorrectedDomainEvent`, when the mark stops being Absent | The one of a corrected absence | The one of a corrected absence |
| Take or correct a mark from Planning (ATT-05, ATT-24, ATT-26) | `AttendanceSheet` | Within the occurrence window, keep both marks, author and instant for each replacement. A correction to absent removes the grade from all calculations | `AbsenceCorrectedDomainEvent`, when the mark stops being Absent | The one of a corrected absence | The one of a corrected absence |
| Read the private support prompt (ATT-28) | `AttendanceSheet` | Recount the current marks for this trainer and enrollment on days confirmed given. A correction changes the next read | *(none)* | — | — |
| Close the sheet (ATT-25) | `AttendanceSheet` | The occurrence has ended and the occurrence has no outcome; the occurrence is `Given` | *(none)* | — | — |
| Declare an occurrence not given | `AttendanceSheet` | The occurrence has ended and the occurrence has no outcome; a cause among `TrainerUnavailable`, `VenueUnavailable` and `Other`, and an optional confidential note | *(none)* | — | — |
| Report or retract an absence | `Enrollment` | The participant holds a confirmed seat for a future dated class (ATT-29) | — | Keep the seat and any attendance evidence intact | — |
| Decide a justification request | `Enrollment` | An administrator reviews the pending report before the recording window closes (ATT-30) | — | Keep the decision separate from attendance | — |
| Cancel a session | `AttendanceSheet` | An occurrence that has begun keeps its sheet | `TrainingSessionCanceledDomainEvent` | In the cancellation transaction, open missing sheets for all started occurrences and record `Interrupted` on any occurrence cut short (ATT-15, ATT-23). Preserve marks and leave earlier occurrences to the trainer or worker | `OpenSheetsForBegunOccurrencesWhenTrainingSessionCanceledDomainEventHandler` |
| Presume the occurrences nobody attested *(attendance worker)* | `AttendanceSheet` | An occurrence that ended seven days ago and has no outcome: an open sheet whatever its session's status, and an occurrence nobody opened only in a published session; its marks stay as they were | *(none)* | — | — |
| Complete a session *(attendance worker)* | `TrainingSession` | Published, and every occurrence has an outcome; from then on it refuses every change, as a canceled session does | `TrainingSessionCompletedDomainEvent` | Log completion and stage the fact for the participant thank-you email | `AuditWhenTrainingSessionCompletedDomainEventHandler`, `PublishIntegrationEventWhenTrainingSessionCompletedDomainEventHandler` |
| Complete a session *(attendance worker)* | `Enrollment` | — | `TrainingSessionCompletedDomainEvent` | Delete the accommodation requests of its enrollments, in the same save (ENR-88) | `DeleteAccommodationRequestsWhenTrainingSessionCompletedDomainEventHandler` |
| Open a survey *(attendance worker)* | `FeedbackSurvey` | The session has just become completed, in the same save; one per session (NOT-50) | *(none)* | — | — |
| Answer a survey, or change the answer | `FeedbackAnswer`, once `FeedbackSurvey` admits the enrollment and unless `FeedbackRight` is suspended | A first answer needs a confirmed enrollment present or late at one class or more, before the deadline, one per enrollment. A change needs only the answer, before the same deadline (ENR-95, ENR-96, ENR-110). Three active warnings refuse both for 90 days (ENR-118) | *(none, so that nothing says who answered and when)* | — | — |
| Delete an answer | `FeedbackAnswer` | Its author, at any time (ENR-112) | *(none)* | — | — |
| Report a comment *(anybody)* | `FeedbackAnswer` | A comment with a text, insulting or discriminatory, not kept as it stands. It waits once (ENR-115, ENR-116) | *(none)* | — | — |
| Keep a reported comment *(administrator)* | `FeedbackAnswer` | A report that waits, on the version read (ENR-117) | *(none)* | — | — |
| Remove an answer *(administrator)* | `RemovedAnswer`, which replaces the `FeedbackAnswer`, and the `FeedbackRight` of its author | The same, and the warnings of this author as they were read: another removal meanwhile refuses this one (ENR-117, ENR-118) | `AnswerRemovedDomainEvent` | Stage the fact that warns its author (NOT-57) | `PublishIntegrationEventWhenAnswerRemovedDomainEventHandler` |
| Look for an author *(administrator)* | `AuthorSearch` | A removed answer whose author is known, and a reason (ENR-121) | *(none)* | — | — |
| Delete an erased account's answers *(Identity's fact)* | `FeedbackAnswer`, `RemovedAnswer`, `FeedbackRight` | All answers still linked to the account, including removed answers, plus its warnings and suspension (ENR-113–114, ENR-119) | *(none)* | — | — |
| Close rooms for a period *(administrator)* | `RoomClosure` | Under the lock of each room; a last day that has not ended. The classes already booked stay (SES-30, SES-32) | `RoomClosureDeclaredDomainEvent` | Stage one fact per session with a class booked there, for its trainer (NOT-51) | `PublishIntegrationEventWhenRoomClosureDeclaredDomainEventHandler` |
| Reopen the rooms *(administrator)* | `RoomClosure` | Once, before the last day ends (SES-33) | *(none)* | — | — |
| Reconfirm attendance *(participant)* | `Enrollment` | The current holder and revision in the week before the first class (ENR-59) | — | — | — |
| Stage an invitation *(reminder worker)* | `Enrollment` | An unanswered current revision within the window (NOT-34) | `EnrollmentReconfirmationDueIntegrationEvent` | — | — |
| Stage the reminders owed *(reminder worker)* | *(no aggregate: a ledger)* | A confirmed enrollment with an occurrence a day away, recorded once; waived when the confirmation already announced that start | *(none: `TrainingOccurrenceReminderDueIntegrationEvent` is staged directly)* | — | — |
| Follow up on a missing date *(reminder worker)* | *(no aggregate: a ledger)* | An occurrence still without a date fourteen days after its postponement, then seven days after the reminder; recorded once each (NOT-38) | *(none: `NewDateReminderDueIntegrationEvent` and `NewDateEscalationDueIntegrationEvent` are staged directly)* | — | — |
| Remind of a survey *(reminder worker)* | *(no aggregate: a ledger)* | A survey that closes within a day, recorded once with a fact for each participant it invites who has not answered (NOT-56) | *(none: `FeedbackReminderDueIntegrationEvent` is staged directly)* | — | — |

Scheduling's twenty-four domain events are answered by thirty-four handlers. Fourteen act inside the transaction: a
canceled session ends its enrollments, and opens the sheets of the occurrences it held, in the save that
canceled it (ADR 0135, ADR 0149), a rescheduled occurrence takes its sheet along (ADR 0150), and a completed
session is logged and loses its accommodation requests (ADR 0202). An uncovered start releases its calendar
commitment. A make-up closes when its
absence or its enrollment does, opens again when its class is canceled or not given, and keeps its place
while it asks for a new confirmation when that class moves (ADR 0200, ADR 0211). A seat ends its member's waiting
priority in the other sessions of the training, and a seat declined or left unanswered ends all their requests
there (ADR 0213). The others each commit an integration event to
Scheduling's own outbox (ADR 0132). Reminders (ADR 0140)
and confirmations that a session continues (NOT-12) go directly to that outbox
without a domain event.

The commands in italics have no human behind them. Each is a reaction that commits, run after a
fact or on a timer, and named for what it does:

| What starts it | Handler | Asks |
|---|---|---|
| `TrainingDeletedIntegrationEvent` | `WithdrawSessionsWhenTrainingDeletedIntegrationEventHandler` | `TrainingSessionPlanningDomainService`, for good |
| `TrainingTransferredIntegrationEvent` | `WithdrawSessionsWhenTrainingTransferredIntegrationEventHandler` | The same, for the sessions not given by the training's current owner, read through `ITrainingOwnerQuery` |
| `TrainingUnpublishedIntegrationEvent` | `WithdrawSessionsWhenTrainingUnpublishedIntegrationEventHandler` | `TrainingSessionPlanningDomainService` for reversible withdrawal. Stage `TrainingSessionMaintainedIntegrationEvent` when Scheduling first keeps a session for its participants (NOT-12) |
| `TrainingWithheldIntegrationEvent` | `WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler` | The same reversible withdrawal, and the same fact staged when a session is first kept (INT-04, NOT-12). It reads the training from the fact and never the reason ([ADR 0187](../adr/0187-tell-a-participant-that-their-training-is-withheld-never-why.md)) |
| `TrainerDeletedIntegrationEvent` | `WithdrawSessionsWhenTrainerDeletedIntegrationEventHandler` | `TrainingSessionPlanningDomainService`, for good |
| `TrainerSuspendedIntegrationEvent` | `WithdrawSessionsWhenTrainerSuspendedIntegrationEventHandler` | `TrainingSessionPlanningDomainService`, for now |
| `AccountErasedIntegrationEvent` | `WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler` | `EnrollmentDomainService` |
| `AccountErasedIntegrationEvent` | `DeleteFeedbackAnswersWhenAccountErasedIntegrationEventHandler` | `IFeedbackAnswerRepository`, `IRemovedAnswerRepository` and `IFeedbackRightRepository`, to delete every answer of the account and its warnings (ENR-113, ENR-119) |
| A timer, every minute unless configured otherwise | `EnrollmentSettlementWorker`, through `EnrollmentSettlement` | `TrainingSessionPlanningDomainService` |
| A timer, every minute unless configured otherwise | `OccurrenceReminderWorker`, through `OccurrenceReminders`, `ReconfirmationInvitations`, `PendingDates` and `FeedbackReminders` | `IOccurrenceReminderLedger`, `IReconfirmationInvitations`, `IPendingDateLedger` and `IFeedbackReminderLedger` |
| A timer, every minute unless configured otherwise | `AttendanceSettlementWorker`, through `AttendanceSettlement` | `AttendanceSheet.OpenToPresume` and `PresumeGiven`, `TrainingSession.Complete` and `FeedbackSurvey.Open` |
| A timer, once a day at `ParticipantRetention:HourUtc`, 02:00 UTC unless configured otherwise | `ParticipantRetentionWorker`, through `ParticipantRetentionBatch` | `AttendanceSheet.RemoveExpiredData`, `Enrollment.RemoveExpiredRefusalMotive`, and `Enrollment.UnlinkExpiredParticipant` with `FeedbackAnswer.UnlinkAuthor` or `RemovedAnswer.UnlinkAuthor` in the same save, which deletes a `RemovedAnswer` whose warning may still count (ENR-114, ENR-119), only when `ReportOnly` is off. `FeedbackRight.EraseEnded` in every mode (RET-07) |

And the notices are written by consumers of Scheduling's own facts, after the commit:

| Fact | Consumers |
|---|---|
| `TrainingSessionCompletedIntegrationEvent` | `ThankParticipantsWhenTrainingSessionCompletedIntegrationEventHandler` |
| `TrainingSessionMaintainedIntegrationEvent` | `NotifyParticipantsWhenTrainingSessionMaintainedIntegrationEventHandler` |
| `TrainingSessionCanceledIntegrationEvent` | `NotifyParticipantsWhenTrainingSessionCanceledIntegrationEventHandler`, `NotifyTrainerWhenTrainingSessionCanceledIntegrationEventHandler`, `NotifyColleaguesWhenTrainingSessionCanceledIntegrationEventHandler` |
| `TrainingOccurrenceRescheduledIntegrationEvent` | `NotifyParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler`, `TextParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler` |
| `TrainingOccurrencePostponedIntegrationEvent` | `NotifyParticipantsWhenTrainingOccurrencePostponedIntegrationEventHandler`, `TextParticipantsWhenTrainingOccurrencePostponedIntegrationEventHandler` |
| `TrainingOccurrenceCanceledIntegrationEvent` | `NotifyParticipantsWhenTrainingOccurrenceCanceledIntegrationEventHandler`, `TextParticipantsWhenTrainingOccurrenceCanceledIntegrationEventHandler`, `NotifyTrainersWhenTrainingOccurrenceCanceledIntegrationEventHandler` |
| `TrainingOccurrenceVenueChangedIntegrationEvent` | `NotifyParticipantsWhenTrainingOccurrenceVenueChangedIntegrationEventHandler`, `NotifyTrainersWhenTrainingOccurrenceVenueChangedIntegrationEventHandler` |
| `NewDateReminderDueIntegrationEvent` | `RemindTrainerWhenNewDateReminderDueIntegrationEventHandler` |
| `NewDateEscalationDueIntegrationEvent` | `AlertAdministrationWhenNewDateEscalationDueIntegrationEventHandler` |
| `FeedbackReminderDueIntegrationEvent` | `RemindParticipantWhenFeedbackReminderDueIntegrationEventHandler` |
| `AnswerRemovedIntegrationEvent` | `WarnAuthorWhenAnswerRemovedIntegrationEventHandler` |
| `TrainingSessionRemoteAccessChangedIntegrationEvent` | `NotifyRemoteParticipantsWhenTrainingSessionRemoteAccessChangedIntegrationEventHandler` |
| `ParticipantEnrolledIntegrationEvent` | `AlertTrainerWhenParticipantEnrolledIntegrationEventHandler`, `NotifyParticipantWhenParticipantEnrolledIntegrationEventHandler`, `NotifyTrainerWhenParticipantEnrolledIntegrationEventHandler` |
| `SeatOfferedIntegrationEvent` | `InviteMemberWhenSeatOfferedIntegrationEventHandler` |
| `TrainerReplacementChangedIntegrationEvent` | `NotifyPeopleWhenTrainerReplacementChangedIntegrationEventHandler` |
| `EnrollmentRefusedIntegrationEvent` | `NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler` |
| `ParticipantWithdrewIntegrationEvent` | `NotifyParticipantWhenParticipantWithdrewIntegrationEventHandler`, `NotifyTrainerWhenParticipantWithdrewIntegrationEventHandler` |
| `ParticipantLeftIntegrationEvent` | `NotifyTrainerWhenParticipantLeftIntegrationEventHandler` |
| `ParticipantChangedSeatIntegrationEvent` | `NotifyParticipantWhenParticipantChangedSeatIntegrationEventHandler`, `NotifyTrainerWhenParticipantChangedSeatIntegrationEventHandler` |
| `ParticipantDeclinedOccurrenceIntegrationEvent` | `NotifyParticipantWhenParticipantDeclinedOccurrenceIntegrationEventHandler`, `NotifyTrainerWhenParticipantDeclinedOccurrenceIntegrationEventHandler` |
| `ParticipationBreakRequestedIntegrationEvent` | `NotifyTrainerWhenParticipationBreakRequestedIntegrationEventHandler` |
| `ParticipationBreakDecidedIntegrationEvent` | `NotifyParticipantWhenParticipationBreakDecidedIntegrationEventHandler` |
| `ParticipantReturnedFromBreakIntegrationEvent` | `NotifyTrainerWhenParticipantReturnedFromBreakIntegrationEventHandler` |
| `MakeUpChangedIntegrationEvent` | `NotifyParticipantWhenMakeUpChangedIntegrationEventHandler`, `NotifyTrainerWhenMakeUpChangedIntegrationEventHandler` |
| `RoomClosureAffectedSessionIntegrationEvent` | `NotifyTrainerWhenRoomClosureAffectedSessionIntegrationEventHandler` |
| `EnrollmentReconfirmationDueIntegrationEvent` | `InviteParticipantWhenEnrollmentReconfirmationDueIntegrationEventHandler` |
| `TrainingOccurrenceReminderDueIntegrationEvent` | `RemindParticipantWhenTrainingOccurrenceReminderDueIntegrationEventHandler` |

### Checking participation

The owner opens one enrollment. Scheduling reads the current marks for that enrollment,
omits private observations and counts each eligible occurrence once (ENR-57).
A correction changes the next read. An interruption can accompany a mark and adds
no extra class. Only complete observations for retained Given classes contribute to the verified
minutes shown on the statement and in the participation summary (ATT-32).

### Participant history

A trainer searches by first and last name, then selects the account. Scheduling checks
enrollment visibility and current account existence on direct access too. It projects
eligible evaluations and unexpired refusal motives with current author names and training titles.
Before paging, merge occurrence starts and refusal decisions in descending order. At a tie,
refusals precede evaluations, with enrollment IDs ordering simultaneous refusals. This
read emits no event and opens no session aggregate (ENR-38, ADR 0171).

### Reading the personal calendar

Scheduling reads the caller’s current assignments and visible enrollments (CAL-12).
A confirmed replacement takes the teaching entry. A move replaces the old slot.
Cancellation removes future appointments and preserves retained history.
Overlaps refer to shared time only. Travel allowances remain a separate policy.
Reading this view creates no reservations or events.

The same read answers the calendar file a member downloads (CAL-13 to CAL-18). Beside the
commitments they hold, it names those they lost, so that importing the file again corrects a
copy made earlier. The download is no event and leaves no trace (ADR 0201).

### Negative record alert

After an enrollment commits, Scheduling considers effective exclusions, refusals and evaluations in
other sessions. A provisional grade below 3/10 or a conduct motive qualifies immediately.
Count an exclusion and a negative evaluation for the same enrollment and sitting only once.
Recheck corrections to exclusions, the latest evaluation, attendance corrections
and the 12-month limit on every delivery attempt. Never add a later concern to the original
alert. If the count is zero or an account has gone, stop. Otherwise email the trainer the
participant's name, count and history link. The ordinary enrollment notice is independent.
The trainer alone decides on a refusal (ENR-39, ADR 0147).

### Reserving a physical room

On publication, Scheduling checks all dated occurrences that use the same room code
(SES-28). This includes onsite and hybrid classes. Remote delivery reserves no physical
room. A draft can reserve trainer time without reserving the room. When two trainers
compete for one slot, only the first successful reservation stands. The other trainer
learns that the room is unavailable. The refusal reveals no roster.

A successful move frees the previous slot. A refusal keeps it. Cancellation and postponement
without a date release the affected reservations. A new date must pass the same check.

### Preventing commitment conflicts

Scheduling serializes confirmations for one account and checks all dated occurrences
before saving (USR-17). Adding or moving an occurrence of a published session passes the
same check (USR-18). Waiting list entries and unanswered invitations reserve no time.
Withdrawal, cancellation and undated postponement release the affected appointments.
If a trainer moves a class into another participant commitment, the participant keeps
the seat and receives a warning in the existing reschedule notice. The trainer learns
nothing about the other appointment.

Before taking an onsite seat, including an invitation or a switch from remote,
Scheduling checks short trips in either direction (ENR-60). A warning leaves the
request uncommitted. Acceptance repeats the checks and applies only to the same trips.
The reschedule email also warns the affected participant privately (NOT-35).
No travel decision creates a separate event.

### Waiting list policy

The [waiting list](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md) belongs to Scheduling.
The invitation is dispatched from the Scheduling outbox after commit (ADR 0172).

| Trigger | Scheduling's decision | Member outcome |
| --- | --- | --- |
| A verified member asks to wait for an onsite seat in a full room | Check eligibility and keep one request in arrival order for the session. | The member can leave the list. They hold no enrollment. |
| A withdrawal, refusal, capacity increase, seat change or place given back by a guest or left unconfirmed frees room | Check capacity across every occurrence, accounting for live offers. Reserve each complete seat for the next eligible member, for three days or until enrollment closes (WAI-15). | Only that member receives the invitation for that offer. |
| The member accepts in time | Recheck eligibility, ask for the prerequisites declaration (ENR-91) and exchange the reservation for a confirmed enrollment in one operation. | The ordinary enrollment notices follow. |
| The member declines or the offer expires | Release the reservation and consider the next member while enrollment remains open. End all the member's other requests for the training (WAI-16). | An old invitation cannot claim the seat. |
| Enrollment closes | End ordinary offers. Keep former positions for onsite priority. Settle the minimum on confirmed enrollments. | No old link works after closing. |
| The owner invites a member after a successful close | Check priority and room, record approval and issue a new personal offer (ENR-61). | Until the earlier of 24 hours and the first start, the member can accept or decline. Changed dates, place, seat or price require fresh consent. |
| A new session of the same training is published before its enrollment opens (WAI-12 to WAI-14) | During the ten days before the opening, hold one onsite seat each for the members still waiting for the training, first in, first out. While a seat is held, the enrollment period stays fixed and the session cannot return to draft. | Each member receives one email when their turn comes and enrolls themselves. The first served have seven days and the next until the opening, which ends every offer. With less than twenty-four hours left, nobody else is served and the requests stay. Declining or not answering ends all the member's requests for the training (WAI-16). |
| The new session is canceled while a seat is held (WAI-14) | End the offer and give the member their priority back. | Their request stays readable, with the end of the priority. No email is sent. |
| A trainer proposes a make-up class (ENR-100 to ENR-104) | Hold one place on that date for three days, never one kept for the waiting list, and only once enrollment is open to everybody. Give it back to the list first when it is refused or left unanswered. | The absent participant accepts or refuses. Three proposals at most. |

## What the boards show that the code does not

Reading the aggregates tells you what is allowed. Reading the boards tells you three things the code
never states in one place:

1. **One command writes to two contexts, and it used to have a mirror.** Erasing a trainer's
   account removes the Identity account, the `Trainer` and their trainings in one ambient
   transaction (ADR 0085). Registration once created the first two the same way (ADR 0040); since
   ADR 0126 it writes Identity alone, and becoming a trainer writes the Catalog alone. You would
   have to open several files to notice either, and nothing but these boards puts them beside each
   other.
2. **Every reaction is a side effect the domain must not know about.** Outbox rows, audit entries,
   the emails and index updates the worker delivers — none of them is a business rule, and none of
   them lives in an aggregate. Six reactions are the exception, and they stay in the domain: a
   canceled session ends its enrollments through `EnrollmentDomainService`, and opens the sheet of
   each occurrence it held through `AttendanceSheet.Open`, a rescheduled occurrence moves its sheet through
   `AttendanceSheet.Reschedule`, a completed session deletes the accommodation requests of its
   participants through `Enrollment.DeleteAccommodationRequest`, and a make-up closes, opens again or
   asks for a new confirmation with its absence, its enrollment or its class through
   `EnrollmentDomainService`, and a seat taken, declined or left unanswered settles what its member still
   waits for in the other sessions of the training through the same service, all inside the transaction
   (ADR 0135, ADR 0149, ADR 0150, ADR 0200, ADR 0202, ADR 0211, ADR 0213).
3. **The events were designed for their policies.** Carrying the old *and* the new value looks like
   redundancy until you see the two policies that would be impossible without it.
